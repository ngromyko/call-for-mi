using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// Trial calls into the browser: the assistant calls a browser tab (Twilio Voice SDK) instead of a phone,
/// so a person can talk to it through the microphone on the same engine as a real call, with no phone line.
/// The browser needs a short-lived access token signed with an API key. The server creates that key itself
/// through the Twilio API, with the account credentials it already has, and keeps it in appsettings.Local.json.
/// </summary>
public sealed class TwilioBrowserCalls(
    HttpClient httpClient,
    IOptionsMonitor<TwilioOptions> options,
    LocalSettingsWriter settings,
    ILogger<TwilioBrowserCalls> logger)
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(30);
    // Static: the service is a typed HTTP client (made anew per use), but there is one key per server.
    private static readonly SemaphoreSlim _keyGate = new(1, 1);
    private static (string Sid, string Secret)? _createdKey;

    /// <summary>The browser identity of a user's trial calls: Twilio dials "client:{identity}".</summary>
    public static string IdentityFor(Guid userId) => $"trial-{userId:N}";

    public async Task<string> CreateTokenAsync(Guid userId, CancellationToken cancellationToken)
    {
        var (keySid, keySecret) = await EnsureKeyAsync(cancellationToken);
        return CreateAccessToken(options.CurrentValue.AccountSid, keySid, keySecret, IdentityFor(userId), DateTimeOffset.UtcNow);
    }

    /// <summary>A Twilio access token (a JWT signed with the API key secret) that lets the browser receive calls.</summary>
    public static string CreateAccessToken(string accountSid, string keySid, string keySecret, string identity, DateTimeOffset now)
    {
        var issuedAt = now.ToUnixTimeSeconds();
        var header = new Dictionary<string, object>
        {
            ["alg"] = "HS256",
            ["typ"] = "JWT",
            ["cty"] = "twilio-fpa;v=1"
        };
        var payload = new Dictionary<string, object>
        {
            ["jti"] = $"{keySid}-{issuedAt}",
            ["iss"] = keySid,
            ["sub"] = accountSid,
            ["iat"] = issuedAt,
            ["exp"] = issuedAt + (long)TokenLifetime.TotalSeconds,
            ["grants"] = new Dictionary<string, object>
            {
                ["identity"] = identity,
                ["voice"] = new Dictionary<string, object>
                {
                    ["incoming"] = new Dictionary<string, object> { ["allow"] = true }
                }
            }
        };

        var unsigned = $"{Base64Url(JsonSerializer.SerializeToUtf8Bytes(header))}.{Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload))}";
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(keySecret), Encoding.ASCII.GetBytes(unsigned));
        return $"{unsigned}.{Base64Url(signature)}";
    }

    private async Task<(string Sid, string Secret)> EnsureKeyAsync(CancellationToken cancellationToken)
    {
        var current = options.CurrentValue;
        if (!string.IsNullOrWhiteSpace(current.ApiKeySid) && !string.IsNullOrWhiteSpace(current.ApiKeySecret))
        {
            return (current.ApiKeySid, current.ApiKeySecret);
        }

        await _keyGate.WaitAsync(cancellationToken);
        try
        {
            // Settings reload a moment after the file is written; until then the key made here is used.
            if (_createdKey is { } created)
            {
                return created;
            }

            current = options.CurrentValue;
            if (!string.IsNullOrWhiteSpace(current.ApiKeySid) && !string.IsNullOrWhiteSpace(current.ApiKeySecret))
            {
                return (current.ApiKeySid, current.ApiKeySecret);
            }

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://api.twilio.com/2010-04-01/Accounts/{current.AccountSid}/Keys.json");
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes($"{current.AccountSid}:{current.AuthToken}")));
            request.Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("FriendlyName", "CallForMe trial calls")]);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Twilio did not create an API key for trial calls ({(int)response.StatusCode}).");
            }

            using var document = JsonDocument.Parse(body);
            var sid = document.RootElement.GetProperty("sid").GetString();
            var secret = document.RootElement.GetProperty("secret").GetString();
            if (string.IsNullOrWhiteSpace(sid) || string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("Twilio returned an API key without a secret.");
            }

            await settings.SaveTwilioApiKeyAsync(sid, secret, cancellationToken);
            _createdKey = (sid, secret);
            logger.LogInformation("Created Twilio API key {KeySid} for trial calls into the browser.", sid);
            return (sid, secret);
        }
        finally
        {
            _keyGate.Release();
        }
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
