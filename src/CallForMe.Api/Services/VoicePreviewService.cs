using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

// Short samples of the voices a user can pick, spoken by ElevenLabs in the site language. Each sample is
// made once and kept on disk, so a voice costs a few characters of ElevenLabs credit once per language.
// Without ELEVENLABS_API_KEY it falls back to the voice's own demo from the ElevenLabs library, saved in
// wwwroot/voice-samples (usually in English, read by the voice's author).
public sealed partial class VoicePreviewService(
    HttpClient http,
    IOptionsMonitor<TwilioOptions> twilio,
    IWebHostEnvironment environment,
    ILogger<VoicePreviewService> logger)
{
    private const int SampleVersion = 1;
    private static readonly string CacheDirectory = Path.GetFullPath(Path.Combine("data", "voice-previews"));
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    // Site locale -> the call language whose native voice "Standard" stands for, and the sample phrase.
    internal static readonly Dictionary<string, (string Language, string Text)> Samples = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ru"] = ("ru-RU", "Здравствуйте! Я звоню по поручению клиента. Подскажите, пожалуйста, можно записаться на четверг, на десять утра?"),
        ["uk"] = ("uk-UA", "Добрий день! Я телефоную від імені клієнта. Підкажіть, будь ласка, чи можна записатися на четвер, на десяту ранку?"),
        ["en"] = ("en-US", "Hi there! I'm calling on behalf of a client. Could I book an appointment for Thursday at ten in the morning?"),
        ["pl"] = ("pl-PL", "Dzień dobry! Dzwonię w imieniu klienta. Czy można umówić wizytę na czwartek na dziesiątą rano?"),
        ["es"] = ("es-ES", "¡Hola, buenos días! Llamo de parte de un cliente. ¿Sería posible reservar una cita para el jueves a las diez de la mañana?"),
        ["de"] = ("de-DE", "Guten Tag! Ich rufe im Auftrag eines Kunden an. Wäre ein Termin am Donnerstag um zehn Uhr morgens möglich?")
    };

    public static string? ApiKey =>
        new[] { "ELEVENLABS_API_KEY", "CALLFORME_ELEVENLABS_API_KEY", "ElevenLabs__ApiKey" }
            .Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();

    private static bool HasKey => !string.IsNullOrWhiteSpace(ApiKey);

    public bool Enabled => ElevenLabsVoices.IsUsed(twilio.CurrentValue);

    public enum Outcome { Ok, NotFound, Unavailable, Static }

    /// <summary>The mp3 of a voice ("" is the standard, native voice) saying the sample in the given site locale.</summary>
    public async Task<(Outcome Outcome, byte[]? Audio)> GetAsync(string? voice, string? locale, CancellationToken cancellationToken)
    {
        if (!Enabled)
        {
            return (Outcome.Unavailable, null);
        }

        var sample = Samples.TryGetValue(locale ?? "", out var found) ? found : Samples["en"];
        var chosen = (voice ?? "").Trim();
        if (chosen.Length > 0 && twilio.CurrentValue.UserVoices.All(item => item.Id != chosen))
        {
            return (Outcome.NotFound, null);
        }

        var voiceId = chosen.Length > 0 ? chosen.Split('-')[0] : ElevenLabsVoices.NativeFor(sample.Language);
        if (string.IsNullOrEmpty(voiceId) || !VoiceIdPattern().IsMatch(voiceId))
        {
            return (Outcome.NotFound, null);
        }

        if (!HasKey)
        {
            return File.Exists(Path.Combine(environment.WebRootPath ?? "wwwroot", "voice-samples", voiceId + ".mp3"))
                ? (Outcome.Static, System.Text.Encoding.ASCII.GetBytes($"/voice-samples/{voiceId}.mp3"))
                : (Outcome.NotFound, null);
        }

        var language = sample.Language[..2];
        var path = Path.Combine(CacheDirectory, $"{voiceId}-{language}-{SampleVersion}.mp3");
        if (File.Exists(path))
        {
            return (Outcome.Ok, await File.ReadAllBytesAsync(path, cancellationToken));
        }

        var gate = Locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(path))
            {
                return (Outcome.Ok, await File.ReadAllBytesAsync(path, cancellationToken));
            }

            var audio = await SynthesizeAsync(voiceId, sample.Text, language, cancellationToken);
            if (audio is null)
            {
                return (Outcome.Unavailable, null);
            }

            Directory.CreateDirectory(CacheDirectory);
            await File.WriteAllBytesAsync(path, audio, cancellationToken);
            return (Outcome.Ok, audio);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<byte[]?> SynthesizeAsync(string voiceId, string text, string language, CancellationToken cancellationToken)
    {
        // Twilio names the model "v4"; the ElevenLabs API calls it "eleven_v4". Older models are the fallback
        // in case the account or the API does not offer the newest one.
        var model = twilio.CurrentValue.ElevenLabsModel?.Trim();
        var models = new[] { string.IsNullOrEmpty(model) ? null : "eleven_" + model, "eleven_v3", "eleven_multilingual_v2" }
            .OfType<string>()
            .Distinct()
            .ToList();

        foreach (var modelId in models)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://api.elevenlabs.io/v1/text-to-speech/{voiceId}?output_format=mp3_44100_64");
            request.Headers.Add("xi-api-key", ApiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("audio/mpeg"));
            request.Content = JsonContent.Create(new
            {
                text,
                model_id = modelId,
                language_code = modelId == "eleven_multilingual_v2" ? null : language,
                voice_settings = new { stability = 0.45, similarity_boost = 0.8 }
            });

            using var response = await http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadAsByteArrayAsync(cancellationToken);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogWarning("ElevenLabs preview with {Model} failed: {Status} {Body}", modelId, (int)response.StatusCode,
                body.Length > 300 ? body[..300] : body);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                return null;
            }
        }

        return null;
    }

    [GeneratedRegex("^[A-Za-z0-9]{10,40}$")]
    private static partial Regex VoiceIdPattern();
}
