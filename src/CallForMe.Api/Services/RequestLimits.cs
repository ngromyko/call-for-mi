using System.Net;
using System.Threading.RateLimiting;
using CallForMe.Api.Endpoints;
using Microsoft.AspNetCore.RateLimiting;

namespace CallForMe.Api.Services;

/// <summary>
/// Limits on how often one visitor can try a password, make accounts or try promo codes, so none of them can be guessed
/// by brute force. Counted per client IP (and for promo codes also per account).
/// </summary>
public static class RequestLimits
{
    public static IServiceCollection AddRequestLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                }
                await context.HttpContext.Response.WriteAsJsonAsync(new
                {
                    title = "Too many attempts",
                    status = 429,
                    code = "rate_limited",
                    detail = "Слишком много попыток. Подождите немного и попробуйте снова."
                }, cancellationToken);
            };

            // Only the endpoints where guessing pays are limited; everything else passes untouched.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!HttpMethods.IsPost(context.Request.Method)) return RateLimitPartition.GetNoLimiter("");
                var path = context.Request.Path.Value ?? "";
                return path switch
                {
                    // 10 password tries a minute from one address.
                    "/api/auth/login" => Window("login:" + ClientIp(context), 10, TimeSpan.FromMinutes(1)),
                    // 5 new accounts in 10 minutes from one address.
                    "/api/auth/register" => Window("register:" + ClientIp(context), 5, TimeSpan.FromMinutes(10)),
                    // 10 promo code tries in 10 minutes per account, and per address.
                    "/api/promocodes/redeem" => Window("promo:" + (EndpointHelpers.CurrentUserId(context)?.ToString() ?? ClientIp(context)), 10, TimeSpan.FromMinutes(10)),
                    // The step counter: plenty for a person, too few to blow the numbers up.
                    "/api/steps" => Window("steps:" + ClientIp(context), 60, TimeSpan.FromMinutes(1)),
                    _ => RateLimitPartition.GetNoLimiter("")
                };
            });
        });

    private static RateLimitPartition<string> Window(string key, int permits, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = window,
            QueueLimit = 0
        });

    /// <summary>
    /// The visitor's address. When the request comes through a proxy on this machine or the local network, the proxy's
    /// own last X-Forwarded-For entry names the visitor; otherwise the header is ignored, since anyone can send it.
    /// </summary>
    public static string ClientIp(HttpContext context)
    {
        var remote = context.Connection.RemoteIpAddress;
        if (remote is not null && IsLocal(remote))
        {
            var forwarded = context.Request.Headers["X-Forwarded-For"].ToString();
            var last = forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
            if (last is not null && IPAddress.TryParse(last, out var visitor)) return visitor.ToString();
        }
        return remote?.ToString() ?? "unknown";
    }

    private static bool IsLocal(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
               (bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168));
    }
}
