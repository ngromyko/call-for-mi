using CallForMe.Api.Models;

namespace CallForMe.Api.Services;

public enum AgentAction { Say, Wait, Press, Hangup }

public enum RemoteKind { Unknown, Human, Ivr, Hold, Voicemail }

public enum AgentEventKind { RemoteSpeech, ConnectedSilent, Silence }

public sealed record AgentEvent(AgentEventKind Kind, int SilenceSeconds = 0, int Attempt = 0, bool LastChance = false);

public sealed record AgentDecision(AgentAction Action, string Say, string Digits, RemoteKind Kind, string AskUser, string NeedSecret = "", string RemoteName = "", string SpokenLanguage = "");

public sealed record RemoteAnnotation(string Translation, IReadOnlyList<ReplySuggestion> Suggestions);

/// <summary>Transcript "source" codes written by the call agent. The UI localizes system lines by these codes.</summary>
public static class AgentSources
{
    public const string Autopilot = "autopilot";
    public const string Filler = "filler";
    public const string DigitsSent = "dtmf-sent";
    public const string DigitsReceived = "dtmf-received";
    public const string SecretDigits = "dtmf-secret";
    public const string HoldStart = "hold-start";
    public const string HoldEnd = "hold-end";
    public const string HoldTimeout = "hold-timeout";
    public const string Voicemail = "voicemail";
    public const string AgentHangup = "agent-hangup";
    /// <summary>The other side hung up while the assistant was still on the line.</summary>
    public const string RemoteHangup = "remote-hangup";
    /// <summary>The connection between Twilio and this server broke: nobody hung up.</summary>
    public const string LineLost = "line-lost";
    /// <summary>This server was restarted (a deploy) while the call was on.</summary>
    public const string ServiceRestart = "service-restart";
    /// <summary>The user ended the call from the app.</summary>
    public const string UserHangup = "user-hangup";
    /// <summary>The balance ran out mid-call and the service ended it.</summary>
    public const string OutOfCredits = "out-of-credits";
    /// <summary>The free first call reached the end of its free minutes with nothing on the balance.</summary>
    public const string FreeCallOver = "free-call-over";
    public const string SilenceHangup = "silence-hangup";
    public const string CallTooLong = "call-too-long";
    public const string AiError = "ai-error";
    public const string LanguageSwitch = "language-switch";
    /// <summary>A reply or instruction the user typed during a Gemini Live call; the model says it in its own words.</summary>
    public const string UserInstruction = "user-instruction";
}

/// <summary>The language model behind the call.</summary>
public interface ICallBrain
{
    Task<AgentDecision> DecideAsync(CallSession call, AgentEvent agentEvent, CancellationToken cancellationToken);
    Task<RemoteAnnotation> AnnotateAsync(CallSession call, string remoteText, bool withSuggestions, CancellationToken cancellationToken);
    Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken);
    Task<string?> OpeningAsync(CallSession call, CancellationToken cancellationToken);
}

/// <summary>The live phone line (Twilio ConversationRelay socket).</summary>
public interface ICallLine
{
    Task<bool> SendTextAsync(Guid callId, string text, CancellationToken cancellationToken);
    /// <summary>The next thing said on this call cannot be cut off by sound from the other side.</summary>
    void ProtectNextSpeech(Guid callId) { }
    Task<bool> SendDigitsAsync(Guid callId, string digits, CancellationToken cancellationToken);
    Task<bool> SendEndAsync(Guid callId, CancellationToken cancellationToken);
    /// <summary>Switches what the line listens for and speaks in. False when the line cannot switch.</summary>
    Task<bool> SendLanguageAsync(Guid callId, string language, CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>Call storage plus live updates to the user's screen.</summary>
public interface ICallJournal
{
    Task<CallSession?> GetCallAsync(Guid callId, CancellationToken cancellationToken);
    Task<TranscriptEntry?> AddRemoteAsync(Guid callId, string text, CancellationToken cancellationToken);
    Task AnnotateRemoteAsync(Guid callId, Guid entryId, RemoteAnnotation annotation, bool replaceSuggestions, CancellationToken cancellationToken);
    Task<TranscriptEntry?> SayAsync(Guid callId, string spokenText, string? translation, string source, CancellationToken cancellationToken);
    /// <summary>Writes down what the assistant already said on the line (engines that speak by themselves, like Gemini Live).</summary>
    Task<TranscriptEntry?> RecordSpokenAsync(Guid callId, string spokenText, string source, CancellationToken cancellationToken) =>
        SayAsync(callId, spokenText, null, source, cancellationToken);
    Task SetTranslationAsync(Guid callId, Guid entryId, string translation, CancellationToken cancellationToken);
    Task AddSystemAsync(Guid callId, string text, string source, CancellationToken cancellationToken);
    Task SetAgentStateAsync(Guid callId, CallPhase phase, string? pendingQuestion, bool updateQuestion, CancellationToken cancellationToken);
    /// <summary>Shows (or clears, with null) the request for a secret code the user enters on the keypad.</summary>
    Task SetPendingSecretAsync(Guid callId, string? label, CancellationToken cancellationToken) => Task.CompletedTask;
    /// <summary>Records who is on the line now (null = a new, not yet introduced speaker) and labels their recent lines.</summary>
    Task SetRemoteNameAsync(Guid callId, string? name, CancellationToken cancellationToken) => Task.CompletedTask;
    /// <summary>Records the language the call moved to.</summary>
    Task SetLanguageAsync(Guid callId, string language, CancellationToken cancellationToken) => Task.CompletedTask;
    Task MarkInterruptedAsync(Guid callId, string? heardText, CancellationToken cancellationToken);
}

public interface ICallHangup
{
    Task HangUpAsync(Guid callId, CancellationToken cancellationToken);
}
