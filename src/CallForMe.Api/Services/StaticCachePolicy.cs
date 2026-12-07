namespace CallForMe.Api.Services;

// How long the browser may keep a static file.
// Build output under /assets/ has a content hash in its name, so a new version is a new URL:
// it is kept for a year and never re-checked. The page itself, the service worker and the manifest
// must pick up a new release at once, so they are re-checked on every load (a cheap 304 when unchanged).
// A file asked for with a version (?v=…) gets a new URL when it changes, so it is kept for a year too.
// Everything else (pictures, voice samples) is kept for a week.
public static class StaticCachePolicy
{
    public const string Immutable = "public, max-age=31536000, immutable";
    public const string Revalidate = "no-cache";
    public const string Week = "public, max-age=604800";

    public static string For(PathString path, QueryString query = default)
    {
        var value = path.Value ?? "/";
        if (value.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))
        {
            return Immutable;
        }

        if (value.EndsWith("/", StringComparison.Ordinal) ||
            value.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith(".webmanifest", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("/service-worker.js", StringComparison.OrdinalIgnoreCase))
        {
            return Revalidate;
        }

        var versioned = query.HasValue &&
            Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query.Value).ContainsKey("v");
        return versioned ? Immutable : Week;
    }
}
