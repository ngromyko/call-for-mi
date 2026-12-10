using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

public sealed partial class CallAgentSession
{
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

        // The caller said not to leave voicemail messages: hang up silently whatever the model wanted to do.
        if (decision.Kind == RemoteKind.Voicemail && (await LimitsAsync(ct)).HangUpOnVoicemail)
        {
            await SetPhaseAsync(CallPhase.Voicemail, ct);
            _hangupAt = now.AddMilliseconds(300);
            _hangupSource = AgentSources.Voicemail;
            return;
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
        if (call is null || call.LanguageByUser || CallLanguages.SameLanguage(call.Language, language))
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
}
