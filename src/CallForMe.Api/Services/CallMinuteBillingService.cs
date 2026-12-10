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
/// </summary>
public sealed class CallMinuteBillingService(
    IServiceScopeFactory scopeFactory,
    ILogger<CallMinuteBillingService> logger) : BackgroundService
{
    private readonly ConcurrentDictionary<Guid, decimal> _chargedMinutesByCall = new();
    private readonly ConcurrentDictionary<Guid, Task> _tracked = new();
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

                wait = UntilNextMinute(call, _chargedMinutesByCall.GetValueOrDefault(call.Id, 1m), DateTimeOffset.UtcNow);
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
    /// </summary>
    public static TimeSpan UntilNextMinute(CallSession call, decimal chargedMinutes, DateTimeOffset now)
    {
        if (call.AnsweredAt is not { } start)
        {
            return TimeSpan.FromSeconds(10);
        }

        var due = start + TimeSpan.FromMinutes((double)chargedMinutes) + TimeSpan.FromMilliseconds(200);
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

        var chargedMinutes = _chargedMinutesByCall.GetOrAdd(call.Id, 1m);
        var requiredMinutes = RequiredMinutes(call, DateTimeOffset.UtcNow);
        if (requiredMinutes <= chargedMinutes)
        {
            return false;
        }

        var extraMinutes = requiredMinutes - chargedMinutes;
        var amountToDebit = Math.Round(extraMinutes * CallPricing.PerMinuteFor(call.PhoneNumber), 2, MidpointRounding.AwayFromZero);
        if (amountToDebit <= 0)
        {
            return false;
        }

        var clientId = BalanceClientId(call.UserId.Value);
        var (updatedBalance, error) = await billing.DebitBalanceAsync(clientId, amountToDebit, cancellationToken);
        if (updatedBalance is not null)
        {
            _chargedMinutesByCall[call.Id] = requiredMinutes;
            await repository.MutateAsync(call.Id, stored =>
            {
                stored.UpdatedAt = DateTimeOffset.UtcNow;
            }, cancellationToken);
            return false;
        }

        logger.LogInformation("Auto-ending call {CallId} due to insufficient balance. Error: {Error}.", call.Id, error);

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
                stored.Error = "Недостаточно кредитов. Звонок автоматически завершён.";
            }, cancellationToken);
            await twilio.EndCallAsync(ended, cancellationToken);
            costRefresh.Queue(ended.Id);
        }
        catch
        {
            // Ignore end-call transport issues while keeping local state coherent.
        }

        return true;
    }

    /// <summary>
    /// Minutes the call has to be paid for so far. Ringing is free: time counts only from the answer,
    /// so a call that is still ringing needs nothing beyond the prepaid first minute.
    /// </summary>
    public static decimal RequiredMinutes(CallSession call, DateTimeOffset now)
    {
        if (call.AnsweredAt is not { } start)
        {
            return 0m;
        }

        var elapsed = Math.Max(0, (now - start).TotalSeconds);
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
