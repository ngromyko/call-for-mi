using System.Collections.Concurrent;
using CallForMe.Api.Models;

namespace CallForMe.Api.Services;

/// <summary>
/// Free trial runs of a call, to see how the assistant talks before paying for a real one.
/// <list type="bullet">
/// <item>"text": no phone line at all. The user types what the other side says, the same assistant answers
/// as it would on a real call (same prompt, decisions, menus, questions to the user, translation).</item>
/// <item>"voice": Twilio calls the user's browser instead of a phone (Twilio Voice SDK), on the chosen engine.</item>
/// </list>
/// </summary>
public sealed class TrialCalls(
    ActiveRelayRegistry line,
    ConversationOrchestrator orchestrator,
    CallAgentManager agents,
    ILogger<TrialCalls> logger)
{
    public const string Text = "text";
    public const string Voice = "voice";
    /// <summary>Trial runs a day for one user (admins have no limit): they are free, so they are capped.</summary>
    public const int DailyLimit = 20;
    /// <summary>A voice trial is hung up by Twilio after this long (admins get <see cref="AdminVoiceSeconds"/>).</summary>
    public const int VoiceSeconds = 180;
    public const int AdminVoiceSeconds = 600;
    /// <summary>
    /// A voice trial after the free one, at about our cost: up to 3 minutes of a browser call through
    /// ConversationRelay (~$0.075 a minute) or Gemini (~$0.03). One credit is one dollar.
    /// </summary>
    public const decimal VoicePrice = 0.25m;
    /// <summary>Typed lines one trial run accepts: every line is an AI request.</summary>
    public const int MaxTypedLines = 60;

    private readonly ConcurrentDictionary<Guid, CallAgentSession> _sessions = new();
    private readonly ConcurrentDictionary<Guid, int> _typedLines = new();

    public static string? NormalizeMode(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        Text => Text,
        Voice => Voice,
        _ => null
    };

    public static int CountToday(IEnumerable<CallSession> calls, DateTimeOffset now) =>
        calls.Count(call => call.TestMode is not null && call.CreatedAt.UtcDateTime.Date == now.UtcDateTime.Date);

    /// <summary>
    /// The first voice trial that actually connected is the free one; one that never got through
    /// (microphone refused, page closed) does not use it up.
    /// </summary>
    public static bool HasFreeVoice(IEnumerable<CallSession> calls) =>
        !calls.Any(call => call.TestMode == Voice && call.AnsweredAt is not null);

    /// <summary>Starts a typed trial: the "line" is the user's keyboard, so the call is picked up at once.</summary>
    public async Task StartTextAsync(CallSession call, CancellationToken cancellationToken)
    {
        line.RegisterSimulated(
            call.Id,
            // Pressed digits are already in the transcript; there is no keypad to press them on.
            onDigits: _ => Task.CompletedTask,
            onEnd: () =>
            {
                Stop(call.Id);
                return Task.CompletedTask;
            });
        agents.PrepareOpening(call);
        await orchestrator.MarkConnectedAsync(call.Id, cancellationToken);
        _sessions[call.Id] = agents.Start(call.Id, typed: true);
    }

    /// <summary>A line typed for the other side. False when the trial run is over or has taken all its lines.</summary>
    public bool Post(Guid callId, string? text, bool typing)
    {
        if (!_sessions.ContainsKey(callId))
        {
            return false;
        }

        if (typing)
        {
            // Someone is still typing: like hearing them speak, it keeps the assistant from asking "are you there?".
            agents.Post(callId, AgentSignal.Partial(string.IsNullOrWhiteSpace(text) ? "…" : text));
            return true;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (_typedLines.AddOrUpdate(callId, 1, (_, count) => count + 1) > MaxTypedLines)
        {
            return false;
        }

        agents.Post(callId, AgentSignal.Final(text.Trim()));
        return true;
    }

    /// <summary>The "End call" button on a typed trial: closes the pretend line, which stops the assistant.</summary>
    public async Task EndAsync(Guid callId, CancellationToken cancellationToken)
    {
        if (line.IsSimulated(callId))
        {
            await line.SendEndAsync(callId, cancellationToken);
        }
    }

    private void Stop(Guid callId)
    {
        _typedLines.TryRemove(callId, out _);
        if (_sessions.TryRemove(callId, out var session))
        {
            agents.Stop(callId, session);
            logger.LogInformation("Typed trial run {CallId} ended.", callId);
        }
    }
}
