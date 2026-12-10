using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// Meta Conversions API: sign-ups and real-money top-ups reported from the server, so Meta sees them even when the
/// pixel in the browser is blocked (Instagram's in-app browser, ad blockers, Safari). Only for visitors who allowed
/// ad cookies: the consent and the browser's Meta cookies are remembered per account, and an account without them is
/// never reported. Events share their id with the pixel's, so Meta counts each once.
/// </summary>
public sealed class MetaConversions
{
    public const string ConsentCookie = "cfm-ads-consent";
    private const string GraphVersion = "v21.0";

    private readonly SqliteDatabase _database;
    private readonly IHttpClientFactory _http;
    private readonly IOptionsMonitor<MetaConversionsOptions> _options;
    private readonly ILogger<MetaConversions> _logger;

    public MetaConversions(SqliteDatabase database, IHttpClientFactory http, IOptionsMonitor<MetaConversionsOptions> options, ILogger<MetaConversions> logger)
    {
        _database = database;
        _http = http;
        _options = options;
        _logger = logger;
    }

    public sealed record Visitor(string? Fbc, string? Fbp, string? Ip, string? UserAgent, string? SourceUrl);

    /// <summary>
    /// Remembers what this request says about the visitor's consent. Allowed: the Meta cookies, IP and browser are kept
    /// for the account. Declined: anything kept is removed. Not answered yet: nothing changes.
    /// </summary>
    public async Task RememberAsync(HttpContext context, Guid userId, CancellationToken cancellationToken)
    {
        var consent = context.Request.Cookies[ConsentCookie];
        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();
        if (consent == "denied")
        {
            command.CommandText = "DELETE FROM meta_visitors WHERE user_id = $user";
            command.Parameters.AddWithValue("$user", userId.ToString("N"));
            await command.ExecuteNonQueryAsync(cancellationToken);
            return;
        }

        if (consent != "granted")
        {
            return;
        }

        var visitor = Read(context);
        command.CommandText = """
            INSERT INTO meta_visitors (user_id, fbc, fbp, ip, user_agent, source_url, updated_at)
            VALUES ($user, $fbc, $fbp, $ip, $ua, $url, $now)
            ON CONFLICT(user_id) DO UPDATE SET
                fbc = COALESCE(excluded.fbc, meta_visitors.fbc),
                fbp = COALESCE(excluded.fbp, meta_visitors.fbp),
                ip = excluded.ip, user_agent = excluded.user_agent,
                source_url = COALESCE(excluded.source_url, meta_visitors.source_url),
                updated_at = excluded.updated_at
            """;
        command.Parameters.AddWithValue("$user", userId.ToString("N"));
        command.Parameters.AddWithValue("$fbc", (object?)visitor.Fbc ?? DBNull.Value);
        command.Parameters.AddWithValue("$fbp", (object?)visitor.Fbp ?? DBNull.Value);
        command.Parameters.AddWithValue("$ip", (object?)visitor.Ip ?? DBNull.Value);
        command.Parameters.AddWithValue("$ua", (object?)visitor.UserAgent ?? DBNull.Value);
        command.Parameters.AddWithValue("$url", (object?)visitor.SourceUrl ?? DBNull.Value);
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>After any sign-in: keeps the consent on record and reports the account if it is new. Never fails the sign-in.</summary>
    public async Task SignedInAsync(HttpContext context, Guid userId, bool newAccount, CancellationToken cancellationToken)
    {
        try
        {
            await RememberAsync(context, userId, cancellationToken);
            if (newAccount)
            {
                TrackSignUp(userId);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Meta consent could not be saved: {Error}", exception.Message);
        }
    }

    public static MetaConversions? Of(HttpContext context) => context.RequestServices.GetService<MetaConversions>();

    /// <summary>Reports a new account. The pixel uses the same id: "signup-" and the account id.</summary>
    public void TrackSignUp(Guid userId) =>
        Queue("CompleteRegistration", SignUpEventId(userId), userId, null, null);

    /// <summary>Reports a paid top-up for a balance of the form "user-{id}"; guest balances are not reported.</summary>
    public void TrackPurchase(string clientId, string eventId, decimal value, string currency)
    {
        if (value > 0 && TryUserOf(clientId, out var userId))
        {
            Queue("Purchase", eventId, userId, value, currency.ToUpperInvariant());
        }
    }

    public static string SignUpEventId(Guid userId) => $"signup-{userId:N}";

    internal static bool TryUserOf(string clientId, out Guid userId)
    {
        userId = Guid.Empty;
        return clientId.StartsWith("user-", StringComparison.Ordinal) && Guid.TryParseExact(clientId[5..], "N", out userId);
    }

    internal static Visitor Read(HttpContext context)
    {
        var cookies = context.Request.Cookies;
        var fbc = Clean(cookies["_fbc"]);
        // A click from an ad that the pixel has not turned into _fbc yet.
        var fbclid = Clean(cookies["cfm-fbclid"]);
        if (fbc is null && fbclid is not null)
        {
            fbc = $"fb.1.{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.{fbclid}";
        }

        var referer = context.Request.Headers.Referer.ToString();
        return new Visitor(
            fbc,
            Clean(cookies["_fbp"]),
            context.Connection.RemoteIpAddress?.ToString(),
            Clean(context.Request.Headers.UserAgent.ToString(), 512),
            Uri.TryCreate(referer, UriKind.Absolute, out var url) ? url.GetLeftPart(UriPartial.Path) : null);
    }

    internal static object? BuildEvent(string name, string eventId, Guid userId, decimal? value, string? currency, Visitor visitor, DateTimeOffset now)
    {
        var userData = new Dictionary<string, object> { ["external_id"] = new[] { Sha256(userId.ToString("N")) } };
        if (visitor.Fbc is not null) userData["fbc"] = visitor.Fbc;
        if (visitor.Fbp is not null) userData["fbp"] = visitor.Fbp;
        if (visitor.Ip is not null) userData["client_ip_address"] = visitor.Ip;
        if (visitor.UserAgent is not null) userData["client_user_agent"] = visitor.UserAgent;

        var item = new Dictionary<string, object>
        {
            ["event_name"] = name,
            ["event_time"] = now.ToUnixTimeSeconds(),
            ["event_id"] = eventId,
            ["action_source"] = "website",
            ["event_source_url"] = visitor.SourceUrl ?? "https://callforme.xyz/",
            ["user_data"] = userData
        };
        if (value is not null)
        {
            item["custom_data"] = new Dictionary<string, object> { ["value"] = decimal.Round(value.Value, 2), ["currency"] = currency ?? "USD" };
        }

        return item;
    }

    private void Queue(string name, string eventId, Guid userId, decimal? value, string? currency)
    {
        var options = _options.CurrentValue;
        if (!options.IsConfigured)
        {
            return;
        }

        // Never in the way of the sign-in or payment that caused it.
        _ = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var visitor = await FindVisitorAsync(userId, timeout.Token);
                if (visitor is null)
                {
                    return; // No consent on record.
                }

                var body = new Dictionary<string, object?>
                {
                    ["data"] = new[] { BuildEvent(name, eventId, userId, value, currency, visitor, DateTimeOffset.UtcNow) }
                };
                if (!string.IsNullOrWhiteSpace(options.TestEventCode))
                {
                    body["test_event_code"] = options.TestEventCode.Trim();
                }

                var url = $"https://graph.facebook.com/{GraphVersion}/{options.PixelId.Trim()}/events?access_token={Uri.EscapeDataString(options.AccessToken.Trim())}";
                using var response = await _http.CreateClient(nameof(MetaConversions)).PostAsJsonAsync(url, body, timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync(timeout.Token);
                    _logger.LogWarning("Meta Conversions API refused {Event} {EventId}: {Status} {Error}", name, eventId, (int)response.StatusCode, error.Length > 400 ? error[..400] : error);
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning("Meta Conversions API call for {Event} failed: {Error}", name, exception.Message);
            }
        });
    }

    private async Task<Visitor?> FindVisitorAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT fbc, fbp, ip, user_agent, source_url FROM meta_visitors WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId.ToString("N"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        string? Text(int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
        return new Visitor(Text(0), Text(1), Text(2), Text(3), Text(4));
    }

    private static string? Clean(string? value, int max = 256)
    {
        value = value?.Trim();
        return string.IsNullOrEmpty(value) || value.Length > max || value.Any(char.IsControl) ? null : value;
    }

    private static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
