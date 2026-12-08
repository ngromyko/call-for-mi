using System.Collections.Concurrent;
using CallForMe.Api.Options;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

public static class DictationEndpoints
{
    private const int MaxBytes = 3 * 1024 * 1024;
    private const int PerHour = 600;
    private static readonly ConcurrentDictionary<Guid, (DateTimeOffset Since, int Count)> Uses = new();

    public static void MapDictationEndpoints(this WebApplication app)
    {
        // POST /api/dictation — body: a WAV recording of the user saying the call's goal; returns { text }.
        app.MapPost("/api/dictation", async (HttpContext context, IOptionsMonitor<GeminiLiveOptions> gemini, ILoggerFactory loggers, CancellationToken cancellationToken) =>
        {
            if (CurrentUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            var options = gemini.CurrentValue;
            if (!options.IsConfigured)
            {
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            var now = DateTimeOffset.UtcNow;
            var use = Uses.AddOrUpdate(userId, _ => (now, 1), (_, old) => now - old.Since > TimeSpan.FromHours(1) ? (now, 1) : (old.Since, old.Count + 1));
            if (use.Count > PerHour)
            {
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, cancellationToken);
            if (buffer.Length is < 1000 or > MaxBytes)
            {
                return Results.BadRequest(new { error = "Запись пустая или слишком длинная." });
            }

            try
            {
                var text = await GeminiDictation.TranscribeAsync(buffer.ToArray(), options, cancellationToken);
                return Results.Ok(new { text });
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                loggers.CreateLogger("Dictation").LogWarning("Dictation failed: {Error}", exception.GetType().Name);
                return Results.StatusCode(StatusCodes.Status502BadGateway);
            }
        }).DisableAntiforgery();
    }
}
