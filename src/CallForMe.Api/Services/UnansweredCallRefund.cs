using CallForMe.Api.Models;

namespace CallForMe.Api.Services;

/// <summary>
/// The first minute of a call is paid when the call is created. If nobody ever picked up
/// (no answer, busy, failed, or the user hung up while it was still ringing), that minute goes back.
/// The call remembers the refund (<see cref="CallSession.PrepaidRefundedAt"/>), so it happens at most once
/// however many status webhooks or checks see the ended call.
/// </summary>
public sealed class UnansweredCallRefund(
    ICallRepository calls,
    IBillingRepository billing,
    ILogger<UnansweredCallRefund> logger)
{
    public static bool ShouldRefund(CallSession call) =>
        call.UserId is not null &&
        call.TestMode is null &&
        call.AnsweredAt is null &&
        call.PrepaidRefundedAt is null &&
        !IsLiveStatus(call.Status);

    /// <summary>Gives the prepaid minute back if the call ended without being answered. Returns true if it did.</summary>
    public async Task<bool> RefundIfUnansweredAsync(Guid callId, CancellationToken cancellationToken)
    {
        var refunded = false;
        var call = await calls.MutateAsync(callId, stored =>
        {
            if (ShouldRefund(stored))
            {
                stored.PrepaidRefundedAt = DateTimeOffset.UtcNow;
                refunded = true;
            }
        }, cancellationToken);

        if (!refunded || call?.UserId is not { } userId)
        {
            return false;
        }

        var amount = CallPricing.PerMinuteFor(call.PhoneNumber);
        try
        {
            await billing.CreditBalanceAsync($"user-{userId:N}", amount, CancellationToken.None);
            logger.LogInformation("Refunded {Amount} for unanswered call {CallId} ({Status}).", amount, call.Id, call.Status);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to refund {Amount} for unanswered call {CallId}.", amount, call.Id);
            return false;
        }
    }

    private static bool IsLiveStatus(CallStatus status) => status is
        CallStatus.Created or
        CallStatus.Queued or
        CallStatus.Calling or
        CallStatus.Ringing or
        CallStatus.InProgress;
}
