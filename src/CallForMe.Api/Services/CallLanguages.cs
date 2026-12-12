namespace CallForMe.Api.Services;

/// <summary>The languages a call can be held in, and the first guess from the number's country.</summary>
public static class CallLanguages
{
    /// <summary>Every language the line can listen and speak in. A call may move between them while it runs.</summary>
    public static readonly IReadOnlyList<string> Supported =
        ["ru-RU", "uk-UA", "en-US", "pl-PL", "de-DE", "es-ES", "fr-FR", "it-IT", "cs-CZ", "nl-NL", "sv-SE", "da-DK", "nb-NO"];

    // Country calling code -> the language a stranger there most likely answers in.
    // Only languages from Supported; a country with none of them is left out and starts in English.
    private static readonly (string Prefix, string Language)[] ByCountry = new (string Prefix, string Language)[]
    {
        ("+48", "pl-PL"),
        ("+49", "de-DE"), ("+43", "de-DE"), ("+41", "de-DE"), ("+423", "de-DE"),
        ("+380", "uk-UA"),
        ("+7", "ru-RU"), ("+375", "ru-RU"), ("+996", "ru-RU"),
        ("+34", "es-ES"), ("+52", "es-ES"), ("+54", "es-ES"), ("+56", "es-ES"), ("+57", "es-ES"),
        ("+51", "es-ES"), ("+58", "es-ES"), ("+593", "es-ES"), ("+598", "es-ES"), ("+506", "es-ES"),
        ("+33", "fr-FR"), ("+32", "fr-FR"), ("+352", "fr-FR"), ("+377", "fr-FR"),
        ("+39", "it-IT"), ("+378", "it-IT"),
        ("+420", "cs-CZ"),
        ("+31", "nl-NL"), ("+46", "sv-SE"), ("+45", "da-DK"), ("+47", "nb-NO"),
        ("+44", "en-US"), ("+1", "en-US"), ("+61", "en-US"), ("+64", "en-US"), ("+353", "en-US"),
        ("+91", "en-US"), ("+65", "en-US"), ("+27", "en-US"), ("+356", "en-US")
    }.OrderByDescending(item => item.Prefix.Length).ToArray();

    /// <summary>The language of the number's country, or null when the country is not in the table.</summary>
    public static string? ForPhone(string? phoneNumber)
    {
        var phone = phoneNumber?.Trim() ?? "";
        foreach (var (prefix, language) in ByCountry)
        {
            if (phone.StartsWith(prefix, StringComparison.Ordinal))
            {
                return language;
            }
        }

        return null;
    }

    /// <summary>The country calling code the number starts with ("+48"), or null when it is not in the table.</summary>
    public static string? CountryCode(string? phoneNumber)
    {
        var phone = phoneNumber?.Trim() ?? "";
        return ByCountry.Select(item => item.Prefix).FirstOrDefault(prefix => phone.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>Turns "pl", "pl-PL" or "PL_pl" into the supported code, or null when the language is not supported.</summary>
    public static string? Normalize(string? code)
    {
        var primary = (code ?? "").Trim().Replace('_', '-').Split('-')[0];
        // Norwegian is written "no", "nb" (Bokmål) or "nn" (Nynorsk); calls are held in Bokmål.
        if (primary.Equals("no", StringComparison.OrdinalIgnoreCase) || primary.Equals("nn", StringComparison.OrdinalIgnoreCase))
        {
            primary = "nb";
        }

        return primary.Length == 0
            ? null
            : Supported.FirstOrDefault(item => item.StartsWith(primary + "-", StringComparison.OrdinalIgnoreCase));
    }

    public static bool SameLanguage(string? left, string? right) =>
        Normalize(left) is { } a && a == Normalize(right);
}
