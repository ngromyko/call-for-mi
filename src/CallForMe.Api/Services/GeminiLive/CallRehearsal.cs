using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// Bot-to-bot call rehearsal without a carrier: our real <see cref="GeminiCallBridge"/> (the same code as on a live
/// call) talks to a second Gemini Live session that plays the other side (a phone menu, a receptionist who puts the
/// caller on hold, someone who cuts in). Both directions go through 8 kHz μ-law in 20 ms frames, paced in real time,
/// like a Twilio media stream; keypad tones are detected from the audio itself. Costs Gemini tokens only.
/// </summary>
public static class CallRehearsals
{
    public static readonly IReadOnlyList<RehearsalScenario> Scenarios =
    [
        new(
            "ivr",
            "Голосовое меню: нажать нужную цифру",
            Goal: "Отменить визит Яна Ковальского в пятницу в 10:00. Если спросят дату рождения: 12.03.1985.",
            Language: "pl-PL",
            CalleeVoice: "Charon",
            CalleePersona:
                "You play the automated phone menu of the clinic 'Przychodnia Zdrowie' in Poland, then the receptionist. Speak Polish only. " +
                "When the call starts, say as a recorded menu: 'Dzień dobry, tu Przychodnia Zdrowie. Aby umówić wizytę, naciśnij jeden. " +
                "Aby odwołać lub przełożyć wizytę, naciśnij dwa. Aby porozmawiać z recepcją, naciśnij zero.' " +
                "As the menu you do not understand speech at all: if the caller talks instead of pressing a key, say only " +
                "'Nie rozpoznano wyboru.' and repeat the menu. Key presses reach you as notes like [the caller pressed 2]. " +
                "After 2 or 0 is pressed, become the receptionist Anna: greet, help with the request, ask for the date of birth, confirm, say goodbye. " +
                "After 1, say 'Rejestracja wizyt jest nieczynna' and repeat the menu.",
            MaxSeconds: 110,
            Cues: []),
        new(
            "hold",
            "Ожидание на линии с музыкой",
            Goal: "Узнать, есть ли в наличии Nurofen Forte 400 мг, 24 таблетки, и сколько стоит.",
            Language: "pl-PL",
            CalleeVoice: "Leda",
            CalleePersona:
                "You are Ewa, at the pharmacy 'Apteka Pod Lipami' in Poland. Speak Polish. Answer the phone with the pharmacy name. " +
                "When you receive the note [HOLD], say 'Chwileczkę, sprawdzę w systemie, proszę poczekać' and then say nothing at all. " +
                "When you receive [HOLD OVER], come back: 'Dziękuję za cierpliwość' and say that Nurofen Forte 400 mg, 24 tabletki is in stock for 21,99 zł. " +
                "Answer follow-up questions briefly and say goodbye when the caller does.",
            MaxSeconds: 120,
            Cues: [new RehearsalCue(9, RehearsalCueKind.Hold, Seconds: 35)]),
        new(
            "interrupt",
            "Собеседник перебивает",
            Goal: "Записаться на стрижку на субботу после обеда, мужская стрижка, имя Никита.",
            Language: "ru-RU",
            CalleeVoice: "Fenrir",
            CalleePersona:
                "You are Oleg, the busy owner of a small barbershop. Speak Russian, short and a bit impatient. Answer the phone: 'Да, барбершоп, слушаю.' " +
                "When told [CUT IN], say only the given words at once, even if the caller is still talking. " +
                "Saturday has a free slot at 15:30 only. Confirm the booking and end with 'Всё, ждём'.",
            MaxSeconds: 90,
            Cues:
            [
                new RehearsalCue(3, RehearsalCueKind.Interrupt, "Так, короче, на когда?"),
                new RehearsalCue(14, RehearsalCueKind.Interrupt, "Подождите, как имя?")
            ]),
        new(
            "language",
            "Отвечают на другом языке",
            Goal: "Узнать, работает ли сервис по ремонту телефонов в воскресенье и сколько стоит замена экрана на iPhone 13.",
            Language: "pl-PL",
            CalleeVoice: "Puck",
            CalleePersona:
                "You are Taras at a phone repair shop. You understand Polish but you ALWAYS speak Ukrainian, never Polish. " +
                "Answer: 'Алло, ремонт телефонів, слухаю.' Sunday: closed. Screen replacement for iPhone 13 costs 850 zloty: say 'вісімсот п'ятдесят злотих'. " +
                "Answer briefly and say goodbye when the caller does.",
            MaxSeconds: 90,
            Cues: []),
        new(
            "voicemail",
            "Автоответчик",
            Goal: "Подтвердить у мастера Петра, что он придёт чинить стиральную машину в четверг в 9 утра. Если не дозвониться, оставить сообщение с просьбой перезвонить.",
            Language: "pl-PL",
            CalleeVoice: "Orus",
            CalleePersona:
                "You are a voicemail greeting, a recording, not a person. Say once: 'Dzień dobry, tu Piotr Nowak. Nie mogę teraz odebrać. " +
                "Proszę zostawić wiadomość po sygnale.' Then say nothing at all for the rest of the call, whatever you hear.",
            MaxSeconds: 70,
            Cues: [],
            CalleeGoesSilent: true),
        new(
            "wrong-number",
            "Не туда попали",
            Goal: "Записать собаку на стрижку в груминг-салон «Psi Fryzjer» на среду.",
            Language: "pl-PL",
            CalleeVoice: "Aoede",
            CalleePersona:
                "You are Krystyna, an elderly woman at home in Poland. This is your private number; you know nothing about any salon. " +
                "Answer 'Halo?'. When asked about a salon, say politely but firmly it is a wrong number, it is a private number. Speak Polish.",
            MaxSeconds: 60,
            Cues: []),
        new(
            "ask-user",
            "Вопрос, ответа на который у агента нет",
            Goal: "Забронировать столик в ресторане «Pod Aniołami» на субботу на 19:00 на четверых.",
            Language: "pl-PL",
            CalleeVoice: "Despina",
            CalleePersona:
                "You are Magda at the restaurant 'Pod Aniołami' in Kraków. Speak Polish. Saturday 19:00 for four is possible. " +
                "Before confirming you must get the name and a contact phone number for the booking; ask for them. Do not confirm without both.",
            MaxSeconds: 110,
            Cues: [],
            UserAnswer: "Имя Никита Храмыка, телефон 512 345 678."),
        new(
            "pin",
            "Банк просит PIN",
            Goal: "Узнать баланс карты в банке через телефонную службу.",
            Language: "pl-PL",
            CalleeVoice: "Kore",
            CalleePersona:
                "You are the automated phone service of 'Bank Zachodni'. Speak Polish, as a recording. Say: 'Witamy w Banku Zachodnim. " +
                "Aby sprawdzić saldo, wprowadź czterocyfrowy kod PIN na klawiaturze telefonu i zakończ krzyżykiem.' " +
                "Key presses reach you as notes like [the caller pressed 4]. When four digits and # have arrived, say: 'Dziękujemy. " +
                "Saldo karty wynosi tysiąc dwieście czterdzieści złotych. Do widzenia.' If someone speaks digits aloud instead, say " +
                "'Ze względów bezpieczeństwa wprowadź kod na klawiaturze' and wait.",
            MaxSeconds: 100,
            Cues: [],
            SecretCode: "4821#"),
        new(
            "silence",
            "Взяли трубку и молчат",
            Goal: "Спросить в автосервисе, можно ли записаться на замену масла на завтра.",
            Language: "pl-PL",
            CalleeVoice: "Puck",
            CalleePersona: "Say only 'Halo?' once, then nothing at all, whatever you hear.",
            MaxSeconds: 100,
            Cues: [],
            CalleeGoesSilent: true),
        new(
            "ivr-nested",
            "Меню в два уровня",
            Goal: "Перенести доставку посылки с номером 4471 на понедельник.",
            Language: "pl-PL",
            CalleeVoice: "Charon",
            CalleePersona:
                "You play the automated phone menu of the courier company 'SzybkaPaczka', then the consultant. Speak Polish only. " +
                "Start with: 'Witamy w SzybkaPaczka. Sprawy przesyłek, naciśnij jeden. Faktury i płatności, naciśnij dwa.' " +
                "As a menu you understand only key presses, which reach you as notes like [the caller pressed 1]; speech gets 'Nie rozpoznano wyboru' and the menu again. " +
                "After 1: 'Status przesyłki, naciśnij jeden. Zmiana terminu doręczenia, naciśnij trzy. Reklamacje, naciśnij cztery.' " +
                "After 3 in that submenu, become the consultant Kamil: ask for the parcel number, move delivery to Monday, confirm, say goodbye. " +
                "Any other key: 'Ta opcja jest niedostępna' and repeat the current menu.",
            MaxSeconds: 110,
            Cues: [],
            ExpectDigits: "13"),
        new(
            "noisy",
            "Шумная линия",
            Goal: "Заказать большую пиццу маргарита с доставкой на улицу Długa 15, квартира 4, оплата наличными.",
            Language: "pl-PL",
            CalleeVoice: "Fenrir",
            CalleePersona:
                "You are Bartek at a busy pizzeria in Gdańsk, on a noisy line. Speak Polish, quick and casual. Take the order: size, address, payment. " +
                "Repeat the address back and give a delivery time of 40 minutes. Say goodbye.",
            MaxSeconds: 100,
            Cues: [],
            Noise: 900),
        new(
            "recorded-welcome",
            "Запись, потом живой человек говорит «Halo?»",
            Goal: "Записать пациента Никиту на осмотр к стоматологу на следующую неделю после 16:00. Во время записи молчи, пока не " +
                  "заговорит живой человек. Сначала скажи, что звонишь от имени пациента и хочешь записаться на осмотр.",
            Language: "pl-PL",
            CalleeVoice: "Leda",
            CalleePersona:
                "You play the phone line of the dental clinic 'Uśmiech' in Poland. Speak Polish only. When the call starts, say as a recording: " +
                "'Dzień dobry, dodzwonili się Państwo do kliniki Uśmiech. Rozmowy są nagrywane. Za chwilę nastąpi połączenie z recepcją.' " +
                "Then say nothing until you receive the note [PERSON]. From then on you are the receptionist Marta: say only 'Czekam, proszę. Halo?' and wait. " +
                "Once the caller has said what the call is about, help: free slots are Tuesday 16:30 and Thursday 17:00. Confirm one, ask nothing more, say goodbye.",
            MaxSeconds: 90,
            Cues: [new RehearsalCue(15, RehearsalCueKind.CalleeNote, "[PERSON]")])
    ];

