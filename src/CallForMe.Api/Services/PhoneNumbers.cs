namespace CallForMe.Api.Services;

/// <summary>Turns a number typed any way people write it into the international form the line needs.</summary>
public static class PhoneNumbers
{
    /// <summary>Country used for a number written without its code when nothing better is known.</summary>
    public const string DefaultCountryCode = "+48";

    /// <summary>
    /// "+48 123-456-789", "0048123456789", "48123456789" and "123 456 789" all become "+48123456789".
    /// A number without a country code gets <paramref name="homeCountryCode"/> (for example the country
    /// the user called last). Returns null when the text cannot be a phone number.
    /// </summary>
    public static string? Normalize(string? input, string? homeCountryCode = null)
    {
        var text = (input ?? "").Trim();
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 0)
        {
            return null;
        }

        string full;
        if (text.StartsWith('+'))
        {
            full = digits;
        }
        else if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            full = digits[2..];
        }
        else if (digits.Length >= 11 && digits[0] != '0' && CallLanguages.CountryCode("+" + digits) is not null)
        {
            // Long enough to already carry a country code that we know: "48123456789".
            full = digits;
        }
        else
        {
            // A national number. One leading zero is the trunk prefix ("030 1234567" in Germany).
            var home = new string((homeCountryCode ?? DefaultCountryCode).Where(char.IsAsciiDigit).ToArray());
            full = home + (digits[0] == '0' ? digits[1..] : digits);
        }

        return full.Length is >= 8 and <= 15 && full[0] != '0' ? "+" + full : null;
    }
}
