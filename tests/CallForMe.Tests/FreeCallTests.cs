using CallForMe.Api.Endpoints;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

/// <summary>
/// The free first call of a new Google, Facebook or Telegram account: up to 3 minutes to any country, no balance needed.
/// </summary>
public class FreeCallTests
{
    private static readonly DateTimeOffset Answered = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Poland = "+48123456789";     // 0.35 a minute
    private const string Moldova = "+37322123456";    // 1.35 a minute: dearer than the old 1-credit gift

    [Fact]
    public async Task A_new_social_account_gets_one_free_call_instead_of_credits()
    {
        await WithAsync(async db =>
        {
            var user = await db.NewUserAsync();
            var gift = await AuthEndpoints.GiveWelcomeBonusAsync(db.Billing, db.FreeCalls, new WelcomeBonusOptions(), user, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(180, gift.FreeCallSeconds);
            Assert.Equal(0m, gift.Credits);
            Assert.Equal(0m, (await db.Billing.GetBalanceAsync(ClientId(user.Id), CancellationToken.None)).Balance);
            Assert.Equal(180, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));
            Assert.Equal("available", (await db.Users.ListWithStatsAsync(CancellationToken.None)).Single(item => item.Id == user.Id).FreeCall);

            // Given once: a second grant changes nothing.
            Assert.False(await db.FreeCalls.GrantAsync(user.Id, 600, CancellationToken.None));
            Assert.Equal(180, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));
        });
    }

    [Fact]
    public async Task With_the_offer_off_a_new_account_gets_the_welcome_credits_and_no_free_call()
    {
        await WithAsync(async db =>
        {
            var user = await db.NewUserAsync();
            var options = new WelcomeBonusOptions { FreeCallEnabled = false, Credits = 1m };
            var gift = await AuthEndpoints.GiveWelcomeBonusAsync(db.Billing, db.FreeCalls, options, user, NullLogger.Instance, CancellationToken.None);

            Assert.Equal(0, gift.FreeCallSeconds);
            Assert.Equal(1m, gift.Credits);
            Assert.Equal(1m, (await db.Billing.GetBalanceAsync(ClientId(user.Id), CancellationToken.None)).Balance);
            Assert.Equal(0, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));
            Assert.Equal(0, options.EffectiveFreeCallSeconds);
            Assert.Equal(180, new WelcomeBonusOptions().EffectiveFreeCallSeconds);
        });
    }

    [Fact]
    public async Task An_account_with_a_username_and_password_and_older_accounts_have_no_free_call()
    {
        await WithAsync(async db =>
        {
            var (registered, error) = await db.Users.RegisterAsync("someone", "long-enough-password", CancellationToken.None);
            Assert.Null(error);
            Assert.Equal(0, await db.FreeCalls.AvailableSecondsAsync(registered!.Id, CancellationToken.None));
            Assert.Equal(0, await db.FreeCalls.TryTakeAsync(registered.Id, Guid.NewGuid(), CancellationToken.None));

            // An account made before the offer: nothing was granted, so nothing to take.
            var older = await db.NewUserAsync();
            Assert.Equal(0, await db.FreeCalls.TryTakeAsync(older.Id, Guid.NewGuid(), CancellationToken.None));
            Assert.Null((await db.Users.ListWithStatsAsync(CancellationToken.None)).Single(item => item.Id == older.Id).FreeCall);
        });
    }

    [Theory]
    [InlineData(Poland)]
    [InlineData(Moldova)]
    public async Task Nothing_is_charged_for_a_free_call_under_three_minutes_to_any_country(string phone)
    {
        await WithAsync(async db =>
        {
            var (user, call) = await db.StartFreeCallAsync(phone);
            Assert.Equal(180, call.FreeSeconds);
            // Nothing was prepaid, and nothing is due while the free seconds run.
            Assert.Equal(0m, CallMinuteBillingService.PrepaidAtStart(call));
            Assert.Equal(0m, CallMinuteBillingService.RequiredMinutes(call, Answered.AddSeconds(179)));
            var (paidUp, charged, _) = await CallMinuteBillingService.ChargeDueMinutesAsync(call, 0m, Answered.AddSeconds(179), db.Billing, db.Calls, CancellationToken.None);
            Assert.True(paidUp);
            Assert.Equal(0m, charged);

            var ended = await db.EndAsync(call, seconds: 170);
            Assert.Equal(0m, await db.Refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(0m, (await db.Billing.GetBalanceAsync(ClientId(user.Id), CancellationToken.None)).Balance);
            Assert.Equal(0m, new CallBillingService(new Monitor<TwilioOptions>(new TwilioOptions())).Calculate(ended).EstimatedCustomerCost);

            // Somebody answered: the free call is spent.
            Assert.Equal(0, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));
            Assert.Equal(0, await db.FreeCalls.TryTakeAsync(user.Id, Guid.NewGuid(), CancellationToken.None));
            var stats = (await db.Users.ListWithStatsAsync(CancellationToken.None)).Single(item => item.Id == user.Id);
            Assert.Equal("used", stats.FreeCall);
            Assert.NotNull(stats.FreeCallUsedAt);
        });
    }

    [Theory]
    [InlineData(Poland, 0.35, 0.12)]      // 20 s past the free minutes at 0.35 a minute
    [InlineData(Moldova, 1.35, 0.45)]     // 20 s at 1.35 a minute
    public async Task After_three_minutes_a_free_call_is_charged_as_usual(string phone, double perMinute, double charge)
    {
        await WithAsync(async db =>
        {
            var (user, call) = await db.StartFreeCallAsync(phone);
            var clientId = ClientId(user.Id);
            await db.Billing.CreditBalanceAsync(clientId, 5m, CancellationToken.None);

            // The first paid minute starts with second 181 and is taken then, like any call's next minute.
            Assert.Equal(1m, CallMinuteBillingService.RequiredMinutes(call, Answered.AddSeconds(181)));
            var (paidUp, charged, _) = await CallMinuteBillingService.ChargeDueMinutesAsync(call, 0m, Answered.AddSeconds(181), db.Billing, db.Calls, CancellationToken.None);
            Assert.True(paidUp);
            Assert.Equal(1m, charged);
            Assert.Equal(5m - (decimal)perMinute, (await db.Billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);
            Assert.Equal(1, (await db.Calls.GetAsync(call.Id, CancellationToken.None))!.PaidMinutes);
            // The next one is due a minute later: 3:00 free + 1:00 paid.
            Assert.Equal(2m, CallMinuteBillingService.RequiredMinutes(call, Answered.AddSeconds(241)));
            Assert.InRange(CallMinuteBillingService.UntilNextMinute(call, 1m, Answered.AddSeconds(230)).TotalSeconds, 10.1, 10.3);

            // Ended at 3:20: of the paid minute only 20 s are kept, the rest goes back.
            var ended = await db.EndAsync(call, seconds: 200);
            Assert.Equal((decimal)perMinute - (decimal)charge, await db.Refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(0m, await db.Refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(5m - (decimal)charge, (await db.Billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);
            Assert.Equal((decimal)charge, new CallBillingService(new Monitor<TwilioOptions>(new TwilioOptions())).Calculate(ended).EstimatedCustomerCost);
        });
    }

    [Fact]
    public async Task With_no_balance_a_free_call_is_cut_off_at_three_minutes_and_costs_nothing()
    {
        await WithAsync(async db =>
        {
            var (user, call) = await db.StartFreeCallAsync(Moldova);
            var clientId = ClientId(user.Id);

            // The billing wakes right after the free seconds end…
            Assert.InRange(CallMinuteBillingService.UntilNextMinute(call, 0m, Answered.AddSeconds(170)).TotalSeconds, 10.1, 10.3);
            Assert.Equal(0m, CallMinuteBillingService.RequiredMinutes(call, Answered.AddSeconds(180)));
            // …and with nothing to pay the next minute with, says the call has to end.
            var (paidUp, charged, error) = await CallMinuteBillingService.ChargeDueMinutesAsync(call, 0m, Answered.AddSeconds(180.2), db.Billing, db.Calls, CancellationToken.None);
            Assert.False(paidUp);
            Assert.Equal(0m, charged);
            Assert.False(string.IsNullOrEmpty(error));
            Assert.Equal(0m, (await db.Billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);

            // The phone company may count a second or two more than 180: still nothing is charged, nothing "returned".
            await db.EndAsync(call, seconds: 182);
            Assert.Equal(0m, await db.Refund.SettleSecondsAsync(call.Id, CancellationToken.None));
            Assert.Equal(0m, (await db.Billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);
        });
    }

    [Theory]
    [InlineData(CallStatus.NoAnswer)]
    [InlineData(CallStatus.Busy)]
    [InlineData(CallStatus.Failed)]
    [InlineData(CallStatus.Canceled)]
    public async Task A_call_nobody_answered_does_not_use_up_the_free_call(CallStatus status)
    {
        await WithAsync(async db =>
        {
            var (user, call) = await db.StartFreeCallAsync(Poland, answered: false);
            var clientId = ClientId(user.Id);
            // While that call is ringing, a second one is not free.
            Assert.Equal(0, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));

            await db.Calls.MutateAsync(call.Id, stored => stored.Status = status, CancellationToken.None);
            Assert.True(await db.Refund.RefundIfUnansweredAsync(call.Id, CancellationToken.None));
            Assert.False(await db.Refund.RefundIfUnansweredAsync(call.Id, CancellationToken.None));

            // Nothing was prepaid, so no money comes "back"; the free call does.
            Assert.Equal(0m, (await db.Billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);
            Assert.Equal(180, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));
            Assert.Equal(180, await db.FreeCalls.TryTakeAsync(user.Id, Guid.NewGuid(), CancellationToken.None));
        });
    }

    [Fact]
    public async Task Of_calls_started_at_the_same_moment_only_one_is_free()
    {
        await WithAsync(async db =>
        {
            var user = await db.NewUserAsync();
            await db.FreeCalls.GrantAsync(user.Id, 180, CancellationToken.None);

            var taken = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ =>
                Task.Run(() => db.FreeCalls.TryTakeAsync(user.Id, Guid.NewGuid(), CancellationToken.None))));

            Assert.Equal(1, taken.Count(seconds => seconds == 180));
            Assert.Equal(23, taken.Count(seconds => seconds == 0));
            Assert.Equal(0, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));
        });
    }

    [Fact]
    public async Task A_spent_free_call_cannot_be_given_back_by_another_call()
    {
        await WithAsync(async db =>
        {
            var (user, call) = await db.StartFreeCallAsync(Poland);
            // A different call cannot release it; nor can the call itself once it was answered.
            Assert.False(await db.FreeCalls.GiveBackAsync(user.Id, Guid.NewGuid(), CancellationToken.None));
            await db.FreeCalls.MarkUsedAsync(user.Id, call.Id, CancellationToken.None);
            Assert.False(await db.FreeCalls.GiveBackAsync(user.Id, call.Id, CancellationToken.None));
            Assert.Equal(0, await db.FreeCalls.AvailableSecondsAsync(user.Id, CancellationToken.None));
        });
    }

    [Fact]
    public void An_ordinary_call_is_billed_exactly_as_before()
    {
        var call = new CallSession { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), PhoneNumber = Poland, Prompt = "test", AnsweredAt = Answered };
        Assert.Equal(1m, CallMinuteBillingService.PrepaidAtStart(call));
        Assert.Equal(1m, CallMinuteBillingService.RequiredMinutes(call, Answered.AddSeconds(30)));
        Assert.Equal(4m, CallMinuteBillingService.RequiredMinutes(call, Answered.AddSeconds(181)));
        Assert.Equal(200, CallPricing.BillableSeconds(200, null));
        Assert.Equal(20, CallPricing.BillableSeconds(200, 180));
        Assert.Equal(0, CallPricing.BillableSeconds(170, 180));
    }

    private static string ClientId(Guid userId) => $"user-{userId:N}";

    private static async Task WithAsync(Func<Db, Task> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-freecall-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var host = new Host(folder);
            var database = new SqliteDatabase(storage, host);
            await test(new Db(database, storage, host));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private sealed class Db
    {
        private int _accounts;

        public Db(SqliteDatabase database, IOptions<StorageOptions> storage, IHostEnvironment host)
        {
            Calls = new SqliteCallRepository(database, storage, host);
            Billing = new SqliteBillingRepository(database);
            Users = new SqliteUserRepository(database, new Monitor<AdminOptions>(new AdminOptions()));
            FreeCalls = new FreeCalls(database);
            Refund = new UnansweredCallRefund(Calls, Billing, FreeCalls, NullLogger<UnansweredCallRefund>.Instance);
        }

        public SqliteCallRepository Calls { get; }
        public SqliteBillingRepository Billing { get; }
        public SqliteUserRepository Users { get; }
        public FreeCalls FreeCalls { get; }
        public UnansweredCallRefund Refund { get; }

        public async Task<UserAccountView> NewUserAsync()
        {
            var number = Interlocked.Increment(ref _accounts);
            var (user, created) = await Users.GetOrCreateGoogleAsync(
                new GoogleUserProfile($"google-{number}", $"person{number}@example.com", $"Person {number}"), CancellationToken.None);
            Assert.True(created);
            return user;
        }

        /// <summary>A new account whose first call took the free call, the way the call endpoint starts it.</summary>
        public async Task<(UserAccountView User, CallSession Call)> StartFreeCallAsync(string phone, bool answered = true)
        {
            var user = await NewUserAsync();
            Assert.True(await FreeCalls.GrantAsync(user.Id, 180, CancellationToken.None));
            var call = new CallSession
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                PhoneNumber = phone,
                Prompt = "Book a table",
                Status = answered ? CallStatus.InProgress : CallStatus.Ringing,
                CreatedAt = Answered.AddSeconds(-20),
                UpdatedAt = Answered,
                AnsweredAt = answered ? Answered : null
            };
            call.FreeSeconds = await FreeCalls.TryTakeAsync(user.Id, call.Id, CancellationToken.None);
            await Calls.CreateAsync(call, CancellationToken.None);
            return (user, call);
        }

        public async Task<CallSession> EndAsync(CallSession call, long seconds) =>
            (await Calls.MutateAsync(call.Id, stored =>
            {
                stored.Status = CallStatus.Completed;
                stored.DurationSeconds = seconds;
                stored.CompletedAt = Answered.AddSeconds(seconds);
            }, CancellationToken.None))!;
    }

    private sealed class Monitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
