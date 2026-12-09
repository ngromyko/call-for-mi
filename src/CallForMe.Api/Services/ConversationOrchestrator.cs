using CallForMe.Api.Hubs;
using CallForMe.Api.Models;
using Microsoft.AspNetCore.SignalR;

namespace CallForMe.Api.Services;

public sealed class ConversationOrchestrator : ICallJournal
{
    private readonly ICallRepository _repository;
    private readonly AiConversationService _ai;
    private readonly ActiveRelayRegistry _relay;
    private readonly IHubContext<CallHub> _hub;
    private readonly CallBillingService _billing;
    private readonly PushService _push;

    public ConversationOrchestrator(
        ICallRepository repository,
        AiConversationService ai,
        ActiveRelayRegistry relay,
        IHubContext<CallHub> hub,
        CallBillingService billing,
        PushService push)
    {
        _repository = repository;
        _ai = ai;
        _relay = relay;
        _hub = hub;
        _billing = billing;
        _push = push;
    }

    public Task<CallSession?> GetCallAsync(Guid callId, CancellationToken cancellationToken) =>
        _repository.GetAsync(callId, cancellationToken);

    public async Task<TranscriptEntry?> AddRemoteAsync(Guid callId, string text, CancellationToken cancellationToken)
    {
        var entry = NewEntry(TranscriptSpeaker.Remote, text, "conversation-relay");
        var call = await _repository.MutateAsync(callId, stored =>
        {
            if (IsLive(stored.Status))
            {
                stored.Status = CallStatus.InProgress;
            }

            stored.AnsweredAt ??= DateTimeOffset.UtcNow;
            stored.Transcript.Add(entry);
            stored.Usage = CallUsageMetrics.From(stored);
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is null)
        {
            return null;
        }

        await PublishTranscriptAsync(callId, entry, cancellationToken);
        return entry;
    }

    public async Task AnnotateRemoteAsync(
        Guid callId,
        Guid entryId,
        RemoteAnnotation annotation,
        bool replaceSuggestions,
        CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            var entry = stored.Transcript.LastOrDefault(candidate => candidate.Id == entryId);
            if (entry is not null && !string.IsNullOrWhiteSpace(annotation.Translation))
            {
                entry.Translation = annotation.Translation;
            }

            // Only offer replies to the newest thing the other side said.
            if (replaceSuggestions &&
                stored.Transcript.LastOrDefault(candidate => candidate.Speaker != TranscriptSpeaker.System)?.Id == entryId)
            {
                stored.Suggestions = annotation.Suggestions.ToList();
            }

            stored.Usage = CallUsageMetrics.From(stored);
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
        }
    }

    public async Task<TranscriptEntry?> SayAsync(
        Guid callId,
        string spokenText,
        string? translation,
        string source,
        CancellationToken cancellationToken)
    {
        var call = await SendAssistantMessageAsync(callId, spokenText, translation, source, cancellationToken);
        return call?.Transcript.LastOrDefault(entry => entry.Speaker == TranscriptSpeaker.Assistant && entry.Text == spokenText);
    }

    public async Task<TranscriptEntry?> RecordSpokenAsync(Guid callId, string spokenText, string source, CancellationToken cancellationToken)
    {
        var call = await SendAssistantMessageAsync(callId, spokenText, null, source, cancellationToken, speak: false);
        return call?.Transcript.LastOrDefault(entry => entry.Speaker == TranscriptSpeaker.Assistant && entry.Text == spokenText);
    }

