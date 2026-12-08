using System.Text.RegularExpressions;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// Twilio "Bring Your Own Carrier": Twilio still runs the call (speech, Gemini audio, webhooks), but the phone leg
/// goes out through another carrier's SIP trunk, Telnyx here, which charges far less per minute to most of Europe.
/// If the trunk cannot place the call, Twilio falls back to its own network by itself.
/// </summary>
public static partial class ByocRoute
{
    [GeneratedRegex(@"^BY[0-9a-fA-F]{32}$")]
    private static partial Regex TrunkSidPattern();

    public static bool IsTrunkSid(string? value) => !string.IsNullOrWhiteSpace(value) && TrunkSidPattern().IsMatch(value.Trim());

    /// <summary>The trunk and caller number for this destination, or null when the call goes over Twilio's own network.</summary>
    public static (string TrunkSid, string From)? For(TwilioOptions options, string destination)
    {
        if (!IsTrunkSid(options.ByocTrunkSid) || !destination.StartsWith('+'))
        {
            // "client:..." (a trial call ringing a browser) and SIP addresses never go out to a carrier.
            return null;
        }

        var prefixes = Prefixes(options.ByocCountries);
        if (prefixes.Count > 0 && !prefixes.Any(prefix => destination.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return null;
        }

        // The carrier may only accept numbers it knows (bought there or verified); without its own list the
        // Twilio numbers are offered.
        var numbers = string.IsNullOrWhiteSpace(options.ByocFromNumber) ? options.FromNumber : options.ByocFromNumber;
        return (options.ByocTrunkSid.Trim(), CallerNumbers.PickFor(numbers, destination));
    }

    /// <summary>"+48, +420 +49": the destinations sent through the trunk. Empty means every destination.</summary>
    public static IReadOnlyList<string> Prefixes(string? value) =>
        (value ?? "")
            .Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(item => item.StartsWith('+') ? item : "+" + item)
            .Where(item => item.Length > 1 && item[1..].All(char.IsAsciiDigit))
            .Distinct(StringComparer.Ordinal)
            .ToList();
}
