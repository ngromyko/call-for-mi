using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;

namespace CallForMe.Api.Endpoints;

internal static class TelegramLoginValidator
{
    internal static async Task<(TelegramUserProfile? Profile, string Error)> ValidateTelegramIdTokenAsync(
        string idToken,
        TelegramAuthOptions options,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            return (null, "Новый Telegram Login не настроен.");
        }

        var parts = idToken.Split('.');
        if (parts.Length != 3)
        {
            return (null, "Некорректный Telegram id_token.");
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
            return (null, "Некорректный Telegram id_token.");
        }

        using (header)
        using (payload)
        {
            var rootHeader = header.RootElement;
            var alg = rootHeader.TryGetProperty("alg", out var algElement) ? algElement.GetString() : "";
            var kid = rootHeader.TryGetProperty("kid", out var kidElement) ? kidElement.GetString() : "";
            if (!string.Equals(alg, "RS256", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(kid))
            {
                return (null, "Неподдерживаемая подпись Telegram id_token.");
            }

            var root = payload.RootElement;
            var issuer = GetJsonString(root, "iss") ?? "";
            if (!string.Equals(issuer, "https://oauth.telegram.org", StringComparison.Ordinal))
            {
                return (null, "Некорректный issuer Telegram id_token.");
            }

            var clientId = options.ClientId.ToString(CultureInfo.InvariantCulture);
            if (!JsonClaimEquals(root, "aud", clientId))
            {
                return (null, "Telegram id_token выпущен не для этого приложения.");
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var exp = GetJsonInt64(root, "exp") ?? 0;
            if (exp <= now)
            {
                return (null, "Telegram id_token устарел.");
            }

            var iat = GetJsonInt64(root, "iat") ?? now;
            var maxAge = Math.Max(options.MaxAuthAgeSeconds, 60);
            if (now - iat > maxAge)
            {
                return (null, "Telegram-сессия устарела. Повторите вход.");
            }

            var signedData = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
            var signature = Base64UrlDecode(parts[2]);
            if (!await VerifyTelegramRs256SignatureAsync(kid, signedData, signature, cancellationToken))
            {
                return (null, "Подпись Telegram id_token не прошла проверку.");
            }

            var id = GetJsonInt64(root, "id") ?? 0;
            if (id <= 0)
            {
                var subject = GetJsonString(root, "sub") ?? "";
                if (!long.TryParse(subject, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
                {
                    return (null, "Telegram не вернул user id.");
                }
            }

            var username = GetJsonString(root, "preferred_username") ?? GetJsonString(root, "username");
            var firstName = GetJsonString(root, "given_name") ?? GetJsonString(root, "first_name");
            var lastName = GetJsonString(root, "family_name") ?? GetJsonString(root, "last_name");
            var name = GetJsonString(root, "name");
            if (string.IsNullOrWhiteSpace(firstName) && string.IsNullOrWhiteSpace(lastName))
            {
                (firstName, lastName) = SplitTelegramName(name);
            }

            var picture = GetJsonString(root, "picture") ?? GetJsonString(root, "photo_url");
            return (new TelegramUserProfile(id, username, firstName, lastName, picture), "");
        }
    }

    private static Task<bool> VerifyTelegramRs256SignatureAsync(
        string kid,
        byte[] signedData,
        byte[] signature,
        CancellationToken cancellationToken) =>
        VerifyRs256SignatureAsync("https://oauth.telegram.org/.well-known/jwks.json", kid, signedData, signature, cancellationToken);

    internal static async Task<bool> VerifyRs256SignatureAsync(
        string jwksUrl,
        string kid,
        byte[] signedData,
        byte[] signature,
        CancellationToken cancellationToken)
    {
        // Telegram serves the keys gzip-compressed even unasked: without decompression the JSON reads as 0x1F garbage.
        using var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
        using var response = await http.GetAsync(jwksUrl, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return false;
        }

        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        // Gzip without a Content-Encoding header has been seen too: unpack it by its magic bytes.
        if (body.Length > 2 && body[0] == 0x1F && body[1] == 0x8B)
        {
            using var packed = new MemoryStream(body);
            using var gzip = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionMode.Decompress);
            using var unpacked = new MemoryStream();
            await gzip.CopyToAsync(unpacked, cancellationToken);
            body = unpacked.ToArray();
        }

        using var document = JsonDocument.Parse(body);
        foreach (var key in document.RootElement.GetProperty("keys").EnumerateArray())
        {
            var keyId = key.TryGetProperty("kid", out var kidElement) ? kidElement.GetString() : "";
            var alg = key.TryGetProperty("alg", out var algElement) ? algElement.GetString() : "";
            var kty = key.TryGetProperty("kty", out var ktyElement) ? ktyElement.GetString() : "";
            if (!string.Equals(keyId, kid, StringComparison.Ordinal) ||
                !string.Equals(alg, "RS256", StringComparison.Ordinal) ||
                !string.Equals(kty, "RSA", StringComparison.Ordinal))
            {
                continue;
            }

            var modulus = Base64UrlDecode(key.GetProperty("n").GetString() ?? "");
            var exponent = Base64UrlDecode(key.GetProperty("e").GetString() ?? "");
            using var rsa = RSA.Create();
            rsa.ImportParameters(new RSAParameters
            {
                Modulus = modulus,
                Exponent = exponent
            });
            return rsa.VerifyData(signedData, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        return false;
    }

    internal static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        return Convert.FromBase64String(base64);
    }

    internal static string? GetJsonString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var element))
        {
            return null;
        }

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    internal static long? GetJsonInt64(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var element))
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var number))
        {
            return number;
        }

        if (element.ValueKind == JsonValueKind.String &&
            long.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    internal static bool JsonClaimEquals(JsonElement root, string propertyName, string expected)
    {
        if (!root.TryGetProperty(propertyName, out var element))
        {
            return false;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().Any(item => JsonElementEquals(item, expected));
        }

        return JsonElementEquals(element, expected);
    }

    private static bool JsonElementEquals(JsonElement element, string expected)
    {
        var value = element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null
        };

        return string.Equals(value, expected, StringComparison.Ordinal);
    }

    private static (string? FirstName, string? LastName) SplitTelegramName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return (null, null);
        }

        var parts = name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 1 ? (parts[0], null) : (parts[0], parts[1]);
    }

    internal static (TelegramUserProfile? Profile, string Error) ValidateLegacyTelegramLogin(
        TelegramLoginRequest request,
        TelegramAuthOptions options)
    {
        if (!options.IsLegacyConfigured)
        {
            return (null, "Legacy Telegram Login не настроен.");
        }

        if (request.Id <= 0 ||
            request.AuthDate <= 0 ||
            string.IsNullOrWhiteSpace(request.Hash))
        {
            return (null, "Некорректные данные Telegram.");
        }

        var authDate = DateTimeOffset.FromUnixTimeSeconds(request.AuthDate);
        var maxAge = TimeSpan.FromSeconds(Math.Max(options.MaxAuthAgeSeconds, 60));
        if (DateTimeOffset.UtcNow - authDate > maxAge)
        {
            return (null, "Telegram-сессия устарела. Повторите вход.");
        }

        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = request.AuthDate.ToString(CultureInfo.InvariantCulture),
            ["id"] = request.Id.ToString(CultureInfo.InvariantCulture)
        };
        AddTelegramField(fields, "first_name", request.FirstName);
        AddTelegramField(fields, "last_name", request.LastName);
        AddTelegramField(fields, "photo_url", request.PhotoUrl);
        AddTelegramField(fields, "username", request.Username);

        var dataCheckString = string.Join('\n', fields.Select(pair => $"{pair.Key}={pair.Value}"));
        var secretKey = SHA256.HashData(Encoding.UTF8.GetBytes(options.BotToken.Trim()));
        using var hmac = new HMACSHA256(secretKey);
        var computed = hmac.ComputeHash(Encoding.UTF8.GetBytes(dataCheckString));
        var provided = HexToBytes(request.Hash.Trim());
        if (provided is null ||
            provided.Length != computed.Length ||
            !CryptographicOperations.FixedTimeEquals(provided, computed))
        {
            return (null, "Подпись Telegram не прошла проверку.");
        }

        return (new TelegramUserProfile(
            request.Id,
            request.Username,
            request.FirstName,
            request.LastName,
            request.PhotoUrl), "");
    }

    private static void AddTelegramField(SortedDictionary<string, string> fields, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            fields[name] = value;
        }
    }

    private static byte[]? HexToBytes(string value)
    {
        if (value.Length % 2 != 0)
        {
            return null;
        }

        var bytes = new byte[value.Length / 2];
        for (var index = 0; index < bytes.Length; index++)
        {
            var span = value.AsSpan(index * 2, 2);
            if (!byte.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[index]))
            {
                return null;
            }
        }

        return bytes;
    }

    // The phone way in: Telegram's page sent the browser back with ?code=…, and only our client secret (plus the
    // PKCE verifier the browser kept) turns that code into the signed id_token, which is then checked as usual.
    internal static async Task<(string? IdToken, string Error)> ExchangeTelegramCodeAsync(
        string code,
        string codeVerifier,
        string redirectUri,
        TelegramAuthOptions options,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured || string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            return (null, "Вход через Telegram на телефоне не настроен.");
        }

        if (string.IsNullOrWhiteSpace(code) || code.Length > 2048 || string.IsNullOrWhiteSpace(codeVerifier) || codeVerifier.Length > 256)
        {
            return (null, "Некорректный ответ Telegram. Войдите ещё раз.");
        }

        using var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = codeVerifier,
            ["client_id"] = options.ClientId.ToString(CultureInfo.InvariantCulture),
            ["client_secret"] = options.ClientSecret.Trim()
        });
        using var response = await http.PostAsync("https://oauth.telegram.org/token", form, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return (null, "Telegram не подтвердил вход. Войдите ещё раз.");
        }

        try
        {
            using var json = JsonDocument.Parse(body);
            var idToken = GetJsonString(json.RootElement, "id_token");
            return string.IsNullOrWhiteSpace(idToken) ? (null, "Telegram не вернул id_token.") : (idToken, "");
        }
        catch (JsonException)
        {
            return (null, "Telegram не вернул id_token.");
        }
    }
}
