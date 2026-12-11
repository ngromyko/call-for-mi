namespace CallForMe.Api.Services;

// Browser protections sent with every answer. A page that sets its own value (the OAuth consent page's
// Referrer-Policy) keeps it.
public static class SecurityHeaders
{
    public static readonly IReadOnlyDictionary<string, string> Values = new Dictionary<string, string>
    {
        // HTTPS only, for a year. Browsers ignore it on plain http, so local development is not affected.
        ["Strict-Transport-Security"] = "max-age=31536000",
        ["X-Content-Type-Options"] = "nosniff",
        ["Referrer-Policy"] = "strict-origin-when-cross-origin",
        // The microphone is for dictation and the voice trial; the app uses neither camera nor location.
        ["Permissions-Policy"] = "microphone=(self), camera=(), geolocation=()",
        // Only Telegram may show the site inside a frame (the Mini App in Telegram's web version).
        // No X-Frame-Options: it has no way to allow Telegram.
        ["Content-Security-Policy"] = "frame-ancestors 'self' https://web.telegram.org https://*.telegram.org; object-src 'none'; base-uri 'self'"
    };

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                foreach (var (name, value) in Values) context.Response.Headers.TryAdd(name, value);
                return Task.CompletedTask;
            });
            return next(context);
        });
}
