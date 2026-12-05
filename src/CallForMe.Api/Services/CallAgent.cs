using System.Collections.Concurrent;
using System.Threading.Channels;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public enum AgentAction { Say, Wait, Press, Hangup }

public enum RemoteKind { Unknown, Human, Ivr, Hold, Voicemail }

public enum AgentEventKind { RemoteSpeech, ConnectedSilent, Silence }

public sealed record AgentEvent(AgentEventKind Kind, int SilenceSeconds = 0, int Attempt = 0, bool LastChance = false);

public sealed record AgentDecision(AgentAction Action, string Say, string Digits, RemoteKind Kind, string AskUser, string NeedSecret = "", string RemoteName = "", string SpokenLanguage = "");

public sealed record RemoteAnnotation(string Translation, IReadOnlyList<ReplySuggestion> Suggestions);

/// <summary>Transcript "source" codes written by the call agent. The UI localizes system lines by these codes.</summary>
public static class AgentSources
{
    public const string Autopilot = "autopilot";
    public const string Filler = "filler";
    public const string DigitsSent = "dtmf-sent";
    public const string DigitsReceived = "dtmf-received";
    public const string SecretDigits = "dtmf-secret";
    public const string HoldStart = "hold-start";
    public const string HoldEnd = "hold-end";
    public const string HoldTimeout = "hold-timeout";
    public const string Voicemail = "voicemail";
    public const string AgentHangup = "agent-hangup";
    public const string SilenceHangup = "silence-hangup";
    public const string CallTooLong = "call-too-long";
    public const string AiError = "ai-error";
    public const string LanguageSwitch = "language-switch";
}

/// <summary>The language model behind the call.</summary>
public interface ICallBrain
{
    Task<AgentDecision> DecideAsync(CallSession call, AgentEvent agentEvent, CancellationToken cancellationToken);
    Task<RemoteAnnotation> AnnotateAsync(CallSession call, string remoteText, bool withSuggestions, CancellationToken cancellationToken);
    Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken);
    Task<string?> OpeningAsync(CallSession call, CancellationToken cancellationToken);
}

/// <summary>The live phone line (Twilio ConversationRelay socket).</summary>
public interface ICallLine
{
    Task<bool> SendTextAsync(Guid callId, string text, CancellationToken cancellationToken);
    /// <summary>The next thing said on this call cannot be cut off by sound from the other side.</summary>
    void ProtectNextSpeech(Guid callId) { }
    Task<bool> SendDigitsAsync(Guid callId, string digits, CancellationToken cancellationToken);
    Task<bool> SendEndAsync(Guid callId, CancellationToken cancellationToken);
    /// <summary>Switches what the line listens for and speaks in. False when the line cannot switch.</summary>
    Task<bool> SendLanguageAsync(Guid callId, string language, CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>Call storage plus live updates to the user's screen.</summary>
public interface ICallJournal
{
    Task<CallSession?> GetCallAsync(Guid callId, CancellationToken cancellationToken);
    Task<TranscriptEntry?> AddRemoteAsync(Guid callId, string text, CancellationToken cancellationToken);
    Task AnnotateRemoteAsync(Guid callId, Guid entryId, RemoteAnnotation annotation, bool replaceSuggestions, CancellationToken cancellationToken);
    Task<TranscriptEntry?> SayAsync(Guid callId, string spokenText, string? translation, string source, CancellationToken cancellationToken);
    Task SetTranslationAsync(Guid callId, Guid entryId, string translation, CancellationToken cancellationToken);
    Task AddSystemAsync(Guid callId, string text, string source, CancellationToken cancellationToken);
    Task SetAgentStateAsync(Guid callId, CallPhase phase, string? pendingQuestion, bool updateQuestion, CancellationToken cancellationToken);
    /// <summary>Shows (or clears, with null) the request for a secret code the user enters on the keypad.</summary>
    Task SetPendingSecretAsync(Guid callId, string? label, CancellationToken cancellationToken) => Task.CompletedTask;
    /// <summary>Records who is on the line now (null = a new, not yet introduced speaker) and labels their recent lines.</summary>
    Task SetRemoteNameAsync(Guid callId, string? name, CancellationToken cancellationToken) => Task.CompletedTask;
    /// <summary>Records the language the call moved to.</summary>
    Task SetLanguageAsync(Guid callId, string language, CancellationToken cancellationToken) => Task.CompletedTask;
    Task MarkInterruptedAsync(Guid callId, string? heardText, CancellationToken cancellationToken);
}

public interface ICallHangup
{
    Task HangUpAsync(Guid callId, CancellationToken cancellationToken);
}

/// <summary>Owns one <see cref="CallAgentSession"/> per live call.</summary>
public sealed class CallAgentManager(
    ICallBrain brain,
    ICallJournal journal,
    ICallLine line,
    ICallHangup hangup,
    IOptionsMonitor<CallAgentOptions> options,
    ILoggerFactory loggerFactory)
{
    private readonly ConcurrentDictionary<Guid, CallAgentSession> _sessions = new();
    private readonly ConcurrentDictionary<Guid, Task<string?>> _openings = new();
    private readonly ILogger _logger = loggerFactory.CreateLogger<CallAgentManager>();

    /// <summary>Writes the first sentence while the phone is still ringing, so there is no pause after pickup.</summary>
    public void PrepareOpening(CallSession call)
    {
        if (!call.AutoPilot)
        {
            return;
        }

        _openings[call.Id] = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                return await brain.OpeningAsync(call, timeout.Token);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Could not prepare the opening line for call {CallId}.", call.Id);
                return null;
            }
        });
    }

    public CallAgentSession Start(Guid callId)
    {
        _openings.TryRemove(callId, out var opening);
        var session = new CallAgentSession(callId, brain, journal, line, hangup, options.CurrentValue, opening, _logger);
        _sessions.AddOrUpdate(callId, session, (_, previous) =>
        {
            previous.Post(AgentSignal.Stop);
            return session;
        });
        session.Start();
        return session;
    }

    public void Post(Guid callId, AgentSignal signal)
    {
        if (_sessions.TryGetValue(callId, out var session))
        {
            session.Post(signal);
        }
    }

    public void Stop(Guid callId, CallAgentSession session)
    {
        session.Post(AgentSignal.Stop);
        _sessions.TryRemove(new KeyValuePair<Guid, CallAgentSession>(callId, session));
        _openings.TryRemove(callId, out _);
    }
}