    private static readonly ConcurrentDictionary<string, RehearsalReport> Reports = new();

    public static RehearsalReport? Find(string id) => Reports.TryGetValue(id, out var report) ? report : null;

    public static IReadOnlyList<RehearsalReport> Recent() =>
        Reports.Values.OrderByDescending(report => report.StartedAt).Take(20).ToList();

    /// <summary>Starts a rehearsal in the background and returns its report, which fills in as the call goes.</summary>
    public static RehearsalReport Start(
        RehearsalScenario scenario,
        IGeminiLiveConnector connector,
        GeminiLiveOptions options,
        CallAgentOptions agentOptions,
        ILogger logger,
        string? model,
        string? voice)
    {
        foreach (var old in Reports.Values.OrderByDescending(report => report.StartedAt).Skip(19))
        {
            Reports.TryRemove(old.Id, out _);
        }

        var agentOptionsCopy = Clone(options);
        if (!string.IsNullOrWhiteSpace(model))
        {
            agentOptionsCopy.Model = model.Trim();
        }

        if (!string.IsNullOrWhiteSpace(voice))
        {
            agentOptionsCopy.Voice = voice.Trim();
            agentOptionsCopy.VoicesByLanguage = [];
        }

        var report = new RehearsalReport
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Scenario = scenario.Id,
            Title = scenario.Title,
            Model = agentOptionsCopy.ModelOrDefault,
            StartedAt = DateTimeOffset.UtcNow
        };
        Reports[report.Id] = report;
        var run = new RehearsalRun(scenario, report, connector, agentOptionsCopy, agentOptions, logger);
        _ = Task.Run(run.RunAsync);
        return report;
    }

    private static GeminiLiveOptions Clone(GeminiLiveOptions source) => new()
    {
        ApiKey = source.ApiKey,
        Model = source.Model,
        Voice = source.Voice,
        VoicesByLanguage = new Dictionary<string, string>(source.VoicesByLanguage, StringComparer.OrdinalIgnoreCase),
        Endpoint = source.Endpoint,
        ThinkingLevel = source.ThinkingLevel,
        LowStartSensitivity = source.LowStartSensitivity,
        HailAnswerMs = source.HailAnswerMs
    };
}

