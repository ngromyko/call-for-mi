using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

public sealed partial class CallAgentSession
{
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

    /// <summary>The call's limits, read once: they are fixed when the call is created.</summary>
    private async Task<CallLimits> LimitsAsync(CancellationToken ct)
    {
        if (_limits is null)
        {
            var call = await _journal.GetCallAsync(_callId, ct);
            _limits = call is null ? CallLimits.Global(_options) : CallLimits.Effective(_options, call);
        }

        return _limits;
    }

    private async Task EndAsync(string source, CancellationToken ct)
    {
        _ended = true;
        var text = _limits?.EndText(source) ?? source switch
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

            AiConversationService.CountFor(call.Id);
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
