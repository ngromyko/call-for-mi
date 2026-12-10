namespace CallForMe.Api.Models;

public sealed class CallSession
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public string? DisplayName { get; set; }
    /// <summary>The caller chose the name, so the AI leaves it alone.</summary>
    public bool NamedByUser { get; set; }
    /// <summary>The user picked the call language, so the assistant keeps to it and does not switch.</summary>
    public bool LanguageByUser { get; set; }
    public required string PhoneNumber { get; set; }
    public required string Prompt { get; set; }
    /// <summary>Text of the documents the user attached for the assistant to consult. Not sent to the browser: it can be long.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Context { get; set; }
    public string Language { get; set; } = "en-US";
    public string UserLanguage { get; set; } = "ru-RU";
    public bool AutoPilot { get; set; } = true;
    public bool RecordingConsentConfirmed { get; set; }
    public bool Hidden { get; set; }
    public string? TwilioCallSid { get; set; }
    public CallStatus Status { get; set; } = CallStatus.Created;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? RingingAt { get; set; }
    public DateTimeOffset? AnsweredAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public long? DurationSeconds { get; set; }
    /// <summary>When the prepaid first minute went back to the user because nobody answered (set once, so it is never refunded twice).</summary>
    public DateTimeOffset? PrepaidRefundedAt { get; set; }
    /// <summary>When the unused seconds of the last paid minute went back to the user (set once, so it happens at most once).</summary>
    public DateTimeOffset? SecondsSettledAt { get; set; }
    /// <summary>A trial run, not a phone call: "text" (the user types the other side's lines) or "voice" (a call into the browser). Free and never billed.</summary>
    public string? TestMode { get; set; }
    /// <summary>The engine this call was started on ("ConversationRelay" or "GeminiLive"). Null for calls made before engines were recorded.</summary>
    public string? Engine { get; set; }
    /// <summary>The caller's own cap on the call's length, in minutes (never above the global one). Null: the global limit.</summary>
    public int? MaxMinutes { get; set; }
    /// <summary>The caller's own cap on waiting on hold, in minutes; 0 hangs up as soon as the call is put on hold. Null: the global limit.</summary>
    public int? MaxHoldMinutes { get; set; }
    /// <summary>What to do on voicemail: "leave_message" or "hang_up". Null (or "auto"): leave a message only if it serves the goal.</summary>
    public string? Voicemail { get; set; }
    /// <summary>
    /// The account's free first call: this many seconds from the answer cost nothing, and nothing was prepaid for it.
    /// Null for every other call.
    /// </summary>
    public int? FreeSeconds { get; set; }
    /// <summary>Free call only: minutes taken from the balance once the free seconds were over.</summary>
    public int? PaidMinutes { get; set; }
    public CallBilling? Billing { get; set; }
    public CallUsageMetrics Usage { get; set; } = new();
    public string? Error { get; set; }
    public CallSummary? Summary { get; set; }
    public CallAgentState Agent { get; set; } = new();
    public List<TranscriptEntry> Transcript { get; set; } = [];
    public List<ReplySuggestion> Suggestions { get; set; } = [];
}

public sealed class CallAgentState
{
    /// <summary>What the assistant believes is on the other end of the line right now.</summary>
    public CallPhase Phase { get; set; } = CallPhase.Connecting;
    public DateTimeOffset? PhaseSince { get; set; }
    /// <summary>A question the assistant needs the user to answer (in the user's language).</summary>
    public string? PendingQuestion { get; set; }
    /// <summary>A few likely answers to the pending question, for the user to send with one tap.</summary>
    public List<string> QuestionOptions { get; set; } = [];
    /// <summary>What secret code the line is asking for (label only, in the user's language). The code itself is never stored.</summary>
    public string? PendingSecret { get; set; }
    /// <summary>Who is on the line right now, as they introduced themselves (e.g. "Marta, consultant"). Null when unknown.</summary>
    public string? RemoteName { get; set; }
}

public enum CallPhase
{
    Connecting,
    Talking,
    Menu,
    OnHold,
    Voicemail,
    Ended
}