    public async Task SetTranslationAsync(Guid callId, Guid entryId, string translation, CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            var entry = stored.Transcript.LastOrDefault(candidate => candidate.Id == entryId);
            if (entry is not null)
            {
                entry.Translation = translation;
            }

            stored.Usage = CallUsageMetrics.From(stored);
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
        }
    }

    public async Task AddSystemAsync(Guid callId, string text, string source, CancellationToken cancellationToken)
    {
        var entry = NewEntry(TranscriptSpeaker.System, text, source);
        var call = await _repository.MutateAsync(callId, stored =>
        {
            stored.Transcript.Add(entry);
            stored.Usage = CallUsageMetrics.From(stored);
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishTranscriptAsync(callId, entry, cancellationToken);
        }
    }

    public async Task SetAgentStateAsync(
        Guid callId,
        CallPhase phase,
        string? pendingQuestion,
        bool updateQuestion,
        CancellationToken cancellationToken)
    {
        string? asked = null;
        var call = await _repository.MutateAsync(callId, stored =>
        {
            if (stored.Agent.Phase != phase)
            {
                stored.Agent.Phase = phase;
                stored.Agent.PhaseSince = DateTimeOffset.UtcNow;
            }

            if (phase == CallPhase.Ended)
            {
                stored.Agent.PendingSecret = null;
            }

            if (updateQuestion)
            {
                var question = string.IsNullOrWhiteSpace(pendingQuestion) ? null : pendingQuestion.Trim();
                asked = question is not null && question != stored.Agent.PendingQuestion ? question : null;
                if (question != stored.Agent.PendingQuestion)
                {
                    stored.Agent.QuestionOptions = [];
                }

                stored.Agent.PendingQuestion = question;
            }

            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
            if (asked is not null)
            {
                _push.Question(call, asked);
                _ = OfferAnswersAsync(call, asked);
            }
        }
    }

    // Likely answers to the assistant's question, shown as buttons; added only while that question still waits.
    private async Task OfferAnswersAsync(CallSession call, string question)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var options = await _ai.AnswerOptionsAsync(call, question, timeout.Token);
            if (options.Count == 0)
            {
                return;
            }

            var updated = await _repository.MutateAsync(call.Id, stored =>
            {
                if (stored.Agent.PendingQuestion == question)
                {
                    stored.Agent.QuestionOptions = options.ToList();
                }
            }, timeout.Token);
            if (updated?.Agent.PendingQuestion == question)
            {
                await PublishCallAsync(updated, timeout.Token);
            }
        }
        catch (Exception)
        {
            // The buttons are a convenience: the question still shows and can be answered by typing.
        }
    }

    public async Task SetLanguageAsync(Guid callId, string language, CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            stored.Language = language;
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
        }
    }

    public async Task SetRemoteNameAsync(Guid callId, string? name, CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            stored.Agent.RemoteName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            if (stored.Agent.RemoteName is { } current)
            {
                // The name is learned right after the introduction, so the lines of that same speaker
                // (back to the previous named speaker, a hold or our own keypad input) get it too.
                for (var index = stored.Transcript.Count - 1; index >= 0; index--)
                {
                    var entry = stored.Transcript[index];
                    if (entry.Speaker == TranscriptSpeaker.System)
                    {
                        if (entry.Source is AgentSources.HoldStart or AgentSources.HoldEnd or AgentSources.DigitsSent)
                        {
                            break;
                        }

                        continue;
                    }

                    if (entry.Speaker != TranscriptSpeaker.Remote)
                    {
                        continue;
                    }

                    if (entry.SpeakerName is not null)
                    {
                        break;
                    }

                    entry.SpeakerName = current;
                }
            }

            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
        }
    }

    public async Task SetPendingSecretAsync(Guid callId, string? label, CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            stored.Agent.PendingSecret = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
            if (call.Agent.PendingSecret is { } needed)
            {
                _push.SecretNeeded(call, needed);
            }
        }
    }

    public Task<CallSession?> SendOperatorMessageAsync(
        Guid callId,
        string text,
        string? spokenText,
        CancellationToken cancellationToken) =>
        SendTranslatedOperatorMessageAsync(callId, text, spokenText, cancellationToken);

    public async Task<CallSession?> SetAutoPilotAsync(
        Guid callId,
        bool enabled,
        CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            stored.AutoPilot = enabled;
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
        }

        return call;
    }

    /// <summary>Replaces the placeholder name of a new call with one the AI writes from the goal.</summary>
    public async Task NameCallAsync(CallSession call, CancellationToken cancellationToken)
    {
        var placeholder = call.DisplayName;
        var title = await _ai.TitleAsync(call, cancellationToken);
        if (title is null)
        {
            return;
        }

        var changed = false;
        var updated = await _repository.MutateAsync(call.Id, stored =>
        {
            if (!stored.NamedByUser && stored.DisplayName == placeholder)
            {
                stored.DisplayName = title;
                changed = true;
            }
        }, cancellationToken);
        if (changed && updated is not null)
        {
            await PublishCallAsync(updated, cancellationToken);
        }
    }

    private async Task GenerateAndPublishSummaryAsync(CallSession call, CancellationToken cancellationToken)
    {
        if (call.Summary is not null || call.Transcript.Count == 0)
        {
            return;
        }

        var summary = await _ai.GenerateSummaryAsync(call, cancellationToken);
        if (summary is null)
        {
            return;
        }

        var updated = await _repository.MutateAsync(call.Id, stored =>
        {
            stored.Summary = new CallSummary
            {
                Outcome = summary.Outcome,
                KeyPoint = summary.KeyPoint,
                NextStep = summary.NextStep,
                Tone = summary.Tone,
                Result = summary.Result,
                CreatedAt = DateTimeOffset.UtcNow
            };
            if (!stored.NamedByUser && !string.IsNullOrWhiteSpace(summary.Title))
            {
                // The call may have reached someone else or turned out to be about something else.
                stored.DisplayName = summary.Title;
            }

            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (updated is not null)
        {
            await PublishCallAsync(updated, cancellationToken);
            _push.Ended(updated, FirstText(summary.Outcome, summary.KeyPoint));
        }
    }

    private static string? FirstText(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    public async Task<CallSession?> MarkConnectedAsync(Guid callId, CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            if (IsLive(stored.Status))
            {
                stored.Status = CallStatus.InProgress;
            }

            stored.AnsweredAt ??= DateTimeOffset.UtcNow;
            stored.Agent.Phase = CallPhase.Connecting;
            stored.Agent.PhaseSince = DateTimeOffset.UtcNow;
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
        }

        return call;
    }

    public async Task MarkInterruptedAsync(Guid callId, string? heardText, CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            var last = stored.Transcript.LastOrDefault(entry => entry.Speaker != TranscriptSpeaker.System);
            if (last is not { Speaker: TranscriptSpeaker.Assistant })
            {
                return;
            }

            last.Interrupted = true;
            heardText = heardText?.Trim();
            if (!string.IsNullOrEmpty(heardText) && heardText.Length < last.Text.Length)
            {
                last.HeardText = heardText;
            }

            stored.Usage = CallUsageMetrics.From(stored);
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
        }
    }

    public async Task<CallSession?> EndAsync(Guid callId, CancellationToken cancellationToken)
    {
        var call = await _repository.MutateAsync(callId, stored =>
        {
            stored.Status = CallStatus.Completed;
            stored.Agent.Phase = CallPhase.Ended;
            stored.Agent.PendingQuestion = null;
            stored.CompletedAt ??= DateTimeOffset.UtcNow;
            stored.DurationSeconds ??= EstimateDurationSeconds(stored);
            stored.Usage = CallUsageMetrics.From(stored);
            stored.Billing = _billing.Calculate(stored);
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishCallAsync(call, cancellationToken);
            await GenerateAndPublishSummaryAsync(call, cancellationToken);
        }

        return call;
    }

    public async Task<CallSession?> EnsureSummaryAsync(Guid callId, CancellationToken cancellationToken)
    {
        var call = await _repository.GetAsync(callId, cancellationToken);
        if (call is null)
        {
            return null;
        }

        await GenerateAndPublishSummaryAsync(call, cancellationToken);
        return await _repository.GetAsync(callId, cancellationToken);
    }

    private async Task<CallSession?> SendAssistantMessageAsync(
        Guid callId,
        string spokenText,
        string? translation,
        string source,
        CancellationToken cancellationToken,
        bool speak = true)
    {
        // The user may have ended the call while the assistant was still thinking.
        var current = await _repository.GetAsync(callId, cancellationToken);
        if (current is null || !IsLive(current.Status))
        {
            return null;
        }

        if (speak)
        {
            await _relay.SendTextAsync(callId, spokenText, cancellationToken);
        }
        var entry = NewEntry(TranscriptSpeaker.Assistant, spokenText, source);
        entry.Translation = translation;
        var call = await _repository.MutateAsync(callId, stored =>
        {
            stored.Transcript.Add(entry);
            stored.Suggestions.Clear();
            if (source == "operator")
            {
                stored.Agent.PendingQuestion = null;
            }

            stored.Usage = CallUsageMetrics.From(stored);
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        if (call is not null)
        {
            await PublishTranscriptAsync(callId, entry, cancellationToken);
            await PublishCallAsync(call, cancellationToken);
        }

        return call;
    }

    private async Task<CallSession?> SendTranslatedOperatorMessageAsync(
        Guid callId,
        string text,
        string? spokenText,
        CancellationToken cancellationToken)
    {
        var call = await _repository.GetAsync(callId, cancellationToken);
        if (call is null)
        {
            return null;
        }

        if (spokenText is null)
        {
            // With automatic language detection, speak the language the other side actually uses.
            var isAuto = string.IsNullOrWhiteSpace(call.Language) || call.Language.Equals("auto", StringComparison.OrdinalIgnoreCase);
            var sample = call.Transcript.LastOrDefault(entry => entry.Speaker == TranscriptSpeaker.Remote)?.Text;
            var target = !isAuto
                ? call.Language
                : sample is null ? "English" : $"the language this sample is written in: \"{sample}\"";
            AiConversationService.CountFor(callId);
            spokenText = await _ai.TranslateAsync(text, target, cancellationToken);
        }

        return await SendAssistantMessageAsync(callId, spokenText, text, "operator", cancellationToken);
    }

    // Goes to the owner's own group: their history list and the open call update from the same signal.
    private Task PublishCallAsync(CallSession call, CancellationToken cancellationToken) =>
        call.UserId is { } userId
            ? _hub.Clients.Group(CallHub.UserGroupName(userId)).SendAsync("CallUpdated", call, cancellationToken)
            : Task.CompletedTask;

    private Task PublishTranscriptAsync(Guid callId, TranscriptEntry entry, CancellationToken cancellationToken) =>
        _hub.Clients.Group(CallHub.GroupName(callId)).SendAsync("TranscriptAdded", entry, cancellationToken);

    private static bool IsLive(CallStatus status) => status is
        CallStatus.Created or CallStatus.Queued or CallStatus.Calling or CallStatus.Ringing or CallStatus.InProgress;

    private static TranscriptEntry NewEntry(TranscriptSpeaker speaker, string text, string source) => new()
    {
        Speaker = speaker,
        Text = text,
        Source = source,
        Timestamp = DateTimeOffset.UtcNow
    };

    private static long EstimateDurationSeconds(CallSession call)
    {
        var start = call.AnsweredAt ?? call.CreatedAt;
        var end = call.CompletedAt ?? DateTimeOffset.UtcNow;
        return Math.Max(0, (long)Math.Ceiling((end - start).TotalSeconds));
    }
}
