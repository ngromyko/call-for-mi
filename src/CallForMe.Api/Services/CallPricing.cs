namespace CallForMe.Api.Services;

// What a minute of calling costs the user, in credits (1 credit = 1 USD).
// Most destinations cost the base price. Calls to the former USSR countries are several times dearer for us,
// so there the price is twice our own cost per minute (a 50% margin), rounded up to 0.05.
public static class CallPricing
{
    public const decimal CreditsPerMinuteUsd = 0.50m;

    // Our cost per minute besides the line itself: Twilio ConversationRelay and the AI.
    public const decimal ConversationRelayRatePerMinute = 0.07m;
    public const decimal AiRatePerMinute = 0.01m;

    private const decimal Markup = 2m;
    private const decimal RoundTo = 0.05m;

    public sealed record Destination(string Country, string Code, string[] Prefixes, decimal TwilioRatePerMinute)
    {
        public decimal CostPerMinute => TwilioRatePerMinute + ConversationRelayRatePerMinute + AiRatePerMinute;

        public decimal CreditsPerMinute =>
            Math.Max(CreditsPerMinuteUsd, Math.Ceiling(CostPerMinute * Markup / RoundTo) * RoundTo);
    }

    // Twilio's highest outbound rate for each country (mobile or landline), from twilio.com/voice/pricing, December 2026.
    // Kazakhstan shares +7 with Russia: its numbers start with +76 and +77.
    public static readonly IReadOnlyList<Destination> Surcharged =
    [
        new("Kazakhstan", "KZ", ["+76", "+77"], 0.5030m),
        new("Russia", "RU", ["+7"], 0.4348m),
        new("Ukraine", "UA", ["+380"], 0.4098m),
        new("Belarus", "BY", ["+375"], 0.6210m),
        new("Moldova", "MD", ["+373"], 0.5895m),
        new("Armenia", "AM", ["+374"], 0.4129m),
        new("Azerbaijan", "AZ", ["+994"], 0.6257m),
        new("Georgia", "GE", ["+995"], 0.4727m),
        new("Kyrgyzstan", "KG", ["+996"], 0.3858m),
        new("Tajikistan", "TJ", ["+992"], 0.4012m),
        new("Uzbekistan", "UZ", ["+998"], 0.1982m)
    ];

    public static Destination? SurchargedDestination(string? phoneNumber)
    {
        var normalized = new string((phoneNumber ?? "").Where(character => char.IsDigit(character) || character == '+').ToArray());
        if (!normalized.StartsWith('+'))
        {
            normalized = "+" + normalized;
        }

        return Surcharged
            .SelectMany(destination => destination.Prefixes.Select(prefix => (destination, prefix)))
            .Where(item => normalized.StartsWith(item.prefix, StringComparison.Ordinal))
            .OrderByDescending(item => item.prefix.Length)
            .Select(item => item.destination)
            .FirstOrDefault();
    }

    /// <summary>Credits per minute for a call to this number.</summary>
    public static decimal PerMinuteFor(string? phoneNumber) =>
        SurchargedDestination(phoneNumber)?.CreditsPerMinute ?? CreditsPerMinuteUsd;
}
