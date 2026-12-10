using System.Globalization;
using System.Security.Claims;
using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Authentication;

namespace CallForMe.Api.Endpoints;

internal static class EndpointHelpers
{
    internal const string UserCookieScheme = "callforme_user";
    internal const string AdminUsername = "admin";
    internal const decimal CallPrice = CallPricing.CreditsPerMinuteUsd;

    internal static string MaskSecret(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        return value.Length <= 8 ? "••••" : $"{value[..4]}…{value[^4..]}";
    }

    internal static IResult AdminRequired() => Results.Problem(
        title: "Admin required",
        detail: "Войдите под пользователем admin.",
        statusCode: StatusCodes.Status401Unauthorized);

    internal static IResult UserRequired() => Results.Problem(
        title: "Login required",
        detail: "Войдите в аккаунт, чтобы видеть и создавать свои звонки.",
        statusCode: StatusCodes.Status401Unauthorized);

    internal static bool IsAdmin(HttpRequest request, AdminOptions admin)
    {
        if (!admin.IsConfigured)
        {
            return false;
        }

        return request.HttpContext.User.Identity?.AuthenticationType == UserCookieScheme && string.Equals(
            request.HttpContext.User.FindFirstValue(ClaimTypes.Name),
            AdminUsername,
            StringComparison.Ordinal);
    }

    internal static async Task SignInUserAsync(HttpContext context, UserAccountView user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username)
        };
        var identity = new ClaimsIdentity(claims, UserCookieScheme);
        await context.SignInAsync(
            UserCookieScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30)
            });
    }

    internal static Guid? CurrentUserId(HttpContext context)
    {
        var value = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }

    internal static Guid? SiteSessionUserId(HttpContext context) =>
        context.User.Identity?.AuthenticationType == UserCookieScheme ? CurrentUserId(context) : null;

    internal static string BalanceClientId(Guid userId) => $"user-{userId:N}";

    /// <summary>
    /// An account's balance ("user-…") is only for that account (or the admin). A guest's balance id is a random id
    /// made on their device, which nobody else knows, so it stays open as before.
    /// </summary>
    internal static bool CanUseBalance(HttpContext context, string clientId, AdminOptions admin)
    {
        if (!clientId.StartsWith("user-", StringComparison.OrdinalIgnoreCase)) return true;
        var userId = CurrentUserId(context);
        return userId is not null && string.Equals(clientId, BalanceClientId(userId.Value), StringComparison.OrdinalIgnoreCase)
               || IsAdmin(context.Request, admin);
    }

    internal static bool CanAccessCall(CallSession call, Guid? userId) =>
        userId is not null && call.UserId == userId;

    internal static async Task<bool> CanAccessCallAsync(
        Guid callId,
        HttpContext context,
        ICallRepository repository,
        CancellationToken cancellationToken)
    {
        var call = await repository.GetAsync(callId, cancellationToken);
        return call is not null && CanAccessCall(call, CurrentUserId(context));
    }

    internal static bool IsValidClientId(string? clientId) =>
        !string.IsNullOrWhiteSpace(clientId) &&
        clientId.Length <= 96 &&
        clientId.All(character => char.IsLetterOrDigit(character) || character is '-' or '_');

    internal static string FirstPresent(string configured, params string[] envNames)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        foreach (var name in envNames)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return configured;
    }

    internal static long FirstPresentLong(long configured, params string[] envNames)
    {
        if (configured > 0)
        {
            return configured;
        }

        foreach (var name in envNames)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
            {
                return parsed;
            }
        }

        return configured;
    }

    internal static string KeepCurrentIfBlankOrMasked(string? incoming, string current)
    {
        if (string.IsNullOrWhiteSpace(incoming) ||
            incoming.Contains('…') ||
            incoming.Contains("...", StringComparison.Ordinal))
        {
            return current;
        }

        return incoming;
    }
}
