namespace CallForMe.Api.Services;

// What a minute of calling costs the user, in credits (1 credit = 1 USD).
// Most destinations cost the base price. Where Twilio's own rate for the number (TwilioPriceTable, read from Twilio
// once a day) makes a minute dearer for us, the price is twice our cost per minute (a 50% margin), rounded up to 0.05.
// Until that table is read, the former USSR countries, the dearest destinations we call, are priced from a built-in list.
public static class CallPricing
{
    public const decimal CreditsPerMinuteUsd = 0.35m;

    // Our cost per minute besides the line itself: Twilio ConversationRelay and the AI.
    public const decimal ConversationRelayRatePerMinute = 0.07m;
    public const decimal AiRatePerMinute = 0.01m;

    private const decimal Markup = 2m;
    private const decimal RoundTo = 0.05m;

    public sealed record Destination(string Country, string Code, string[] Prefixes, decimal TwilioRatePerMinute)
    {
        public decimal CostPerMinute => TwilioRatePerMinute + ConversationRelayRatePerMinute + AiRatePerMinute;

        public decimal CreditsPerMinute => FromTwilioRate(TwilioRatePerMinute);
    }

    /// <summary>The price per minute for a destination Twilio charges this much a minute for: at least the base price.</summary>
    public static decimal FromTwilioRate(decimal twilioRatePerMinute) =>
        Math.Max(CreditsPerMinuteUsd,
            Math.Ceiling((twilioRatePerMinute + ConversationRelayRatePerMinute + AiRatePerMinute) * Markup / RoundTo) * RoundTo);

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
    public static decimal PerMinuteFor(string? phoneNumber) => PerMinuteFor(phoneNumber, TwilioPriceTable.Current);

    /// <summary>Credits per minute for a call to this number, by this table of Twilio's prices (null: the built-in list).</summary>
    public static decimal PerMinuteFor(string? phoneNumber, TwilioPriceSnapshot? prices) =>
        prices?.For(phoneNumber) is { } rate
            ? FromTwilioRate(rate.TwilioRatePerMinute)
            : SurchargedDestination(phoneNumber)?.CreditsPerMinute ?? CreditsPerMinuteUsd;

    /// <summary>
    /// What an answered call of this length costs: per second, rounded up to the cent. Minutes are still taken
    /// in advance while the call runs (so it can be cut off when the balance runs out); the unused part of the
    /// last minute goes back when the call ends.
    /// </summary>
    public static decimal ChargeForSeconds(string? phoneNumber, long seconds) =>
        Math.Ceiling(Math.Max(0, seconds) * PerMinuteFor(phoneNumber) / 60m * 100m) / 100m;

    /// <summary>
    /// Seconds of an answered call that are paid for: all of them, or for an account's free first call only those
    /// after its free seconds.
    /// </summary>
    public static long BillableSeconds(long seconds, int? freeSeconds) =>
        Math.Max(0, Math.Max(0, seconds) - Math.Max(0, freeSeconds ?? 0));

    /// <summary>What the minute-by-minute billing has taken for an answered call of this length: every started minute.</summary>
    public static decimal PrepaidForSeconds(string? phoneNumber, long seconds) =>
        Math.Max(1L, (Math.Max(0, seconds) + 59) / 60) * PerMinuteFor(phoneNumber);
}