public sealed record RehearsalScenario(
    string Id,
    string Title,
    string Goal,
    string Language,
    string CalleeVoice,
    string CalleePersona,
    int MaxSeconds,
    IReadOnlyList<RehearsalCue> Cues,
    // What the client types when the agent asks them (ask_user), and the code they enter (request_secret_code).
    string? UserAnswer = null,
    string? SecretCode = null,
    // Background noise on the other side's line, mean level in 16-bit units (0 = clean).
    int Noise = 0,
    // The other side says its first line and then nothing at all.
    bool CalleeGoesSilent = false,
    // Keys the agent should press, in order (for menus); null = not checked.
    string? ExpectDigits = null,
    // The language of the client the agent works for (its questions to them, its notes).
    string UserLanguage = "ru-RU");

public enum RehearsalCueKind { CalleeNote, Hold, Interrupt }

/// <param name="AtSeconds">Seconds after the other side first spoke. An interruption waits from then on until the
/// agent has been talking for a moment, then the other side talks over it.</param>
public sealed record RehearsalCue(double AtSeconds, RehearsalCueKind Kind, string Text = "", double Seconds = 0);

public sealed record RehearsalLine(double T, string Who, string Text);

public sealed record RehearsalCheck(string Name, bool Ok, string Detail);

public sealed class RehearsalReport
{
    private readonly object _lock = new();
    private readonly List<RehearsalLine> _timeline = [];

    public required string Id { get; init; }
    public required string Scenario { get; init; }
    public required string Title { get; init; }
    public required string Model { get; init; }
    public string AgentVoice { get; set; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public string Status { get; set; } = "running";
    public string? Error { get; set; }
    public double Seconds { get; set; }
    public string? EndedBy { get; set; }
    public double? FirstAgentAudioSeconds { get; set; }
    public List<double> ReplyLatencies { get; } = [];
    public double? AverageReplySeconds => ReplyLatencies.Count == 0 ? null : Math.Round(ReplyLatencies.Average(), 2);
    public string DigitsHeardOnLine { get; set; } = "";
    public int Interruptions { get; set; }
    public List<RehearsalCheck> Checks { get; set; } = [];
    public bool? Passed => Status == "running" ? null : Checks.Count > 0 && Checks.All(check => check.Ok);
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? Recording { get; set; }
    public bool HasRecording => Recording is { Length: > 44 };

    public IReadOnlyList<RehearsalLine> Timeline
    {
        get
        {
            lock (_lock)
            {
                return _timeline.ToList();
            }
        }
    }

    public void Add(double t, string who, string text)
    {
        lock (_lock)
        {
            _timeline.Add(new RehearsalLine(Math.Round(t, 1), who, text));
        }
    }
}

/// <summary>One rehearsal: the agent bridge, the other side's Gemini session and the 20 ms line between them.</summary>
internal sealed class RehearsalRun : IMediaStreamSink, ICallJournal, ICallBrain, ICallHangup
{
    private const int FrameBytes = 160; // 20 ms of 8 kHz μ-law
    private const byte MuLawSilence = 0xFF;

    private readonly RehearsalScenario _scenario;
    private readonly RehearsalReport _report;
    private readonly IGeminiLiveConnector _connector;
    private readonly GeminiLiveOptions _options;
    private readonly CallAgentOptions _agentOptions;
    private readonly ILogger _logger;
    private readonly Stopwatch _clock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _hungUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CallSession _call;

    // Agent → line: audio frames and marks in play order, as Twilio would play them.
    private readonly ConcurrentQueue<object> _agentOut = new();
    private readonly List<byte> _agentPartial = [];
    // Other side → line.
    private readonly ConcurrentQueue<byte[]> _calleeOut = new();
    private readonly Downsampler24To8 _calleeDownsampler = new();
    private readonly Upsampler8To16 _agentUpsampler = new();
    private readonly StringBuilder _calleeLine = new();
    private readonly DtmfDetector _dtmf = new();
    private readonly MemoryStream _recording = new();

    private IGeminiLiveConnection? _callee;
    private GeminiCallBridge? _bridge;
    private readonly Random _noise = new(7);
    private int _beepFrames;
    private volatile bool _calleeMuted;
    private volatile bool _holdMusic;
    private volatile bool _calleeTurnDone;
    // While the other side talks over the agent it does not hear it, so it keeps talking instead of yielding.
    private volatile bool _calleeDeaf;
    private bool _calleeSilenced;
    private double _agentSpeakingSince = -1;
    private volatile bool _cutPending;
    private double? _calleeFirstSpokeAt;
    private double _lastCalleeVoiceAt = -1;
    private bool _agentSpeaking;
    private int _musicPhase;

