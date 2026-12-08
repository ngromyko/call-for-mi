using System.Collections.Concurrent;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// The sample call every visitor sees, made for real: the same agent as on a real call phones a clinic's receptionist
/// played by another Gemini Live session, in the visitor's site language, and the line is recorded the way the agent
/// heard it. The transcript, the recording and an AI summary are kept on disk per language; made once.
/// </summary>
public sealed class DemoCallRecording(
    IGeminiLiveConnector connector,
    IOptionsMonitor<GeminiLiveOptions> gemini,
    IOptionsMonitor<CallAgentOptions> agent,
    IServiceScopeFactory scopes,
    ILogger<DemoCallRecording> logger)
{
    private const int Version = 3;
    private static readonly string Folder = Path.GetFullPath(Path.Combine("data", "demo-calls"));
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Setup(string Language, string Goal, string Greeting, string LanguageName, string Answer);

    private static readonly Dictionary<string, Setup> Setups = new()
    {
        ["ru"] = new("ru-RU", "Записаться к терапевту в ближайшие дни, лучше в пятницу после обеда, и попросить подтверждение по SMS. Пациентка — Анна Ковальчук.", "Семейная клиника «Здоровье», администратор Марта, слушаю вас.", "Russian", "Да, пятница в 15:00 подходит."),
        ["uk"] = new("uk-UA", "Записатися до терапевта найближчими днями, краще в п'ятницю після обіду, і попросити підтвердження в SMS. Пацієнтка — Анна Ковальчук.", "Сімейна клініка «Здоров'я», адміністратор Марта, слухаю вас.", "Ukrainian", "Так, п'ятниця о 15:00 підходить."),
        ["pl"] = new("pl-PL", "Umówić wizytę u internisty w najbliższych dniach, najlepiej w piątek po południu, i poprosić o potwierdzenie SMS-em. Pacjentka: Anna Kowalczuk.", "Przychodnia rodzinna Zdrowie, rejestracja, Marta, słucham.", "Polish", "Tak, piątek o 15:00 pasuje."),
        ["en"] = new("en-US", "Book a GP appointment in the next few days, ideally Friday afternoon, and ask for an SMS confirmation. The patient is Anna Kowalczuk.", "Family Health Clinic, this is Martha at reception, how can I help?", "English", "Yes, Friday at 15:00 works."),
        ["de"] = new("de-DE", "Einen Termin beim Hausarzt in den nächsten Tagen vereinbaren, am liebsten Freitagnachmittag, und um eine SMS-Bestätigung bitten. Die Patientin ist Anna Kowalczuk.", "Hausarztpraxis Gesundheit, Anmeldung, Sie sprechen mit Marta.", "German", "Ja, Freitag um 15 Uhr passt."),
        ["es"] = new("es-ES", "Pedir cita con el médico de cabecera para los próximos días, mejor el viernes por la tarde, y pedir confirmación por SMS. La paciente es Anna Kowalczuk.", "Clínica familiar Salud, recepción, le atiende Marta.", "Spanish", "Sí, el viernes a las 15:00 me viene bien.")
    };

    public bool Enabled => gemini.CurrentValue.IsConfigured;

    public static string Locale(string? locale) => Setups.ContainsKey(locale ?? "") ? locale! : "en";

    public static string AudioPath(string locale) => Path.Combine(Folder, $"{Locale(locale)}-v{Version}.wav");

    private static string DataPath(string locale) => Path.Combine(Folder, $"{Locale(locale)}-v{Version}.json");

    /// <summary>The sample call for a site language (made first if needed, which takes a minute); null when it failed.</summary>
    public async Task<JsonElement?> GetAsync(string? locale, CancellationToken cancellationToken)
    {
        var code = Locale(locale);
        if (File.Exists(DataPath(code)))
        {
            return JsonDocument.Parse(await File.ReadAllTextAsync(DataPath(code), cancellationToken)).RootElement.Clone();
        }

        var gate = Gates.GetOrAdd(code, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(DataPath(code)))
            {
                // Made in the background: a visitor who leaves does not cancel it half way.
                await Task.Run(() => MakeAsync(code), CancellationToken.None).WaitAsync(cancellationToken);
            }

            return File.Exists(DataPath(code))
                ? JsonDocument.Parse(await File.ReadAllTextAsync(DataPath(code), cancellationToken)).RootElement.Clone()
                : null;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task MakeAsync(string code)
    {
        var setup = Setups[code];
        // Two tries: a Live session now and then drops or the model wanders off.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var scenario = new RehearsalScenario(
                "demo-" + code,
                "Пример звонка",
                setup.Goal,
                setup.Language,
                "Sulafat",
                $"You are Marta, the receptionist of a family clinic. Speak {setup.LanguageName} only, warmly and naturally, in short phone sentences. " +
                $"Answer the call with: '{setup.Greeting}' and then wait for the caller. A GP has free slots tomorrow at 10:30 and on Friday at 15:00. " +
                "Offer both. When the caller picks one, ask for the patient's name if you do not have it, confirm the slot, " +
                "promise an SMS confirming the appointment with the clinic's address, and say goodbye.",
                MaxSeconds: 80,
                Cues: [],
                UserAnswer: setup.Answer,
                UserLanguage: setup.Language);
            var report = CallRehearsals.Start(scenario, connector, gemini.CurrentValue, agent.CurrentValue, logger, null, null);
            var deadline = DateTimeOffset.UtcNow.AddSeconds(scenario.MaxSeconds + 40);
            while (report.Status == "running" && DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(500);
            }

            // The recording is written as the run closes, just after its status.
            for (var wait = 0; wait < 20 && !report.HasRecording; wait++)
            {
                await Task.Delay(250);
            }

            var lines = report.Timeline.Where(line => line.Who is "agent" or "callee" && !string.IsNullOrWhiteSpace(line.Text)).ToList();
            if (report.Status != "done" || !report.HasRecording || lines.Count(line => line.Who == "agent") < 2 || lines.Count(line => line.Who == "callee") < 2)
            {
                logger.LogWarning("Sample call for {Locale} came out unusable ({Status}, {Lines} lines); trying again.", code, report.Status, lines.Count);
                continue;
            }

            var started = DateTimeOffset.UtcNow.AddSeconds(-report.Seconds);
            var call = new CallSession
            {
                Id = Guid.NewGuid(),
                PhoneNumber = "+48123456789",
                Prompt = setup.Goal,
                Language = setup.Language,
                UserLanguage = setup.Language,
                AutoPilot = true,
                Status = CallStatus.Completed,
                CreatedAt = started,
                UpdatedAt = DateTimeOffset.UtcNow,
                Transcript = lines.Select(line => new TranscriptEntry
                {
                    Speaker = line.Who == "agent" ? TranscriptSpeaker.Assistant : TranscriptSpeaker.Remote,
                    Text = line.Text.Trim(),
                    Source = line.Who == "agent" ? "autopilot" : "conversation-relay",
                    Timestamp = started.AddSeconds(line.T)
                }).ToList()
            };

            AiCallSummary? summary = null;
            try
            {
                using var scope = scopes.CreateScope();
                summary = await scope.ServiceProvider.GetRequiredService<AiConversationService>().GenerateSummaryAsync(call, CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Sample call summary for {Locale} failed.", code);
            }

            var data = new
            {
                language = setup.Language,
                userLanguage = setup.Language,
                prompt = setup.Goal,
                durationSeconds = (int)Math.Round(report.Seconds),
                transcript = call.Transcript.Select((entry, index) => new
                {
                    id = $"demo-{index}",
                    speaker = entry.Speaker.ToString(),
                    source = entry.Source,
                    text = entry.Text,
                    timestamp = entry.Timestamp
                }),
                summary = summary is null ? null : new
                {
                    title = summary.Title,
                    result = summary.Result,
                    outcome = summary.Outcome,
                    keyPoint = summary.KeyPoint,
                    nextStep = summary.NextStep
                }
            };

            Directory.CreateDirectory(Folder);
            await File.WriteAllBytesAsync(AudioPath(code), report.Recording!);
            await File.WriteAllTextAsync(DataPath(code), JsonSerializer.Serialize(data, Json));
            logger.LogInformation("Sample call for {Locale} made: {Seconds}s, {Lines} lines.", code, report.Seconds, lines.Count);
            return;
        }
    }
}
