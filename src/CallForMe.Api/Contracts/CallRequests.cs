using System.Text.RegularExpressions;

namespace CallForMe.Api.Contracts;

public sealed record CreateCallRequest(
    string PhoneNumber,
    string Prompt,
    string? DisplayName = null,
    string? Language = "en-US",
    string? UserLanguage = "ru-RU",
    bool AutoPilot = true,
    bool RecordingConsentConfirmed = false,
    string? Context = null);

/// <param name="Skip">"Find more": the places already found, as "name, phone", so the search brings new ones.</param>
public sealed record PlaceSearchRequest(string Query, string? UserLanguage = "ru-RU", IReadOnlyList<string>? Skip = null);
public sealed record SendMessageRequest(string Text, string? SpokenText = null);
public sealed record SetAutoPilotRequest(bool Enabled);
public sealed record CreatePromoCodeRequest(string Code, decimal Amount, int? MaxRedemptions = null, DateTimeOffset? ExpiresAt = null);
public sealed record RedeemPromoCodeRequest(string ClientId, string Code);
public sealed record SetPromoCodeActiveRequest(bool Active);

public static partial class RequestValidation
{
    public static Dictionary<string, string[]> Validate(CreateCallRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.PhoneNumber) || !E164Regex().IsMatch(request.PhoneNumber.Trim()))
        {
            errors["phoneNumber"] = ["This does not look like a phone number."];
        }

        if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Trim().Length < 10)
        {
            errors["prompt"] = ["Prompt must contain at least 10 characters."];
        }

        return errors;
    }

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex E164Regex();
}

/// <summary>A free trial run of a call: "text" (the user types the other side's lines) or "voice" (a call into the browser).</summary>
public sealed record CreateTrialCallRequest(
    string Mode,
    string Prompt,
    string? PhoneNumber = null,
    string? DisplayName = null,
    string? Language = "auto",
    string? UserLanguage = "ru-RU",
    bool AutoPilot = true,
    string? Context = null,
    string? Engine = null);

/// <summary>What the other side "says" in a typed trial run. Typing = true only tells the assistant someone is still typing.</summary>
public sealed record TrialLineRequest(string? Text, bool Typing = false);
