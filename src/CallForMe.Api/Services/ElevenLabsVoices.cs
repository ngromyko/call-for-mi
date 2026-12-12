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

    /// <summary>Voices a user may pick when the admin has not set a list: native, conversational speakers of each site language
    /// from the ElevenLabs library. A voice speaks its own language on the call; other languages get the native voice.</summary>
    public static readonly IReadOnlyList<VoiceChoice> DefaultChoices =
    [
        new() { Name = "Talia", Id = "OZ0L6eISlOejga3XjDFt", Language = "en-US" },
        new() { Name = "Jade", Id = "g7LVvkPWALzPxOQbF6OE", Language = "en-US" },
        new() { Name = "Alexandra", Id = "kdmDKE6EkgrWrrykO9Qt", Language = "en-US" },
        new() { Name = "Eddie", Id = "l7kNoIfnJKPg7779LI2t", Language = "en-US" },
        new() { Name = "Caleb", Id = "AaOhDHYJ1XLZk74lXhdE", Language = "en-US" },
        new() { Name = "Mark", Id = "1SM7GgM6IMuvQlz2BwM3", Language = "en-US" },
        new() { Name = "Наталья", Id = "dHAwRJVaEPhU907QLTPW", Language = "ru-RU" },
        new() { Name = "Лиза", Id = "CamFZN2KIaqnyvcaFe3E", Language = "ru-RU" },
        new() { Name = "Максим", Id = "6YjFofyVXU1ASguf2hTJ", Language = "ru-RU" },
        new() { Name = "Егор", Id = "qJBO8ZmKp4te7NTtYgzz", Language = "ru-RU" },
        new() { Name = "Марлена", Id = "W4ZBKBsXCMS1XKvLLTlU", Language = "uk-UA" },
        new() { Name = "Ярина", Id = "JOQst3wrnXwBfeTEW2ts", Language = "uk-UA" },
        new() { Name = "Володимир", Id = "B31Kx7rXmNnYqp1QWHR2", Language = "uk-UA" },
        new() { Name = "Михайло", Id = "Y2hoWSWMNUPHrfANpX56", Language = "uk-UA" },
        new() { Name = "Alicja", Id = "ldzFbnOs5w23MLcNBXQx", Language = "pl-PL" },
        new() { Name = "Aleksandra", Id = "NOWYzprzTwfZQqU76pBX", Language = "pl-PL" },
        new() { Name = "Maciej", Id = "Qs4qmNrqlneCgYPLSNQ7", Language = "pl-PL" },
        new() { Name = "Patryk", Id = "TfkrMC39TgmIwxRUP4Bd", Language = "pl-PL" },
        new() { Name = "Nadine", Id = "XFigb6fqZPxl2Q2dFOXN", Language = "de-DE" },
        new() { Name = "Nina", Id = "zLd785CYtzW2Wndqs0Wx", Language = "de-DE" },
        new() { Name = "Konrad", Id = "nRizl2WHqTxtSuBesijh", Language = "de-DE" },
        new() { Name = "Christian", Id = "Zk6PNhET4ocTIpiuaraU", Language = "de-DE" },
        new() { Name = "Valeria", Id = "SzSUM9aqTucCylaROOmf", Language = "es-ES" },
        new() { Name = "Maya", Id = "nbcvT3C2tyOd2OsRAtUf", Language = "es-ES" },
        new() { Name = "Pepe", Id = "Bjo910sM1tlOHJqsdAWP", Language = "es-ES" },
        new() { Name = "Tony", Id = "851ejYcv2BoNPjrkw93G", Language = "es-ES" }
    ];

    /// <summary>The native voice ID for a call language such as "pl-PL", if there is one.</summary>
    public static string? NativeFor(string language) => Native.TryGetValue(language, out var voice) ? voice : null;

    public static bool IsUsed(TwilioOptions options) =>
        string.IsNullOrWhiteSpace(options.TtsProvider) ||
        string.Equals(options.TtsProvider, "ElevenLabs", StringComparison.Ordinal);

    /// <summary>
    /// The voice for one language of the call. A chosen voice with a language of its own speaks only that language;
    /// one without speaks the call's language. Every other language gets its native voice.
    /// </summary>
    public static string For(string language, string callLanguage, string? chosen, string model, string? chosenLanguage = null)
    {
        var speaksIt = string.IsNullOrWhiteSpace(chosenLanguage)
            ? string.Equals(language, callLanguage, StringComparison.OrdinalIgnoreCase)
            : CallLanguages.SameLanguage(language, chosenLanguage);
        if (!string.IsNullOrWhiteSpace(chosen) && (speaksIt || !Native.ContainsKey(language)))
        {
            return WithModel(chosen, model);
        }

        // A language with no native voice of its own (Dutch, the Scandinavian ones) speaks through the English one:
        // the model is multilingual, so it speaks that language, with a slight accent.
        return Native.TryGetValue(language, out var native) || Native.TryGetValue("en-US", out native)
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
