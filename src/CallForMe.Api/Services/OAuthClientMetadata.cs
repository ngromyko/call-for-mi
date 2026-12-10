using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace CallForMe.Api.Services;

/// <summary>
/// OAuth Client ID Metadata Documents: a client (Claude, ChatGPT, Claude Code) names itself with an https URL
/// as client_id, and the document at that URL lists its name and redirect addresses. This server fetches it,
/// so the fetch is locked down: https on port 443 only, public addresses only (checked at connect time, so a
/// DNS answer cannot switch to an internal address later), no redirects, a small body and a short timeout.
/// </summary>
public sealed class OAuthClientMetadata(IHttpClientFactory clients, OAuthStore store, ILogger<OAuthClientMetadata> logger)
{
    public const string HttpClientName = "oauth-client-metadata";
    private const int MaxBytes = 64 * 1024;
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(24);

    public static bool IsMetadataClientId(string clientId) => clientId.StartsWith("https://", StringComparison.Ordinal);

    /// <summary>The client named by this URL, from the cache or freshly fetched; null if the document is unusable.</summary>
    public async Task<OAuthClient?> GetAsync(string clientId, CancellationToken cancellationToken)
    {
        if (!IsUsableClientIdUrl(clientId))
        {
            return null;
        }

        var cached = await store.GetClientAsync(clientId, cancellationToken);
        if (cached is { Source: "cimd", FetchedAt: { } fetchedAt } && DateTimeOffset.UtcNow - fetchedAt < CacheFor)
        {
            return cached;
        }

        try
        {
            using var client = clients.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, clientId);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new byte[MaxBytes + 1];
            var length = 0;
            int read;
            while (length <= MaxBytes && (read = await stream.ReadAsync(buffer.AsMemory(length, buffer.Length - length), cancellationToken)) > 0)
            {
                length += read;
            }

            if (length > MaxBytes)
            {
                return null;
            }

            var parsed = Parse(clientId, JsonNode.Parse(buffer.AsSpan(0, length)) as JsonObject);
            if (parsed is not null)
            {
                await store.SaveClientAsync(parsed, cancellationToken);
            }

            return parsed;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            logger.LogInformation("Client metadata document {ClientId} could not be read: {Reason}", clientId, exception.Message);
            return null;
        }
    }

    /// <summary>Checks a fetched document: its client_id must be its own URL, and every redirect must be one we allow.</summary>
    public static OAuthClient? Parse(string clientId, JsonObject? document)
    {
        if (document is null ||
            document["client_id"] is not JsonValue id || !id.TryGetValue<string>(out var documentId) ||
            !string.Equals(documentId, clientId, StringComparison.Ordinal) ||
            document["redirect_uris"] is not JsonArray uris || uris.Count is 0 or > 20)
        {
            return null;
        }

        // We verify no client assertions, so a client that insists on private_key_jwt cannot sign in here.
        if (document["token_endpoint_auth_method"] is JsonValue method &&
            method.TryGetValue<string>(out var authMethod) && authMethod != "none")
        {
            return null;
        }

        var redirects = new List<string>();
        foreach (var item in uris)
        {
            if (item is not JsonValue value || !value.TryGetValue<string>(out var uri) || !OAuthRedirects.IsAllowed(uri))
            {
                return null;
            }

            redirects.Add(uri);
        }

        var name = document["client_name"] is JsonValue nameValue && nameValue.TryGetValue<string>(out var clientName) && !string.IsNullOrWhiteSpace(clientName)
            ? clientName.Trim()
            : new Uri(clientId).Host;
        return new OAuthClient(clientId, Truncate(name, 100), redirects, "cimd", DateTimeOffset.UtcNow);
    }

    public static bool IsUsableClientIdUrl(string clientId) =>
        clientId.Length <= 512 &&
        Uri.TryCreate(clientId, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.IsDefaultPort &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        string.IsNullOrEmpty(uri.Fragment) &&
        uri.AbsolutePath.Length > 1 &&
        uri.HostNameType == UriHostNameType.Dns &&
        !uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

    /// <summary>Only addresses on the public internet: no loopback, private, link-local, CGNAT or multicast ranges.</summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
            address.Equals(IPAddress.Broadcast))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127 ||
                     (b[0] == 100 && b[1] >= 64 && b[1] <= 127) ||
                     (b[0] == 169 && b[1] == 254) ||
                     (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                     (b[0] == 192 && b[1] == 168) ||
                     (b[0] == 192 && b[1] == 0 && b[2] == 0) ||
                     (b[0] == 198 && (b[1] == 18 || b[1] == 19)) ||
                     b[0] >= 224);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast ||
                     (b[0] & 0xFE) == 0xFC);
        }

        return false;
    }

    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(4),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            var target = addresses.FirstOrDefault(IsPublicAddress)
                ?? throw new HttpRequestException($"{context.DnsEndPoint.Host} does not resolve to a public address.");
            var socket = new Socket(target.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(target, context.DnsEndPoint.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}

/// <summary>Which redirect addresses an OAuth client may use here, and how a request's address is matched.</summary>
public static class OAuthRedirects
{
    /// <summary>https anywhere; plain http only back to this computer (Claude Code, MCP Inspector and other local tools).</summary>
    public static bool IsAllowed(string value) =>
        value.Length <= 2000 &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        string.IsNullOrEmpty(uri.Fragment) &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        uri.Host.Length > 0 &&
        (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && IsLoopback(uri)));

    public static bool IsLoopback(Uri uri) =>
        uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host == "127.0.0.1" || uri.Host == "[::1]";

    /// <summary>
    /// Exact match, except that a loopback address matches on any port (RFC 8252 7.3): native apps such as
    /// Claude Code listen on a port picked per session.
    /// </summary>
    public static bool Matches(string registered, string requested)
    {
        if (string.Equals(registered, requested, StringComparison.Ordinal))
        {
            return true;
        }

        return Uri.TryCreate(registered, UriKind.Absolute, out var a) &&
               Uri.TryCreate(requested, UriKind.Absolute, out var b) &&
               a.Scheme == Uri.UriSchemeHttp && b.Scheme == Uri.UriSchemeHttp &&
               IsLoopback(a) && IsLoopback(b) &&
               string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(a.AbsolutePath, b.AbsolutePath, StringComparison.Ordinal) &&
               string.Equals(a.Query, b.Query, StringComparison.Ordinal) &&
               string.IsNullOrEmpty(b.Fragment);
    }
}