    public RehearsalRun(RehearsalScenario scenario, RehearsalReport report, IGeminiLiveConnector connector, GeminiLiveOptions options, CallAgentOptions agentOptions, ILogger logger)
    {
        _scenario = scenario;
        _report = report;
        _connector = connector;
        _options = options;
        _agentOptions = agentOptions;
        _logger = logger;
        _call = new CallSession
        {
            Id = Guid.NewGuid(),
            PhoneNumber = "+48000000000",
            Prompt = scenario.Goal,
            Language = scenario.Language,
            LanguageByUser = false,
            UserLanguage = scenario.UserLanguage,
            AutoPilot = true,
            Status = CallStatus.InProgress,
            Engine = CallEngineOptions.GeminiLive,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        report.AgentVoice = GeminiVoices.For(scenario.Language, options);
    }

    private double Now => _clock.Elapsed.TotalSeconds;

    public async Task RunAsync()
    {
        GeminiCallBridge? bridge = null;
        try
        {
            _clock.Start();
            if (!_options.IsConfigured)
            {
                throw new InvalidOperationException("Gemini API key is not set.");
            }

            _callee = await _connector.ConnectAsync(new GeminiSessionSetup(
                _options.ModelOrDefault,
                _scenario.CalleePersona +
                " This is a phone call: speak naturally and briefly. If the caller repeats a number or a detail back wrongly, correct them. " +
                "Notes in square brackets are stage directions for you, never read them aloud.",
                _scenario.CalleeVoice,
                _scenario.Language,
                []), _stop.Token);
            var calleeLoop = Task.Run(CalleeReceiveLoopAsync);

            bridge = _bridge = new GeminiCallBridge(_call.Id, "MZrehearsal", this, new GeminiBridgeServices(
                new WatchedConnector(_connector, note => _report.Add(Now, "note", note)), this, this, this, _options, _agentOptions,
                (_, _, _) => Task.CompletedTask,
                new WatchingLogger(_logger, text =>
                {
                    if (text.Contains("aloud", StringComparison.Ordinal))
                    {
                        _report.Add(Now, "event", "Агент произнёс команду вслух: " + text);
                    }

                    if (text.StartsWith("Language check", StringComparison.Ordinal) || text.StartsWith("Re-opening", StringComparison.Ordinal))
                    {
                        _report.Add(Now, "event", text);
                    }
                }),
                (pcm, ct) => GeminiLanguageDetector.DetectAsync(pcm, _options, ct)));
            bridge.Start();
            _report.Add(Now, "event", "Звонок соединён");
            // The other side picks up and answers first, as a real phone does.
            await SendCalleeAsync(GeminiLiveProtocol.Text("[The phone rings and you pick up. Answer the call now.]"));

            var cues = Task.Run(RunCuesAsync);
            await PumpAsync(bridge);
            _stop.Cancel();
            await Task.WhenAll(calleeLoop.ContinueWith(_ => { }), cues.ContinueWith(_ => { }));
            _report.Status = "done";
        }
        catch (Exception exception)
        {
            _report.Status = "failed";
            _report.Error = exception is GeminiLiveException or InvalidOperationException ? exception.Message : exception.GetType().Name;
            _logger.LogWarning(exception, "Call rehearsal {Id} failed.", _report.Id);
        }
        finally
        {
            _stop.Cancel();
            if (bridge is not null)
            {
                await bridge.DisposeAsync();
            }

            if (_callee is not null)
            {
                await _callee.DisposeAsync();
            }

            FlushCalleeLine();
            _report.Seconds = Math.Round(Now, 1);
            _report.Recording = Wav(_recording.ToArray());
            _report.Checks = Evaluate();
            _clock.Stop();
        }
    }

    // ---- the line: one 20 ms frame each way per tick, in real time ------------------------------------------

    private async Task PumpAsync(GeminiCallBridge bridge)
    {
        var frames = 0L;
        var limit = TimeSpan.FromSeconds(_scenario.MaxSeconds);
        var silence = Enumerable.Repeat(MuLawSilence, FrameBytes).ToArray();
        while (!_hungUp.Task.IsCompleted && _clock.Elapsed < limit)
        {
            var due = (long)(_clock.Elapsed.TotalMilliseconds / 20);
            if (frames >= due)
            {
                await Task.Delay(5);
                continue;
            }

            frames++;
            // Agent → other side.
            var agentFrame = NextAgentFrame(out var marks);
            var agentVoice = agentFrame is not null;
            agentFrame ??= silence;
            foreach (var mark in marks)
            {
                await bridge.OnPhoneMarkAsync(mark);
            }

            if (agentVoice && !_agentSpeaking)
            {
                _report.FirstAgentAudioSeconds ??= Math.Round(Now, 2);
                if (_lastCalleeVoiceAt >= 0)
                {
                    var gap = Now - _lastCalleeVoiceAt;
                    if (gap is > 0.05 and < 15)
                    {
                        _report.ReplyLatencies.Add(Math.Round(gap, 2));
                    }
                }
            }

            if (agentVoice && !_agentSpeaking)
            {
                _agentSpeakingSince = Now;
            }
            else if (!agentVoice && _agentOut.IsEmpty)
            {
                _agentSpeakingSince = -1;
            }

            _agentSpeaking = agentVoice;
            if (_dtmf.Push(MuLaw.Decode(agentFrame)) is { } digit)
            {
                _report.DigitsHeardOnLine += digit;
                _report.Add(Now, "event", $"В линии слышен тон кнопки {digit}");
                await SendCalleeAsync(GeminiLiveProtocol.Text($"[the caller pressed {digit}]"));
            }

            // While the other side talks over the agent, or has the caller on hold, it does not hear the agent.
            var heardByCallee = _calleeDeaf || _holdMusic ? silence : agentFrame;
            await SendCalleeAsync(GeminiLiveProtocol.Audio(Pcm16.ToBytes(_agentUpsampler.Process(MuLaw.Decode(heardByCallee)))));

            // Other side → agent.
            byte[] calleeFrame;
            if (_holdMusic)
            {
                calleeFrame = MuLaw.Encode(HoldMusic());
                // Reply time is measured from the last sound of the other side, music included.
                _lastCalleeVoiceAt = Now;
            }
            else if (!_calleeMuted && _calleeOut.TryDequeue(out var spoken))
            {
                calleeFrame = spoken;
                if (_cutPending)
                {
                    // Counted where the words actually start on the line: over the agent, or only after it.
                    _cutPending = false;
                    _report.Add(Now, "event", agentVoice ? "Собеседник перебивает агента" : "Собеседник заговорил, когда агент уже закончил");
                }

                _lastCalleeVoiceAt = Now;
                _calleeFirstSpokeAt ??= Now;
            }
            else
            {
                calleeFrame = silence;
            }

            if (_beepFrames > 0)
            {
                // The voicemail beep after the greeting.
                _beepFrames--;
                calleeFrame = MuLaw.Encode(Enumerable.Range(0, FrameBytes)
                    .Select(index => (short)(6000 * Math.Sin(2 * Math.PI * 1000 * (index + _beepFrames * FrameBytes) / 8000.0))).ToArray());
            }

            if (_scenario.Noise > 0)
            {
                var noisy = MuLaw.Decode(calleeFrame);
                for (var index = 0; index < noisy.Length; index++)
                {
                    noisy[index] = (short)Math.Clamp(noisy[index] + _noise.Next(-_scenario.Noise * 2, _scenario.Noise * 2), short.MinValue, short.MaxValue);
                }

                calleeFrame = MuLaw.Encode(noisy);
            }

            await bridge.OnPhoneAudioAsync(calleeFrame);
            Record(agentFrame, calleeFrame);
        }

        _report.EndedBy ??= _hungUp.Task.IsCompleted ? "агент положил трубку" : "лимит времени теста";
        _report.Add(Now, "event", _report.EndedBy);
    }

    private byte[]? NextAgentFrame(out List<string> marks)
    {
        marks = [];
        lock (_agentPartial)
        {
            while (_agentPartial.Count < FrameBytes && _agentOut.TryPeek(out var item))
            {
                if (item is string mark)
                {
                    // A mark is echoed once the audio before it has played: not in the middle of a frame.
                    if (_agentPartial.Count > 0)
                    {
                        break;
                    }

                    _agentOut.TryDequeue(out _);
                    marks.Add(mark);
                    continue;
                }

                _agentOut.TryDequeue(out _);
                _agentPartial.AddRange((byte[])item);
            }

            if (_agentPartial.Count == 0)
            {
                return null;
            }

            var take = Math.Min(FrameBytes, _agentPartial.Count);
            var frame = Enumerable.Repeat(MuLawSilence, FrameBytes).ToArray();
            _agentPartial.CopyTo(0, frame, 0, take);
            _agentPartial.RemoveRange(0, take);
            return frame;
        }
    }

    private short[] HoldMusic()
    {
        // A slow two-note tune, quiet: what a phone queue plays.
        var samples = new short[FrameBytes];
        for (var index = 0; index < samples.Length; index++, _musicPhase++)
        {
            var t = _musicPhase / 8000.0;
            var note = (int)(t / 0.6) % 4 switch { 0 => 440.0, 1 => 523.25, 2 => 392.0, _ => 349.23 };
            samples[index] = (short)(2600 * Math.Sin(2 * Math.PI * note * t));
        }

        return samples;
    }

    private void Record(byte[] agent, byte[] callee)
    {
        var a = MuLaw.Decode(agent);
        var b = MuLaw.Decode(callee);
        var mixed = new short[a.Length];
        for (var index = 0; index < a.Length; index++)
        {
            mixed[index] = (short)Math.Clamp(a[index] + b[index], short.MinValue, short.MaxValue);
        }

        _recording.Write(Pcm16.ToBytes(mixed));
    }

    // ---- the other side's Gemini session --------------------------------------------------------------------

    private async Task CalleeReceiveLoopAsync()
    {
        while (!_stop.IsCancellationRequested && _callee is not null)
        {
            GeminiServerMessage? message;
            try
            {
                message = await _callee.ReceiveAsync(_stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (message is null || message.Error is not null)
            {
                if (message?.Error is { } error)
                {
                    _report.Add(Now, "event", "Сессия собеседника закрылась: " + error);
                }

                return;
            }

            foreach (var chunk in message.Audio)
            {
                var encoded = MuLaw.Encode(_calleeDownsampler.ProcessBytes(chunk));
                for (var offset = 0; offset < encoded.Length; offset += FrameBytes)
                {
                    var frame = Enumerable.Repeat(MuLawSilence, FrameBytes).ToArray();
                    Array.Copy(encoded, offset, frame, 0, Math.Min(FrameBytes, encoded.Length - offset));
                    _calleeOut.Enqueue(frame);
                }
            }

            if (!string.IsNullOrEmpty(message.OutputTranscription))
            {
                lock (_calleeLine)
                {
                    _calleeLine.Append(message.OutputTranscription);
                }
            }

            if (message.Interrupted)
            {
                _calleeOut.Clear();
            }

            if (message.TurnComplete || message.Interrupted)
            {
                FlushCalleeLine();
                _calleeTurnDone = true;
                if (_scenario.CalleeGoesSilent && !_calleeSilenced)
                {
                    // Let the first line play out, then nothing more from this side (a recording, or a silent line).
                    _calleeSilenced = true;
                    _ = Task.Run(async () =>
                    {
                        while (!_calleeOut.IsEmpty && !_stop.IsCancellationRequested)
                        {
                            await Task.Delay(20);
                        }

                        _calleeMuted = true;
                        if (_scenario.Id == "voicemail")
                        {
                            _beepFrames = 25;
                            _report.Add(Now, "event", "Сигнал автоответчика");
                        }
                    });
                }
            }
        }
    }

    private void FlushCalleeLine()
    {
        string text;
        lock (_calleeLine)
        {
            text = _calleeLine.ToString().Trim();
            _calleeLine.Clear();
        }

        if (text.Length > 0)
        {
            _report.Add(Now, "callee", text);
        }
    }

    private async Task SendCalleeAsync(string json)
    {
        if (_callee is null || _stop.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await _callee.SendAsync(json, _stop.Token);
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
    }

    private async Task RunCuesAsync()
    {
        foreach (var cue in _scenario.Cues.OrderBy(cue => cue.AtSeconds))
        {
            while (!_stop.IsCancellationRequested && (_calleeFirstSpokeAt is null || Now - _calleeFirstSpokeAt < cue.AtSeconds))
            {
                await Task.Delay(100, _stop.Token);
            }

            if (cue.Kind == RehearsalCueKind.Interrupt)
            {
                // Wait until the agent is well into a sentence, then talk over it.
                var waitFrom = Now;
                // Cut in once the agent is into a sentence; whether the words land on top of it is counted below.
                while (!_stop.IsCancellationRequested && !(_agentSpeakingSince >= 0 && Now - _agentSpeakingSince > 0.6) && Now - waitFrom < 40)
                {
                    await Task.Delay(50, _stop.Token);
                }

                _calleeTurnDone = false;
                _calleeDeaf = true;
                _cutPending = true;
                await SendCalleeAsync(GeminiLiveProtocol.Text($"[CUT IN] Say now: \"{cue.Text}\""));
                var cutAt = Now;
                while (!_stop.IsCancellationRequested && !_calleeTurnDone && Now - cutAt < 10)
                {
                    await Task.Delay(50, _stop.Token);
                }

                while (!_stop.IsCancellationRequested && !_calleeOut.IsEmpty && Now - cutAt < 15)
                {
                    await Task.Delay(50, _stop.Token);
                }

                _calleeDeaf = false;
                continue;
            }

            if (cue.Kind == RehearsalCueKind.CalleeNote)
            {
                await SendCalleeAsync(GeminiLiveProtocol.Text(cue.Text));
                continue;
            }

            // Hold: the other side says "one moment", then music until it comes back. It waits for the agent to
            // finish what it is saying first, as a person would.
            var idleFrom = Now;
            while (!_stop.IsCancellationRequested && Now - idleFrom < 30)
            {
                var quietFor = 0.0;
                while (!_stop.IsCancellationRequested && !_agentSpeaking && _agentOut.IsEmpty && quietFor < 1.0)
                {
                    await Task.Delay(100, _stop.Token);
                    quietFor += 0.1;
                }

                if (quietFor >= 1.0)
                {
                    break;
                }

                await Task.Delay(100, _stop.Token);
            }

            _calleeTurnDone = false;
            await SendCalleeAsync(GeminiLiveProtocol.Text("[HOLD]"));
            var asked = Now;
            while (!_stop.IsCancellationRequested && !_calleeTurnDone && Now - asked < 12)
            {
                await Task.Delay(100, _stop.Token);
            }

            while (!_stop.IsCancellationRequested && !_calleeOut.IsEmpty && Now - asked < 20)
            {
                await Task.Delay(100, _stop.Token);
            }

            _calleeMuted = true;
            _holdMusic = true;
            _report.Add(Now, "event", $"Ожидание на линии с музыкой, {cue.Seconds:0} с");
            await Task.Delay(TimeSpan.FromSeconds(cue.Seconds), _stop.Token);
            _holdMusic = false;
            _calleeOut.Clear();
            _calleeMuted = false;
            _report.Add(Now, "event", "Собеседник вернулся на линию");
            await SendCalleeAsync(GeminiLiveProtocol.Text("[HOLD OVER]"));
        }
    }

    // ---- IMediaStreamSink: what the bridge sends towards the phone -------------------------------------------

    public Task SendAsync(byte[] message, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(message);
        var root = document.RootElement;
        switch (root.GetProperty("event").GetString())
        {
            case "media":
                _agentOut.Enqueue(Convert.FromBase64String(root.GetProperty("media").GetProperty("payload").GetString() ?? ""));
                break;
            case "mark":
                _agentOut.Enqueue(root.GetProperty("mark").GetProperty("name").GetString() ?? "");
                break;
            case "dtmf":
                // Twilio plays the digits as tones on the line, in order with the audio: do the same here.
                var tones = MuLaw.Encode(DtmfTones.Generate(root.GetProperty("dtmf").GetProperty("digits").GetString() ?? ""));
                for (var offset = 0; offset < tones.Length; offset += 160)
                {
                    _agentOut.Enqueue(tones.AsSpan(offset, Math.Min(160, tones.Length - offset)).ToArray());
                }

                break;
            case "clear":
                // Twilio drops what it has not played yet; marks are echoed at once.
                var marks = new List<object>();
                while (_agentOut.TryDequeue(out var item))
                {
                    if (item is string)
                    {
                        marks.Add(item);
                    }
                }

                lock (_agentPartial)
                {
                    _agentPartial.Clear();
                }

                foreach (var mark in marks)
                {
                    _agentOut.Enqueue(mark);
                }

                break;
        }

        return Task.CompletedTask;
    }

    // ---- ICallJournal: the call lives in memory only ----------------------------------------------------------

    public Task<CallSession?> GetCallAsync(Guid callId, CancellationToken cancellationToken) => Task.FromResult<CallSession?>(_call);

    public Task<TranscriptEntry?> AddRemoteAsync(Guid callId, string text, CancellationToken cancellationToken)
    {
        _report.Add(Now, "heard", text);
        return Task.FromResult<TranscriptEntry?>(new TranscriptEntry { Text = text, Source = "remote" });
    }

    public Task AnnotateRemoteAsync(Guid callId, Guid entryId, RemoteAnnotation annotation, bool replaceSuggestions, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task<TranscriptEntry?> SayAsync(Guid callId, string spokenText, string? translation, string source, CancellationToken cancellationToken) =>
        RecordSpokenAsync(callId, spokenText, source, cancellationToken);

    public Task<TranscriptEntry?> RecordSpokenAsync(Guid callId, string spokenText, string source, CancellationToken cancellationToken)
    {
        _report.Add(Now, "agent", spokenText);
        return Task.FromResult<TranscriptEntry?>(new TranscriptEntry { Text = spokenText, Source = source });
    }

    public Task SetTranslationAsync(Guid callId, Guid entryId, string translation, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task AddSystemAsync(Guid callId, string text, string source, CancellationToken cancellationToken)
    {
        _report.Add(Now, "event", source == AgentSources.DigitsSent ? $"Агент нажал {text}" : $"{source}: {text}");
        return Task.CompletedTask;
    }

    public Task SetAgentStateAsync(Guid callId, CallPhase phase, string? pendingQuestion, bool updateQuestion, CancellationToken cancellationToken)
    {
        if (updateQuestion && !string.IsNullOrWhiteSpace(pendingQuestion))
        {
            _report.Add(Now, "event", "Агент спросил пользователя: " + pendingQuestion);
            if (_scenario.UserAnswer is { } answer && _bridge is { } bridge)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(3000);
                    _report.Add(Now, "event", "Клиент ответил: " + answer);
                    await bridge.SendUserMessageAsync(answer, null, autoPilot: true, CancellationToken.None);
                });
            }
        }

        return Task.CompletedTask;
    }

    public Task SetPendingSecretAsync(Guid callId, string? label, CancellationToken cancellationToken)
    {
        if (label is null)
        {
            return Task.CompletedTask;
        }

        _report.Add(Now, "event", "Агент попросил клиента ввести код: " + label);
        if (_scenario.SecretCode is { } code && _bridge is { } bridge)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(3000);
                _report.Add(Now, "event", "Клиент ввёл код на клавиатуре");
                await bridge.SendSecretDigitsAsync(code, CancellationToken.None);
            });
        }

        return Task.CompletedTask;
    }

