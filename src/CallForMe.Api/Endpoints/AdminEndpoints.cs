using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;
using static CallForMe.Api.Endpoints.PaymentHelpers;

namespace CallForMe.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        app.MapGet("/api/admin/status", (HttpRequest request, IOptionsMonitor<AdminOptions> admin) => Results.Ok(new
        {
            configured = admin.CurrentValue.IsConfigured,
            authenticated = IsAdmin(request, admin.CurrentValue)
        }));

        app.MapGet("/api/admin/users", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IUserRepository users,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await users.ListWithStatsAsync(cancellationToken));
        });

        app.MapGet("/api/admin/promocodes", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await billing.ListPromoCodesAsync(cancellationToken));
        });

        app.MapPost("/api/admin/promocodes", async (
            CreatePromoCodeRequest request,
            HttpRequest httpRequest,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var errors = ValidateCreatePromoCode(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var promo = await billing.CreatePromoCodeAsync(
                request.Code.Trim(),
                request.Amount,
                request.MaxRedemptions,
                request.ExpiresAt,
                cancellationToken);
            return Results.Created($"/api/admin/promocodes/{promo.Id}", promo);
        });

        app.MapPatch("/api/admin/promocodes/{id:guid}", async (
            Guid id,
            SetPromoCodeActiveRequest request,
            HttpRequest httpRequest,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var promo = await billing.SetPromoCodeActiveAsync(id, request.Active, cancellationToken);
            return promo is null ? Results.NotFound() : Results.Ok(promo);
        });

        app.MapGet("/api/admin/ton-payments", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await billing.ListTonPaymentsAsync(null, cancellationToken));
        });
    }
}