public enum AgentSignalKind { Partial, Final, Interrupt, Digit, SecretDigits, OperatorSpoke, UserTurn, Tick, Decided, DecisionFailed, Stop }

public sealed record AgentSignal(AgentSignalKind Kind, string? Text = null, AgentDecision? Decision = null, int Turn = 0)
{
    public static readonly AgentSignal Stop = new(AgentSignalKind.Stop);
    public static readonly AgentSignal Tick = new(AgentSignalKind.Tick);
    public static AgentSignal Partial(string text) => new(AgentSignalKind.Partial, text);
    public static AgentSignal Final(string text) => new(AgentSignalKind.Final, text);
    public static AgentSignal Digit(string digit) => new(AgentSignalKind.Digit, digit);
    /// <summary>A secret code typed by the user: sent to the line as keypad tones, never written anywhere.</summary>
    public static AgentSignal SecretDigits(string digits) => new(AgentSignalKind.SecretDigits, digits);
    public static AgentSignal OperatorSpoke(string text) => new(AgentSignalKind.OperatorSpoke, text);
    public static AgentSignal Interrupted(string? heardText) => new(AgentSignalKind.Interrupt, heardText);
    public static readonly AgentSignal UserTurn = new(AgentSignalKind.UserTurn);
}

/// <summary>
/// Drives one live call. Everything that happens on the line arrives as a signal and is handled on a single loop,
/// so slow AI requests never block listening and stale answers are dropped instead of spoken late.
/// </summary>
public sealed class CallAgentSession
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);

    private readonly Guid _callId;
    private readonly ICallBrain _brain;
    private readonly ICallJournal _journal;
    private readonly ICallLine _line;
    private readonly ICallHangup _hangup;
    private readonly CallAgentOptions _options;
    private readonly Task<string?>? _opening;
    private readonly ILogger _logger;
    private readonly Channel<AgentSignal> _inbox = Channel.CreateUnbounded<AgentSignal>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _lifetime = new();

    private readonly List<string> _pending = [];
    private DateTimeOffset _pendingDueAt;
    private readonly DateTimeOffset _connectedAt = DateTimeOffset.UtcNow;
    private DateTimeOffset _remoteSpeakingAt = DateTimeOffset.MinValue;
    private DateTimeOffset _quietSince;
    private DateTimeOffset _agentQuietAt = DateTimeOffset.MinValue;
    private DateTimeOffset? _hangupAt;
    private DateTimeOffset? _redoAt;
    private DateTimeOffset? _fillerAt;
    private string _hangupSource = AgentSources.AgentHangup;
    private const int MaxLanguageSwitches = 3;
    private int _languageSwitches;
    private CancellationTokenSource? _turnCts;
    private int _turn;
    private bool _deciding;
    private bool _anyRemote;
    private bool _anyAgentSpeech;
    private bool _openingTried;
    private bool _aiErrorReported;
    private bool _secretRequested;
    private string _remoteName = "";
    private RemoteKind _speakerKind = RemoteKind.Unknown;
    private bool _protectNextSpeech;
    private bool _lastSpeechProtected;
    private string _lastSaid = "";
    private DateTimeOffset _lastSaidAt = DateTimeOffset.MinValue;
    private bool _lastSaidCutOff;
    private bool _ended;
    private int _nudges;
    private CallPhase _phase = CallPhase.Connecting;
    private DateTimeOffset _phaseSince = DateTimeOffset.UtcNow;

    internal CallAgentSession(
        Guid callId,
        ICallBrain brain,
        ICallJournal journal,
        ICallLine line,
        ICallHangup hangup,
        CallAgentOptions options,
        Task<string?>? opening,
        ILogger logger)
    {
        _callId = callId;
        _brain = brain;
        _journal = journal;
        _line = line;
        _hangup = hangup;
        _options = options;
        _opening = opening;
        _logger = logger;
        _quietSince = _connectedAt;
    }

    public Task Completion { get; private set; } = Task.CompletedTask;

    public void Post(AgentSignal signal) => _inbox.Writer.TryWrite(signal);

    internal void Start()
    {
        Completion = Task.Run(RunAsync);
        _ = Task.Run(async () =>
        {
            try
            {
                using var timer = new PeriodicTimer(TickInterval);
                while (await timer.WaitForNextTickAsync(_lifetime.Token))
                {
                    Post(AgentSignal.Tick);
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    private async Task RunAsync()
    {
        try
        {
            await foreach (var signal in _inbox.Reader.ReadAllAsync(_lifetime.Token))
            {
                try
                {
                    await HandleAsync(signal);
                }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Call agent failed to handle {Signal} for call {CallId}.", signal.Kind, _callId);
                }

                if (_ended)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            CancelTurn();
            _lifetime.Cancel();
        }
    }

    private async Task HandleAsync(AgentSignal signal)
    {
        var now = DateTimeOffset.UtcNow;
        var ct = _lifetime.Token;
        switch (signal.Kind)
        {
            case AgentSignalKind.Stop:
                _ended = true;
                break;

            case AgentSignalKind.Partial:
                _remoteSpeakingAt = now;
                _quietSince = now;
                break;

            case AgentSignalKind.Final:
                if (string.IsNullOrWhiteSpace(signal.Text))
                {
                    break;
                }

                _anyRemote = true;
                _quietSince = now;
                _nudges = 0;
                _redoAt = null;
                _fillerAt = null;
                _pending.Add(signal.Text.Trim());
                _pendingDueAt = now.AddMilliseconds(_options.ReplyDebounceMs);
                // Whatever we were about to answer is out of date now.
                CancelTurn();
                break;

            case AgentSignalKind.Interrupt:
                _agentQuietAt = now;
                if (_phase != CallPhase.OnHold)
                {
                    await _journal.MarkInterruptedAsync(_callId, signal.Text, ct);
                }

                // A "hello?" or line noise keeps cutting the assistant off and the other side never hears it.
                // So the next reply is spoken through — but only one in a row, to stay polite to a real talker.
                _lastSaidCutOff = true;
                _protectNextSpeech = !_lastSpeechProtected;

                break;

            case AgentSignalKind.UserTurn:
                // Manual mode: a person said something and now waits for the user to type.
                if (_options.ManualFillerSeconds > 0)
                {
                    _fillerAt = now.AddSeconds(_options.ManualFillerSeconds);
                }

                break;

            case AgentSignalKind.Digit:
                if (!string.IsNullOrWhiteSpace(signal.Text))
                {
                    await _journal.AddSystemAsync(_callId, signal.Text, AgentSources.DigitsReceived, ct);
                }

                break;

            case AgentSignalKind.SecretDigits:
                if (!string.IsNullOrEmpty(signal.Text))
                {
                    CancelTurn();
                    await _line.SendDigitsAsync(_callId, signal.Text, ct);
                    // The transcript only records that a code was entered — not the code.
                    await _journal.AddSystemAsync(_callId, "•••", AgentSources.SecretDigits, ct);
                    await _journal.SetPendingSecretAsync(_callId, null, ct);
                    _secretRequested = false;
                    _nudges = 0;
                    _agentQuietAt = now.AddSeconds(1 + signal.Text.Length * 0.3);
                    _quietSince = _agentQuietAt;
                }

                break;

            case AgentSignalKind.OperatorSpoke:
                _fillerAt = null;
                CancelTurn();
                _anyAgentSpeech = true;
                _openingTried = true;
                _nudges = 0;
                _agentQuietAt = now + EstimateSpeech(signal.Text ?? "");
                _quietSince = _agentQuietAt;
                break;

            case AgentSignalKind.Decided:
                if (signal.Turn != _turn)
                {
                    break;
                }

                _deciding = false;
                if (signal.Decision is not null)
                {
                    await ApplyAsync(signal.Decision, now, ct);
                }

                break;

            case AgentSignalKind.DecisionFailed:
                if (signal.Turn != _turn)
                {
                    break;
                }

                _deciding = false;
                if (!_aiErrorReported)
                {
                    _aiErrorReported = true;
                    await _journal.AddSystemAsync(
                        _callId,
                        "ИИ не смог ответить. Напишите ответ сами или завершите звонок.",
                        AgentSources.AiError,
                        ct);
                }

                break;

            case AgentSignalKind.Tick:
                await TickAsync(now, ct);
                break;
        }
    }

    private async Task TickAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (_hangupAt is not null)
        {
            if (now >= _hangupAt)
            {
                await EndAsync(_hangupSource, ct);
            }

            return;
        }

        if (now - _connectedAt > TimeSpan.FromMinutes(_options.MaxCallMinutes))
        {
            await EndAsync(AgentSources.CallTooLong, ct);
            return;
        }

        if (_phase == CallPhase.OnHold && now - _phaseSince > TimeSpan.FromMinutes(_options.MaxHoldMinutes))
        {
            await EndAsync(AgentSources.HoldTimeout, ct);
            return;
        }

        if (_deciding)
        {
            return;
        }

        if (_pending.Count > 0)
        {
            if (now >= _pendingDueAt)
            {
                await FlushPendingAsync(now, ct);
            }

            return;
        }

        var remoteMidSentence = now - _remoteSpeakingAt < TimeSpan.FromMilliseconds(900);
        if (_redoAt is not null && now >= _redoAt && !remoteMidSentence)
        {
            _redoAt = null;
            StartDecision(new AgentEvent(AgentEventKind.RemoteSpeech));
            return;
        }

        // Manual mode: the user is still typing, so ask the other side to hold on instead of leaving dead air.
        if (_fillerAt is not null && now >= _fillerAt && !remoteMidSentence)
        {
            _fillerAt = null;
            var waiting = await _journal.GetCallAsync(_callId, ct);
            if (waiting is { AutoPilot: false })
            {
                var text = FillerPhrases.For(waiting.Language);
                var entry = await _journal.SayAsync(_callId, text, null, AgentSources.Filler, ct);
                _anyAgentSpeech = true;
                _agentQuietAt = now + EstimateSpeech(text);
                _quietSince = _agentQuietAt;
                if (entry is not null)
                {
                    _ = TranslateInBackgroundAsync(entry, text);
                }
            }

            return;
        }

        // Picked up, nobody talks: start the conversation ourselves.
        if (!_openingTried && !_anyRemote && !_anyAgentSpeech && !remoteMidSentence &&
            now - _connectedAt >= TimeSpan.FromMilliseconds(_options.OpeningDelayMs))
        {
            _openingTried = true;
            var call = await _journal.GetCallAsync(_callId, ct);
            if (call?.AutoPilot != true)
            {
                return;
            }

            var opening = ReadyOpening();
            if (opening is not null)
            {
                await SpeakAsync(opening, now, ct);
                await SetPhaseAsync(CallPhase.Talking, ct);
            }
            else
            {
                StartDecision(new AgentEvent(AgentEventKind.ConnectedSilent));
            }

            return;
        }

        // Long silence while we are not on hold: check the line, with growing patience.
        if (_phase is CallPhase.OnHold or CallPhase.Connecting || remoteMidSentence || _nudges >= _options.MaxSilenceNudges)
        {
            return;
        }

        var quietSince = _quietSince > _agentQuietAt ? _quietSince : _agentQuietAt;
        var patience = TimeSpan.FromSeconds(_options.SilenceNudgeSeconds * (_nudges + 1));
        if (now - quietSince >= patience)
        {
            _nudges++;
            _quietSince = now;
            StartDecision(new AgentEvent(
                AgentEventKind.Silence,
                (int)patience.TotalSeconds,
                _nudges,
                _nudges >= _options.MaxSilenceNudges));
        }
    }

    private async Task FlushPendingAsync(DateTimeOffset now, CancellationToken ct)
    {
        var text = string.Join(" ", _pending);
        _pending.Clear();
        var entry = await _journal.AddRemoteAsync(_callId, text, ct);
        var call = await _journal.GetCallAsync(_callId, ct);
        if (entry is null || call is null)
        {
            return;
        }

        var autoPilot = call.AutoPilot;
        _ = AnnotateInBackgroundAsync(call, entry, text, withSuggestions: !autoPilot);
        if (!autoPilot)
        {
            return;
        }

        // A short "Hello?" right after pickup: answer instantly with the prepared opening instead of waiting for the AI.
        var firstWords = !_anyAgentSpeech && !_openingTried;
        _openingTried = true;
        if (firstWords && WordCount(text) <= 5 && ReadyOpening() is { } opening)
        {
            await SpeakAsync(opening, now, ct);
            await SetPhaseAsync(CallPhase.Talking, ct);
            return;
        }

        StartDecision(new AgentEvent(AgentEventKind.RemoteSpeech));
    }

    private void StartDecision(AgentEvent agentEvent)
    {
        CancelTurn();
        var turn = ++_turn;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _turnCts = cts;
        _deciding = true;
        var token = cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                var call = await _journal.GetCallAsync(_callId, token);
                if (call is null || !call.AutoPilot)
                {
                    Post(new AgentSignal(AgentSignalKind.Decided, Turn: turn));
                    return;
                }

                AgentDecision decision;
                try
                {
                    decision = await _brain.DecideAsync(call, agentEvent, token);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogWarning(exception, "AI decision failed for call {CallId}; retrying once.", _callId);
                    decision = await _brain.DecideAsync(call, agentEvent, token);
                }

                Post(new AgentSignal(AgentSignalKind.Decided, Decision: decision, Turn: turn));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "AI decision failed twice for call {CallId}.", _callId);
                Post(new AgentSignal(AgentSignalKind.DecisionFailed, Turn: turn));
            }
        });
    }

    private async Task ApplyAsync(AgentDecision decision, DateTimeOffset now, CancellationToken ct)
    {
        // The other side started talking again while we were thinking: do not talk over them.
        if (decision.Action == AgentAction.Say && now - _remoteSpeakingAt < TimeSpan.FromMilliseconds(700))
        {
            _redoAt = now.AddSeconds(2.5);
            return;
        }

        if (!string.IsNullOrWhiteSpace(decision.AskUser))
        {
            await _journal.SetAgentStateAsync(_callId, _phase, decision.AskUser, updateQuestion: true, ct);
        }

        await SwitchLanguageAsync(decision.SpokenLanguage, ct);

        await TrackSpeakerAsync(decision, ct);

        if (!string.IsNullOrWhiteSpace(decision.NeedSecret) && !_secretRequested)
        {
            _secretRequested = true;
            await _journal.SetPendingSecretAsync(_callId, decision.NeedSecret.Trim(), ct);
        }

        switch (decision.Action)
        {
            case AgentAction.Say:
                await SetPhaseAsync(decision.Kind == RemoteKind.Voicemail ? CallPhase.Voicemail : CallPhase.Talking, ct);
                if (IsEcho(decision.Say, now))
                {
                    // The same sentence was just said in full; saying it again only sounds broken.
                    break;
                }

                await SpeakAsync(decision.Say, now, ct);
                break;

            case AgentAction.Wait:
                await SetPhaseAsync(decision.Kind switch
                {
                    RemoteKind.Hold => CallPhase.OnHold,
                    RemoteKind.Ivr => CallPhase.Menu,
                    RemoteKind.Voicemail => CallPhase.Voicemail,
                    RemoteKind.Human => CallPhase.Talking,
                    _ => _phase == CallPhase.Connecting ? CallPhase.Talking : _phase
                }, ct);
                break;

            case AgentAction.Press:
                await SetPhaseAsync(CallPhase.Menu, ct);
                await _line.SendDigitsAsync(_callId, decision.Digits, ct);
                await _journal.AddSystemAsync(_callId, decision.Digits, AgentSources.DigitsSent, ct);
                _agentQuietAt = now.AddSeconds(1);
                _quietSince = _agentQuietAt;
                break;

            case AgentAction.Hangup:
                if (decision.Kind == RemoteKind.Voicemail)
                {
                    await SetPhaseAsync(CallPhase.Voicemail, ct);
                }

                if (decision.Say.Length > 0)
                {
                    await SpeakAsync(decision.Say, now, ct);
                    _hangupAt = _agentQuietAt.AddMilliseconds(600);
                }
                else
                {
                    _hangupAt = now.AddMilliseconds(300);
                }

                _hangupSource = decision.Kind == RemoteKind.Voicemail ? AgentSources.Voicemail : AgentSources.AgentHangup;
                break;
        }
    }

    /// <summary>Keeps the "who is speaking" label current: a name once they introduce themselves, reset when a bot hands over to a person.</summary>
    private async Task TrackSpeakerAsync(AgentDecision decision, CancellationToken ct)
    {
        var name = decision.RemoteName.Trim();
        var kind = decision.Kind is RemoteKind.Human or RemoteKind.Ivr ? decision.Kind : _speakerKind;
        var switched = kind != _speakerKind && _speakerKind != RemoteKind.Unknown;
        _speakerKind = kind;

        if (name.Length > 0 && name.Length <= 80)
        {
            if (!string.Equals(name, _remoteName, StringComparison.OrdinalIgnoreCase))
            {
                _remoteName = name;
                await _journal.SetRemoteNameAsync(_callId, name, ct);
            }
        }
        else if (switched && _remoteName.Length > 0)
        {
            // Bot -> person (or back) and the new speaker has not introduced themselves: drop the old name.
            _remoteName = "";
            await _journal.SetRemoteNameAsync(_callId, null, ct);
        }
    }

    // The line recognises one language at a time. When the brain hears that the other side speaks
    // a different one, recognition and the voice both move to it.
    private async Task SwitchLanguageAsync(string spokenLanguage, CancellationToken ct)
    {
        if (CallLanguages.Normalize(spokenLanguage) is not { } language || _languageSwitches >= MaxLanguageSwitches)
        {
            return;
        }

        var call = await _journal.GetCallAsync(_callId, ct);
        if (call is null || CallLanguages.SameLanguage(call.Language, language))
        {
            return;
        }

        if (!await _line.SendLanguageAsync(_callId, language, ct))
        {
            return;
        }

        _languageSwitches++;
        await _journal.SetLanguageAsync(_callId, language, ct);
        await _journal.AddSystemAsync(_callId, language, AgentSources.LanguageSwitch, ct);
    }

    private bool IsEcho(string text, DateTimeOffset now) =>
        !_lastSaidCutOff &&
        now - _lastSaidAt < TimeSpan.FromSeconds(12) &&
        string.Equals(text.Trim(), _lastSaid, StringComparison.OrdinalIgnoreCase);

    private async Task SpeakAsync(string text, DateTimeOffset now, CancellationToken ct)
    {
        _lastSpeechProtected = _protectNextSpeech;
        if (_protectNextSpeech)
        {
            _protectNextSpeech = false;
            _line.ProtectNextSpeech(_callId);
        }

        _lastSaid = text.Trim();
        _lastSaidAt = now;
        _lastSaidCutOff = false;
        var entry = await _journal.SayAsync(_callId, text, null, AgentSources.Autopilot, ct);
        _anyAgentSpeech = true;
        _agentQuietAt = now + EstimateSpeech(text);
        _quietSince = _agentQuietAt;
        if (entry is not null)
        {
            _ = TranslateInBackgroundAsync(entry, text);
        }
    }

    private async Task SetPhaseAsync(CallPhase phase, CancellationToken ct)
    {
        if (phase == _phase)
        {
            return;
        }

        var previous = _phase;
        _phase = phase;
        _phaseSince = DateTimeOffset.UtcNow;
        if (phase == CallPhase.OnHold)
        {
            await _journal.AddSystemAsync(_callId, "Поставили на удержание. Ассистент ждёт на линии.", AgentSources.HoldStart, ct);
        }
        else if (previous == CallPhase.OnHold)
        {
            await _journal.AddSystemAsync(_callId, "Удержание закончилось.", AgentSources.HoldEnd, ct);
        }

        await _journal.SetAgentStateAsync(_callId, phase, null, updateQuestion: false, ct);
    }

    private async Task EndAsync(string source, CancellationToken ct)
    {
        _ended = true;
        var text = source switch
        {
            AgentSources.HoldTimeout => "Слишком долгое ожидание на линии. Ассистент завершил звонок.",
            AgentSources.CallTooLong => "Звонок длился слишком долго и был завершён.",
            AgentSources.Voicemail => "Ответил автоответчик. Ассистент завершил звонок.",
            _ => "Ассистент завершил звонок."
        };
        await _journal.AddSystemAsync(_callId, text, source, ct);
        await _journal.SetAgentStateAsync(_callId, CallPhase.Ended, null, updateQuestion: true, ct);
        await _hangup.HangUpAsync(_callId, CancellationToken.None);
    }

    private async Task AnnotateInBackgroundAsync(CallSession call, TranscriptEntry entry, string text, bool withSuggestions)
    {
        try
        {
            var annotation = await _brain.AnnotateAsync(call, text, withSuggestions, _lifetime.Token);
            await _journal.AnnotateRemoteAsync(_callId, entry.Id, annotation, withSuggestions, _lifetime.Token);
            // Suggestions are only produced for a live person, never for recordings, menus or hold messages.
            if (withSuggestions && annotation.Suggestions.Count > 0)
            {
                Post(AgentSignal.UserTurn);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not translate remote speech for call {CallId}.", _callId);
        }
    }

    private async Task TranslateInBackgroundAsync(TranscriptEntry entry, string text)
    {
        try
        {
            var call = await _journal.GetCallAsync(_callId, _lifetime.Token);
            if (call is null)
            {
                return;
            }

            var translation = await _brain.TranslateAsync(text, call.UserLanguage, _lifetime.Token);
            if (!string.IsNullOrWhiteSpace(translation) && translation != text)
            {
                await _journal.SetTranslationAsync(_callId, entry.Id, translation, _lifetime.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not translate assistant speech for call {CallId}.", _callId);
        }
    }

    private string? ReadyOpening() =>
        _opening is { IsCompletedSuccessfully: true, Result: { Length: > 0 } text } ? text : null;

    private void CancelTurn()
    {
        _deciding = false;
        _turn++;
        var cts = Interlocked.Exchange(ref _turnCts, null);
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        cts.Dispose();
    }

    private static TimeSpan EstimateSpeech(string text) =>
        TimeSpan.FromMilliseconds(400 + text.Length * 65);

    private static int WordCount(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
}

/// <summary>"One moment, please" in the call language, for when the user needs time to answer.</summary>
public static class FillerPhrases
{
    public static string For(string? language) => (language ?? "").Split('-')[0].ToLowerInvariant() switch
    {
        "ru" => "Одну минуту, пожалуйста, я уточняю.",
        "uk" => "Хвилинку, будь ласка, я уточнюю.",
        "pl" => "Proszę o chwilę, już sprawdzam.",
        "de" => "Einen Moment bitte, ich kläre das kurz.",
        "es" => "Un momento, por favor, lo estoy comprobando.",
        "fr" => "Un instant, s'il vous plaît, je vérifie.",
        "it" => "Un momento, per favore, sto verificando.",
        "cs" => "Okamžik prosím, hned to ověřím.",
        _ => "One moment, please, I am checking."
    };
}
