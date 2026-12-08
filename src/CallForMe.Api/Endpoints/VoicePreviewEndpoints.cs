using CallForMe.Api.Options;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Options;
using CallForMe.Api.Services;

namespace CallForMe.Api.Endpoints;

public static class VoicePreviewEndpoints
{
    public static void MapVoicePreviewEndpoints(this WebApplication app)
    {
        // GET /api/voices/preview?voice=<id or empty>&lang=ru — an mp3 sample of the voice.
        app.MapGet("/api/voices/preview", async (
            string? voice,
            string? lang,
            VoicePreviewService previews,
            GeminiVoicePreview geminiPreviews,
            IOptionsMonitor<CallEngineOptions> engine,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            // Calls on Gemini Live: its own voices, read by Gemini itself.
            var geminiCalls = engine.CurrentValue.EffectiveEngine(gemini.CurrentValue) == CallEngineOptions.GeminiLive;
            if (GeminiVoices.IsUserChoice(voice) || (geminiCalls && string.IsNullOrWhiteSpace(voice)))
            {
                var wav = await geminiPreviews.GetAsync(voice, lang, cancellationToken);
                if (wav is null)
                {
                    return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                }

                response.Headers.CacheControl = "public, max-age=604800";
                return Results.File(wav, "audio/wav");
            }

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
