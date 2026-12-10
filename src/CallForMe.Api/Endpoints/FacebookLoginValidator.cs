using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using static CallForMe.Api.Endpoints.TelegramLoginValidator;

namespace CallForMe.Api.Endpoints;

// Checks the access token that Facebook Login hands to the browser, and the signed requests Meta sends
// when someone removes the app. Both are checked with the app secret, which never leaves the server.
internal static class FacebookLoginValidator
{
    private const string GraphUrl = "https://graph.facebook.com";
    private const string GraphVersion = "v21.0";
    // A static client like Google's: a logging HttpClientFactory would write the token-bearing URLs to the log.
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    // Facebook itself says which app the token belongs to: it must be ours, or it is someone else's token.
    // The id is app-scoped and stable, so the account is found by it, never by e-mail.
    internal static async Task<(FacebookUserProfile? Profile, string Error)> ValidateAccessTokenAsync(
        string accessToken,
        FacebookAuthOptions options,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            return (null, "Вход через Facebook не настроен.");
        }

        if (string.IsNullOrWhiteSpace(accessToken) || accessToken.Length > 4096)
        {
            return (null, "Некорректный Facebook-токен.");
        }

        var appId = options.AppId.Trim();
        var appSecret = options.AppSecret.Trim();
        var debugUrl = $"{GraphUrl}/debug_token?input_token={Uri.EscapeDataString(accessToken)}" +
            $"&access_token={Uri.EscapeDataString($"{appId}|{appSecret}")}";
        using var debugResponse = await Http.GetAsync(debugUrl, cancellationToken);
        if (!debugResponse.IsSuccessStatusCode)
        {
            return (null, "Facebook не подтвердил вход. Войдите ещё раз.");
        }

        string tokenUserId;
        using (var debug = JsonDocument.Parse(await debugResponse.Content.ReadAsStringAsync(cancellationToken)))
        {
            if (!debug.RootElement.TryGetProperty("data", out var data) || GetJsonString(data, "is_valid") != "true")
            {
                return (null, "Facebook не подтвердил вход. Войдите ещё раз.");
            }

            if (!string.Equals(GetJsonString(data, "app_id"), appId, StringComparison.Ordinal))
            {
                return (null, "Facebook-токен выпущен не для этого сайта.");
            }

            tokenUserId = GetJsonString(data, "user_id") ?? "";
        }

        // appsecret_proof ties the call to our secret, so a stolen token alone cannot be replayed through us.
        var proof = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), Encoding.UTF8.GetBytes(accessToken))).ToLowerInvariant();
        var meUrl = $"{GraphUrl}/{GraphVersion}/me?fields=id,name,email,picture.type(large)" +
            $"&access_token={Uri.EscapeDataString(accessToken)}&appsecret_proof={proof}";
        using var meResponse = await Http.GetAsync(meUrl, cancellationToken);
        if (!meResponse.IsSuccessStatusCode)
        {
            return (null, "Facebook не вернул профиль. Войдите ещё раз.");
        }

        using var me = JsonDocument.Parse(await meResponse.Content.ReadAsStringAsync(cancellationToken));
        var root = me.RootElement;
        var id = GetJsonString(root, "id") ?? "";
        if (string.IsNullOrWhiteSpace(id) || id.Length > 64 ||
            (tokenUserId.Length > 0 && !string.Equals(tokenUserId, id, StringComparison.Ordinal)))
        {
            return (null, "Facebook не вернул id пользователя.");
        }

        string? picture = null;
        if (root.TryGetProperty("picture", out var pictureElement) &&
            pictureElement.ValueKind == JsonValueKind.Object &&
            pictureElement.TryGetProperty("data", out var pictureData) &&
            GetJsonString(pictureData, "is_silhouette") != "true")
        {
            picture = GetJsonString(pictureData, "url");
        }

        // Facebook shares only confirmed addresses, and only when the person allowed it.
        return (new FacebookUserProfile(id, GetJsonString(root, "email"), GetJsonString(root, "name"), picture), "");
    }

    // A signed_request is "signature.payload", both base64url; the signature is HMAC-SHA256 of the payload part.
    // Returns the app-scoped user id, or null when the request was not signed with our secret.
    internal static string? ReadSignedRequestUserId(string? signedRequest, FacebookAuthOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.AppSecret) || string.IsNullOrWhiteSpace(signedRequest) || signedRequest.Length > 8192)
        {
            return null;
        }

        var parts = signedRequest.Split('.', 2);
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return null;
        }

        try
        {
            var signature = Base64UrlDecode(parts[0]);
            var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.AppSecret.Trim()), Encoding.ASCII.GetBytes(parts[1]));
            if (!CryptographicOperations.FixedTimeEquals(signature, expected))
            {
                return null;
            }

            using var payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
            var root = payload.RootElement;
            if (!string.Equals(GetJsonString(root, "algorithm"), "HMAC-SHA256", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var userId = GetJsonString(root, "user_id");
            return string.IsNullOrWhiteSpace(userId) || userId.Length > 64 ? null : userId;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }
}
