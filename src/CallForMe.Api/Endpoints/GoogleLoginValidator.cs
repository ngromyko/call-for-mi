using System.Text;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using static CallForMe.Api.Endpoints.TelegramLoginValidator;

namespace CallForMe.Api.Endpoints;

// Checks the ID token that the "Sign in with Google" button hands to the browser:
// Google's signature, that it was issued for our client ID, and that it has not expired.
internal static class GoogleLoginValidator
{
    private const string GoogleKeysUrl = "https://www.googleapis.com/oauth2/v3/certs";
    private const string TokenInfoUrl = "https://oauth2.googleapis.com/tokeninfo?access_token=";
    private const string UserInfoUrl = "https://openidconnect.googleapis.com/v1/userinfo";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    // Our own "Sign in with Google" button opens Google's account chooser and gets an access token.
    // Google itself says whom the token was issued to: it must be our client ID, or it is someone else's token.
    // The subject is the same Google user id as in an ID token, so existing accounts are found as before.
    internal static async Task<(GoogleUserProfile? Profile, string Error)> ValidateGoogleAccessTokenAsync(
        string accessToken,
        GoogleAuthOptions options,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            return (null, "Вход через Google не настроен.");
        }

        if (string.IsNullOrWhiteSpace(accessToken) || accessToken.Length > 4096)
        {
            return (null, "Некорректный Google-токен.");
        }

        using var infoResponse = await Http.GetAsync(TokenInfoUrl + Uri.EscapeDataString(accessToken), cancellationToken);
        if (!infoResponse.IsSuccessStatusCode)
        {
            return (null, "Google не подтвердил вход. Войдите ещё раз.");
        }

        using var info = JsonDocument.Parse(await infoResponse.Content.ReadAsStringAsync(cancellationToken));
        var root = info.RootElement;
        var clientId = options.ClientId.Trim();
        var audience = GetJsonString(root, "aud") ?? GetJsonString(root, "azp") ?? "";
        if (!string.Equals(audience, clientId, StringComparison.Ordinal))
        {
            return (null, "Google-токен выпущен не для этого сайта.");
        }

        var subject = GetJsonString(root, "sub") ?? "";
        if (string.IsNullOrWhiteSpace(subject))
        {
            return (null, "Google не вернул id пользователя.");
        }

        var email = GetJsonString(root, "email_verified") == "true" ? GetJsonString(root, "email") : null;

        string? name = null;
        string? picture = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, UserInfoUrl);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            using var userResponse = await Http.SendAsync(request, cancellationToken);
            if (userResponse.IsSuccessStatusCode)
            {
                using var user = JsonDocument.Parse(await userResponse.Content.ReadAsStringAsync(cancellationToken));
                if (GetJsonString(user.RootElement, "sub") == subject)
                {
                    name = GetJsonString(user.RootElement, "name");
                    picture = GetJsonString(user.RootElement, "picture");
                }
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The name is only for display; the account is found by its subject.
        }

        return (new GoogleUserProfile(subject, email, name, picture), "");
    }

    internal static async Task<(GoogleUserProfile? Profile, string Error)> ValidateGoogleIdTokenAsync(
        string idToken,
        GoogleAuthOptions options,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            return (null, "Вход через Google не настроен.");
        }

        var parts = idToken.Split('.');
        if (parts.Length != 3)
        {
            return (null, "Некорректный Google-токен.");
        }

        JsonDocument header;
        JsonDocument payload;
        try
        {
            header = JsonDocument.Parse(Base64UrlDecode(parts[0]));
            payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
        }
        catch
        {
            return (null, "Некорректный Google-токен.");
        }

        using (header)
        using (payload)
        {
            var alg = GetJsonString(header.RootElement, "alg") ?? "";
            var kid = GetJsonString(header.RootElement, "kid") ?? "";
            if (alg != "RS256" || string.IsNullOrWhiteSpace(kid))
            {
                return (null, "Неподдерживаемая подпись Google-токена.");
            }

            var root = payload.RootElement;
            var issuer = GetJsonString(root, "iss") ?? "";
            if (issuer is not ("accounts.google.com" or "https://accounts.google.com"))
            {
                return (null, "Токен выдан не Google.");
            }

            if (!JsonClaimEquals(root, "aud", options.ClientId.Trim()))
            {
                return (null, "Google-токен выпущен не для этого сайта.");
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if ((GetJsonInt64(root, "exp") ?? 0) <= now)
            {
                return (null, "Google-токен устарел. Войдите ещё раз.");
            }

            var signedData = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
            if (!await VerifyRs256SignatureAsync(GoogleKeysUrl, kid, signedData, Base64UrlDecode(parts[2]), cancellationToken))
            {
                return (null, "Подпись Google-токена не прошла проверку.");
            }

            var subject = GetJsonString(root, "sub") ?? "";
            if (string.IsNullOrWhiteSpace(subject))
            {
                return (null, "Google не вернул id пользователя.");
            }

            var email = GetJsonString(root, "email_verified") == "true" ? GetJsonString(root, "email") : null;
            return (new GoogleUserProfile(subject, email, GetJsonString(root, "name"), GetJsonString(root, "picture")), "");
        }
    }
}
