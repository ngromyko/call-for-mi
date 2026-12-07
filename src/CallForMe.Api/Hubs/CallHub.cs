using System.Security.Claims;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace CallForMe.Api.Hubs;

/// <summary>
/// Live updates for the site. Every signed-in connection joins its own user group, which gets
/// "CallUpdated" (any of the user's calls changed) and "BalanceChanged". A call's group, joined while
/// the call is open on screen, adds the word-by-word stream: "TranscriptAdded" and "RemotePartial".
/// </summary>
public sealed class CallHub(ICallRepository calls) : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (CurrentUserId() is { } userId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroupName(userId));
        }

        await base.OnConnectedAsync();
    }

    public async Task SubscribeCall(Guid callId)
    {
        // Only the call's owner may follow its transcript.
        var call = await calls.GetAsync(callId, Context.ConnectionAborted);
        if (call is null || call.UserId is null || call.UserId != CurrentUserId())
        {
            throw new HubException("Call not found.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(callId));
    }

    public Task UnsubscribeCall(Guid callId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(callId));

    public static string GroupName(Guid callId) => $"call:{callId:N}";

    public static string UserGroupName(Guid userId) => $"user:{userId:N}";

    private Guid? CurrentUserId() =>
        Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
