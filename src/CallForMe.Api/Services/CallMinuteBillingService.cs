using System.Collections.Concurrent;
using CallForMe.Api.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CallForMe.Api.Services;

/// <summary>
/// Charges a call minute by minute and hangs up when the credits run out.
/// Each live call gets its own timer that wakes exactly when the next paid minute starts
/// (no polling of the database every few seconds). A call is tracked from the moment it is created
/// (<see cref="Track"/>); after a restart the calls still live are picked up once.
/// An account's free first call (<see cref="CallSession.FreeSeconds"/>) prepaid nothing: its first paid minute starts
/// when the free seconds are over, and with an empty balance the call ends right there.
/// </summary>
public sealed class CallMinuteBillingService(
    IServiceScopeFactory scopeFactory,
    ILogger<CallMinuteBillingService> logger) : BackgroundService
{
    private readonly ConcurrentDictionary<Guid, decimal> _chargedMinutesByCall = new();
    private readonly ConcurrentDictionary<Guid, Task> _tracked = new();
    private readonly ConcurrentDictionary<Guid, bool> _freeCallMarkedUsed = new();
    private CancellationToken _stopping = CancellationToken.None;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stopping = stoppingToken;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ICallRepository>();
            foreach (var call in await repository.ListLiveAsync(stoppingToken))
            {
                Track(call.Id);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to resume billing of live calls.");
        }

        await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    /// <summary>Starts billing a call (does nothing if it is already being billed).</summary>
    public void Track(Guid callId)
    {
        if (_tracked.ContainsKey(callId))
        {
            return;
        }

        var run = new TaskCompletionSource();
        if (_tracked.TryAdd(callId, run.Task))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await RunAsync(callId, _stopping);
                }
                finally
                {
                    _tracked.TryRemove(callId, out _);
                    _chargedMinutesByCall.TryRemove(callId, out _);
                    _freeCallMarkedUsed.TryRemove(callId, out _);
                    run.TrySetResult();
                }
            });
        }
    }

    private async Task RunAsync(Guid callId, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TimeSpan wait;
            try
            {
                using var scope = scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<ICallRepository>();
                var call = await repository.GetAsync(callId, cancellationToken);
                // A trial run is free: nothing was prepaid and nothing is charged.
                if (call is null || call.UserId is null || call.TestMode is not null)
                {
                    return;
                }

                if (!IsLiveStatus(call.Status))
                {
                    // Safety net for a missed status webhook: an ended call nobody answered gets its minute back.
                    var refunds = scope.ServiceProvider.GetRequiredService<UnansweredCallRefund>();
                    await refunds.RefundIfUnansweredAsync(call.Id, cancellationToken);
                    await refunds.SettleSecondsAsync(call.Id, cancellationToken);
                    return;
                }

                // Somebody answered the free first call: it is spent from this moment, whatever happens next.
                if (call.FreeSeconds is > 0 && call.AnsweredAt is not null && _freeCallMarkedUsed.TryAdd(call.Id, true))
                {
                    await scope.ServiceProvider.GetRequiredService<FreeCalls>().MarkUsedAsync(call.UserId.Value, call.Id, cancellationToken);
                }

                var ended = await EnsureBalanceOrEndCallAsync(
                    call,
                    scope.ServiceProvider.GetRequiredService<IBillingRepository>(),
                    repository,
                    scope.ServiceProvider.GetRequiredService<ConversationOrchestrator>(),
                    scope.ServiceProvider.GetRequiredService<TwilioCallService>(),
                    scope.ServiceProvider.GetRequiredService<TwilioCostRefreshService>(),
                    cancellationToken);
                if (ended)
                {
                    return;
                }

                wait = UntilNextMinute(call, _chargedMinutesByCall.GetValueOrDefault(call.Id, PrepaidAtStart(call)), DateTimeOffset.UtcNow);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Failed to bill call {CallId}.", callId);
                wait = TimeSpan.FromSeconds(5);
            }

            await Task.Delay(wait, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    /// <summary>
    /// Time until the next paid minute begins. Capped at 20 seconds so the call's end is noticed soon;
    /// never shorter than half a second. While the call is still ringing nothing is charged, so the
    /// check simply comes back every 10 seconds to see whether it was answered or ended.
    /// On the free first call the paid minutes begin after its free seconds.
    /// </summary>
    public static TimeSpan UntilNextMinute(CallSession call, decimal chargedMinutes, DateTimeOffset now)
    {
        if (call.AnsweredAt is not { } start)
        {
            return TimeSpan.FromSeconds(10);
        }

        var due = start + TimeSpan.FromSeconds(FreeSecondsOf(call)) + TimeSpan.FromMinutes((double)chargedMinutes) + TimeSpan.FromMilliseconds(200);
        var wait = due - now;
        if (wait < TimeSpan.FromMilliseconds(500))
        {
            return TimeSpan.FromMilliseconds(500);
        }

        return wait > TimeSpan.FromSeconds(20) ? TimeSpan.FromSeconds(20) : wait;
    }

    private async Task<bool> EnsureBalanceOrEndCallAsync(
        CallSession call,
        IBillingRepository billing,
        ICallRepository repository,
        ConversationOrchestrator orchestrator,
        TwilioCallService twilio,
        TwilioCostRefreshService costRefresh,
        CancellationToken cancellationToken)
    {
        if (call.UserId is null)
        {
            return true;
        }

        var chargedMinutes = _chargedMinutesByCall.GetOrAdd(call.Id, PrepaidAtStart(call));
        var (paidUp, nowCharged, error) = await ChargeDueMinutesAsync(call, chargedMinutes, DateTimeOffset.UtcNow, billing, repository, cancellationToken);
        if (paidUp)
        {
            _chargedMinutesByCall[call.Id] = nowCharged;
            return false;
        }

        logger.LogInformation("Auto-ending call {CallId} due to insufficient balance. Error: {Error}.", call.Id, error);

        // The free first call that paid nothing yet ends where its free minutes end; any other call ran out of credits.
        var freeCallOver = call.FreeSeconds is > 0 && chargedMinutes == 0;
        var reason = freeCallOver ? FreeCallOverError : OutOfCreditsError;
        var lineClosed = false;
        try
        {
            // Said in the conversation, so the user sees why the call stopped (the final status webhook clears Error).
            await orchestrator.AddSystemAsync(call.Id, reason, freeCallOver ? AgentSources.FreeCallOver : AgentSources.OutOfCredits, cancellationToken);
            // The line goes first: ending the call locally also writes its summary, which takes seconds,
            // and the call must not run on unpaid meanwhile.
            await twilio.EndCallAsync(call, cancellationToken);
            lineClosed = true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(exception, "Could not close the line of call {CallId} before ending it.", call.Id);
        }

        var ended = await orchestrator.EndAsync(call.Id, cancellationToken);
        if (ended is null)
        {
            _chargedMinutesByCall.TryRemove(call.Id, out _);
            return true;
        }

        _chargedMinutesByCall.TryRemove(ended.Id, out _);
        try
        {
            await repository.MutateAsync(ended.Id, stored =>
            {
                stored.Error = reason;
            }, cancellationToken);
            if (!lineClosed)
            {
                await twilio.EndCallAsync(ended, cancellationToken);
            }

            costRefresh.Queue(ended.Id);
        }
        catch
        {
            // Ignore end-call transport issues while keeping local state coherent.
        }

        return true;
    }

    /// <summary>Shown to the user when the balance ran out during a call. The site matches these to its own wording.</summary>
    public const string OutOfCreditsError = "На балансе закончились деньги. Звонок автоматически завершён.";
    public const string FreeCallOverError = "Бесплатные минуты закончились, а на балансе нет денег. Звонок автоматически завершён.";

    /// <summary>Minutes paid before the call began: the first one, or none on an account's free first call.</summary>
    public static decimal PrepaidAtStart(CallSession call) => call.FreeSeconds is > 0 ? call.PaidMinutes ?? 0 : 1m;

    private static int FreeSecondsOf(CallSession call) => call.FreeSeconds is > 0 ? call.FreeSeconds.Value : 0;

    /// <summary>
    /// Takes from the balance every minute the call has started and not yet paid for. PaidUp is false when the
    /// balance cannot cover them: the call has to end now. Nothing is taken while the call rings, nor during the
    /// free seconds of a free first call.
    /// </summary>
    public static async Task<(bool PaidUp, decimal ChargedMinutes, string? Error)> ChargeDueMinutesAsync(
        CallSession call,
        decimal chargedMinutes,
        DateTimeOffset now,
        IBillingRepository billing,
        ICallRepository repository,
        CancellationToken cancellationToken)
    {
        var requiredMinutes = RequiredMinutes(call, now);
        if (call.UserId is null || requiredMinutes <= chargedMinutes)
        {
            return (true, chargedMinutes, null);
        }

        var amountToDebit = Math.Round((requiredMinutes - chargedMinutes) * CallPricing.PerMinuteFor(call.PhoneNumber), 2, MidpointRounding.AwayFromZero);
        if (amountToDebit <= 0)
        {
            return (true, chargedMinutes, null);
        }

        var (updatedBalance, error) = await billing.DebitBalanceAsync(BalanceClientId(call.UserId.Value), amountToDebit, cancellationToken);
        if (updatedBalance is null)
        {
            return (false, chargedMinutes, error);
        }

        await repository.MutateAsync(call.Id, stored =>
        {
            // The free call remembers what it paid: when it ends, only those minutes are settled per second.
            if (stored.FreeSeconds is > 0)
            {
                stored.PaidMinutes = (int)requiredMinutes;
            }

            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        return (true, requiredMinutes, null);
    }

    /// <summary>
    /// Minutes the call has to be paid for so far. Ringing is free: time counts only from the answer,
    /// so a call that is still ringing needs nothing beyond the prepaid first minute. On an account's free
    /// first call time counts only after its free seconds.
    /// </summary>
    public static decimal RequiredMinutes(CallSession call, DateTimeOffset now)
    {
        if (call.AnsweredAt is not { } start)
        {
            return 0m;
        }

        var elapsed = Math.Max(0, (now - start).TotalSeconds) - FreeSecondsOf(call);
        if (elapsed <= 0)
        {
            return 0m;
        }

        return Math.Ceiling((decimal)elapsed / 60m);
    }

    private static string BalanceClientId(Guid userId) => $"user-{userId:N}";

    private static bool IsLiveStatus(CallStatus status) => status is
        CallStatus.Created or
        CallStatus.Queued or
        CallStatus.Calling or
        CallStatus.Ringing or
        CallStatus.InProgress;
}
