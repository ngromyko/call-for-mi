using CallForMe.Api.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace CallForMe.Api.Services;

/// <summary>Tells the user's open pages that their balance changed (a call minute, a top-up, a promo code).</summary>
public sealed class BalanceSignal(IHubContext<CallHub> hub, ILogger<BalanceSignal> logger)
{
    public void Changed(string clientId, decimal balance)
    {
        if (!clientId.StartsWith("user-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(clientId["user-".Length..], "N", out var userId))
        {
            return;
        }

        _ = hub.Clients.Group(CallHub.UserGroupName(userId))
            .SendAsync("BalanceChanged", new { clientId, balance })
            .ContinueWith(task => logger.LogDebug(task.Exception, "Balance update was not sent."), TaskContinuationOptions.OnlyOnFaulted);
    }
}
