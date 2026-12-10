using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

public sealed partial class CallAgentSession
{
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

        // The global limits, tightened by any the caller set for this call.
        var limits = await LimitsAsync(ct);
        if (now - _connectedAt > limits.CallTime)
        {
            await EndAsync(limits.CallEndSource, ct);
            return;
        }

        if (_phase == CallPhase.OnHold && now - _phaseSince > limits.HoldTime)
        {
            await EndAsync(limits.HoldEndSource, ct);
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
}
