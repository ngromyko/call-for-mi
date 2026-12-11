namespace CallForMe.Api.Options;

/// <summary>Which engine carries the voice of a call. Chosen on the admin page; ConversationRelay unless switched.</summary>
public sealed class CallEngineOptions
{
    public const string SectionName = "CallEngine";

    /// <summary>Twilio ConversationRelay: Twilio hears and speaks, our own LLM writes the words.</summary>
    public const string ConversationRelay = "ConversationRelay";
    /// <summary>Twilio Media Streams (raw audio) bridged to Google's Gemini Live speech-to-speech model.</summary>
    public const string GeminiLive = "GeminiLive";

    public string Engine { get; set; } = ConversationRelay;

    public static string Normalize(string? engine) =>
        string.Equals(engine?.Trim(), GeminiLive, StringComparison.OrdinalIgnoreCase) ? GeminiLive : ConversationRelay;

    /// <summary>The engine a new call actually uses: Gemini Live only when it is chosen and has a key.</summary>
    public string EffectiveEngine(GeminiLiveOptions gemini) =>
        Normalize(Engine) == GeminiLive && gemini.IsConfigured ? GeminiLive : ConversationRelay;
}

public sealed class GeminiLiveOptions
{
    public const string SectionName = "Gemini";

    /// <summary>The stable Live model at the time of writing (gemini-4-live, December 2026); the admin can type another id.</summary>
    public const string DefaultModel = "gemini-4-live";
    public const string DefaultVoice = "Kore";

    /// <summary>These options for one call in the voice the user picked: it wins over the admin's voices.</summary>
    public GeminiLiveOptions WithVoice(string voice)
    {
        var copy = Copy();
        copy.Voice = voice;
        copy.VoicesByLanguage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        return copy;
    }

    /// <summary>A copy that can be changed without touching these options.</summary>
    public GeminiLiveOptions Copy()
    {
        var copy = (GeminiLiveOptions)MemberwiseClone();
        copy.VoicesByLanguage = new Dictionary<string, string>(VoicesByLanguage, StringComparer.OrdinalIgnoreCase);
        return copy;
    }

    /// <summary>Plain (not Live) model that tells the other side's language from their first words.</summary>
    public const string DefaultDetectModel = "gemini-flash-latest";
    public const string DefaultEndpoint =
        "wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent";

    /// <summary>Gemini API key from Google AI Studio. Typed by the admin, never sent back to the page or logged.</summary>
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = DefaultModel;
    /// <summary>Prebuilt voice for every call. Empty = picked per call language (see <see cref="VoicesByLanguage"/>).</summary>
    public string Voice { get; set; } = "";
    /// <summary>Optional voice per language, keyed by the language part ("ru", "pl") or the full code ("pt-BR").</summary>
    public Dictionary<string, string> VoicesByLanguage { get; set; } = [];
    public string Endpoint { get; set; } = DefaultEndpoint;
    /// <summary>
    /// Thinking level for models that support it (gemini-4-live: MINIMAL, LOW, MEDIUM, HIGH). Empty = not sent,
    /// which keeps the model's fastest default. Other levels turn tools into non-blocking only.
    /// </summary>
    public string ThinkingLevel { get; set; } = "";
    /// <summary>Lets the agent look up public facts (weather, opening hours) with Google Search during the call.</summary>
    public bool GoogleSearch { get; set; } = true;
    public string DetectModel { get; set; } = DefaultDetectModel;
    /// <summary>
    /// Silence after the other side's words before the model answers, in milliseconds. The server default is about
    /// 800; Google recommends 500 to 800. People on the phone hang up when the caller is slow to answer. 0 = server default.
    /// </summary>
    public int SilenceDurationMs { get; set; } = 500;
    /// <summary>
    /// Makes a sound count as speech less easily, so a cough or a short "hello?" cuts the assistant off less often.
    /// Off by default: not tried on real calls yet, and a quiet speaker may then go unnoticed.
    /// </summary>
    public bool LowStartSensitivity { get; set; }
    /// <summary>Makes the server decide sooner that the other side has finished speaking.</summary>
    public bool HighEndSensitivity { get; set; }
    /// <summary>
    /// The rate the other side's audio is sent to the model at: 16000 (raised from the line's 8 kHz) or 8000 (as it
    /// is). Google's guide says gemini-4-live has voice detection tuned for phone lines at 8000, but measured here on
    /// 11 Dec 2026 it was worse: replies came later (median 1.3 s against 1.0 s, on a noisy line 2 s and more against
    /// 1.1 s) and in 11 of 26 trial calls the sessions were dropped by the server, against none of 42 at 16000.
    /// </summary>
    public int InputSampleRate { get; set; } = 16000;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public string ModelOrDefault => string.IsNullOrWhiteSpace(Model) ? DefaultModel : Model.Trim();
}
