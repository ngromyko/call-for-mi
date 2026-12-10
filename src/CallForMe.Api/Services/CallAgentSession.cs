using System.Threading.Channels;
using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// Drives one live call. Everything that happens on the line arrives as a signal and is handled on a single loop,
/// so slow AI requests never block listening and stale answers are dropped instead of spoken late.
/// </summary>
public sealed partial class CallAgentSession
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
    private CallLimits? _limits;
    private const int MaxLanguageSwitches = 4;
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
}
