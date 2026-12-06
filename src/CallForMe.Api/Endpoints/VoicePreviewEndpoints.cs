using CallForMe.Api.Services;

namespace CallForMe.Api.Endpoints;

public static class VoicePreviewEndpoints
{
    public static void MapVoicePreviewEndpoints(this WebApplication app)
    {
        // GET /api/voices/preview?voice=<id or empty>&lang=ru — an mp3 sample of the voice.
        app.MapGet("/api/voices/preview", async (string? voice, string? lang, VoicePreviewService previews, HttpResponse response, CancellationToken cancellationToken) =>
        {
            var (outcome, audio) = await previews.GetAsync(voice, lang, cancellationToken);
            switch (outcome)
            {
                case VoicePreviewService.Outcome.Ok:
                    response.Headers.CacheControl = "public, max-age=604800";
                    return Results.File(audio!, "audio/mpeg");
                case VoicePreviewService.Outcome.Static:
                    return Results.Redirect(System.Text.Encoding.ASCII.GetString(audio!));
                case VoicePreviewService.Outcome.NotFound:
                    return Results.NotFound();
                default:
                    return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        });
    }
}
