using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

public sealed record TelegramWebAppLoginRequest(string? InitData);

// The site opened as a Telegram Mini App (the bot's menu button or a t.me link): Telegram hands the page a signed
// initData, and the person is signed in with no dialog, on the same account Telegram Login uses (by telegram_id).
public static class TelegramWebAppEndpoints
{
    public static void MapTelegramWebAppEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/telegram-webapp", async (
            TelegramWebAppLoginRequest request,
            HttpContext context,
            IUserRepository users,
            IOptionsMonitor<TelegramAuthOptions> telegram,
            IBillingRepository billing,
            IOptionsMonitor<WelcomeBonusOptions> welcome,
            FreeCalls freeCalls,
            ReferralService referrals,
            UserAvatars avatars,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            var options = telegram.CurrentValue;
            if (!options.Enabled || string.IsNullOrWhiteSpace(options.BotToken))
            {
                return Results.Problem(
                    title: "Telegram Mini App is not configured",
                    detail: "Вход из Telegram пока не настроен.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            // Telegram's own rule of thumb is a day; a longer configured age is not stretched further.
            var maxAge = TimeSpan.FromSeconds(Math.Clamp(options.MaxAuthAgeSeconds, 60, 86400));
            var (webAppUser, error) = TelegramWebAppValidator.Validate(request.InitData, options.BotToken, maxAge, DateTimeOffset.UtcNow);
            if (webAppUser is null)
            {
                logger.LogWarning("Telegram Mini App sign-in rejected: {Error}", error);
                return Results.Problem(title: "Telegram login failed", detail: error, statusCode: StatusCodes.Status401Unauthorized);
            }

            var profile = webAppUser.Profile;
            try
            {
                var (user, created) = await users.GetOrCreateTelegramAsync(profile, cancellationToken);
                await avatars.TrySaveAsync(user.Id, profile.PhotoUrl, cancellationToken);
                if (created)
                {
                    await referrals.AttachFromCookieAsync(context, user.Id, cancellationToken);
                    // Only for a new account: someone who already picked a language on the site keeps it.
                    await RememberLanguageAsync(users, user.Id, webAppUser.LanguageCode, logger, cancellationToken);
                }

                var gift = created
                    ? await AuthEndpoints.GiveWelcomeBonusAsync(billing, freeCalls, welcome.CurrentValue, user, logger, cancellationToken)
                    : AuthEndpoints.WelcomeGift.None;
                await (MetaConversions.Of(context)?.SignedInAsync(context, user.Id, created, cancellationToken) ?? Task.CompletedTask);
                await SignInUserAsync(context, user);
                return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id), welcomeCredits = gift.Credits, freeCallSeconds = gift.FreeCallSeconds, newAccount = created });
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Telegram Mini App sign-in failed while creating or signing in user {TelegramId}.", profile.Id);
                return Results.Problem(
                    title: "Telegram login failed",
                    detail: "Telegram подтвердил вход, но сервер не смог создать сессию.",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        });
    }

    private static async Task RememberLanguageAsync(
        IUserRepository users,
        Guid userId,
        string? language,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (WelcomeEmailService.NormalizeLanguage(language) is not { } code)
        {
            return;
        }

        try
        {
            await users.SetLanguageAsync(userId, code, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Could not save the language of user {UserId}.", userId);
        }
    }
}
