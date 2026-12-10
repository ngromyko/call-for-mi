using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Models;

namespace CallForMe.Api.Endpoints;

/// <summary>The person opening the Mini App, as Telegram signed it, plus what the site may use besides the profile.</summary>
internal sealed record TelegramWebAppUser(TelegramUserProfile Profile, string? LanguageCode, string? StartParam);

// The Mini App gets initData from Telegram, signed with a key derived from our bot token:
// https://core.telegram.org/bots/webapps#validating-data-received-via-the-mini-app
internal static class TelegramWebAppValidator
{
    internal const int MaxInitDataLength = 8192;

    internal static (TelegramWebAppUser? User, string Error) Validate(
        string? initData,
        string botToken,
        TimeSpan maxAge,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(botToken))
        {
            return (null, "Telegram Mini App не настроен.");
        }

        if (string.IsNullOrWhiteSpace(initData) || initData.Length > MaxInitDataLength)
        {
            return (null, "Некорректные данные Telegram.");
        }

        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in initData.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                return (null, "Некорректные данные Telegram.");
            }

            var key = Uri.UnescapeDataString(pair[..separator].Replace('+', ' '));
            var value = Uri.UnescapeDataString(pair[(separator + 1)..].Replace('+', ' '));
            // A repeated key could be read one way here and another way by the check: refuse it.
            if (!fields.TryAdd(key, value))
            {
                return (null, "Некорректные данные Telegram.");
            }
        }

        if (!fields.Remove("hash", out var hash) || string.IsNullOrWhiteSpace(hash))
        {
            return (null, "Некорректные данные Telegram.");
        }

        // "signature" is the newer Ed25519 proof for third parties; it is part of the checked string like any field.
        var dataCheckString = string.Join('\n', fields.Select(pair => $"{pair.Key}={pair.Value}"));
        var secretKey = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(botToken.Trim()));
        var computed = HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString));
        var provided = HexToBytes(hash.Trim());
        if (provided is null ||
            provided.Length != computed.Length ||
            !CryptographicOperations.FixedTimeEquals(provided, computed))
        {
            return (null, "Подпись Telegram не прошла проверку.");
        }

        // Checked after the signature, so a forged auth_date is never trusted.
        if (!fields.TryGetValue("auth_date", out var authDateText) ||
            !long.TryParse(authDateText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var authDate) ||
            authDate <= 0)
        {
            return (null, "Некорректные данные Telegram.");
        }

        if (now - DateTimeOffset.FromUnixTimeSeconds(authDate) > maxAge)
        {
            return (null, "Telegram-сессия устарела. Откройте приложение заново.");
        }

        if (!fields.TryGetValue("user", out var userJson))
        {
            return (null, "Telegram не передал пользователя.");
        }

        try
        {
            using var document = JsonDocument.Parse(userJson);
            var root = document.RootElement;
            var id = TelegramLoginValidator.GetJsonInt64(root, "id") ?? 0;
            if (id <= 0)
            {
                return (null, "Telegram не вернул user id.");
            }

            var profile = new TelegramUserProfile(
                id,
                TelegramLoginValidator.GetJsonString(root, "username"),
                TelegramLoginValidator.GetJsonString(root, "first_name"),
                TelegramLoginValidator.GetJsonString(root, "last_name"),
                TelegramLoginValidator.GetJsonString(root, "photo_url"));
            fields.TryGetValue("start_param", out var startParam);
            return (new TelegramWebAppUser(profile, TelegramLoginValidator.GetJsonString(root, "language_code"), startParam), "");
        }
        catch (JsonException)
        {
            return (null, "Некорректные данные Telegram.");
        }
    }

    private static byte[]? HexToBytes(string value)
    {
        try
        {
            return value.Length == 64 ? Convert.FromHexString(value) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
