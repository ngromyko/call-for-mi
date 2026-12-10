using CallForMe.Api.Models;

namespace CallForMe.Api.Services;

/// <summary>
/// The first minute of a call is paid when the call is created. If nobody ever picked up
/// (no answer, busy, failed, or the user hung up while it was still ringing), that minute goes back.
/// The call remembers the refund (<see cref="CallSession.PrepaidRefundedAt"/>), so it happens at most once
/// however many status webhooks or checks see the ended call.
/// An account's free first call prepaid nothing: unanswered, it gives the free call back to the account instead,
/// so only a call somebody answered uses it up.
/// </summary>
public sealed class UnansweredCallRefund(
    ICallRepository calls,
    IBillingRepository billing,
    FreeCalls freeCalls,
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

        if (call.FreeSeconds is > 0)
        {
            try
            {
                await freeCalls.GiveBackAsync(userId, call.Id, CancellationToken.None);
                logger.LogInformation("Unanswered call {CallId} ({Status}) did not use up the free first call.", call.Id, call.Status);
                return true;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Failed to give the free first call back after unanswered call {CallId}.", call.Id);
                return false;
            }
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

    public static bool ShouldSettleSeconds(CallSession call) =>
        call.UserId is not null &&
        call.TestMode is null &&
        call.AnsweredAt is not null &&
        call.DurationSeconds is not null &&
        call.SecondsSettledAt is null &&
        !IsLiveStatus(call.Status);

    /// <summary>
    /// Calls are billed per second: while the call runs each started minute is taken in advance, and once it has
    /// ended this gives back the part of the last minute that was not used. Happens at most once per call.
    /// </summary>
    public async Task<decimal> SettleSecondsAsync(Guid callId, CancellationToken cancellationToken)
    {
        var settle = false;
        var call = await calls.MutateAsync(callId, stored =>
        {
            if (ShouldSettleSeconds(stored))
            {
                stored.SecondsSettledAt = DateTimeOffset.UtcNow;
                settle = true;
            }
        }, cancellationToken);

        if (!settle || call?.UserId is not { } userId || call.DurationSeconds is not { } seconds)
        {
            return 0m;
        }

        decimal amount;
        if (call.FreeSeconds is > 0)
        {
            // Somebody answered: the free call is spent. Only the minutes taken after the free seconds were paid
            // (none if the call ended inside them, or was cut off there for an empty balance), and of those only
            // the seconds really used are kept.
            await freeCalls.MarkUsedAsync(userId, call.Id, CancellationToken.None);
            var prepaid = (call.PaidMinutes ?? 0) * CallPricing.PerMinuteFor(call.PhoneNumber);
            var charge = Math.Min(prepaid, CallPricing.ChargeForSeconds(call.PhoneNumber, CallPricing.BillableSeconds(seconds, call.FreeSeconds)));
            amount = prepaid - charge;
        }
        else
        {
            amount = CallPricing.PrepaidForSeconds(call.PhoneNumber, seconds) - CallPricing.ChargeForSeconds(call.PhoneNumber, seconds);
        }

        if (amount <= 0)
        {
            return 0m;
        }

        try
        {
            await billing.CreditBalanceAsync($"user-{userId:N}", amount, CancellationToken.None);
            logger.LogInformation("Returned {Amount} of unused seconds for call {CallId} ({Seconds}s).", amount, call.Id, seconds);
            return amount;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to return {Amount} of unused seconds for call {CallId}.", amount, call.Id);
            return 0m;
        }
    }

    private static bool IsLiveStatus(CallStatus status) => status is
        CallStatus.Created or
        CallStatus.Queued or
        CallStatus.Calling or
        CallStatus.Ringing or
        CallStatus.InProgress;
}
