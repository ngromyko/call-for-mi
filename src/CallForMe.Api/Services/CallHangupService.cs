namespace CallForMe.Api.Services;

/// <summary>Ends a call the way the "End call" button does: local state, relay session, then the Twilio call itself.</summary>
public sealed class CallHangupService(
    IServiceProvider services,
    ICallLine line,
    ILogger<CallHangupService> logger) : ICallHangup
{
    public async Task HangUpAsync(Guid callId, CancellationToken cancellationToken)
    {
        try
        {
            await line.SendEndAsync(callId, cancellationToken);
            var orchestrator = services.GetRequiredService<ConversationOrchestrator>();
            var call = await orchestrator.EndAsync(callId, cancellationToken);
            if (call is null)
            {
                return;
            }

            try
            {
                await services.GetRequiredService<TwilioCallService>().EndCallAsync(call, cancellationToken);
            }
            catch (Exception exception) when (exception is TwilioApiException or HttpRequestException)
            {
                // Usually "call is already completed" after the relay session ended.
                logger.LogDebug(exception, "Twilio hang-up for call {CallId} was not needed.", callId);
            }

            services.GetRequiredService<TwilioCostRefreshService>().Queue(callId);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not hang up call {CallId}.", callId);
        }
    }
}
