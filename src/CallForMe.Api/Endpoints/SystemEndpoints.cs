using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Endpoints;

public static class SystemEndpoints
{
    public static void MapSystemEndpoints(this WebApplication app)
    {
        // activeCalls: a deploy waits for it to reach zero, so a restart does not cut a conversation off.
        app.MapGet("/health", (CallForMe.Api.Services.GeminiLive.GeminiBridgeRegistry bridges, ActiveRelayRegistry relays) => Results.Ok(new
        {
            service = "CallForMe.Api",
            status = "ok",
            docs = "/api",
            activeCalls = bridges.Count + relays.Count
        }));

        app.MapGet("/api", (IOptionsMonitor<TwilioOptions> twilio, IOptionsMonitor<AiOptions> ai) => Results.Ok(new
        {
            endpoints = new[]
            {
                "POST /api/calls",
                "GET /api/calls",
                "GET /api/calls/{id}",
                "POST /api/calls/{id}/messages",
                "POST /api/calls/{id}/autopilot",
                "POST /api/calls/{id}/end",
                "GET /api/balance/{clientId}",
                "GET /api/ton/deposit-info",
                "GET /api/ton/deposits",
                "POST /api/ton/refresh",
                "GET /api/usdt/deposit-info",
                "POST /api/promocodes/redeem",
                "GET /api/admin/users",
                "GET /api/admin/ton-payments",
                "GET /api/admin/promocodes",
                "POST /api/admin/promocodes",
                "GET /api/auth/me",
                "POST /api/auth/register",
                "POST /api/auth/login",
                "POST /api/auth/telegram",
                "POST /api/auth/logout",
                "WS /twilio/conversation-relay",
                "SignalR /hubs/calls"
            },
            twilioEnabled = twilio.CurrentValue.IsConfigured,
            aiEnabled = ai.CurrentValue.IsConfigured
        }));
    }
}
