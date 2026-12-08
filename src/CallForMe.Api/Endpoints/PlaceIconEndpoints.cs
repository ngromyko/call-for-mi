using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace CallForMe.Api.Endpoints;

/// <summary>
/// Small site icons for the places Find turns up. Fetched here rather than in the browser, so the visitor's address
/// goes to no icon service, and kept in memory so each site is asked once.
/// </summary>
public static partial class PlaceIconEndpoints
{
    private const int MaxCached = 2000;
    private static readonly ConcurrentDictionary<string, Icon?> Cache = new(StringComparer.OrdinalIgnoreCase);

    private sealed record Icon(byte[] Bytes, string ContentType);

    [GeneratedRegex(@"^(?=.{4,253}$)([a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,24}$", RegexOptions.IgnoreCase)]
    private static partial Regex DomainPattern();

    public static IEndpointRouteBuilder MapPlaceIconEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/place-icon", async (string? domain, IHttpClientFactory clients, HttpContext context, CancellationToken cancellationToken) =>
        {
            var host = (domain ?? "").Trim().TrimEnd('.').ToLowerInvariant();
            if (host.StartsWith("www.", StringComparison.Ordinal))
            {
                host = host[4..];
            }

            if (!DomainPattern().IsMatch(host))
            {
                return Results.NotFound();
            }

            if (!Cache.TryGetValue(host, out var icon))
            {
                icon = await FetchAsync(clients, host, cancellationToken);
                if (Cache.Count >= MaxCached)
                {
                    Cache.Clear();
                }

                Cache[host] = icon;
            }

            if (icon is null)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "public, max-age=604800";
            return Results.File(icon.Bytes, icon.ContentType);
        });
        return app;
    }

    private static async Task<Icon?> FetchAsync(IHttpClientFactory clients, string host, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var client = clients.CreateClient();
            // Google's icon service gives a 64px icon; a site without one gets its stock globe, 726 bytes, treated as none.
            using var response = await client.GetAsync($"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(host)}&sz=64", timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var type = response.Content.Headers.ContentType?.MediaType ?? "";
            if (!type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || type.Contains("svg", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token);
            return bytes.Length is < 100 or > 200_000 || IsStockGlobe(bytes) ? null : new Icon(bytes, type);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }

    private static bool IsStockGlobe(byte[] bytes) => bytes.Length == 726;
}
