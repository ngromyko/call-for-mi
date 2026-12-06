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
            return (new GoogleUserProfile(subject, email, GetJsonString(root, "name")), "");
        }
    }
}
