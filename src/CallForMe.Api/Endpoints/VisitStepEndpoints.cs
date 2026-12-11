using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

public sealed record VisitStepRequest(string? Step, string? Source);

public static class VisitStepEndpoints
{
    public static void MapVisitStepEndpoints(this WebApplication app)
    {
        app.MapPost("/api/steps", async (VisitStepRequest request, HttpContext context, VisitSteps steps, CancellationToken cancellationToken) =>
        {
            if (!VisitSteps.IsRobot(context.Request.Headers.UserAgent.ToString()))
            {
                await steps.CountAsync(request.Step, request.Source, DateTimeOffset.UtcNow, cancellationToken);
            }
            return Results.NoContent();
        });

        app.MapGet("/api/admin/steps", async (int? days, HttpRequest request, IOptionsMonitor<AdminOptions> admin, VisitSteps steps, CancellationToken cancellationToken) =>
            IsAdmin(request, admin.CurrentValue)
                ? Results.Ok(new { steps = VisitSteps.Steps, totals = await steps.ListAsync(days ?? 7, DateTimeOffset.UtcNow, cancellationToken) })
                : AdminRequired());
    }
}