public sealed class CallBilling
{
    public string Currency { get; set; } = "USD";
    public string DestinationCountry { get; set; } = "unknown";
    public string PricingTier { get; set; } = "premium";
    public long BilledSeconds { get; set; }
    public decimal BilledMinutes { get; set; }
    public decimal CustomerRatePerMinute { get; set; }
    public decimal EstimatedCustomerCost { get; set; }
    public decimal TwilioVoiceRatePerMinute { get; set; }
    public decimal TwilioConversationRelayRatePerMinute { get; set; }
    public decimal AiEstimatedRatePerMinute { get; set; }
    public decimal? TwilioVoiceActualCost { get; set; }
    public string? TwilioVoiceActualCostUnit { get; set; }
    public DateTimeOffset? TwilioVoiceActualCostFetchedAt { get; set; }
    public string? TwilioVoiceActualCostError { get; set; }
    public decimal EstimatedProviderCost { get; set; }
    public decimal EstimatedMargin { get; set; }
    public decimal FinalProviderCost { get; set; }
    public decimal FinalMargin { get; set; }
    public DateTimeOffset CalculatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class CallUsageMetrics
{
    public int RemoteMessages { get; set; }
    public int AssistantMessages { get; set; }
    public int OperatorMessages { get; set; }
    public int AutopilotMessages { get; set; }
    public int SystemMessages { get; set; }
    public int Interruptions { get; set; }
    public int SuggestionsAvailable { get; set; }
    public int TranscriptCharacters { get; set; }
    public int TranslationCharacters { get; set; }
    public DateTimeOffset? FirstTranscriptAt { get; set; }
    public DateTimeOffset? LastTranscriptAt { get; set; }

    public static CallUsageMetrics From(CallSession call)
    {
        var transcript = call.Transcript;
        return new CallUsageMetrics
        {
            RemoteMessages = transcript.Count(entry => entry.Speaker == TranscriptSpeaker.Remote),
            AssistantMessages = transcript.Count(entry => entry.Speaker == TranscriptSpeaker.Assistant),
            OperatorMessages = transcript.Count(entry => entry.Source == "operator"),
            AutopilotMessages = transcript.Count(entry => entry.Source == "autopilot"),
            SystemMessages = transcript.Count(entry => entry.Speaker == TranscriptSpeaker.System),
            Interruptions = transcript.Count(entry => entry.Interrupted || (entry.Source == "conversation-relay" && entry.Speaker == TranscriptSpeaker.System)),
            SuggestionsAvailable = call.Suggestions.Count,
            TranscriptCharacters = transcript.Sum(entry => entry.Text.Length),
            TranslationCharacters = transcript.Sum(entry => entry.Translation?.Length ?? 0),
            FirstTranscriptAt = transcript.Count == 0 ? null : transcript.Min(entry => entry.Timestamp),
            LastTranscriptAt = transcript.Count == 0 ? null : transcript.Max(entry => entry.Timestamp)
        };
    }
}

public sealed class CallSummary
{
    public string Outcome { get; set; } = "";
    public string KeyPoint { get; set; } = "";
    public string NextStep { get; set; } = "";
    public string Tone { get; set; } = "";
    /// <summary>"achieved", "partial" or "failed"; empty for summaries made before this was recorded.</summary>
    public string Result { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TranscriptEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TranscriptSpeaker Speaker { get; set; }
    public required string Text { get; set; }
    public string? Translation { get; set; }
    public required string Source { get; set; }
    /// <summary>The other side started talking over this line before it was finished.</summary>
    public bool Interrupted { get; set; }
    /// <summary>The part of the line that was actually played before the interruption, when known.</summary>
    public string? HeardText { get; set; }
    /// <summary>For the other side's lines: who was speaking, when they introduced themselves.</summary>
    public string? SpeakerName { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record ReplySuggestion(string Text, string SpokenText);

public enum TranscriptSpeaker
{
    Remote,
    Assistant,
    System
}

public enum CallStatus
{
    Created,
    Queued,
    Calling,
    Ringing,
    InProgress,
    Completed,
    Failed,
    Busy,
    NoAnswer,
    Canceled
}
