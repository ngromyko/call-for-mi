using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

// ElevenLabs voices for ConversationRelay. Twilio's voice string is "VoiceId-model-speed_stability_similarity".
// Each call language gets a native speaker unless the admin or the user chose a voice, and every voice runs on
// the current model (v4): the older Flash models are what made the assistant sound robotic.
public static class ElevenLabsVoices
{
    // Lively but steady for a phone line. v3/v4 accept only speed 1.0.
    private const string DefaultSettings = "1.0_0.45_0.8";

    // Twilio's own ElevenLabs default voice for each language: a native speaker, no foreign accent.
    private static readonly Dictionary<string, string> Native = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pl-PL"] = "W0sqKm1Sfw1EzlCH14FQ",
        ["ru-RU"] = "AB9XsbSA4eLG12t2myjN",
        ["uk-UA"] = "nCqaTnIbLdME87OuQaZY",
        ["cs-CZ"] = "uYFJyGaibp4N2VwYQshk",
        ["de-DE"] = "FTNCalFNG5bRnkkaP5Ug",
        ["es-ES"] = "6xftrpatV0jGmFHxDjUv",
        ["en-US"] = "UgBBYS2sOqTuMpoF3BR0",
        ["fr-FR"] = "a5n9pJUnAhX4fn7lx3uo",
        ["it-IT"] = "uScy1bXtKz8vPzfdFsFw"
    };

    /// <summary>Voices a user may pick when the admin has not set a list: conversational voices that stay supported.</summary>
    public static readonly IReadOnlyList<VoiceChoice> DefaultChoices =
    [
        new() { Name = "Talia", Id = "OZ0L6eISlOejga3XjDFt" },
        new() { Name = "Jade", Id = "g7LVvkPWALzPxOQbF6OE" },
        new() { Name = "Alexandra", Id = "kdmDKE6EkgrWrrykO9Qt" },
        new() { Name = "Eddie", Id = "l7kNoIfnJKPg7779LI2t" },
        new() { Name = "Caleb", Id = "AaOhDHYJ1XLZk74lXhdE" },
        new() { Name = "Mark", Id = "1SM7GgM6IMuvQlz2BwM3" }
    ];

    /// <summary>The native voice ID for a call language such as "pl-PL", if there is one.</summary>
    public static string? NativeFor(string language) => Native.TryGetValue(language, out var voice) ? voice : null;

    public static bool IsUsed(TwilioOptions options) =>
        string.IsNullOrWhiteSpace(options.TtsProvider) ||
        string.Equals(options.TtsProvider, "ElevenLabs", StringComparison.Ordinal);

    /// <summary>The voice for one language of the call: the chosen voice for the call's language, a native one elsewhere.</summary>
    public static string For(string language, string callLanguage, string? chosen, string model)
    {
        var isCallLanguage = string.Equals(language, callLanguage, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(chosen) && (isCallLanguage || !Native.ContainsKey(language)))
        {
            return WithModel(chosen, model);
        }

        return Native.TryGetValue(language, out var native)
            ? $"{native}-{model}-{DefaultSettings}"
            : WithModel(chosen ?? "", model);
    }

    /// <summary>Moves a voice string to the given model; a bare voice ID gets the model and default settings.</summary>
    public static string WithModel(string voice, string model)
    {
        var parts = voice.Trim().Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || string.IsNullOrWhiteSpace(model))
        {
            return voice.Trim();
        }

        var settings = parts.Length >= 3 ? parts[2] : parts.Length == 2 && parts[1].Contains('.') ? parts[1] : DefaultSettings;
        var values = settings.Split('_');
        if (values.Length == 3 && IsNewModel(model))
        {
            values[0] = "1.0";
        }

        return $"{parts[0]}-{model}-{string.Join('_', values)}";
    }

    private static bool IsNewModel(string model) => model.StartsWith("v3", StringComparison.Ordinal) || model.StartsWith("v4", StringComparison.Ordinal);
}
