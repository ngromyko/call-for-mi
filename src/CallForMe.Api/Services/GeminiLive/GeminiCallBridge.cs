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

/// <summary>How the phone side of a call went away.</summary>
public enum LineEnd
{
    /// <summary>Twilio sent "stop": the call is over on the phone side.</summary>
    Stopped,
    /// <summary>The socket closed or broke without a "stop".</summary>
    Lost,
    /// <summary>This server is shutting down (a deploy).</summary>
    ServerStopping
}

/// <summary>
/// One live call on the Gemini Live engine: phone audio in both directions between the carrier's media stream and a
/// Gemini Live session, plus everything the text engine does around the voice: transcript with translations,
/// questions to the user, keypad, hang-up, silence checks and time limits.
/// Audio never waits on the database: transcript writes go through an ordered queue of their own.
/// </summary>
public sealed class GeminiCallBridge : IAsyncDisposable
{
    private const string HangupMark = "hangup";
    // Sent once with nothing to play before it: Twilio returns it at once, which shows how far away Twilio is.
    private const string RoundTripMark = "round-trip";
    private long _roundTripSentTicks;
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
    private readonly Downsampler24To8 _downsampler = new();
    // The line's 8 kHz is raised to 16 kHz for the model unless the options ask for it as it is.
    private readonly Upsampler8To16? _upsampler;
    private readonly int _inputRate;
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
    // Answers to the functions that do not hold the model up, kept until its turn is over: only then is it known
    // whether the turn said anything. A turn that only called a function is answered so that the model goes on and
    // speaks; one that spoke is answered silently, or the model answers the same words twice.
    private readonly List<(GeminiFunctionCall Call, string Result, bool Speak, DateTimeOffset At)> _toolAnswers = [];
    private long _textSentTicks;
    private static readonly TimeSpan LoneSoundAtMost = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ToolAnswerWait = TimeSpan.FromSeconds(2);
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
    // The other side said something and the assistant has not started to speak since.
    private bool _unanswered;
    private DateTimeOffset _soundFrom = DateTimeOffset.MinValue;
    // The server's own voice detection on the other side's audio, once it has reported any: it tells speech from the
    // steady noise of a line, which the sound level cannot (on a noisy line the level never drops).
    private bool _voiceReported;
    private bool _remoteSpeaking;
    private DateTimeOffset _speechFrom = DateTimeOffset.MinValue;
    private DateTimeOffset _speechEndedAt = DateTimeOffset.MinValue;
    // People talking quietly in the room behind the other side kept the server "hearing speech" for 6 to 11 s after
    // a short "Hello?", and the model waited all that time: two of a paying client's four calls opened that way, and
    // one person hung up. A second of nothing on the line under the server's "speech" and it is told the audio has
    // paused, as the API asks of a client whose audio stops; once per piece of speech.
    private static readonly TimeSpan QuietUnderSpeech = TimeSpan.FromSeconds(1);
    private bool _pauseSent;
    // The turn under way: whether it carried speech, was talked over.
    private bool _turnHadAudio;
    private bool _turnCut;
    // The last turn ended without a word (often only report_line): no answer to the words before it is on the way.
    private bool _passed;
    /// <summary>When things happened on this call, without any of its words.</summary>
    public CallTrace Trace { get; }
    // When the first sentence has been played to the end; null until it was said without being cut off.
    private DateTimeOffset? _firstSentenceEndsAt;
    private static readonly TimeSpan FirstSentenceLimit = TimeSpan.FromSeconds(8);
    private DateTimeOffset _turnSpeaksSince = DateTimeOffset.MinValue;
    // The reply under way as the line plays it: when its first sound started playing and how much has been sent.
    // Gemini can send a reply faster than it plays, so a reply cut off was heard only up to here.
    private DateTimeOffset _turnPlaysFrom = DateTimeOffset.MinValue;
    private double _turnAudioSeconds;
    // The words of the last reply, for when its tail is talked over after the model has finished the turn.
    private string _lastReply = "";
    // What the other side said over the first sentence. The model gets it once the sentence is out.
    private readonly List<(DateTimeOffset At, int Level, bool Sound, byte[] Pcm)> _heldSpeech = [];
    private const int MaxHeldSpeechSeconds = 8;
    // The assistant's own voice coming back on the line is kept from the model (and from every check on the line).
    private readonly EchoGuard _echo = new();
    // When the model put a question to its client, until the client answers: the other side was told to wait, so
    // quiet on the line then is not a lost line.
    private long _clientAskedTicks;
    private bool _echoKnown;
    // Said early in the first sentence and followed by this much quiet: they went on listening, and the rest of the
    // sentence was their answer. Passing a stale "halo?" on made the model answer it over their reply.
    private static readonly TimeSpan HeldSpeechStale = TimeSpan.FromMilliseconds(2500);
    // A sound of the other side that began while the assistant was not speaking, and when. A short "mhm" or "tak"
    // is often neither detected as speech nor transcribed by the server, and the call then sat in silence until
    // the ten-second check.
    private long _loneSoundTicks;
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
        _inputRate = services.Options.InputSampleRate == GeminiLiveProtocol.PhoneSampleRate ? GeminiLiveProtocol.PhoneSampleRate : 16000;
        _upsampler = _inputRate == 16000 ? new Upsampler8To16() : null;
    }

    /// <summary>How the phone side went away; set by the media stream handler before the bridge is disposed.</summary>
    public LineEnd LineEnd { get; set; } = LineEnd.Stopped;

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
        var level = EchoGuard.Level(samples);
        // Nothing but our own voice coming back: silence, for the model and for everything that listens to the line.
        var echo = _echo.Heard(now, samples);
        if (_echo.On != _echoKnown)
        {
            _echoKnown = _echo.On;
            Trace.Add(now, _echoKnown
                ? $"line: returns the assistant's own voice {_echo.DelayMs} ms later at {_echo.Gain * 100:0}% of its level; that sound is kept from the model"
                : "line: the assistant's voice no longer comes back");
        }

        if (echo)
        {
            samples = new short[samples.Length];
        }

        var sound = !echo && IsSound(samples);
        var heldBack = SayingFirstSentence(now);
        Trace.Line(now, sound, heldBack);
        if (sound)
        {
            if (now - LastRemoteSound > TimeSpan.FromSeconds(1))
            {
                _soundFrom = now;
                // Over the assistant's own speech the server's barge-in decides; a sound into silence is watched here.
                Interlocked.Exchange(ref _loneSoundTicks, heldBack || now < _playbackEndsAt ? 0 : now.UtcTicks);
            }

            Interlocked.Exchange(ref _lastRemoteSoundTicks, now.UtcTicks);
        }

        var pcm = Pcm16.ToBytes(_upsampler is null ? samples : _upsampler.Process(samples));
        // Hold music, menus and voicemail greetings are not the person: their "words" once read as English. Music
        // the model did not report as hold was read as English too, twice in a row, and the call went on in English:
        // once the server tells speech from other sound, only what it calls speech is checked.
        if (_probing && _phase is not (CallPhase.OnHold or CallPhase.Menu or CallPhase.Voicemail))
        {
            Probe(pcm, sound && (!_voiceReported || _remoteSpeaking));
        }

        if (heldBack)
        {
            // "Halo?", "Dobry" over the first sentence cut it off again and again, and people hung up without having
            // heard who is calling. Until it is out the model gets silence, so it finishes. What was said meanwhile
            // is kept and passed on right after: a question asked over the sentence was otherwise never answered.
            if ((sound || _heldSpeech.Count > 0) && _heldSpeech.Count < MaxHeldSpeechSeconds * 50)
            {
                _heldSpeech.Add((now, level, sound, pcm));
            }

            pcm = new byte[pcm.Length];
        }

        var gemini = _gemini;
        if (_ready && gemini is not null && _remoteSpeaking && !_pauseSent && !sound && !heldBack &&
            LastRemoteSound >= _speechFrom.AddSeconds(-1) && now - LastRemoteSound >= QuietUnderSpeech)
        {
            _pauseSent = true;
            Trace.Add(now, $"line: quiet for {Seconds((now - LastRemoteSound).TotalSeconds)} s while the server still hears speech; told it the audio has paused");
            await SendToGeminiAsync(GeminiLiveProtocol.AudioStreamEnd());
        }

        if (!_ready || gemini is null)
        {
            _earlyAudio.Enqueue(pcm);
            while (_earlyAudio.Count > MaxEarlyAudioChunks && _earlyAudio.TryDequeue(out _))
            {
            }

            return;
        }

        if (!heldBack && _heldSpeech.Count > 0)
        {
            // The sentence may have been half over before its echo was recognised: what was kept is judged again.
            var held = _heldSpeech.Select(frame => frame.Sound && _echo.IsEcho(frame.At, frame.Level)
                ? (frame.At, Sound: false, Pcm: new byte[frame.Pcm.Length])
                : (frame.At, frame.Sound, frame.Pcm)).ToList();
            _heldSpeech.Clear();
            var lastSound = held.LastOrDefault(frame => frame.Sound).At;
            if (lastSound == default)
            {
                Trace.Add(now, "line: only the assistant's own voice came back over the first sentence");
            }
            else if (now - lastSound > HeldSpeechStale)
            {
                Trace.Add(now, "line: what was said early in the first sentence is not passed on");
            }
            else
            {
                Trace.Add(now, $"line: {Seconds(held.Count / 50.0)} s said over the first sentence go to the model");
                // In pieces of a second: one message per piece, like the audio held while the session was opening.
                foreach (var piece in held.Chunk(50))
                {
                    await SendToGeminiAsync(GeminiLiveProtocol.Audio(piece.SelectMany(frame => frame.Pcm).ToArray(), _inputRate));
                }
            }
        }

        await SendToGeminiAsync(GeminiLiveProtocol.Audio(pcm, _inputRate));
    }

    private static string Seconds(double seconds) => seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    private bool SayingFirstSentence(DateTimeOffset now) =>
        _phase is not (CallPhase.Menu or CallPhase.Voicemail) && now - _turnSpeaksSince < FirstSentenceLimit &&
        (_firstSentenceEndsAt is { } end ? now < end : _generating || now < _playbackEndsAt);

    public async Task OnPhoneMarkAsync(string? name)
    {
        if (name == RoundTripMark && Interlocked.Exchange(ref _roundTripSentTicks, 0) is > 0 and var sent)
        {
            // Every reply crosses this distance twice more than a rehearsal shows: their words to us, ours to them.
            var now = DateTimeOffset.UtcNow;
            Trace.Add(now, $"line: a round trip to Twilio takes {(now.UtcTicks - sent) / TimeSpan.TicksPerMillisecond} ms");
            return;
        }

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
        await TextAsync($"[the other side pressed {digit} on their keypad]");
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
        Trace.Add(DateTimeOffset.UtcNow, "note to the model: a message typed by the client");
        Interlocked.Exchange(ref _clientAskedTicks, 0);
        _nudges = 0;
        await TextAsync(note);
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
        await TextAsync("[Your client typed the requested code; its keypad tones are playing on the line now. Say nothing and listen to what the line says next.]");
    }

    public Task AutoPilotChangedAsync(bool enabled, CancellationToken cancellationToken) =>
        TextAsync(enabled
            ? "[SYSTEM] Your client switched autopilot on: from now on handle the call yourself, following the goal."
            : "[SYSTEM] Your client switched to MANUAL MODE: do not answer questions on your own any more. Say a short holding phrase when needed and wait for [USER] messages, then say what they tell you.");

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

        Trace.Add(DateTimeOffset.UtcNow, "gemini: session dropped, resuming");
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
            _callId, guess?.Code ?? "unknown", guess is { Sure: false } ? " (not sure)" : "", watch.ElapsedMilliseconds, audio.Length / (2.0 * _inputRate));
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
                    _echo.Dropped(DateTimeOffset.UtcNow);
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
        _unanswered = false;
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
            Trace.Add(now, "gemini: session ready");
            if (!_anyAgentAudio && Interlocked.CompareExchange(ref _roundTripSentTicks, DateTimeOffset.UtcNow.UtcTicks, 0) == 0)
            {
                await SendToPhoneAsync(MediaStreamProtocol.Mark(_streamSid, RoundTripMark));
            }
            if (_afterSetupNote is { } note)
            {
                _afterSetupNote = null;
                await NoteAsync(note, now);
            }

            while (_earlyAudio.TryDequeue(out var early))
            {
                await SendToGeminiAsync(GeminiLiveProtocol.Audio(early, _inputRate));
            }
        }

        if (message.WaitingForInput)
        {
            Trace.Add(now, "gemini: waits for more words");
        }

        string? cutNote = null;
        bool? turnSpoke = null;
        await _gate.WaitAsync(_lifetime.Token);
        try
        {
            if (message.VoiceActivity is { } activity)
            {
                var starts = activity == GeminiLiveProtocol.VoiceStarts;
                if (starts || activity == GeminiLiveProtocol.VoiceEnds)
                {
                    Trace.Add(now, starts ? "gemini hears: speech starts" : "gemini hears: speech ends");
                    _voiceReported = true;
                    _remoteSpeaking = starts;
                    _pauseSent = false;
                    if (!starts)
                    {
                        _speechEndedAt = now;
                    }
                    else if (now - _speechEndedAt > TimeSpan.FromSeconds(1))
                    {
                        _speechFrom = now;
                    }
                }
            }

            if (message.InputTranscription is { Length: > 0 } heard)
            {
                // The other side talks while the end of a finished reply is still playing. Gemini will not report
                // that as an interruption (its turn is over), so stop the line here, as Twilio would on barge-in.
                if (!_generating && now + TimeSpan.FromMilliseconds(300) < _playbackEndsAt && now >= _tonesUntil && heard.Any(char.IsLetter))
                {
                    var played = PlayedSeconds(now);
                    var heardPart = HeardPart(_lastReply, played, _turnAudioSeconds);
                    Trace.Add(now, $"assistant: talked over after {Seconds(played)} s of {Seconds(_turnAudioSeconds)} s");
                    _playbackEndsAt = now;
                    cutNote = CutOffNote(heardPart, byMessage: false);
                    await SendToPhoneAsync(MediaStreamProtocol.Clear(_streamSid));
                    Recording?.DropQueuedAgent();
                    _echo.Dropped(now);
                    QueueJournal(ct => _services.Journal.MarkInterruptedAsync(_callId, heardPart, ct));
                }

                _remoteLine.Append(heard);
                Trace.Add(now, $"words back: {heard.Trim().Length} characters");
                _unanswered = true;
                _passed = false;
                Interlocked.Exchange(ref _loneSoundTicks, 0);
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
                    _turnPlaysFrom = _playbackEndsAt > now ? _playbackEndsAt : now;
                    _turnAudioSeconds = 0;
                    Trace.Add(now, "assistant: starts speaking");
                    _unanswered = false;
                    Interlocked.Exchange(ref _loneSoundTicks, 0);
                    if (_phase == CallPhase.Connecting)
                    {
                        // The model reports menus, hold and voicemail; a person who picked up it simply talks to.
                        await SetPhaseAsync(CallPhase.Talking);
                    }
                }

                _generating = true;
                _turnHadAudio = true;
            }

            foreach (var chunk in message.Audio)
            {
                var muLaw = MuLaw.Encode(_downsampler.ProcessBytes(chunk));
                if (muLaw.Length > 0)
                {
                    await SendToPhoneAsync(MediaStreamProtocol.Media(_streamSid, muLaw));
                    var played = MuLaw.Decode(muLaw);
                    Recording?.AddAgent(played);
                    var from = _playbackEndsAt > now ? _playbackEndsAt : now;
                    _echo.Played(from, played);
                    _playbackEndsAt = from + TimeSpan.FromSeconds(muLaw.Length / 8000.0);
                    _turnAudioSeconds += muLaw.Length / 8000.0;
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

            if (message.Interrupted && _hangupRequested)
            {
                // The call is ending: what the assistant still says is its goodbye or the message it leaves, and
                // what interrupts it is a voicemail beep or a "bye" said over it. A voicemail message was cut at its
                // second word this way and the line closed at once. All that came is played, then the call ends.
                Trace.Add(now, "assistant: spoken over while the call is ending; what came is played to the end");
                FlushAssistantLine(interrupted: false);
                _generating = false;
                await SendHangupMarkIfDueAsync();
            }
            else if (message.Interrupted)
            {
                // The other side talked over the assistant: drop the rest of what Twilio still has queued, unless
                // keypad tones are among it.
                if (now >= _tonesUntil)
                {
                    await SendToPhoneAsync(MediaStreamProtocol.Clear(_streamSid));
                    Recording?.DropQueuedAgent();
                    _echo.Dropped(now);
                }

                _playbackEndsAt = now;
                // A message of ours just went to the model and the server hears no voice: the message cut the reply.
                var byMessage = _voiceReported && !_remoteSpeaking &&
                                DateTimeOffset.UtcNow.UtcTicks - Interlocked.Read(ref _textSentTicks) < TimeSpan.TicksPerSecond;
                if (_turnHadAudio)
                {
                    // The server keeps everything it has sent as said. The line had played only part of it.
                    var played = PlayedSeconds(now);
                    var heardPart = HeardPart(_assistantLine.ToString(), played, _turnAudioSeconds);
                    Trace.Add(now, $"assistant: cut off after {Seconds(played)} s of {Seconds(_turnAudioSeconds)} s{(byMessage ? " by a message to the model" : "")}");
                    cutNote = CutOffNote(heardPart, byMessage);
                    FlushAssistantLine(interrupted: true, heardPart);
                }
                else
                {
                    Trace.Add(now, "assistant: cut off before a word");
                    FlushAssistantLine(interrupted: true);
                }

                _generating = false;
                _turnCut = true;
                // Whatever they said over it, they have not heard the reply.
                _unanswered |= !byMessage;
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
                    : "turn over: nothing said");
                if (_turnHadAudio && !_turnCut)
                {
                    _firstSentenceEndsAt ??= _playbackEndsAt;
                    // Words that came in while a reply was being made were heard before it: they are answered.
                    _unanswered = false;
                }

                turnSpoke = _turnHadAudio;
                // A turn cut off before its first word is not a choice to stay silent.
                _passed = !_turnHadAudio && !_turnCut;
                _turnHadAudio = false;
                _turnCut = false;
                await SendHangupMarkIfDueAsync();
            }
        }
        finally
        {
            _gate.Release();
        }

        if (cutNote is not null)
        {
            await NoteAsync(cutNote, now);
        }

        foreach (var call in message.FunctionCalls)
        {
            await HandleToolAsync(call);
        }

        if (turnSpoke is { } spoke)
        {
            await SendToolAnswersAsync(spoke, now);
        }

        while (_spokenTools.TryDequeue(out var spoken))
        {
            _services.Logger.LogWarning("Gemini said {Tool} aloud on call {CallId} instead of calling it; carried out.", spoken.Name, _callId);
            await HandleToolAsync(spoken, respond: false);
            if (spoken.Name != GeminiCallTools.EndCall)
            {
                await TextAsync($"[{spoken.Name} was carried out. Call functions as functions; never say their names aloud.]");
            }
        }
    }

    private async Task HandleToolAsync(GeminiFunctionCall call, bool respond = true)
    {
        var journal = _services.Journal;
        string result;
        // The model should say something after this function when its turn held nothing but the call.
        var speak = false;
        var afterTurn = false;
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
                Interlocked.CompareExchange(ref _clientAskedTicks, DateTimeOffset.UtcNow.UtcTicks, 0);
                _nudges = 0;
                result = "The question is on your client's screen. If you have not told the other side yet, tell them briefly, in the language of the call, that you are checking with your client; then wait for the [USER] answer.";
                speak = true;
                afterTurn = true;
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
                speak = true;
                afterTurn = true;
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

                afterTurn = true;
                speak = _phase == CallPhase.Talking;
                result = speak ? "Noted. If you have not answered the person yet, answer them now." : "Noted.";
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

        if (!respond)
        {
            return;
        }

        if (afterTurn)
        {
            lock (_toolAnswers)
            {
                _toolAnswers.Add((call, result, speak, DateTimeOffset.UtcNow));
            }

            return;
        }

        await SendToGeminiAsync(GeminiLiveProtocol.ToolResponse(call.Id, call.Name, result, "SILENT"));
    }

    /// <param name="turnSpoke">The turn that called the functions also said something.</param>
    /// <param name="olderThan">Only answers waiting at least this long (no end of turn came for them).</param>
    private async Task SendToolAnswersAsync(bool turnSpoke, DateTimeOffset now, TimeSpan olderThan = default)
    {
        List<(GeminiFunctionCall Call, string Result, bool Speak, DateTimeOffset At)> due;
        lock (_toolAnswers)
        {
            due = _toolAnswers.Where(item => now - item.At >= olderThan).ToList();
            _toolAnswers.RemoveAll(item => now - item.At >= olderThan);
        }

        foreach (var (call, result, speak, _) in due)
        {
            // Only a person is owed words. To a menu or a recording the model, made to go on, said its own
            // instruction aloud ("I say nothing and wait for the code").
            var goOn = speak && !turnSpoke && _phase == CallPhase.Talking;
            if (goOn)
            {
                // The answer is on its way: the half-second check for a turn without words would ask for it twice.
                _passed = false;
            }

            Trace.Add(now, $"function answered: {call.Name}, {(goOn ? "the model goes on" : "silently")}");
            await SendToGeminiAsync(GeminiLiveProtocol.ToolResponse(call.Id, call.Name, result, goOn ? "WHEN_IDLE" : "SILENT"));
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
            return;
        }

        if (!_generating)
        {
            // A function called after its turn had already ended gets no end of turn of its own.
            await SendToolAnswersAsync(turnSpoke: false, now, ToolAnswerWait);
        }

        if (note is not null)
        {
            await NoteAsync(note, now);
        }
    }

    /// <summary>A bracketed note to the model about the line. Every one is on the call's timeline.</summary>
    private Task NoteAsync(string note, DateTimeOffset now)
    {
        Trace.Add(now, "note to the model: " + CallTrace.Subject(note));
        return TextAsync(note);
    }

    /// <summary>
    /// Text for the model. It stops the model's speech just as a voice on the line does, and the server reports
    /// that as an interruption too: the moment is kept to tell the two apart.
    /// </summary>
    private Task TextAsync(string text)
    {
        Interlocked.Exchange(ref _textSentTicks, DateTimeOffset.UtcNow.UtcTicks);
        return SendToGeminiAsync(GeminiLiveProtocol.Text(text));
    }

    private double PlayedSeconds(DateTimeOffset now) => Math.Clamp((now - _turnPlaysFrom).TotalSeconds, 0, _turnAudioSeconds);

    /// <summary>
    /// The part of a reply the line had played when the other side talked over it, cut at a word. Null when nearly
    /// all of it was played, empty when nothing was.
    /// </summary>
    internal static string? HeardPart(string reply, double playedSeconds, double sentSeconds)
    {
        reply = reply.Trim();
        if (reply.Length == 0 || sentSeconds <= 0 || playedSeconds >= sentSeconds * 0.9)
        {
            return null;
        }

        var cut = (int)(reply.Length * Math.Max(0, playedSeconds) / sentSeconds);
        while (cut > 0 && !char.IsWhiteSpace(reply[cut]))
        {
            cut--;
        }

        return reply[..cut].TrimEnd();
    }

    private static string? CutOffNote(string? heardPart, bool byMessage) => heardPart switch
    {
        null => null,
        "" when byMessage => "[The message above stopped your last reply before the other side heard any of it. Do what the message says.]",
        _ when byMessage => $"[The message above stopped your last reply. The other side heard only this much of it: \"{heardPart}\" Do what the message says.]",
        "" => "[The other side started talking before your last reply reached them. They heard none of it. Answer what they say now; " +
              "what you were saying is still unsaid. If they say nothing more, say it again.]",
        _ => $"[The other side talked over your last reply. They heard only this much of it: \"{heardPart}\" The rest did not reach them. " +
             "Answer what they say now, then say what they missed if it still matters. If they say nothing more, go on from where you were cut off.]"
    };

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
        var lastSound = LastRemoteSound;
        // When the other side last spoke and since when: by the server's voice detection when it reports one.
        // On hold the music is what is heard: nobody is waiting for an answer while it plays.
        var lastVoice = !_voiceReported || _phase == CallPhase.OnHold ? lastSound : _remoteSpeaking ? now : _speechEndedAt;
        var voiceFrom = _voiceReported ? _speechFrom : _soundFrom;
        // Someone spoke, the line went quiet and no answer has begun. The model decides by itself whether a voice is a
        // person or a recording, and has left a receptionist saying "Halo?" until she hung up. Before any conversation
        // a longer piece of speech is a recording; what is left the model judges again. One note for each thing said.
        // Once the model has ended its turn without a word, waiting longer only lets that person hang up.
        var quiet = now - (lastVoice > _lastRemoteWordAt ? lastVoice : _lastRemoteWordAt);
        var due = quiet >= TimeSpan.FromMilliseconds(_passed && _phase != CallPhase.OnHold ? 500 : options.AnswerNudgeMs);
        if (_unanswered && options.AnswerNudgeMs > 0 && due &&
            (_phase == CallPhase.Talking || lastVoice - voiceFrom < TimeSpan.FromSeconds(5)) && now >= _playbackEndsAt && now >= _tonesUntil &&
            _phase is not (CallPhase.Menu or CallPhase.Voicemail))
        {
            _unanswered = false;
            _quietSince = now;
            if (Interlocked.Read(ref _clientAskedTicks) > 0)
            {
                return "[The other side spoke while you wait for your client's answer, and you have not answered them. " +
                       "If they only agreed to wait, stay silent. Otherwise answer in a few words: " +
                       "your client's answer has not come yet, so do not say that it is coming.]";
            }

            return "[Someone on the line spoke and is waiting, and you have not answered. If it was a recording, or they asked you to wait, stay silent. " +
                   (_firstSentenceEndsAt is null
                       ? "Otherwise answer now, starting with your first sentence.]"
                       : "Otherwise answer now in a few words and go on. They have already heard who is calling: do not introduce yourself again.]");
        }

        // A sound into the silence after the assistant's words, quiet again, and neither words nor a reply came of it.
        // Only a short one: seconds of sound with no words in it are music or noise, not an "mhm".
        var loneSound = Interlocked.Read(ref _loneSoundTicks);
        if (loneSound != 0 && lastSound - _soundFrom > LoneSoundAtMost)
        {
            Interlocked.Exchange(ref _loneSoundTicks, loneSound = 0);
        }

        if (loneSound != 0 && !_unanswered && !_remoteSpeaking && _phase == CallPhase.Talking && options.AnswerNudgeMs > 0 &&
            now - lastSound >= TimeSpan.FromMilliseconds(options.AnswerNudgeMs) && now >= _playbackEndsAt && now >= _tonesUntil)
        {
            Interlocked.Exchange(ref _loneSoundTicks, 0);
            _quietSince = now;
            return "[The other side made a short sound that was not made out, perhaps \"mhm\" or \"yes\", and the line is quiet again. " +
                   "If you were waiting for them, take it as a sign to go on: continue in a few words, without introducing yourself again.]";
        }

        if (!_openingNudged && !_anyRemote && !_anyAgentAudio &&
            now - _connectedAt >= TimeSpan.FromMilliseconds(options.OpeningDelayMs) &&
            now - lastVoice >= TimeSpan.FromMilliseconds(1500))
        {
            _openingNudged = true;
            _quietSince = now;
            return "[The call was just answered and someone may be waiting on the line. Say your first sentence now.]";
        }

        // Hold means music or announcements. A line on "hold" that has been dead silent for long is more likely
        // a line nobody is on: it gets the checks too, and the model can say goodbye instead of waiting 25 minutes.
        var silentHold = _phase == CallPhase.OnHold && now - lastSound >= SilentHoldAfter && now - _phaseSince >= SilentHoldAfter;
        if (!(_anyRemote || _anyAgentAudio) || (_phase == CallPhase.OnHold && !silentHold) || _nudges >= options.MaxSilenceNudges ||
            now - _lastRemoteWordAt < TimeSpan.FromMilliseconds(900))
        {
            return null;
        }

        // Nobody has said a word since the pickup: an empty line is left after two checks, not a minute later.
        var patience = TimeSpan.FromSeconds(options.SilenceNudgeSeconds * (_anyRemote ? _nudges + 1 : 1));
        // Music or an announcement on the line is not silence: no "can you hear me?" while the caller is on hold,
        // whether the model has reported the hold or not. So this check goes by the sound on the line, not by the
        // server's voice detection, which takes music for nothing at all.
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
        var last = _nudges >= options.MaxSilenceNudges || (!_anyRemote && _nudges >= 2);
        if (silentHold)
        {
            return $"[The line has been completely silent for over {(int)(now - lastSound).TotalSeconds} seconds: no music, no voice. " +
                   "Ask once whether anyone is there; if nobody answers, say goodbye and call end_call.]";
        }

        // The quiet is our own doing: the other side was asked to wait while the client answers. They are told
        // that it takes a little longer, and are not kept on a silent line for good.
        if (Interlocked.Read(ref _clientAskedTicks) is > 0 and var asked)
        {
            return last
                ? $"[Your client has not answered for about {(now.UtcTicks - asked) / TimeSpan.TicksPerSecond} seconds. Do not keep the other side waiting any longer: " +
                  "tell them you could not get the answer right now, settle what can be settled without it, then say goodbye and call end_call.]"
                : "[Your client has not answered yet, and the other side is waiting for you in silence. " +
                  "Tell them in a few words that you are still waiting for the answer. Do not ask whether they can hear you.]";
        }

        // Speaking is the rule and waiting the exception: worded the other way round, the model once sat through
        // two of these checks and half a minute of dead air after its own question.
        return $"[Silence for about {(int)patience.TotalSeconds} seconds. Unless the other side asked you to wait, speak now: " +
               "if you were talking to a person, ask briefly whether they can hear you; " +
               "if a menu is waiting for input, choose the best option; if goodbyes have been said, call end_call now." +
               (last ? " This is the last check: if nobody answers, say goodbye and call end_call.]" : "]");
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
        Trace.Add(DateTimeOffset.UtcNow, "call ended by the service: " + source);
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
        Trace.Add(DateTimeOffset.UtcNow, "gemini: session lost for good (" + stage + "), the call is ended");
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
        // The same on the call's timeline: who was talking when the line went away tells a person who hung up on
        // the introduction from one who left after a long silence.
        Trace.Add(closedAt, $"line closed: {(_ended ? "the service ended the call" : LineEnd switch
        {
            LineEnd.Stopped => "Twilio stopped the stream (the other side or the carrier hung up)",
            LineEnd.ServerStopping => "this server was shutting down",
            _ => "the connection to Twilio was lost"
        })}; {(closedAt < _playbackEndsAt ? "the assistant was speaking" : $"the assistant was silent for {Ago(_playbackEndsAt)} s")}, " +
            $"the other side last spoke {Ago(_lastRemoteWordAt)} s ago");
        await FlushLinesLockedAsync();
        if (!_ended)
        {
            // The line went away without the assistant ending it. Twilio's "stop" means the phone side hung up (the
            // user ending the call from the app arrives the same way and is already written down). A socket that
            // just went away is this server restarting or the network, and must not be blamed on the other side.
            var (text, source) = LineEnd switch
            {
                LineEnd.Stopped => ("Собеседник положил трубку.", AgentSources.RemoteHangup),
                LineEnd.ServerStopping => ("Сервис перезапускался, и звонок оборвался.", AgentSources.ServiceRestart),
                _ => ("Связь с телефонной линией оборвалась.", AgentSources.LineLost)
            };
            QueueJournal(async ct =>
            {
                var call = await _services.Journal.GetCallAsync(_callId, ct);
                if (call is { TestMode: null } && !call.Transcript.Any(entry => entry.Source is AgentSources.UserHangup or AgentSources.OutOfCredits or AgentSources.FreeCallOver))
                {
                    await _services.Journal.AddSystemAsync(_callId, text, source, ct);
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

    /// <param name="heardPart">For a reply cut off: what the line had played of it, when that is less than all.</param>
    private void FlushAssistantLine(bool interrupted, string? heardPart = null)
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

        _lastReply = text;
        Remember("You: " + (heardPart is null ? text + (interrupted ? " (cut off)" : "") : heardPart + " (cut off here; the rest was not heard)"));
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
                await journal.MarkInterruptedAsync(_callId, heardPart, ct);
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
