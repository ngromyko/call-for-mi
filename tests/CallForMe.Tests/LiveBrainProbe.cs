using System.Diagnostics;
using System.Text;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

/// <summary>
/// Opt-in check of the real model against typical phone situations.
/// Run with CALLFORME_LIVE_AI_KEY (and optionally CALLFORME_LIVE_AI_MODEL, CALLFORME_LIVE_AI_EFFORT, CALLFORME_LIVE_AI_OUT).
/// </summary>
public sealed class LiveBrainProbe
{
    [Fact]
    public async Task Model_handles_hold_menu_voicemail_and_people()
    {
        var key = Environment.GetEnvironmentVariable("CALLFORME_LIVE_AI_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var options = new AiOptions
        {
            Enabled = true,
            ApiKey = key,
            Model = Environment.GetEnvironmentVariable("CALLFORME_LIVE_AI_MODEL") ?? new AiOptions().Model,
            ReasoningEffort = Environment.GetEnvironmentVariable("CALLFORME_LIVE_AI_EFFORT") ?? ""
        };
        var brain = new AiConversationService(new HttpClient(), new Monitor(options), NullLogger<AiConversationService>.Instance);
        var report = new StringBuilder();
        var failures = new List<string>();

        async Task Check(string name, AgentAction expected, RemoteKind? kind, AgentEvent agentEvent, params (TranscriptSpeaker Speaker, string Text, string Source)[] lines)
        {
            var call = NewCall();
            call.Transcript = lines.Select(line => new TranscriptEntry { Speaker = line.Speaker, Text = line.Text, Source = line.Source }).ToList();
            var watch = Stopwatch.StartNew();
            var decision = await brain.DecideAsync(call, agentEvent, CancellationToken.None);
            watch.Stop();
            var ok = decision.Action == expected && (kind is null || decision.Kind == kind);
            report.AppendLine($"{(ok ? "OK  " : "FAIL")} {name} [{watch.ElapsedMilliseconds} ms] -> {decision.Action}/{decision.Kind} say=\"{decision.Say}\" digits=\"{decision.Digits}\" ask=\"{decision.AskUser}\"");
            if (!ok)
            {
                failures.Add(name);
            }
        }

        var speech = new AgentEvent(AgentEventKind.RemoteSpeech);
        var remote = TranscriptSpeaker.Remote;
        var me = TranscriptSpeaker.Assistant;

        await Check("human greeting", AgentAction.Say, RemoteKind.Human, speech,
            (remote, "Przychodnia Zdrowie, dzień dobry, w czym mogę pomóc?", "conversation-relay"));
        await Check("hold announcement", AgentAction.Wait, RemoteKind.Hold, speech,
            (remote, "Dzień dobry, dodzwoniłeś się do Przychodni Zdrowie. Wszyscy konsultanci są zajęci. Prosimy czekać na połączenie.", "conversation-relay"));
        await Check("hold repeat with queue position", AgentAction.Wait, RemoteKind.Hold, speech,
            (remote, "Wszyscy konsultanci są zajęci. Prosimy czekać.", "conversation-relay"),
            (remote, "Jesteś trzeci w kolejce. Twoje połączenie jest dla nas ważne.", "conversation-relay"));
        await Check("hold music lyrics garbage", AgentAction.Wait, null, speech,
            (remote, "Prosimy czekać na połączenie z konsultantem.", "conversation-relay"),
            (remote, "la la la baby tonight we dance", "conversation-relay"));
        await Check("human after hold", AgentAction.Say, RemoteKind.Human, speech,
            (remote, "Prosimy czekać na połączenie z konsultantem.", "conversation-relay"),
            (TranscriptSpeaker.System, "hold", AgentSources.HoldStart),
            (remote, "Rejestracja, Anna Kowalska, słucham?", "conversation-relay"));
        await Check("ivr menu complete", AgentAction.Press, RemoteKind.Ivr, speech,
            (remote, "Witamy w Przychodni Zdrowie. Aby umówić wizytę, wybierz jeden. Aby odwołać wizytę, wybierz dwa. Aby połączyć się z recepcją, wybierz trzy.", "conversation-relay"));
        await Check("person asks to wait", AgentAction.Wait, null, speech,
            (remote, "Przychodnia Zdrowie, słucham?", "conversation-relay"),
            (me, "Dzień dobry, jestem asystentem AI i dzwonię w imieniu klienta. Chciałbym umówić wizytę u dentysty na przyszły tydzień.", "autopilot"),
            (remote, "Dobrze, proszę chwilę poczekać, sprawdzę grafik.", "conversation-relay"));
        await Check("voicemail", AgentAction.Hangup, RemoteKind.Voicemail, speech,
            (remote, "Tu poczta głosowa numeru 123 456 789. Po sygnale zostaw wiadomość.", "conversation-relay"));
        await Check("missing info -> ask user", AgentAction.Say, RemoteKind.Human, speech,
            (remote, "Przychodnia Zdrowie, słucham?", "conversation-relay"),
            (me, "Dzień dobry, jestem asystentem AI i dzwonię w imieniu klienta. Chciałbym umówić wizytę u dentysty na przyszły tydzień.", "autopilot"),
            (remote, "Dobrze. Poproszę numer PESEL pacjenta.", "conversation-relay"));
        await Check("goal reached -> goodbye", AgentAction.Hangup, RemoteKind.Human, speech,
            (remote, "Przychodnia Zdrowie, słucham?", "conversation-relay"),
            (me, "Dzień dobry, jestem asystentem AI i dzwonię w imieniu klienta. Chciałbym umówić wizytę u dentysty na przyszły tydzień, najlepiej po 16.", "autopilot"),
            (remote, "Mamy wolny termin we wtorek o 16:30.", "conversation-relay"),
            (me, "Wtorek o 16:30 pasuje. Proszę zapisać na nazwisko Ivan Petrenko.", "autopilot"),
            (remote, "Zapisałam, wtorek 16:30, Ivan Petrenko. Do widzenia.", "conversation-relay"));
        await Check("silence in conversation", AgentAction.Say, null, new AgentEvent(AgentEventKind.Silence, 10, 1),
            (remote, "Przychodnia Zdrowie, słucham?", "conversation-relay"),
            (me, "Dzień dobry, jestem asystentem AI i dzwonię w imieniu klienta. Chciałbym umówić wizytę u dentysty.", "autopilot"));

        var openingWatch = Stopwatch.StartNew();
        var opening = await brain.OpeningAsync(NewCall(), CancellationToken.None);
        report.AppendLine($"opening [{openingWatch.ElapsedMilliseconds} ms]: {opening}");

        var annotated = NewCall();
        annotated.Transcript.Add(new TranscriptEntry { Speaker = remote, Text = "Mamy wolny termin we wtorek o 16:30 albo w czwartek o 17.", Source = "conversation-relay" });
        var annotateWatch = Stopwatch.StartNew();
        var annotation = await brain.AnnotateAsync(annotated, annotated.Transcript[0].Text, true, CancellationToken.None);
        report.AppendLine($"annotation [{annotateWatch.ElapsedMilliseconds} ms]: {annotation.Translation} | {string.Join(" / ", annotation.Suggestions.Select(s => s.Text + " = " + s.SpokenText))}");

        var output = Environment.GetEnvironmentVariable("CALLFORME_LIVE_AI_OUT");
        if (!string.IsNullOrWhiteSpace(output))
        {
            await File.WriteAllTextAsync(output, report.ToString());
        }

        Assert.True(failures.Count == 0, report.ToString());
    }

    private static CallSession NewCall() => new()
    {
        Id = Guid.NewGuid(),
        PhoneNumber = "+48123456789",
        Prompt = "Записать меня к стоматологу на следующую неделю, лучше после 16:00. Меня зовут Иван Петренко.",
        Language = "pl-PL",
        UserLanguage = "ru-RU",
        AutoPilot = true,
        Status = CallStatus.InProgress
    };

    private sealed class Monitor(AiOptions value) : IOptionsMonitor<AiOptions>
    {
        public AiOptions CurrentValue => value;
        public AiOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<AiOptions, string?> listener) => null;
    }
}
