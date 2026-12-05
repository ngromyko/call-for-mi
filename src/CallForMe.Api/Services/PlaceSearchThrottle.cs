using System.Collections.Concurrent;

namespace CallForMe.Api.Services;

/// <summary>One web search per user every few seconds: each search is a paid AI request.</summary>
public static class PlaceSearchThrottle
{
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(8);
    private static readonly ConcurrentDictionary<Guid, DateTimeOffset> Last = new();

    public static bool TryEnter(Guid userId)
    {
        var now = DateTimeOffset.UtcNow;
        var allowed = true;
        Last.AddOrUpdate(userId, now, (_, previous) =>
        {
            if (now - previous < Gap)
            {
                allowed = false;
                return previous;
            }

            return now;
        });
        return allowed;
    }
}
