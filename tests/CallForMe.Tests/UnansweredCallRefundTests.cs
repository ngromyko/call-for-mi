using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CallForMe.Tests;

public class UnansweredCallRefundTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(CallStatus.NoAnswer)]
    [InlineData(CallStatus.Busy)]
    [InlineData(CallStatus.Failed)]
    [InlineData(CallStatus.Canceled)]
    [InlineData(CallStatus.Completed)]
    public void An_ended_call_nobody_answered_is_refunded(CallStatus status)
    {
        Assert.True(UnansweredCallRefund.ShouldRefund(Call(status, answered: false)));
    }

    [Theory]
    [InlineData(CallStatus.Ringing, false)]
    [InlineData(CallStatus.Calling, false)]
    [InlineData(CallStatus.Completed, true)]
    [InlineData(CallStatus.NoAnswer, true)]
    public void A_live_or_answered_call_is_not_refunded(CallStatus status, bool answered)
    {
        Assert.False(UnansweredCallRefund.ShouldRefund(Call(status, answered)));
    }

    [Fact]
    public void Ringing_is_free_and_time_counts_from_the_answer()
    {
        var ringing = Call(CallStatus.Ringing, answered: false);
        Assert.Equal(0m, CallMinuteBillingService.RequiredMinutes(ringing, Created.AddSeconds(90)));
        Assert.Equal(TimeSpan.FromSeconds(10), CallMinuteBillingService.UntilNextMinute(ringing, 1m, Created.AddSeconds(90)));

        var answered = Call(CallStatus.InProgress, answered: true); // answered 45 s after it was created
        Assert.Equal(1m, CallMinuteBillingService.RequiredMinutes(answered, Created.AddSeconds(100)));
        Assert.Equal(2m, CallMinuteBillingService.RequiredMinutes(answered, Created.AddSeconds(110)));
    }

    [Fact]
    public async Task The_prepaid_minute_comes_back_once_however_often_the_end_is_seen()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-refund-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var host = new Host(folder);
            var database = new SqliteDatabase(storage, host);
            var calls = new SqliteCallRepository(database, storage, host);
            var billing = new SqliteBillingRepository(database);
            var refund = new UnansweredCallRefund(calls, billing, new FreeCalls(database), NullLogger<UnansweredCallRefund>.Instance);

            var call = Call(CallStatus.NoAnswer, answered: false);
            var clientId = $"user-{call.UserId!.Value:N}";
            await billing.CreditBalanceAsync(clientId, 5m, CancellationToken.None);
            var price = CallPricing.PerMinuteFor(call.PhoneNumber);
            await billing.DebitBalanceAsync(clientId, price, CancellationToken.None);
            await calls.CreateAsync(call, CancellationToken.None);

            Assert.True(await refund.RefundIfUnansweredAsync(call.Id, CancellationToken.None));
            Assert.False(await refund.RefundIfUnansweredAsync(call.Id, CancellationToken.None));
            Assert.Equal(5m, (await billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);
            Assert.NotNull((await calls.GetAsync(call.Id, CancellationToken.None))!.PrepaidRefundedAt);

            var answered = Call(CallStatus.Completed, answered: true);
            await calls.CreateAsync(answered, CancellationToken.None);
            Assert.False(await refund.RefundIfUnansweredAsync(answered.Id, CancellationToken.None));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task The_unused_part_of_the_last_prepaid_minute_comes_back_once()
    {
        await WithRefundAsync(async (calls, billing, refund) =>
        {
            // 61 s to Poland: 2 started minutes prepaid (0.70), 0.36 charged per second, 0.34 back.
            var call = Call(CallStatus.Completed, answered: true);
            call.DurationSeconds = 61;
            var clientId = $"user-{call.UserId!.Value:N}";
            await billing.CreditBalanceAsync(clientId, 5m, CancellationToken.None);
            await billing.DebitBalanceAsync(clientId, CallPricing.PrepaidForSeconds(call.PhoneNumber, 61), CancellationToken.None);
            await calls.CreateAsync(call, CancellationToken.None);

            Assert.Equal(0.34m, await refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(0m, await refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(4.64m, (await billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);   // 5 - 0.36
            Assert.NotNull((await calls.GetAsync(call.Id, CancellationToken.None))!.SecondsSettledAt);
        });
    }

    [Fact]
    public async Task A_call_of_whole_minutes_has_nothing_to_give_back()
    {
        await WithRefundAsync(async (calls, billing, refund) =>
        {
            var call = Call(CallStatus.Completed, answered: true);
            call.DurationSeconds = 120;
            var clientId = $"user-{call.UserId!.Value:N}";
            await billing.CreditBalanceAsync(clientId, 5m, CancellationToken.None);
            await calls.CreateAsync(call, CancellationToken.None);

            Assert.Equal(0m, await refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(5m, (await billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);
            Assert.NotNull((await calls.GetAsync(call.Id, CancellationToken.None))!.SecondsSettledAt);
        });
    }

    public static TheoryData<string> CallsNotSettled => ["unanswered", "test", "live", "no-duration"];

    [Theory]
    [MemberData(nameof(CallsNotSettled))]
    public async Task Unanswered_test_live_and_unmeasured_calls_are_not_settled(string kind)
    {
        await WithRefundAsync(async (calls, billing, refund) =>
        {
            var call = kind switch
            {
                "unanswered" => Call(CallStatus.Completed, answered: false),
                "live" => Call(CallStatus.InProgress, answered: true),
                _ => Call(CallStatus.Completed, answered: true)
            };
            call.DurationSeconds = kind == "no-duration" ? null : 61;
            call.TestMode = kind == "test" ? "browser" : null;
            var clientId = $"user-{call.UserId!.Value:N}";
            await billing.CreditBalanceAsync(clientId, 5m, CancellationToken.None);
            await calls.CreateAsync(call, CancellationToken.None);

            Assert.False(UnansweredCallRefund.ShouldSettleSeconds(call));
            Assert.Equal(0m, await refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(5m, (await billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);
            Assert.Null((await calls.GetAsync(call.Id, CancellationToken.None))!.SecondsSettledAt);
        });
    }

    private static async Task WithRefundAsync(Func<SqliteCallRepository, SqliteBillingRepository, UnansweredCallRefund, Task> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-refund-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var host = new Host(folder);
            var database = new SqliteDatabase(storage, host);
            var calls = new SqliteCallRepository(database, storage, host);
            var billing = new SqliteBillingRepository(database);
            await test(calls, billing, new UnansweredCallRefund(calls, billing, new FreeCalls(database), NullLogger<UnansweredCallRefund>.Instance));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private static CallSession Call(CallStatus status, bool answered) => new()
    {
        Id = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        PhoneNumber = "+48123456789",
        Prompt = "Book a table",
        Status = status,
        CreatedAt = Created,
        UpdatedAt = Created,
        AnsweredAt = answered ? Created.AddSeconds(45) : null
    };

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
