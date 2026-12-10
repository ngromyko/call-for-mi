using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace CallForMe.Tests;

public class CallLimitsTests
{
    private static readonly CallAgentOptions Global = new() { MaxCallMinutes = 40, MaxHoldMinutes = 25 };

    private static CreateCallRequest Request(int? maxMinutes = null, int? maxHold = null, string? voicemail = null) =>
        new("+48123456789", "Book a table for two at seven", MaxMinutes: maxMinutes, MaxHoldMinutes: maxHold, Voicemail: voicemail);

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(1, 0, "auto")]
    [InlineData(40, 25, "hang_up")]
    [InlineData(5, 3, "leave_message")]
    [InlineData(5, 3, "HANG_UP")]
    public void Accepts_limits_within_the_global_ones(int? maxMinutes, int? maxHold, string? voicemail) =>
        Assert.Empty(RequestValidation.Validate(Request(maxMinutes, maxHold, voicemail), Global));

    [Theory]
    [InlineData(0, null, null, "maxMinutes")]
    [InlineData(41, null, null, "maxMinutes")]
    [InlineData(-5, null, null, "maxMinutes")]
    [InlineData(null, -1, null, "maxHoldMinutes")]
    [InlineData(null, 26, null, "maxHoldMinutes")]
    [InlineData(null, null, "sometimes", "voicemail")]
    public void Rejects_limits_outside_the_bounds(int? maxMinutes, int? maxHold, string? voicemail, string field)
    {
        var errors = RequestValidation.Validate(Request(maxMinutes, maxHold, voicemail), Global);
        Assert.Equal([field], errors.Keys);
    }

    [Fact]
    public void Bounds_follow_the_configured_global_limits()
    {
        var tight = new CallAgentOptions { MaxCallMinutes = 10, MaxHoldMinutes = 5 };
        Assert.Contains("maxMinutes", RequestValidation.Validate(Request(maxMinutes: 11), tight).Keys);
        Assert.Contains("maxHoldMinutes", RequestValidation.Validate(Request(maxHold: 6), tight).Keys);
    }

    [Fact]
    public void A_call_without_limits_uses_the_global_ones()
    {
        var limits = CallLimits.Effective(40, 25, null, null, null);
        Assert.Equal(new CallLimits(40, 25, false, false, CallLimits.VoicemailAuto), limits);
        Assert.Equal(AgentSources.CallTooLong, limits.CallEndSource);
        Assert.Equal(AgentSources.HoldTimeout, limits.HoldEndSource);
        Assert.Null(limits.EndText(AgentSources.CallTooLong));
    }

    [Fact]
    public void A_per_call_limit_only_tightens_the_global_one()
    {
        var tighter = CallLimits.Effective(40, 25, 5, 0, "hang_up");
        Assert.Equal(5, tighter.CallMinutes);
        Assert.Equal(0, tighter.HoldMinutes);
        Assert.Equal(CallLimits.CallLimitSource, tighter.CallEndSource);
        Assert.Equal(CallLimits.HoldLimitSource, tighter.HoldEndSource);
        Assert.True(tighter.HangUpOnVoicemail);
        Assert.Contains("5 мин", tighter.EndText(CallLimits.CallLimitSource));

        // Stored before the global limit was lowered: the global one wins.
        var looser = CallLimits.Effective(20, 10, 30, 15, null);
        Assert.Equal((20, 10), (looser.CallMinutes, looser.HoldMinutes));
        Assert.Equal(AgentSources.CallTooLong, looser.CallEndSource);
        Assert.Equal(AgentSources.HoldTimeout, looser.HoldEndSource);
    }

    [Fact]
    public void The_voicemail_choice_reaches_both_engines_instructions()
    {
        var call = new CallSession { PhoneNumber = "+48123456789", Prompt = "Book a table", Voicemail = CallLimits.VoicemailHangUp };
        Assert.Contains("NOT to leave a message", GeminiCallPrompt.Instruction(call, "pl-PL"));
        Assert.Contains("NOT to leave a message", AiConversationService.VoicemailRule(call));

        call.Voicemail = CallLimits.VoicemailLeaveMessage;
        Assert.Contains("asked you to leave a message", GeminiCallPrompt.Instruction(call, "pl-PL"));
        Assert.Contains("asked you to leave a message", AiConversationService.VoicemailRule(call));

        call.Voicemail = null;
        Assert.Contains("only if a message serves the goal", GeminiCallPrompt.Instruction(call, "pl-PL"));
        Assert.Contains("only if the goal can be served by a message", AiConversationService.VoicemailRule(call));
    }

    [Fact]
    public async Task Limits_are_stored_and_read_back_and_older_calls_have_none()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-limits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var host = new Host(folder);
            var repository = new SqliteCallRepository(new SqliteDatabase(storage, host), storage, host);
            var now = DateTimeOffset.UtcNow;
            var limited = Call(now);
            limited.MaxMinutes = 5;
            limited.MaxHoldMinutes = 0;
            limited.Voicemail = CallLimits.VoicemailLeaveMessage;
            await repository.CreateAsync(limited, CancellationToken.None);
            var plain = await repository.CreateAsync(Call(now), CancellationToken.None);

            var reopened = new SqliteCallRepository(new SqliteDatabase(storage, host), storage, host);
            var read = await reopened.GetAsync(limited.Id, CancellationToken.None);
            Assert.NotNull(read);
            Assert.Equal((5, 0, "leave_message"), (read.MaxMinutes, read.MaxHoldMinutes, read.Voicemail));

            var old = await reopened.GetAsync(plain.Id, CancellationToken.None);
            Assert.NotNull(old);
            Assert.Null(old.MaxMinutes);
            Assert.Null(old.MaxHoldMinutes);
            Assert.Null(old.Voicemail);
            Assert.Equal(CallLimits.Global(Global), CallLimits.Effective(Global, old));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private static CallSession Call(DateTimeOffset createdAt) => new()
    {
        Id = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        PhoneNumber = "+48123456789",
        Prompt = "Book a table",
        Status = CallStatus.Completed,
        CreatedAt = createdAt,
        UpdatedAt = createdAt
    };

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
