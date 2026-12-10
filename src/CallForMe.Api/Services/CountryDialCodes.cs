namespace CallForMe.Api.Services;

/// <summary>Country (ISO 3166-1 alpha-2) to its international dialling code, for numbers written without one.</summary>
public static class CountryDialCodes
{
    private static readonly Dictionary<string, string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PL"] = "+48", ["DE"] = "+49", ["CZ"] = "+420", ["SK"] = "+421", ["AT"] = "+43", ["CH"] = "+41",
        ["LT"] = "+370", ["LV"] = "+371", ["EE"] = "+372", ["FI"] = "+358", ["SE"] = "+46", ["NO"] = "+47",
        ["DK"] = "+45", ["NL"] = "+31", ["BE"] = "+32", ["LU"] = "+352", ["FR"] = "+33", ["ES"] = "+34",
        ["PT"] = "+351", ["IT"] = "+39", ["IE"] = "+353", ["GB"] = "+44", ["UK"] = "+44", ["IS"] = "+354",
        ["HU"] = "+36", ["RO"] = "+40", ["BG"] = "+359", ["GR"] = "+30", ["CY"] = "+357", ["MT"] = "+356",
        ["HR"] = "+385", ["SI"] = "+386", ["RS"] = "+381", ["ME"] = "+382", ["BA"] = "+387", ["MK"] = "+389",
        ["AL"] = "+355", ["MD"] = "+373", ["UA"] = "+380", ["BY"] = "+375", ["RU"] = "+7", ["KZ"] = "+7",
        ["GE"] = "+995", ["AM"] = "+374", ["AZ"] = "+994", ["TR"] = "+90", ["IL"] = "+972", ["AE"] = "+971",
        ["UZ"] = "+998", ["KG"] = "+996", ["TJ"] = "+992", ["US"] = "+1", ["CA"] = "+1", ["MX"] = "+52",
        ["BR"] = "+55", ["AR"] = "+54", ["AU"] = "+61", ["NZ"] = "+64", ["JP"] = "+81", ["KR"] = "+82",
        ["CN"] = "+86", ["IN"] = "+91", ["TH"] = "+66", ["VN"] = "+84", ["ID"] = "+62", ["SG"] = "+65"
    };

    public static string? For(string? country) =>
        country is not null && Codes.TryGetValue(country.Trim(), out var code) ? code : null;
}
