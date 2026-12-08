using System.Collections.Concurrent;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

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

    public CallAgentSession Start(Guid callId, bool typed = false)
    {
        _openings.TryRemove(callId, out var opening);
        var settings = typed ? options.CurrentValue.ForTypedTrial() : options.CurrentValue;
        var session = new CallAgentSession(callId, brain, journal, line, hangup, settings, opening, _logger);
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
