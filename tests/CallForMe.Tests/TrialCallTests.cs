using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace CallForMe.Tests;

public class TrialCallTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_browser_token_is_a_twilio_access_token_signed_with_the_key_secret()
    {
        var token = TwilioBrowserCalls.CreateAccessToken("AC123", "SK456", "secret", "trial-abc", Now);
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);

        using var header = JsonDocument.Parse(FromBase64Url(parts[0]));
        Assert.Equal("HS256", header.RootElement.GetProperty("alg").GetString());
        Assert.Equal("twilio-fpa;v=1", header.RootElement.GetProperty("cty").GetString());

        using var payload = JsonDocument.Parse(FromBase64Url(parts[1]));
        var root = payload.RootElement;
        Assert.Equal("SK456", root.GetProperty("iss").GetString());
        Assert.Equal("AC123", root.GetProperty("sub").GetString());
        Assert.Equal(Now.ToUnixTimeSeconds() + 1800, root.GetProperty("exp").GetInt64());
        var grants = root.GetProperty("grants");
        Assert.Equal("trial-abc", grants.GetProperty("identity").GetString());
        Assert.True(grants.GetProperty("voice").GetProperty("incoming").GetProperty("allow").GetBoolean());

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes("secret"), Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));
        Assert.Equal(expected, FromBase64Url(parts[2]));
    }

    [Theory]
    [InlineData("text", "text")]
    [InlineData(" Voice ", "voice")]
    [InlineData("phone", null)]
    [InlineData(null, null)]
    public void Only_text_and_voice_are_trial_modes(string? mode, string? expected) =>
        Assert.Equal(expected, TrialCalls.NormalizeMode(mode));

    [Fact]
    public void The_daily_limit_counts_only_todays_trials()
    {
        var calls = new[]
        {
            Call("text", Now.AddHours(-1)),
            Call("voice", Now.AddHours(-2)),
            Call(null, Now.AddHours(-1)),
            Call("text", Now.AddDays(-1))
        };
        Assert.Equal(2, TrialCalls.CountToday(calls, Now));
    }

    [Fact]
    public void Only_a_voice_trial_that_got_through_uses_up_the_free_one()
    {
        var unanswered = Call("voice", Now);
        var typed = Call("text", Now);
        typed.AnsweredAt = Now;
        Assert.True(TrialCalls.HasFreeVoice([unanswered, typed]));

        var answered = Call("voice", Now);
        answered.AnsweredAt = Now;
        Assert.False(TrialCalls.HasFreeVoice([unanswered, answered]));
    }

    [Fact]
    public void A_trial_is_never_charged_or_refunded()
    {
        var trial = Call("voice", Now);
        trial.Status = CallStatus.NoAnswer;
        Assert.False(UnansweredCallRefund.ShouldRefund(trial));

        trial.Status = CallStatus.Completed;
        trial.AnsweredAt = Now;
        trial.CompletedAt = Now.AddMinutes(3);
        trial.DurationSeconds = 180;
        var billing = new CallBillingService(new Monitor<TwilioOptions>(new TwilioOptions())).Calculate(trial);
        Assert.Equal(0m, billing.EstimatedCustomerCost);
        Assert.Equal(0m, billing.BilledMinutes);
    }

    [Fact]
    public async Task A_typed_trial_line_takes_speech_and_hands_over_the_end()
    {
        var registry = new ActiveRelayRegistry(Microsoft.Extensions.Options.Options.Create(new TwilioOptions()));
        var callId = Guid.NewGuid();
        var ended = 0;
        registry.RegisterSimulated(callId, _ => Task.CompletedTask, () => { ended++; return Task.CompletedTask; });

        Assert.True(registry.IsConnected(callId));
        Assert.True(await registry.SendTextAsync(callId, "Dzień dobry", CancellationToken.None));
        Assert.True(await registry.SendDigitsAsync(callId, "1", CancellationToken.None));
        Assert.True(await registry.SendEndAsync(callId, CancellationToken.None));
        Assert.Equal(1, ended);

        // Once ended, the pretend line is gone: a second end does nothing.
        Assert.False(registry.IsSimulated(callId));
        Assert.False(await registry.SendEndAsync(callId, CancellationToken.None));
        Assert.Equal(1, ended);
    }

    [Fact]
    public async Task Trial_mode_and_engine_are_stored_with_the_call()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-trial-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var host = new Host(folder);
            var calls = new SqliteCallRepository(new SqliteDatabase(storage, host), storage, host);
            var call = Call("voice", Now);
            call.Engine = CallEngineOptions.GeminiLive;
            call.PhoneNumber = "";
            await calls.CreateAsync(call, CancellationToken.None);

            var stored = await calls.GetAsync(call.Id, CancellationToken.None);
            Assert.Equal("voice", stored!.TestMode);
            Assert.Equal(CallEngineOptions.GeminiLive, stored.Engine);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private static CallSession Call(string? testMode, DateTimeOffset created) => new()
    {
        Id = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        PhoneNumber = "+48123456789",
        Prompt = "Book a table for two",
        TestMode = testMode,
        Status = CallStatus.InProgress,
        CreatedAt = created,
        UpdatedAt = created
    };

    private static byte[] FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }

    private sealed class Monitor<T>(T value) : Microsoft.Extensions.Options.IOptionsMonitor<T>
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
