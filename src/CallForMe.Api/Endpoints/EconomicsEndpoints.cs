using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

public static class EconomicsEndpoints
{
    public static void MapEconomicsEndpoints(this WebApplication app)
    {
        // Money in, money out and what is left over the last N days (UTC), with Twilio's own bill to check against.
        app.MapGet("/api/admin/economics", async (HttpRequest request, IOptionsMonitor<AdminOptions> admin, CallEconomics economics, CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var days = int.TryParse(request.Query["days"], out var value) ? Math.Clamp(value, 1, 120) : 30;
            var to = DateOnly.FromDateTime(DateTime.UtcNow);
            return Results.Ok(await economics.ReportAsync(to.AddDays(1 - days), to, cancellationToken));
        });

        // Asks Twilio and Stripe again now, instead of waiting for the next round.
        app.MapPost("/api/admin/economics/refresh", async (HttpRequest request, IOptionsMonitor<AdminOptions> admin, CostSweepService sweep, CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            await sweep.RunOnceAsync(cancellationToken, force: true);
            return Results.NoContent();
        });
    }
}