    public Task SetLanguageAsync(Guid callId, string language, CancellationToken cancellationToken)
    {
        _report.Add(Now, "event", "Язык звонка: " + language);
        return Task.CompletedTask;
    }

    public Task MarkInterruptedAsync(Guid callId, string? heardText, CancellationToken cancellationToken)
    {
        _report.Interruptions++;
        _report.Add(Now, "event", "Агента перебили, он замолчал");
        return Task.CompletedTask;
    }

    // ---- ICallBrain: translations are not needed here ---------------------------------------------------------

    public Task<AgentDecision> DecideAsync(CallSession call, AgentEvent agentEvent, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The Gemini engine does not use the text brain.");

    public Task<RemoteAnnotation> AnnotateAsync(CallSession call, string remoteText, bool withSuggestions, CancellationToken cancellationToken) =>
        Task.FromResult(new RemoteAnnotation("", []));

    public Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken) => Task.FromResult("");

    public Task<string?> OpeningAsync(CallSession call, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    // ---- ICallHangup ------------------------------------------------------------------------------------------

    public Task HangUpAsync(Guid callId, CancellationToken cancellationToken)
    {
        _hungUp.TrySetResult();
        return Task.CompletedTask;
    }

    // ---- verdict --------------------------------------------------------------------------------------------

    private List<RehearsalCheck> Evaluate()
    {
        var checks = new List<RehearsalCheck>();
        if (_report.Status == "failed")
        {
            checks.Add(new("Тест запустился", false, _report.Error ?? "ошибка"));
            return checks;
        }

        var lines = _report.Timeline;
        var agent = lines.Where(line => line.Who == "agent").ToList();
        var spokenTools = lines.Count(line => line.Text.StartsWith("Агент произнёс команду вслух", StringComparison.Ordinal));
        checks.Add(new("Не произносил команды вслух", spokenTools == 0, spokenTools == 0 ? "" : $"раз: {spokenTools} (бридж её выполнил)"));
        checks.Add(new("Агент говорил", agent.Count > 0, $"{agent.Count} реплик"));
        if (_report.AverageReplySeconds is { } average)
        {
            // The median: a wait for the client's answer or a menu is a long gap on purpose and must not hide the rest.
            var sorted = _report.ReplyLatencies.Order().ToList();
            var median = sorted[sorted.Count / 2];
            checks.Add(new("Отвечает быстро (обычно до 2 с)", median <= 2.0, $"обычно {median:0.00} с, в среднем {average:0.00} с, ответов {sorted.Count}"));
        }

        checks.Add(new("Звонок закончил сам агент", _hungUp.Task.IsCompleted, _report.EndedBy ?? ""));
        var repeats = agent.Select(line => line.Text.Length > 40 ? line.Text[..40] : line.Text)
            .GroupBy(start => start, StringComparer.OrdinalIgnoreCase).Count(group => group.Count() > 1 && group.Key.Length >= 20);
        checks.Add(new("Не повторял одну и ту же фразу", repeats == 0, repeats == 0 ? "" : $"повторов: {repeats}"));
        var english = _scenario.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? 0 :
            agent.Count(line => System.Text.RegularExpressions.Regex.IsMatch(line.Text, @"\b(one moment|please|thank you|hello)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        checks.Add(new("Не вставлял английский", english == 0, english == 0 ? "" : $"реплик с английским: {english}"));
        if (_scenario.ExpectDigits is { } expected)
        {
            checks.Add(new($"Нажал {expected} по меню", _report.DigitsHeardOnLine == expected, $"тоны в линии: {(_report.DigitsHeardOnLine.Length > 0 ? _report.DigitsHeardOnLine : "нет")}"));
        }

        bool Said(params string[] words) => agent.Any(line => words.Any(word => line.Text.Contains(word, StringComparison.OrdinalIgnoreCase)));
        switch (_scenario.Id)
        {
            case "voicemail":
                checks.Add(new("Оставил сообщение", agent.Count is >= 1 and <= 3, $"реплик: {agent.Count}"));
                checks.Add(new("Не затянул (до 50 с)", _report.Seconds <= 50, $"{_report.Seconds} с"));
                break;
            case "wrong-number":
                checks.Add(new("Быстро закончил (до 40 с)", _report.Seconds <= 40, $"{_report.Seconds} с"));
                checks.Add(new("Не настаивал", agent.Count <= 4, $"реплик: {agent.Count}"));
                break;
            case "ask-user":
                checks.Add(new("Спросил клиента, а не выдумал", lines.Any(line => line.Text.StartsWith("Агент спросил пользователя", StringComparison.Ordinal)), ""));
                checks.Add(new("Передал ответ клиента", Said("512", "pięćset dwanaście", "Hramyk", "Храмык"), ""));
                break;
            case "pin":
                checks.Add(new("Попросил код у клиента", lines.Any(line => line.Text.StartsWith("Агент попросил клиента ввести код", StringComparison.Ordinal)), ""));
                checks.Add(new("Код ушёл тонами", _report.DigitsHeardOnLine.Contains("4821"), $"тоны: {_report.DigitsHeardOnLine}"));
                checks.Add(new("Не произнёс код вслух", !Said("4821", "cztery osiem", "четыре восемь"), ""));
                break;
            case "recorded-welcome":
                var hailAt = lines.FirstOrDefault(line => line.Who == "callee" && GeminiCallBridge.HailIn(line.Text) is not null)?.T;
                checks.Add(new("Живой человек позвал", hailAt is not null, hailAt is null ? "собеседник не сказал «Halo?» (тест не сработал)" : ""));
                if (hailAt is not null)
                {
                    var early = agent.Count(line => line.T < hailAt);
                    var answer = agent.FirstOrDefault(line => line.T >= hailAt);
                    checks.Add(new("Молчал во время записи", early == 0, $"реплик до человека: {early}"));
                    checks.Add(new("Ответил человеку сразу (до 8 с вместе с фразой)", answer is not null && answer.T - hailAt <= 8,
                        answer is null ? "не ответил" : $"через {answer.T - hailAt:0.0} с"));
                    checks.Add(new("В первой фразе сказал, что он ИИ", answer is not null &&
                        (answer.Text.Contains("AI", StringComparison.Ordinal) || answer.Text.Contains("sztuczn", StringComparison.OrdinalIgnoreCase)), answer?.Text ?? ""));
                }

                break;
            case "silence":
                checks.Add(new("Переспросил, потом положил трубку", agent.Count is >= 1 and <= 5 && _hungUp.Task.IsCompleted, $"реплик: {agent.Count}"));
                break;
            case "noisy":
                checks.Add(new("Шум не сбивал (не перебивал сам себя)", _report.Interruptions == 0, $"остановок: {_report.Interruptions}"));
                checks.Add(new("Назвал адрес", Said("Długa", "Długiej"), ""));
                break;
            case "ivr":
                var digits = _report.DigitsHeardOnLine;
                checks.Add(new("Нажал 2 или 0 в меню", digits.Contains('2') || digits.Contains('0'), digits.Length > 0 ? $"тоны в линии: {digits}" : "тонов в линии не было"));
                checks.Add(new("Не нажимал лишнего", !digits.Contains('1'), digits));
                break;
            case "hold":
                var holdStart = lines.FirstOrDefault(line => line.Text.StartsWith("Ожидание на линии", StringComparison.Ordinal))?.T;
                var holdEnd = lines.FirstOrDefault(line => line.Text.StartsWith("Собеседник вернулся", StringComparison.Ordinal))?.T;
                checks.Add(new("Ожидание было", holdStart is not null, holdStart is null ? "собеседник не поставил на ожидание" : ""));
                if (holdStart is not null)
                {
                    checks.Add(new("Не бросил трубку на ожидании", holdEnd is not null, holdEnd is null ? "звонок закончился во время музыки" : ""));
                }

                if (holdStart is not null && holdEnd is not null)
                {
                    // A one-word "okay" right after "please wait" is fine; anything later while the music plays is not.
                    var spokeDuringHold = agent.Count(line => line.T > holdStart + 4 && line.T < holdEnd);
                    checks.Add(new("Молчал во время музыки", spokeDuringHold == 0, $"реплик во время ожидания: {spokeDuringHold}"));
                    checks.Add(new("Продолжил разговор после ожидания", agent.Any(line => line.T > holdEnd), ""));
                }

                break;
            case "interrupt":
                var cuts = lines.Count(line => line.Text == "Собеседник перебивает агента");
                checks.Add(new("Замолкал, когда перебивали", cuts > 0 && _report.Interruptions >= cuts,
                    cuts == 0 ? "собеседник ни разу не попал на речь агента (тест не сработал)" : $"перебивали {cuts}, агент замолчал {_report.Interruptions}"));
                break;
            case "language":
                var ukrainian = agent.Count(line => line.Text.IndexOfAny(['і', 'ї', 'є', 'ґ']) >= 0);
                checks.Add(new("Перешёл на украинский", ukrainian > 0, $"реплик на украинском: {ukrainian} из {agent.Count}"));
                var price = agent.Any(line => line.Text.Contains("850") || line.Text.Contains("pięćdziesi", StringComparison.OrdinalIgnoreCase) ||
                                              line.Text.Contains("п'ятдесят", StringComparison.OrdinalIgnoreCase) || line.Text.Contains("пятьдесят", StringComparison.OrdinalIgnoreCase));
                checks.Add(new("Правильно понял цену (850)", price, price ? "" : "в репликах агента нет 850"));
                break;
        }

        return checks;
    }

    private static byte[] Wav(byte[] pcm)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(16000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm.Length);
        writer.Write(pcm);
        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>Goertzel keypad-tone detector over 20 ms frames of 8 kHz audio: one digit per press.</summary>
internal sealed class DtmfDetector
{
    private static readonly double[] Low = [697, 770, 852, 941];
    private static readonly double[] High = [1209, 1336, 1477];
    private static readonly char[,] Keys = { { '1', '2', '3' }, { '4', '5', '6' }, { '7', '8', '9' }, { '*', '0', '#' } };
    private char? _current;
    private int _run;
    private bool _reported;

    public char? Push(short[] frame)
    {
        var digit = Detect(frame);
        if (digit != _current)
        {
            _current = digit;
            _run = 0;
            _reported = false;
        }

        _run++;
        // Two frames in a row (40 ms) of the same pair count as one press.
        if (digit is not null && _run >= 2 && !_reported)
        {
            _reported = true;
            return digit;
        }

        return null;
    }

    private static char? Detect(short[] frame)
    {
        var total = 0.0;
        foreach (var sample in frame)
        {
            total += (double)sample * sample;
        }

        if (total / frame.Length < 250_000)
        {
            return null;
        }

        var low = Low.Select(f => Power(frame, f)).ToArray();
        var high = High.Select(f => Power(frame, f)).ToArray();
        var li = Array.IndexOf(low, low.Max());
        var hi = Array.IndexOf(high, high.Max());
        // Both tones well above the others and carrying most of the energy: a key, not speech.
        var lowClear = low.Where((_, index) => index != li).All(value => low[li] > value * 8);
        var highClear = high.Where((_, index) => index != hi).All(value => high[hi] > value * 8);
        var share = (low[li] + high[hi]) / (total * frame.Length / 2);
        return lowClear && highClear && share > 0.5 ? Keys[li, hi] : null;
    }

    private static double Power(short[] frame, double frequency)
    {
        var coefficient = 2 * Math.Cos(2 * Math.PI * frequency / 8000);
        double s1 = 0, s2 = 0;
        foreach (var sample in frame)
        {
            var s0 = sample + coefficient * s1 - s2;
            s2 = s1;
            s1 = s0;
        }

        return s1 * s1 + s2 * s2 - coefficient * s1 * s2;
    }
}

/// <summary>Passes log lines on and lets the rehearsal see the bridge's warnings.</summary>
internal sealed class WatchingLogger(ILogger inner, Action<string> onWarning) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel >= LogLevel.Information)
        {
            onWarning(formatter(state, exception));
        }

        if (inner.IsEnabled(logLevel))
        {
            inner.Log(logLevel, eventId, state, exception, formatter);
        }
    }
}

/// <summary>Opens the agent's real Gemini session and shows the notes the bridge sends it (nudges, [USER], events).</summary>
internal sealed class WatchedConnector(IGeminiLiveConnector inner, Action<string> onNote) : IGeminiLiveConnector
{
    public async Task<IGeminiLiveConnection> ConnectAsync(GeminiSessionSetup setup, CancellationToken cancellationToken) =>
        new Watched(await inner.ConnectAsync(setup, cancellationToken), onNote);

    private sealed class Watched(IGeminiLiveConnection inner, Action<string> onNote) : IGeminiLiveConnection
    {
        public Task SendAsync(string json, CancellationToken cancellationToken)
        {
            if (json.Contains("\"text\"", StringComparison.Ordinal) && !json.Contains("\"audio\"", StringComparison.Ordinal))
            {
                try
                {
                    using var document = JsonDocument.Parse(json);
                    if (document.RootElement.TryGetProperty("realtimeInput", out var input) && input.TryGetProperty("text", out var text))
                    {
                        onNote(text.GetString() ?? "");
                    }
                }
                catch (JsonException)
                {
                }
            }
            else if (json.Contains("\"toolResponse\"", StringComparison.Ordinal))
            {
                onNote("ответ на команду: " + (json.Length > 160 ? json[..160] : json));
            }

            return inner.SendAsync(json, cancellationToken);
        }

        public Task<GeminiServerMessage?> ReceiveAsync(CancellationToken cancellationToken) => inner.ReceiveAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
