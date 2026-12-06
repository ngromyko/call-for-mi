namespace CallForMe.Api.Services;

// Picks which of our Twilio numbers a call goes out from. Calling a country from a local number,
// or an EU country from an EU number, is cheaper (Twilio adds a surcharge to calls into the EU/EEA
// from numbers outside it) and is answered more often than an unknown foreign number.
public static class CallerNumbers
{
    // EU/EEA calling codes, plus Switzerland and the UK, which Twilio prices the same way.
    private static readonly HashSet<string> EuropeanCodes =
    [
        "30", "31", "32", "33", "34", "36", "39", "40", "41", "43", "44", "45", "46", "47", "48", "49",
        "351", "352", "353", "354", "356", "357", "358", "359", "370", "371", "372", "385", "386", "420", "421", "423"
    ];

    // Two-digit country calling codes; 1 and 7 are one digit, every other code has three.
    private static readonly HashSet<string> TwoDigitCodes =
    [
        "20", "27", "30", "31", "32", "33", "34", "36", "39", "40", "41", "43", "44", "45", "46", "47", "48", "49",
        "51", "52", "53", "54", "55", "56", "57", "58", "60", "61", "62", "63", "64", "65", "66",
        "81", "82", "84", "86", "90", "91", "92", "93", "94", "95", "98"
    ];

    /// <summary>The numbers in a setting that may hold several, separated by commas, semicolons or spaces.</summary>
    public static IReadOnlyList<string> Parse(string? value) =>
        (value ?? "")
            .Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => item.StartsWith('+'))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>A number from the same country; else a European one for a European destination; else the first.</summary>
    public static string PickFor(string? setting, string destination)
    {
        var numbers = Parse(setting);
        if (numbers.Count == 0)
        {
            return (setting ?? "").Trim();
        }

        var country = CountryCode(destination);
        var sameCountry = numbers.FirstOrDefault(number => CountryCode(number) == country);
        if (sameCountry is not null)
        {
            return sameCountry;
        }

        if (IsEuropean(destination))
        {
            var european = numbers.FirstOrDefault(IsEuropean);
            if (european is not null)
            {
                return european;
            }
        }

        return numbers[0];
    }

    public static bool IsEuropean(string? phoneNumber) => EuropeanCodes.Contains(CountryCode(phoneNumber));

    public static string CountryCode(string? phoneNumber)
    {
        var digits = new string((phoneNumber ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
        {
            return "";
        }

        if (digits[0] is '1' or '7')
        {
            return digits[..1];
        }

        if (digits.Length >= 2 && TwoDigitCodes.Contains(digits[..2]))
        {
            return digits[..2];
        }

        return digits.Length >= 3 ? digits[..3] : digits;
    }
}
