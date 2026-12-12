namespace CallForMe.Api.Services;

/// <summary>"One moment, please" in the call language, for when the user needs time to answer.</summary>
public static class FillerPhrases
{
    public static string For(string? language) => (language ?? "").Split('-')[0].ToLowerInvariant() switch
    {
        "ru" => "Одну минуту, пожалуйста, я уточняю.",
        "uk" => "Хвилинку, будь ласка, я уточнюю.",
        "pl" => "Proszę o chwilę, już sprawdzam.",
        "de" => "Einen Moment bitte, ich kläre das kurz.",
        "es" => "Un momento, por favor, lo estoy comprobando.",
        "fr" => "Un instant, s'il vous plaît, je vérifie.",
        "it" => "Un momento, per favore, sto verificando.",
        "cs" => "Okamžik prosím, hned to ověřím.",
        "nl" => "Een moment alstublieft, ik kijk het even na.",
        "sv" => "Ett ögonblick, jag kontrollerar det.",
        "da" => "Et øjeblik, jeg tjekker det lige.",
        "nb" or "no" => "Et øyeblikk, jeg sjekker det.",
        _ => "One moment, please, I am checking."
    };
}
