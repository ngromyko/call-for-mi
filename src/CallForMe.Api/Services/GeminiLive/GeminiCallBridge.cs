using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>Where the bridge sends audio and control messages for the phone side (the carrier's media socket).</summary>
public interface IMediaStreamSink
{
    Task SendAsync(byte[] message, CancellationToken cancellationToken);
}

/// <summary>Everything outside the bridge it talks to. Separate so tests can drive a bridge with fakes.</summary>
public sealed record GeminiBridgeServices(
    IGeminiLiveConnector Connector,
    ICallJournal Journal,
    ICallBrain Brain,
    ICallHangup Hangup,
    GeminiLiveOptions Options,
    CallAgentOptions AgentOptions,
    Func<Guid, string, CancellationToken, Task> PublishRemotePartial,
    ILogger Logger,
    // Tells the language of a few seconds of the other side's voice (16 kHz PCM); null turns the check off.
    Func<byte[], CancellationToken, Task<LanguageGuess?>>? DetectLanguage = null,
    // Keeps the session's tokens with the call when it closes; null in tests and rehearsals.
    Func<Guid, GeminiTokenUsage, CancellationToken, Task>? RecordUsage = null);

/// <summary>
/// One live call on the Gemini Live engine: phone audio in both directions between the carrier's media stream and a
/// Gemini Live session, plus everything the text engine does around the voice: transcript with translations,
/// questions to the user, keypad, hang-up, silence checks and time limits.
/// Audio never waits on the database: transcript writes go through an ordered queue of their own.
/// </summary>
public sealed class GeminiCallBridge : IAsyncDisposable
{
    private const string HangupMark = "hangup";
    private const int MaxReconnects = 3;
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(250);
    /// <summary>A pause this long after the other side's last recognised word closes their line in the transcript.</summary>
    private static readonly TimeSpan RemoteLineGap = TimeSpan.FromMilliseconds(1200);
    private static readonly TimeSpan HangupFallback = TimeSpan.FromSeconds(12);
    // Audio that arrives while the Gemini session is still opening: a "Hello?" right at pickup must not be lost.
    private const int MaxEarlyAudioChunks = 150;

    private readonly Guid _callId;
    private readonly string _streamSid;
    private readonly IMediaStreamSink _phone;
    private readonly GeminiBridgeServices _services;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Channel<Func<CancellationToken, Task>> _journalQueue =
        Channel.CreateUnbounded<Func<CancellationToken, Task>>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Upsampler8To16 _upsampler = new();
    private readonly Downsampler24To8 _downsampler = new();
    private readonly ConcurrentQueue<byte[]> _earlyAudio = new();
    private readonly StringBuilder _remoteLine = new();
    private readonly StringBuilder _assistantLine = new();

    private IGeminiLiveConnection? _gemini;
    private volatile bool _ready;
    private string? _resumptionHandle;
    // The language the language check moved the call to; the session is re-opened tuned to it.
    private string? _language;
    private bool _languageSwitchPending;
    private string? _afterSetupNote;
    private string? _currentLanguage;
    // The call so far, for a session re-opened from scratch (a resumed one lost its functions).
    private readonly List<string> _history = [];
    // Cancelled to drop the current session on purpose (the language check), which wakes the receive loop.
    private CancellationTokenSource _session = new();
    // The other side's first words, collected for the language check while it is still wanted.
    private volatile bool _probing;
    private readonly MemoryStream _probe = new();
    private int _probeSound;
    private int _probeQuiet;
    private int _probeAttempts;
    private const int ProbeAttempts = 5;
    // A guess the model was not sure of, waiting for the next phrase to agree.
    private string? _unsureGuess;
    // The language may still follow the other side (not chosen by the user).
    private bool _autoLanguage;
    private int _reconnects;
    private Task _receiveLoop = Task.CompletedTask;
    private Task _tickLoop = Task.CompletedTask;
    private Task _journalLoop = Task.CompletedTask;

    private readonly DateTimeOffset _connectedAt;
    private DateTimeOffset _lastRemoteWordAt = DateTimeOffset.MinValue;
    // Last time the phone side carried real sound (speech, hold music, an announcement), in UTC ticks.
    private long _lastRemoteSoundTicks;
    private static readonly TimeSpan SilentHoldAfter = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DeadHoldLimit = TimeSpan.FromMinutes(3);
    private DateTimeOffset LastRemoteSound => new(Interlocked.Read(ref _lastRemoteSoundTicks), TimeSpan.Zero);
    private readonly ConcurrentQueue<GeminiFunctionCall> _spokenTools = new();
    private string _lastDigits = "";
    private DateTimeOffset _lastDigitsAt = DateTimeOffset.MinValue;
    // A menu acts on a key only after a pause (it waits for more digits) and is silent meanwhile. A second key in
    // that pause is read together with the first ("3", "3" is "33": "invalid selection"), so none goes out for this
    // long unless the menu has spoken again. Shorter than the first silence check, which may then press again.
    private static readonly TimeSpan MenuAnswerWait = TimeSpan.FromSeconds(8);
    // Words of the prompt that was cut off by the key reach us this long after it: they are not the menu's answer.
    private static readonly TimeSpan MenuTailGrace = TimeSpan.FromMilliseconds(1500);
    private DateTimeOffset _lastAgentAudioAt = DateTimeOffset.MinValue;
    // Gemini sends speech faster than it plays: when the line will have played everything sent so far.
    private DateTimeOffset _playbackEndsAt = DateTimeOffset.MinValue;
    // Keypad tones still queued on the line: a "clear" would wipe them (a PIN cut short), so none is sent until then.
    private DateTimeOffset _tonesUntil = DateTimeOffset.MinValue;
    private bool _secretPending;
    private DateTimeOffset _quietSince;
    private DateTimeOffset _phaseSince;
    private DateTimeOffset? _hangupDeadline;
    private bool _hangupRequested;
    private bool _hangupMarkSent;
    private string _hangupSource = AgentSources.AgentHangup;
    // The global limits until the call is read, then tightened by any the caller set for this call.
    private CallLimits _limits;
    private bool _generating;
    private bool _anyRemote;
    private bool _anyAgentAudio;
    private bool _openingNudged;
    private int _nudges;
    // What the other side has said since the assistant last began to speak, kept for the hail check: a person who
    // calls out ("Halo?", "Słucham?") and then waits must get an answer even when the model chose to keep quiet.
    private readonly StringBuilder _unanswered = new();
    private const int MaxUnanswered = 400;
    // The turn under way: whether it carried speech, was talked over, or called a function.
    private bool _turnHadAudio;
    private bool _turnCut;
    private bool _turnHadCall;
    // The model took its turn after those words and said nothing: its answer is not on the way.
    private bool _silentTurn;
    // The assistant has said a whole sentence that was not talked over: the other side knows who is calling.
    private bool _introduced;
    // Speech that never came back as words: the model did not hear it, so nothing above can notice it.
    private readonly UnheardVoice _unheard = new();
    /// <summary>When things happened on this call, without any of its words.</summary>
    public CallTrace Trace { get; }
    // When the first sentence has been played to the end; null until it was said without being cut off.
    private DateTimeOffset? _firstSentenceEndsAt;
    // The first sentence was cut off and the model has not started again.
    private bool _firstSentenceCut;
    private static readonly TimeSpan FirstSentenceLimit = TimeSpan.FromSeconds(8);
    private DateTimeOffset _turnSpeaksSince = DateTimeOffset.MinValue;
    private int _hailNudges;
    private DateTimeOffset _hailNudgedAt = DateTimeOffset.MinValue;
    private const int MaxHailNudges = 2;
    private static readonly TimeSpan HailNudgeGap = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan HailSilentTurnWait = TimeSpan.FromMilliseconds(500);
    private bool _ended;
    private bool _disposed;
    private CallPhase _phase = CallPhase.Connecting;
    private string _remoteName = "";
    private long _promptTokens;
    private long _responseTokens;
    private readonly GeminiTokenUsage _usage = new();
    // The latest usage snapshot of the turn under way: added to _usage when the turn completes.
    private GeminiTurnUsage? _turnUsage;

    public GeminiCallBridge(Guid callId, string streamSid, IMediaStreamSink phone, GeminiBridgeServices services, DateTimeOffset? now = null)
    {
        _callId = callId;
        _streamSid = streamSid;
        _phone = phone;
        _services = services;
        _connectedAt = now ?? DateTimeOffset.UtcNow;
        Trace = new CallTrace(_connectedAt);
        _quietSince = _connectedAt;
        _phaseSince = _connectedAt;
        _limits = CallLimits.Global(services.AgentOptions);
    }

    public Guid CallId => _callId;
    /// <summary>Set for a voice trial only: both sides are kept so the user can listen back.</summary>
    public TrialRecording? Recording { get; set; }
    public bool IsOpen => !_ended && !_disposed;

    /// <summary>Opens the Gemini session in the background; phone audio is held until it is ready.</summary>
    public void Start()
    {
        _journalLoop = Task.Run(RunJournalAsync);
        _receiveLoop = Task.Run(async () =>
        {
            if (await ConnectAsync())
            {
                await ReceiveLoopAsync();
            }
        });
        _tickLoop = Task.Run(TickLoopAsync);
    }

    // ---- phone side -------------------------------------------------------------------------------------------

    /// <summary>8 kHz μ-law from the phone: decoded, raised to 16 kHz and passed to Gemini.</summary>
    public Task OnPhoneAudioAsync(byte[] muLaw) => OnPhoneAudioAsync(muLaw, DateTimeOffset.UtcNow);

    /// <param name="now">The time the audio arrived; tests pass their own clock.</param>
    internal async Task OnPhoneAudioAsync(byte[] muLaw, DateTimeOffset now)
    {
        if (muLaw.Length == 0 || !IsOpen)
        {
            return;
        }

        var samples = MuLaw.Decode(muLaw);
        Recording?.AddRemote(samples);
        var sound = IsSound(samples);
        var heldBack = SayingFirstSentence(now);
        Trace.Line(now, sound, heldBack);
        if (sound)
        {
            Interlocked.Exchange(ref _lastRemoteSoundTicks, now.UtcTicks);
        }

        if (heldBack)
        {
            // "Halo?", "Dobry" over the first sentence cut it off again and again, and people hung up without having
            // heard who is calling. Until it is out the model gets silence, so it finishes; then it hears them again.
            Array.Clear(samples);
        }
        else if (sound)
        {
            _unheard.Add(samples, now);
        }

        var pcm = Pcm16.ToBytes(_upsampler.Process(samples));
        // Hold music, menus and voicemail greetings are not the person: their "words" once read as English.
        if (_probing && _phase is not (CallPhase.OnHold or CallPhase.Menu or CallPhase.Voicemail))
        {
            Probe(pcm, IsSound(samples));
        }

        var gemini = _gemini;
        if (!_ready || gemini is null)
        {
            _earlyAudio.Enqueue(pcm);
            while (_earlyAudio.Count > MaxEarlyAudioChunks && _earlyAudio.TryDequeue(out _))
            {
            }

            return;
        }

        await SendToGeminiAsync(GeminiLiveProtocol.Audio(pcm));
    }

    private bool SayingFirstSentence(DateTimeOffset now) =>
        _phase is not (CallPhase.Menu or CallPhase.Voicemail) && now - _turnSpeaksSince < FirstSentenceLimit &&
        (_firstSentenceEndsAt is { } end ? now < end : _generating || now < _playbackEndsAt);

    public async Task OnPhoneMarkAsync(string? name)
    {
        if (name != HangupMark)
        {
            return;
        }

        // The goodbye has been played to the end: now the line can be closed.
        await _gate.WaitAsync();
        try
        {
            if (_hangupRequested && !_ended)
            {
                _hangupDeadline = DateTimeOffset.UtcNow;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task OnPhoneDigitAsync(string? digit)
    {
        if (string.IsNullOrWhiteSpace(digit) || !IsOpen)
        {
            return;
        }

        QueueJournal(ct => _services.Journal.AddSystemAsync(_callId, digit, AgentSources.DigitsReceived, ct));
        await SendToGeminiAsync(GeminiLiveProtocol.Text($"[the other side pressed {digit} on their keypad]"));
    }

    // ---- user side (the page, Telegram, MCP) ------------------------------------------------------------------

    /// <summary>
    /// A reply or instruction the user typed. Gemini says it in its own voice; what it actually says reaches the
    /// transcript through its output transcription, so the typed text is kept as a note line.
    /// </summary>
    public async Task SendUserMessageAsync(string text, string? spokenText, bool autoPilot, CancellationToken cancellationToken)
    {
        var note = !string.IsNullOrWhiteSpace(spokenText)
            ? $"[USER] Say exactly this to the other side now: \"{spokenText.Trim()}\""
            : autoPilot
                ? $"[USER] {text.Trim()}"
                : $"[USER] Say this to the other side now, in the language of the call, without adding facts: \"{text.Trim()}\"";
        QueueJournal(async ct =>
        {
            await _services.Journal.AddSystemAsync(_callId, text.Trim(), AgentSources.UserInstruction, ct);
            await _services.Journal.SetAgentStateAsync(_callId, _phase, null, updateQuestion: true, ct);
        });
        await SendToGeminiAsync(GeminiLiveProtocol.Text(note));
    }

    /// <summary>A secret code the user typed: played as keypad tones only, never shown to Gemini or written down.</summary>
    public async Task SendSecretDigitsAsync(string digits, CancellationToken cancellationToken)
    {
        _secretPending = false;
        await PlayDigitsAsync(digits);
        QueueJournal(async ct =>
        {
            await _services.Journal.AddSystemAsync(_callId, "•••", AgentSources.SecretDigits, ct);
            await _services.Journal.SetPendingSecretAsync(_callId, null, ct);
        });
        _nudges = 0;
        await SendToGeminiAsync(GeminiLiveProtocol.Text("[Your client typed the requested code; its keypad tones are playing on the line now. Say nothing and listen to what the line says next.]"));
    }

    public Task AutoPilotChangedAsync(bool enabled, CancellationToken cancellationToken) =>
        SendToGeminiAsync(GeminiLiveProtocol.Text(enabled
            ? "[SYSTEM] Your client switched autopilot on: from now on handle the call yourself, following the goal."
            : "[SYSTEM] Your client switched to MANUAL MODE: do not answer questions on your own any more. Say a short holding phrase when needed and wait for [USER] messages, then say what they tell you."));

    // ---- Gemini side ------------------------------------------------------------------------------------------

    private async Task<bool> ConnectAsync()
    {
        var token = _lifetime.Token;
        try
        {
            var call = await _services.Journal.GetCallAsync(_callId, token);
            if (call is null)
            {
                await FailAsync("call not found");
                return false;
            }

            _limits = CallLimits.Effective(_services.AgentOptions, call);
            var setup = GeminiCallPrompt.Setup(call, _services.Options, _resumptionHandle, _language);
            if (_currentLanguage is null)
            {
                _probing = _services.DetectLanguage is not null && !GeminiCallPrompt.ChosenByUser(call);
                _autoLanguage = !GeminiCallPrompt.ChosenByUser(call);
            }

            _currentLanguage = _language ?? GeminiCallPrompt.LanguageCode(call);
            var previousSession = _session;
            _session = CancellationTokenSource.CreateLinkedTokenSource(token);
            previousSession.Dispose();
            _gemini = await _services.Connector.ConnectAsync(setup, token);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception)
        {
            _services.Logger.LogWarning("Gemini Live session for call {CallId} did not open: {Error}", _callId, Describe(exception));
            await FailAsync("connect");
            return false;
        }
    }

    private async Task ReceiveLoopAsync()
    {
        var token = _lifetime.Token;
        while (!token.IsCancellationRequested)
        {
            GeminiServerMessage? message;
            try
            {
                message = _gemini is null ? null : await _gemini.ReceiveAsync(_session.Token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _services.Logger.LogWarning("Gemini Live session for call {CallId} broke: {Error}", _callId, Describe(exception));
                message = null;
            }

            if (message?.Error is { } error)
            {
                _services.Logger.LogWarning("Gemini Live closed the session for call {CallId}: {Error}", _callId, error);
                message = null;
            }

            if (message is null)
            {
                if (token.IsCancellationRequested || _ended)
                {
                    return;
                }

                if (_languageSwitchPending)
                {
                    // The language check closed the session on purpose to re-open it in the language it heard.
                    _languageSwitchPending = false;
                    if (!await SwitchSessionLanguageAsync())
                    {
                        await FailAsync("language switch");
                        return;
                    }

                    continue;
                }

                if (!await ReconnectAsync())
                {
                    await FailAsync("closed");
                    return;
                }

                continue;
            }

            try
            {
                await HandleAsync(message);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _services.Logger.LogError(exception, "Gemini Live message for call {CallId} could not be handled.", _callId);
            }

            if (_languageSwitchPending && !_ended)
            {
                _languageSwitchPending = false;
                if (!await SwitchSessionLanguageAsync())
                {
                    await FailAsync("language switch");
                    return;
                }

                continue;
            }

            if (message.GoAwayTimeLeft is not null && !_ended)
            {
                // The server is about to drop this connection (session time limit): continue the same conversation
                // on a new one before it does.
                if (!await ReconnectAsync())
                {
                    await FailAsync("goAway");
                    return;
                }
            }
        }
    }

    private async Task<bool> ReconnectAsync()
    {
        if (_reconnects >= MaxReconnects || _resumptionHandle is null)
        {
            return false;
        }

        _reconnects++;
        _ready = false;
        var previous = _gemini;
        _gemini = null;
        if (previous is not null)
        {
            await previous.DisposeAsync();
        }

        _services.Logger.LogInformation("Resuming the Gemini Live session for call {CallId} (attempt {Attempt}).", _callId, _reconnects);
        return await ConnectAsync();
    }

    // The speech language is fixed when a session opens, so a switch opens a new one: resumed from the same
    // conversation when the server has given a handle, else fresh with a note of where the call stands.
    private async Task<bool> SwitchSessionLanguageAsync()
    {
        _ready = false;
        var previous = _gemini;
        _gemini = null;
        if (previous is not null)
        {
            await previous.DisposeAsync();
        }

        // A fresh session, not a resumed one: resumed sessions stopped calling functions (no end_call, the call hung on).
        _resumptionHandle = null;
        _services.Logger.LogInformation("Re-opening the Gemini Live session for call {CallId} in {Language}.", _callId, _language);
        return await ConnectAsync();
    }

    private void Probe(byte[] pcm, bool sound)
    {
        lock (_probe)
        {
            if (!_probing)
            {
                return;
            }

            if (sound)
            {
                _probeSound++;
                _probeQuiet = 0;
            }
            else if (_probeSound > 0)
            {
                _probeQuiet++;
                if (_probeQuiet > 25)
                {
                    // Too little voice yet: the silence between phrases is not kept.
                    return;
                }
            }

            if (_probeSound == 0)
            {
                return;
            }

            _probe.Write(pcm);
            // 1.5 s of voice (across short pauses) and the end of a phrase, or 4 s of voice. Too little to tell
            // (a lone "Halo?") comes back as unsure, and the next phrase is checked.
            if (_probeSound < 200 && !(_probeSound >= 75 && _probeQuiet >= 25))
            {
                return;
            }

            var audio = _probe.ToArray();
            _probe.SetLength(0);
            _probeSound = 0;
            _probeQuiet = 0;
            _probeAttempts++;
            _probing = false;
            _ = Task.Run(() => CheckLanguageAsync(audio));
        }
    }

    private async Task CheckLanguageAsync(byte[] audio)
    {
        LanguageGuess? guess = null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            guess = await _services.DetectLanguage!(audio, timeout.Token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !_lifetime.IsCancellationRequested)
        {
            _services.Logger.LogWarning("Language check for call {CallId} failed: {Error}", _callId, Describe(exception));
        }

        if (!IsOpen)
        {
            return;
        }

        _services.Logger.LogInformation("Language check for call {CallId}: {Language}{Sure} in {Ms} ms ({Seconds:0.0} s of audio).",
            _callId, guess?.Code ?? "unknown", guess is { Sure: false } ? " (not sure)" : "", watch.ElapsedMilliseconds, audio.Length / 32000.0);
        // Switch only when two phrases in a row agree: single guesses took noise for German and music for English.
        string? heard = null;
        if (guess is not null && !string.Equals(guess.Code, _currentLanguage, StringComparison.OrdinalIgnoreCase))
        {
            heard = guess.Code == _unsureGuess ? guess.Code : null;
            _unsureGuess = heard is null ? guess.Code : null;
        }
        else
        {
            _unsureGuess = null;
        }

        if (heard is null || string.Equals(heard, _currentLanguage, StringComparison.OrdinalIgnoreCase))
        {
            // Unsure (music, a beep, too short), or the expected language: check the next phrase too, a few times,
            // as one short phrase in a close language (Ukrainian heard as Polish) can fool the check.
            _probing = _probeAttempts < ProbeAttempts && _language is null;
            return;
        }

        await SwitchLanguageAsync(heard, dropQueuedSpeech: true);
    }

    // The written lines already agree on a language: the other side speaks it and the model has answered in it
    // (a pl-PL voice speaking Russian sounds Polish and slips into Polish). Only alphabets tell languages apart
    // reliably here, so this catches Russian and Ukrainian; the audio check handles the rest.
    private void CheckWrittenLanguage()
    {
        if (!_autoLanguage || _language is not null || _languageSwitchPending || _hangupRequested)
        {
            return;
        }

        string heard;
        string said;
        lock (_history)
        {
            heard = string.Join(" ", _history.Where(line => line.StartsWith("Other side: ", StringComparison.Ordinal)).TakeLast(3).Select(line => line[12..]));
            said = _history.LastOrDefault(line => line.StartsWith("You: ", StringComparison.Ordinal))?[5..] ?? "";
        }

        foreach (var code in new[] { "ru-RU", "uk-UA" })
        {
            if (!string.Equals(code, _currentLanguage, StringComparison.OrdinalIgnoreCase) &&
                GeminiLanguageDetector.Matches(code, heard) && GeminiLanguageDetector.Matches(code, said))
            {
                _services.Logger.LogInformation("Language of call {CallId} follows the written lines: {Language}.", _callId, code);
                // The model is already speaking it: what is queued on the line stays.
                _ = Task.Run(() => SwitchLanguageAsync(code, dropQueuedSpeech: false));
                return;
            }
        }
    }

    private async Task SwitchLanguageAsync(string heard, bool dropQueuedSpeech)
    {
        await _gate.WaitAsync();
        try
        {
            if (!IsOpen || _language is not null || _languageSwitchPending || string.Equals(heard, _currentLanguage, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            BeginLanguageSwitch(heard);
            if (dropQueuedSpeech)
            {
                // Words in the wrong language still queued on the line are dropped.
                _playbackEndsAt = DateTimeOffset.UtcNow;
                if (DateTimeOffset.UtcNow >= _tonesUntil)
                {
                    await SendToPhoneAsync(MediaStreamProtocol.Clear(_streamSid));
                    Recording?.DropQueuedAgent();
                }
            }

            _ready = false;
            // The receive loop wakes up, closes this session and opens one in the new language.
            _session.Cancel();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void BeginLanguageSwitch(string wanted)
    {
        _language = wanted;
        _languageSwitchPending = true;
        _probing = false;
        // The note below tells the new session what to answer.
        _unanswered.Clear();
        _silentTurn = false;
        var lastHeard = _remoteLine.ToString().Trim();
        string sofar;
        lock (_history)
        {
            sofar = string.Join("\n", _history.Append(lastHeard.Length > 0 ? "Other side: " + lastHeard : "").Where(line => line.Length > 0));
        }

        _afterSetupNote = $"[This call is already in progress and the other side speaks {wanted}, so your voice is now tuned to {wanted}: from now on speak only {wanted}. "
            + (sofar.Length > 0 ? $"The call so far:\n{sofar}\n" : "")
            + "Go on from where it stopped: reply to what the other side said last, unless your last line above already did (then wait for them); say again in " + wanted
            + " anything they could not understand in another language; do not introduce yourself again if you already did. Use your functions as before, and call end_call when the call is done.]";
        var journal = _services.Journal;
        QueueJournal(ct => journal.SetLanguageAsync(_callId, wanted, ct));
        QueueJournal(ct => journal.AddSystemAsync(_callId, wanted, AgentSources.LanguageSwitch, ct));
    }

    /// <param name="at">The time the message arrived; tests pass their own clock.</param>
    internal async Task HandleAsync(GeminiServerMessage message, DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        if (message.ResumptionHandle is { } handle)
        {
            _resumptionHandle = handle;
        }

        if (message.Usage is { } usage)
        {
            _turnUsage = usage;
        }

        if (message.TurnComplete)
        {
            CommitTurnUsage();
        }

        if (message.SetupComplete)
        {
            _ready = true;
            if (_afterSetupNote is { } note)
            {
                _afterSetupNote = null;
                await SendToGeminiAsync(GeminiLiveProtocol.Text(note));
            }

            while (_earlyAudio.TryDequeue(out var early))
            {
                await SendToGeminiAsync(GeminiLiveProtocol.Audio(early));
            }
        }

        var cutIn = false;
        await _gate.WaitAsync(_lifetime.Token);
        try
        {
            if (message.InputTranscription is { Length: > 0 } heard)
            {
                // The other side talks while the end of a finished reply is still playing. Gemini will not report
                // that as an interruption (its turn is over), so stop the line here, as Twilio would on barge-in.
                if (!_generating && now + TimeSpan.FromMilliseconds(300) < _playbackEndsAt && now >= _tonesUntil && heard.Any(char.IsLetter))
                {
                    _playbackEndsAt = now;
                    cutIn = true;
                    await SendToPhoneAsync(MediaStreamProtocol.Clear(_streamSid));
                    Recording?.DropQueuedAgent();
                    QueueJournal(ct => _services.Journal.MarkInterruptedAsync(_callId, null, ct));
                }

                _remoteLine.Append(heard);
                Trace.Add(now, $"words back: {heard.Trim().Length} characters");
                _unanswered.Append(heard);
                _unheard.Clear();
                if (_unanswered.Length > MaxUnanswered)
                {
                    _unanswered.Remove(0, _unanswered.Length - MaxUnanswered);
                }

                // They are talking again: the model gets a new turn to answer in.
                _silentTurn = false;
                _lastRemoteWordAt = now;
                _quietSince = now;
                _anyRemote = true;
                _nudges = 0;
                var partial = _remoteLine.ToString().Trim();
                if (partial.Length > 0)
                {
                    _ = PublishPartialAsync(partial);
                }
            }

            if (message.Audio.Count > 0 || message.OutputTranscription is { Length: > 0 })
            {
                // The model answers: whatever the other side said before it is a finished line now.
                FlushRemoteLine();
            }

            // Only sound starts a reply. A transcription fragment can arrive after its turn has ended (or was cut
            // off), and would otherwise leave the bridge believing that the model is still talking.
            if (message.Audio.Count > 0)
            {
                if (!_generating)
                {
                    _turnSpeaksSince = now;
                    Trace.Add(now, "assistant: starts speaking");
                    _firstSentenceCut = false;
                    _unanswered.Clear();
                    _unheard.Clear();
                    _silentTurn = false;
                    _hailNudges = 0;
                }

                _generating = true;
                _turnHadAudio = true;
            }

            if (message.FunctionCalls.Count > 0)
            {
                _turnHadCall = true;
            }

            foreach (var chunk in message.Audio)
            {
                var muLaw = MuLaw.Encode(_downsampler.ProcessBytes(chunk));
                if (muLaw.Length > 0)
                {
                    await SendToPhoneAsync(MediaStreamProtocol.Media(_streamSid, muLaw));
                    Recording?.AddAgent(MuLaw.Decode(muLaw));
                    var from = _playbackEndsAt > now ? _playbackEndsAt : now;
                    _playbackEndsAt = from + TimeSpan.FromSeconds(muLaw.Length / 8000.0);
                }

                if (!_anyAgentAudio)
                {
                    // The number that decides whether the other side stays on the line: how long they waited for a voice.
                    _services.Logger.LogInformation("Call {CallId}: first assistant audio {Milliseconds} ms after pickup.",
                        _callId, (int)(now - _connectedAt).TotalMilliseconds);
                }

                _anyAgentAudio = true;
                _lastAgentAudioAt = now;
                _quietSince = now;
            }

            if (message.OutputTranscription is { Length: > 0 } said)
            {
                _assistantLine.Append(said);
            }

            if (message.Interrupted)
            {
                // The other side talked over the assistant: drop the rest of what Twilio still has queued, unless
                // keypad tones are among it.
                if (now >= _tonesUntil)
                {
                    await SendToPhoneAsync(MediaStreamProtocol.Clear(_streamSid));
                    Recording?.DropQueuedAgent();
                }

                _playbackEndsAt = now;
                FlushAssistantLine(interrupted: true);
                _generating = false;
                _turnCut = true;
                _firstSentenceCut = !_introduced;
                Trace.Add(now, "assistant: cut off");
            }

            if (message.GenerationComplete || message.TurnComplete)
            {
                FlushAssistantLine(interrupted: false);
            }

            if (message.TurnComplete)
            {
                _generating = false;
                Trace.Add(now, _turnHadAudio
                    ? $"turn over: plays for another {Math.Max(0, (_playbackEndsAt - now).TotalSeconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s"
                    : _turnHadCall ? "turn over: function only, nothing said" : "turn over: nothing said");
                if (_turnHadAudio && !_turnCut)
                {
                    _firstSentenceEndsAt ??= _playbackEndsAt;
                    // Words that came in while a reply was being made were heard before it: they are answered.
                    _unanswered.Clear();
                }
                else if (!_turnHadAudio && !_turnHadCall && _unanswered.Length > 0)
                {
                    _silentTurn = true;
                }

                _turnHadAudio = false;
                _turnCut = false;
                _turnHadCall = false;
                await SendHangupMarkIfDueAsync();
            }
        }
        finally
        {
            _gate.Release();
        }

        if (cutIn)
        {
            await SendToGeminiAsync(GeminiLiveProtocol.Text("[The other side cut in while the end of your last reply was playing; they did not hear the rest of it.]"));
        }

        foreach (var call in message.FunctionCalls)
        {
            await HandleToolAsync(call);
        }

        while (_spokenTools.TryDequeue(out var spoken))
        {
            _services.Logger.LogWarning("Gemini said {Tool} aloud on call {CallId} instead of calling it; carried out.", spoken.Name, _callId);
            await HandleToolAsync(spoken, respond: false);
            if (spoken.Name != GeminiCallTools.EndCall)
            {
                await SendToGeminiAsync(GeminiLiveProtocol.Text(
                    $"[{spoken.Name} was carried out. Call functions as functions; never say their names aloud.]"));
            }
        }
    }

    private async Task HandleToolAsync(GeminiFunctionCall call, bool respond = true)
    {
        var journal = _services.Journal;
        string result;
        string? scheduling = "SILENT";
        Trace.Add(DateTimeOffset.UtcNow, "function: " + call.Name + (call.Name == GeminiCallTools.ReportLine ? " " + call.Arg("kind") : ""));
        switch (call.Name)
        {
            case GeminiCallTools.AskUser:
            {
                var question = call.Arg("question");
                if (question.Length == 0)
                {
                    result = "The question was empty; nothing was sent.";
                    break;
                }

                QueueJournal(ct => journal.SetAgentStateAsync(_callId, _phase, question, updateQuestion: true, ct));
                result = "The question is on your client's screen. If you have not told the other side yet, tell them briefly, in the language of the call, that you are checking with your client; then wait for the [USER] answer.";
                scheduling = "SILENT";
                break;
            }

            case GeminiCallTools.PressDigits:
            {
                var digits = new string(call.Arg("digits").Where(ch => !char.IsWhiteSpace(ch) && ch != '-').ToArray());
                if (!DtmfTones.IsValid(digits) || digits.Length > 32)
                {
                    result = "Not pressed: use only 0-9, * and #.";
                    break;
                }

                // The model presses again (the same key or another) while the menu is still acting on the first one;
                // the menu then takes both as one choice. A single key waits for the menu's answer; a longer entry
                // (a number typed in parts) is let through.
                var pressedAt = DateTimeOffset.UtcNow;
                var menuAnswered = _lastRemoteWordAt > _tonesUntil + MenuTailGrace;
                if (digits.Count(ch => ch is not ('w' or 'W')) <= 1 && pressedAt - _lastDigitsAt < MenuAnswerWait && !menuAnswered)
                {
                    result = $"Already pressed {_lastDigits} a moment ago and the menu has not answered yet: it can take several seconds to act on a key, " +
                             "and a second key now would be read together with the first. Press nothing and say nothing; listen to what the menu says next.";
                    break;
                }

                _lastDigits = digits;
                _lastDigitsAt = pressedAt;
                await SetPhaseAsync(CallPhase.Menu);
                await PlayDigitsAsync(digits);
                QueueJournal(ct => journal.AddSystemAsync(_callId, digits, AgentSources.DigitsSent, ct));
                result = $"Pressed {digits}. The menu can take several seconds to react: say nothing and press nothing more until it speaks.";
                break;
            }

            case GeminiCallTools.RequestSecretCode:
            {
                var what = call.Arg("what");
                if (_secretPending)
                {
                    result = "Your client is already being asked for this code. Do not ask again; wait.";
                    break;
                }

                _secretPending = true;
                QueueJournal(ct => journal.SetPendingSecretAsync(_callId, what.Length == 0 ? "Код" : what, ct));
                result = "Your client was asked to type the code on their keypad. If a person is on the line, say a short 'one moment' in the language of the call (to a recording, say nothing), and wait.";
                scheduling = "SILENT";
                break;
            }

            case GeminiCallTools.ReportLine:
            {
                await SetPhaseAsync(call.Arg("kind").ToLowerInvariant() switch
                {
                    "hold" => CallPhase.OnHold,
                    "ivr" => CallPhase.Menu,
                    "voicemail" => CallPhase.Voicemail,
                    "human" => CallPhase.Talking,
                    _ => _phase == CallPhase.Connecting ? CallPhase.Talking : _phase
                });
                // The caller said not to leave voicemail messages: end the call now, before the model starts one.
                if (_phase == CallPhase.Voicemail && _limits.HangUpOnVoicemail)
                {
                    await RequestHangupAsync(AgentSources.Voicemail, immediately: true);
                    result = "Voicemail: your client asked not to leave a message. The call is ending now. Say nothing.";
                    break;
                }

                var name = call.Arg("speaker_name");
                if (name.Length is > 0 and <= 80 && !string.Equals(name, _remoteName, StringComparison.OrdinalIgnoreCase))
                {
                    _remoteName = name;
                    QueueJournal(ct => journal.SetRemoteNameAsync(_callId, name, ct));
                }

                // Said at this moment it is followed better than among the instructions.
                result = _phase == CallPhase.OnHold
                    ? "Noted. Say nothing until a new voice speaks. When a live person does, answer at once; if it is someone new, or nobody has heard yet who is calling, begin with your full first sentence, with the AI notice."
                    : "Noted.";
                break;
            }

            case GeminiCallTools.EndCall:
            {
                var voicemail = call.Arg("reason") == "voicemail";
                await RequestHangupAsync(voicemail ? AgentSources.Voicemail : AgentSources.AgentHangup);
                result = "The call will end as soon as your last words have been played. Say nothing more.";
                break;
            }

            default:
                result = $"Unknown function {call.Name}.";
                break;
        }

        if (respond)
        {
            await SendToGeminiAsync(GeminiLiveProtocol.ToolResponse(call.Id, call.Name, result, scheduling));
        }
    }

    // Now and then the model says a function call aloud ("end_call(reason done)") instead of calling it. The words
    // are already on the line; at least do what it meant, so the call does not hang open or skip a menu choice.
    private static readonly System.Text.RegularExpressions.Regex SpokenTool = new(
        @"\b(end_call|press_digits|report_line|ask_user|request_secret_code)\s*\(([^)]*)\)?",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"*(silence)*", "(cisza)": the model writing down that it stays quiet, not something said.</summary>
    internal static bool IsSilenceMarker(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(text.Trim(), @"^[\W_]*(silence|cisza|тишина|тиша|stille|silencio)[\W_]*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    internal static (string Text, GeminiFunctionCall? Call) SplitSpokenTool(string text)
    {
        var match = SpokenTool.Match(text);
        if (!match.Success)
        {
            return (text, null);
        }

        var rest = SpokenTool.Replace(text, "").Trim();
        var name = match.Groups[1].Value.ToLowerInvariant();
        var args = match.Groups[2].Value;
        GeminiFunctionCall? call = name switch
        {
            GeminiCallTools.EndCall => new("spoken", name, new Dictionary<string, string>
            {
                ["reason"] = args.Contains("voicemail", StringComparison.OrdinalIgnoreCase) ? "voicemail" : "done"
            }),
            GeminiCallTools.PressDigits when new string(args.Where(ch => char.IsDigit(ch) || ch is '*' or '#').ToArray()) is { Length: > 0 } digits =>
                new("spoken", name, new Dictionary<string, string> { ["digits"] = digits }),
            _ => null
        };
        return (rest, call);
    }

    // ---- timers -----------------------------------------------------------------------------------------------

    private async Task TickLoopAsync()
    {
        try
        {
            using var timer = new PeriodicTimer(TickInterval);
            while (await timer.WaitForNextTickAsync(_lifetime.Token))
            {
                try
                {
                    await TickAsync(DateTimeOffset.UtcNow);
                }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    _services.Logger.LogError(exception, "Gemini Live timer failed for call {CallId}.", _callId);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    internal async Task TickAsync(DateTimeOffset now)
    {
        string? note = null;
        string? endSource = null;
        await _gate.WaitAsync(_lifetime.Token);
        try
        {
            if (_ended)
            {
                return;
            }

            if (_hangupDeadline is { } deadline)
            {
                if (now >= deadline)
                {
                    endSource = _hangupSource;
                }
            }
            else if (now - _connectedAt > _limits.CallTime)
            {
                endSource = _limits.CallEndSource;
            }
            else if (_phase == CallPhase.OnHold && now - _phaseSince > _limits.HoldTime)
            {
                endSource = _limits.HoldEndSource;
            }
            else if (_phase == CallPhase.OnHold && now - _phaseSince > DeadHoldLimit && now - LastRemoteSound > DeadHoldLimit)
            {
                // Real hold plays something; minutes of dead silence are an empty line, and each minute costs the user.
                endSource = AgentSources.HoldTimeout;
            }

            if (endSource is null)
            {
                // A line the model chose not to answer (a recording, hold message, "mhm") still belongs in the transcript.
                if (_remoteLine.Length > 0 && now - _lastRemoteWordAt >= RemoteLineGap && !_generating)
                {
                    FlushRemoteLine();
                }

                note = NudgeFor(now);
            }
        }
        finally
        {
            _gate.Release();
        }

        if (endSource is not null)
        {
            await EndCallAsync(endSource);
        }
        else if (note is not null)
        {
            Trace.Add(now, "note to the model: " + CallTrace.Subject(note));
            await SendToGeminiAsync(GeminiLiveProtocol.Text(note));
        }
    }

    // Gemini only talks when it hears something. Silence right after pickup, or a long silence later, gets a nudge,
    // the way the text engine starts the conversation and checks the line.
    private string? NudgeFor(DateTimeOffset now)
    {
        if (!_ready || _hangupRequested || _generating)
        {
            return null;
        }

        var options = _services.AgentOptions;
        // Someone may already be talking ("Restauracja Pod Aniołami, dzień dobry...") before their words come back
        // transcribed: nudging then makes the model answer twice, to the greeting and to the nudge.
        var lastSound = new DateTimeOffset(Interlocked.Read(ref _lastRemoteSoundTicks), TimeSpan.Zero);
        if (HailNote(now, lastSound) is { } hail)
        {
            return hail;
        }

        if (!_openingNudged && !_anyRemote && !_anyAgentAudio &&
            now - _connectedAt >= TimeSpan.FromMilliseconds(options.OpeningDelayMs) &&
            now - lastSound >= TimeSpan.FromMilliseconds(2000))
        {
            _openingNudged = true;
            _quietSince = now;
            return "[The call was just answered and nobody has said anything yet. Start the conversation.]";
        }

        // Hold means music or announcements. A line on "hold" that has been dead silent for long is more likely
        // a line nobody is on: it gets the checks too, and the model can say goodbye instead of waiting 25 minutes.
        var silentHold = _phase == CallPhase.OnHold && now - lastSound >= SilentHoldAfter && now - _phaseSince >= SilentHoldAfter;
        if (!(_anyRemote || _anyAgentAudio) || (_phase == CallPhase.OnHold && !silentHold) || _nudges >= options.MaxSilenceNudges ||
            now - _lastRemoteWordAt < TimeSpan.FromMilliseconds(900))
        {
            return null;
        }

        // The first check comes sooner: a person who hears nothing for ten seconds hangs up.
        var patience = TimeSpan.FromSeconds(_nudges == 0 && !silentHold ? options.SilenceNudgeSeconds * 0.6 : options.SilenceNudgeSeconds * (_nudges + 1));
        // Music or an announcement on the line is not silence: no "can you hear me?" while the caller is on hold.
        // Gemini sends a reply faster than it plays: the quiet starts when the line has played it all.
        var quietFrom = lastSound > _quietSince ? lastSound : _quietSince;
        if (_playbackEndsAt > quietFrom)
        {
            quietFrom = _playbackEndsAt;
        }

        if (now - quietFrom < patience)
        {
            return null;
        }

        _nudges++;
        _quietSince = now;
        var last = _nudges >= options.MaxSilenceNudges;
        if (silentHold)
        {
            return $"[The line has been completely silent for over {(int)(now - lastSound).TotalSeconds} seconds: no music, no voice. " +
                   "Ask once whether anyone is there; if nobody answers, say goodbye and call end_call.]";
        }

        return $"[Silence for about {(int)patience.TotalSeconds} seconds. If the other side asked you to wait, keep waiting silently. " +
               "If you were talking to a person, check briefly that they can hear you; " +
               "if a menu is waiting for input, choose the best option; if goodbyes have been said, call end_call now." +
               (last ? " This is the last check: if nobody answers, say goodbye and call end_call.]" : "]");
    }

    // Words a person calls out with to find out whether anyone is on the line. Recordings, menus and queue messages
    // do not end with them and then wait, which is what tells a live person from a recording here.
    private static readonly HashSet<string> HailWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "halo", "haló", "hallo", "hello", "alo", "allo", "allô", "alô", "aló", "алло", "аллё", "алё", "ало",
        "słucham", "слушаю", "слухаю", "dígame", "efendim", "czekam"
    };
    private const int HailTailWords = 6;
    private static readonly System.Text.RegularExpressions.Regex SpokenWord = new(
        @"[\p{L}\p{M}]+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The end of what was heard, from the word that calls out to the line ("Halo? Proszę."), when one of
    /// the last few words does; null otherwise.</summary>
    internal static string? HailIn(string heard)
    {
        var words = SpokenWord.Matches(heard);
        for (var index = Math.Max(0, words.Count - HailTailWords); index < words.Count; index++)
        {
            if (HailWords.Contains(words[index].Value))
            {
                return heard[words[index].Index..].Trim().Replace('"', '\'');
            }
        }

        return null;
    }

    // The model decides by itself whether a voice is a person or a recording, and after a recorded welcome it has
    // kept quiet while a receptionist said "Halo?" three times and hung up. So the bridge watches for it: someone
    // called out, the line went quiet (a recording or music would go on), and no answer has begun.
    private string? HailNote(DateTimeOffset now, DateTimeOffset lastSound)
    {
        var wait = _services.Options.HailAnswerMs;
        if (wait <= 0 || _hailNudges >= MaxHailNudges || _phase == CallPhase.Voicemail ||
            now < _playbackEndsAt || now < _tonesUntil || now - _hailNudgedAt < HailNudgeGap)
        {
            return null;
        }

        // Words come back about a second after they are said: a voice still without words after this long was missed.
        // Sound that began while the assistant was playing may be its own echo.
        if (_unheard.Last() is { } voice && now - voice.To >= TimeSpan.FromMilliseconds(wait + 1000) &&
            voice.From > _playbackEndsAt + TimeSpan.FromMilliseconds(300))
        {
            _unheard.Clear();
            _hailNudges++;
            _hailNudgedAt = now;
            _quietSince = now;
            _services.Logger.LogInformation("Call {CallId}: a short voice on the line was not heard by the model (check {Check}); it is told to answer.", _callId, _hailNudges);
            return "[Someone has just said something short on the line and is waiting; the words did not reach you. It is most likely a live person saying hello. " +
                   "Speak right now. " + (_introduced
                       ? "If this person may not have heard who is calling, say your first sentence again from the beginning (a greeting, that you are an AI assistant calling for your client, what the call is about); otherwise ask them in a few words to repeat.]"
                       : "Say your first sentence from the beginning (a greeting, that you are an AI assistant calling for your client, what the call is about).]");
        }

        if (_firstSentenceCut && HailIn(_unanswered.ToString()) is null && now - (lastSound > _lastRemoteWordAt ? lastSound : _lastRemoteWordAt) >= TimeSpan.FromMilliseconds(wait))
        {
            _firstSentenceCut = false;
            _hailNudges++;
            _hailNudgedAt = now;
            _quietSince = now;
            _silentTurn = false;
            return "[Your first sentence was cut off, they did not hear it and are waiting. Say it again now from the beginning (a greeting, that you are an AI assistant calling for your client, what the call is about).]";
        }

        if (_unanswered.Length == 0)
        {
            return null;
        }

        // The model's own answer normally starts within a second of their last word: a note sent sooner would be
        // answered as well, and the other side would hear the greeting twice. After a turn that ended without a
        // sound no answer is coming, so there is nothing to wait for.
        var quietFrom = lastSound > _lastRemoteWordAt ? lastSound : _lastRemoteWordAt;
        if (now - quietFrom < (_silentTurn ? HailSilentTurnWait : TimeSpan.FromMilliseconds(wait)))
        {
            return null;
        }

        if (HailIn(_unanswered.ToString()) is not { } said)
        {
            // The model itself reported a live person, and then left their words without an answer ("Restauracja Pod
            // Aniołami, w czym mogę pomóc?"): its function call was its whole turn.
            if (_phase != CallPhase.Talking || _hailNudges > 0 || now - quietFrom < TimeSpan.FromMilliseconds(wait + 500))
            {
                return null;
            }

            _hailNudges++;
            _hailNudgedAt = now;
            _quietSince = now;
            _silentTurn = false;
            return "[The other side has finished speaking and you have not answered. If they asked you to wait, or this is a recording, stay silent. Otherwise answer now" +
                   (_introduced ? ".]" : ", with your first sentence (a greeting, that you are an AI assistant calling for your client, what the call is about).]");
        }

        _hailNudges++;
        _hailNudgedAt = now;
        _quietSince = now;
        _services.Logger.LogInformation("Call {CallId}: the other side called out and got no answer (silent turn: {SilentTurn}, check {Check}); the model is told to answer.",
            _callId, _silentTurn, _hailNudges);
        _silentTurn = false;
        return _introduced
            ? $"[A live person is on the line: they said \"{said}\" and are waiting for an answer. This is not a recording. " +
              "Answer right now in a few words, then go on with the call. If this person has not heard yet who is calling, say first that you are an AI assistant calling for your client, and why.]"
            : $"[A live person is on the line: they said \"{said}\" and are waiting for you. This is not a recording: a recording does not call out and wait. " +
              "Speak right now: say your first sentence from the beginning (a greeting, that you are an AI assistant calling for your client, what the call is about).]";
    }

    /// <summary>Speech or music rather than line hiss: mean level above about -36 dBFS.</summary>
    internal static bool IsSound(ReadOnlySpan<short> samples)
    {
        if (samples.Length == 0)
        {
            return false;
        }

        long sum = 0;
        foreach (var sample in samples)
        {
            sum += Math.Abs((int)sample);
        }

        return sum / samples.Length > 500;
    }

    // ---- ending -----------------------------------------------------------------------------------------------

    /// <param name="immediately">End at the next tick instead of waiting for the last words to be played.</param>
    private async Task RequestHangupAsync(string source, bool immediately = false)
    {
        await _gate.WaitAsync(_lifetime.Token);
        try
        {
            if (_hangupRequested)
            {
                return;
            }

            _hangupRequested = true;
            _hangupSource = source;
            _hangupDeadline = immediately ? DateTimeOffset.UtcNow : DateTimeOffset.UtcNow + HangupFallback;
            if (source == AgentSources.Voicemail)
            {
                _phase = CallPhase.Voicemail;
            }

            await SendHangupMarkIfDueAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    // The mark goes after the goodbye's audio, so Twilio echoes it once the goodbye has been heard in full.
    private async Task SendHangupMarkIfDueAsync()
    {
        if (_hangupRequested && !_hangupMarkSent && !_generating)
        {
            _hangupMarkSent = true;
            await SendToPhoneAsync(MediaStreamProtocol.Mark(_streamSid, HangupMark));
        }
    }

    private async Task EndCallAsync(string source)
    {
        if (_ended)
        {
            return;
        }

        _ended = true;
        var text = _limits.EndText(source) ?? source switch
        {
            AgentSources.HoldTimeout => "Слишком долгое ожидание на линии. Ассистент завершил звонок.",
            AgentSources.CallTooLong => "Звонок длился слишком долго и был завершён.",
            AgentSources.Voicemail => "Ответил автоответчик. Ассистент завершил звонок.",
            _ => "Ассистент завершил звонок."
        };
        await FlushLinesLockedAsync();
        QueueJournal(async ct =>
        {
            await _services.Journal.AddSystemAsync(_callId, text, source, ct);
            await _services.Journal.SetAgentStateAsync(_callId, CallPhase.Ended, null, updateQuestion: true, ct);
        });
        await DrainJournalAsync();
        // Same path as the text engine: ends the call here (status, billing, summary) and at Twilio.
        await _services.Hangup.HangUpAsync(_callId, CancellationToken.None);
    }

    private async Task FailAsync(string stage)
    {
        if (_ended)
        {
            return;
        }

        // Without Gemini nobody can speak on the line: tell the user and end the call rather than leave dead air.
        _ended = true;
        await FlushLinesLockedAsync();
        QueueJournal(async ct =>
        {
            await _services.Journal.AddSystemAsync(
                _callId,
                "Голосовой ИИ (Gemini Live) отключился, звонок завершён.",
                AgentSources.AiError,
                ct);
            await _services.Journal.SetAgentStateAsync(_callId, CallPhase.Ended, null, updateQuestion: true, ct);
        });
        _services.Logger.LogWarning("Gemini Live engine gave up on call {CallId} at stage {Stage}.", _callId, stage);
        await DrainJournalAsync();
        await _services.Hangup.HangUpAsync(_callId, CancellationToken.None);
    }

    /// <summary>The phone side is gone (hang-up from either side, stream stop): write down what is left and close Gemini.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        // How the line ended, for calls that stop oddly: when the other side last made sound and last had words
        // transcribed, whether the model was mid-reply, and when its audio stopped playing.
        var closedAt = DateTimeOffset.UtcNow;
        _services.Logger.LogInformation(
            "Gemini Live call {CallId} line closed (agent ended: {Ended}): last sound {Sound}s ago, last words {Words}s ago, " +
            "playback ended {Playback}s ago, generating {Generating}, nudges {Nudges}, unflushed remote {Pending} chars.",
            _callId, _ended, Ago(LastRemoteSound), Ago(_lastRemoteWordAt), Ago(_playbackEndsAt), _generating, _nudges, _remoteLine.Length);
        string Ago(DateTimeOffset at) => at == DateTimeOffset.MinValue || at.UtcTicks == 0 ? "never" : ((closedAt - at).TotalSeconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        await FlushLinesLockedAsync();
        if (!_ended)
        {
            // The line went away without the assistant ending it: unless the user ended it from the app, the other
            // side hung up. Say so, or the transcript just stops after the last line.
            QueueJournal(async ct =>
            {
                var call = await _services.Journal.GetCallAsync(_callId, ct);
                if (call is { TestMode: null } && !call.Transcript.Any(entry => entry.Source is AgentSources.UserHangup or AgentSources.OutOfCredits or AgentSources.FreeCallOver))
                {
                    await _services.Journal.AddSystemAsync(_callId, "Собеседник положил трубку.", AgentSources.RemoteHangup, ct);
                }
            });
        }

        await DrainJournalAsync();
        _journalQueue.Writer.TryComplete();
        _lifetime.Cancel();
        try
        {
            await Task.WhenAll(_receiveLoop, _tickLoop);
        }
        catch (Exception exception) when (exception is OperationCanceledException or GeminiLiveException)
        {
        }

        if (_gemini is { } gemini)
        {
            await gemini.DisposeAsync();
        }

        CommitTurnUsage();
        _services.Logger.LogInformation(
            "Gemini Live call {CallId} closed: {PromptTokens} prompt tokens, {ResponseTokens} response tokens (audio in {AudioIn}, text in {TextIn}, audio out {AudioOut}, text out {TextOut}).",
            _callId, _promptTokens, _responseTokens, _usage.AudioInput, _usage.TextInput, _usage.AudioOutput, _usage.TextOutput);
        if (_services.RecordUsage is { } record && !_usage.IsEmpty)
        {
            try
            {
                await record(_callId, _usage, CancellationToken.None);
            }
            catch (Exception exception)
            {
                _services.Logger.LogWarning(exception, "Could not save Gemini usage of call {CallId}.", _callId);
            }
        }
        _lifetime.Dispose();
    }

    // ---- helpers ----------------------------------------------------------------------------------------------

    private void CommitTurnUsage()
    {
        if (_turnUsage is not { } turn)
        {
            return;
        }

        _turnUsage = null;
        _usage.AudioInput += turn.AudioInput;
        _usage.TextInput += turn.TextInput;
        _usage.AudioOutput += turn.AudioOutput;
        _usage.TextOutput += turn.TextOutput;
        _promptTokens += turn.AudioInput + turn.TextInput;
        _responseTokens += turn.AudioOutput + turn.TextOutput;
    }

    /// <summary>Tokens of the session so far, turn by turn (for tests and the log).</summary>
    internal GeminiTokenUsage Usage => _usage;

    private async Task SetPhaseAsync(CallPhase phase)
    {
        if (phase == _phase)
        {
            return;
        }

        var previous = _phase;
        _phase = phase;
        _phaseSince = DateTimeOffset.UtcNow;
        var journal = _services.Journal;
        QueueJournal(async ct =>
        {
            if (phase == CallPhase.OnHold)
            {
                await journal.AddSystemAsync(_callId, "Поставили на удержание. Ассистент ждёт на линии.", AgentSources.HoldStart, ct);
            }
            else if (previous == CallPhase.OnHold)
            {
                await journal.AddSystemAsync(_callId, "Удержание закончилось.", AgentSources.HoldEnd, ct);
            }

            await journal.SetAgentStateAsync(_callId, phase, null, updateQuestion: false, ct);
        });
        await Task.CompletedTask;
    }

    private async Task PlayDigitsAsync(string digits)
    {
        // The tones are still made here, for the rehearsal recording and to know how long the digits take.
        var generated = DtmfTones.Generate(digits);
        Recording?.AddAgent(generated);
        var now = DateTimeOffset.UtcNow;
        var from = _playbackEndsAt > now ? _playbackEndsAt : now;
        _playbackEndsAt = from + TimeSpan.FromSeconds(generated.Length / 8000.0);
        // While the digits play, nothing may send "clear": it would drop the ones not yet played.
        _tonesUntil = _playbackEndsAt;
        // Twilio plays real DTMF (Media Streams "dtmf" message): menus did not recognise tones mixed into our audio.
        await SendToPhoneAsync(MediaStreamProtocol.Dtmf(_streamSid, digits.Replace('W', 'w')));

        _quietSince = DateTimeOffset.UtcNow;
    }

    private async Task FlushLinesLockedAsync()
    {
        await _gate.WaitAsync();
        try
        {
            FlushLines();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void FlushLines()
    {
        FlushRemoteLine();
        FlushAssistantLine(interrupted: false);
    }

    private void FlushRemoteLine()
    {
        var text = _remoteLine.ToString().Trim();
        _remoteLine.Clear();
        if (text.Length == 0)
        {
            return;
        }

        Remember("Other side: " + text);
        CheckWrittenLanguage();

        var journal = _services.Journal;
        QueueJournal(async ct =>
        {
            var entry = await journal.AddRemoteAsync(_callId, text, ct);
            var call = await journal.GetCallAsync(_callId, ct);
            if (entry is null || call is null)
            {
                return;
            }

            // Translation (and reply suggestions in manual mode) are slow: they must not hold up the next line.
            _ = Task.Run(async () =>
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                    var annotation = await _services.Brain.AnnotateAsync(call, text, withSuggestions: !call.AutoPilot, timeout.Token);
                    await journal.AnnotateRemoteAsync(_callId, entry.Id, annotation, !call.AutoPilot, timeout.Token);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _services.Logger.LogWarning(exception, "Could not translate remote speech for call {CallId}.", _callId);
                }
                catch (OperationCanceledException)
                {
                }
            }, CancellationToken.None);
        });
    }

    private void Remember(string line)
    {
        lock (_history)
        {
            _history.Add(line);
            if (_history.Count > 30)
            {
                _history.RemoveAt(0);
            }
        }
    }

    private void FlushAssistantLine(bool interrupted)
    {
        var (text, spoken) = SplitSpokenTool(_assistantLine.ToString().Trim());
        if (IsSilenceMarker(text))
        {
            text = "";
        }

        _assistantLine.Clear();
        if (spoken is not null)
        {
            _spokenTools.Enqueue(spoken);
        }

        if (text.Length == 0)
        {
            return;
        }

        _introduced |= !interrupted;
        Remember("You: " + text + (interrupted ? " (cut off)" : ""));
        CheckWrittenLanguage();
        var journal = _services.Journal;
        QueueJournal(async ct =>
        {
            var entry = await journal.RecordSpokenAsync(_callId, text, AgentSources.Autopilot, ct);
            if (entry is null)
            {
                return;
            }

            if (interrupted)
            {
                await journal.MarkInterruptedAsync(_callId, null, ct);
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                    var call = await journal.GetCallAsync(_callId, timeout.Token);
                    if (call is null)
                    {
                        return;
                    }

                    AiConversationService.CountFor(_callId);
                    var translation = await _services.Brain.TranslateAsync(text, call.UserLanguage, timeout.Token);
                    if (!string.IsNullOrWhiteSpace(translation) && translation != text)
                    {
                        await journal.SetTranslationAsync(_callId, entry.Id, translation, timeout.Token);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _services.Logger.LogWarning(exception, "Could not translate assistant speech for call {CallId}.", _callId);
                }
                catch (OperationCanceledException)
                {
                }
            }, CancellationToken.None);
        });
    }

    private void QueueJournal(Func<CancellationToken, Task> work) => _journalQueue.Writer.TryWrite(work);

    private async Task RunJournalAsync()
    {
        // Not tied to the call's lifetime: the last lines are written even while the bridge shuts down.
        await foreach (var work in _journalQueue.Reader.ReadAllAsync())
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await work(timeout.Token);
            }
            catch (Exception exception)
            {
                _services.Logger.LogWarning(exception, "Could not update the transcript of call {CallId}.", _callId);
            }
        }
    }

    private async Task DrainJournalAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_journalQueue.Writer.TryWrite(_ => { done.TrySetResult(); return Task.CompletedTask; }))
        {
            return;
        }

        await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(10)));
    }

    /// <summary>Waits until every transcript update queued so far has been written. For tests.</summary>
    internal Task FlushJournalForTestsAsync() => DrainJournalAsync();

    private async Task PublishPartialAsync(string text)
    {
        try
        {
            await _services.PublishRemotePartial(_callId, text, _lifetime.Token);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
        }
        catch (Exception exception)
        {
            _services.Logger.LogDebug(exception, "Live words for call {CallId} were not published.", _callId);
        }
    }

    private async Task SendToGeminiAsync(string json)
    {
        var gemini = _gemini;
        if (gemini is null || !_ready || _disposed)
        {
            return;
        }

        try
        {
            await gemini.SendAsync(json, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (GeminiLiveException exception)
        {
            // The receive loop notices the broken session and resumes or ends the call.
            _services.Logger.LogDebug("Gemini Live send for call {CallId} failed: {Error}", _callId, exception.Message);
        }
    }

    private async Task SendToPhoneAsync(byte[] message)
    {
        try
        {
            await _phone.SendAsync(message, _lifetime.Token);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or System.Net.WebSockets.WebSocketException)
        {
        }
    }

    private static string Describe(Exception exception) =>
        exception is GeminiLiveException ? exception.Message : exception.GetType().Name;
}
