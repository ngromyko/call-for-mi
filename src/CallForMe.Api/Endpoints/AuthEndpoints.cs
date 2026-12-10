using CallForMe.Api.Services.GeminiLive;
using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;
using static CallForMe.Api.Endpoints.TelegramLoginValidator;

namespace CallForMe.Api.Endpoints;

public static class AuthEndpoints
{
    // A body without a username or password is turned away before any lookup: nulls used to crash deep in
    // the repository, and only for a username that exists, which told anyone which usernames are taken.
    internal static IResult? MissingCredentials(AuthRequest? request, string title) =>
        string.IsNullOrWhiteSpace(request?.Username) || string.IsNullOrEmpty(request.Password)
            ? Results.Problem(title: title, detail: "Введите username и пароль.", statusCode: StatusCodes.Status400BadRequest)
            : null;

    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/api/auth/me", async (
            HttpContext context,
            IUserRepository users,
            FreeCalls freeCalls,
            CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is null)
            {
                return Results.Ok(new { authenticated = false });
            }

            var user = await users.GetAsync(userId.Value, cancellationToken);
            return user is null
                ? Results.Ok(new { authenticated = false })
                : Results.Ok(new
                {
                    authenticated = true,
                    user,
                    balanceClientId = BalanceClientId(user.Id),
                    // Seconds of the free first call still waiting for this account; 0 when there is none.
                    freeCallSeconds = await freeCalls.AvailableSecondsAsync(user.Id, cancellationToken)
                });
        });

        app.MapPost("/api/auth/register", async (
            AuthRequest request,
            HttpContext context,
            IUserRepository users,
            ReferralService referrals,
            CancellationToken cancellationToken) =>
        {
            if (MissingCredentials(request, "Регистрация не удалась") is { } missing)
            {
                return missing;
            }

            var (user, error) = await users.RegisterAsync(request.Username, request.Password, cancellationToken);
            if (user is null)
            {
                return Results.Problem(title: "Регистрация не удалась", detail: error, statusCode: StatusCodes.Status400BadRequest);
            }

            await referrals.AttachFromCookieAsync(context, user.Id, cancellationToken);

            await (MetaConversions.Of(context)?.SignedInAsync(context, user.Id, true, cancellationToken) ?? Task.CompletedTask);
            await SignInUserAsync(context, user);
            return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id) });
        });

        // The cookie notice was answered: keep (or drop) the visitor's ad cookies for the signed-in account.
        app.MapPost("/api/ads/consent", async (HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = CurrentUserId(context);
            if (userId is not null)
            {
                await (MetaConversions.Of(context)?.SignedInAsync(context, userId.Value, false, cancellationToken) ?? Task.CompletedTask);
            }

            return Results.NoContent();
        });

        app.MapPost("/api/auth/login", async (
            AuthRequest request,
            HttpContext context,
            IUserRepository users,
            CancellationToken cancellationToken) =>
        {
            if (MissingCredentials(request, "Вход не удался") is { } missing)
            {
                return missing;
            }

            var user = await users.ValidateLoginAsync(request.Username, request.Password, cancellationToken);
            if (user is null)
            {
                return Results.Problem(title: "Вход не удался", detail: "Неверный username или пароль.", statusCode: StatusCodes.Status401Unauthorized);
            }

            await (MetaConversions.Of(context)?.SignedInAsync(context, user.Id, false, cancellationToken) ?? Task.CompletedTask);
            await SignInUserAsync(context, user);
            return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id) });
        });

        app.MapPost("/api/auth/telegram", async (
            TelegramLoginRequest request,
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
            if (!options.IsConfigured && !options.IsLegacyConfigured)
            {
                return Results.Problem(
                    title: "Telegram login is not configured",
                    detail: "Telegram-вход пока не настроен.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            TelegramUserProfile? profile;
            string error;
            try
            {
                var idToken = request.IdToken;
                if (!string.IsNullOrWhiteSpace(request.Code))
                {
                    // Telegram returns only to this site's root. The scheme is not compared: behind the proxy the
                    // request may arrive as http; Telegram itself checks the address against the one it sent back to.
                    var redirectUri = (request.RedirectUri ?? "").Trim();
                    if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var returnedTo) ||
                        !string.Equals(returnedTo.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase) ||
                        returnedTo.AbsolutePath != "/")
                    {
                        return Results.Problem(title: "Telegram login failed", detail: "Некорректный адрес возврата.", statusCode: StatusCodes.Status400BadRequest);
                    }

                    (idToken, error) = await ExchangeTelegramCodeAsync(request.Code, request.CodeVerifier ?? "", redirectUri, options, cancellationToken);
                    if (idToken is null)
                    {
                        logger.LogWarning("Telegram code exchange rejected: {Error}", error);
                        return Results.Problem(title: "Telegram login failed", detail: error, statusCode: StatusCodes.Status401Unauthorized);
                    }
                }

                (profile, error) = !string.IsNullOrWhiteSpace(idToken)
                    ? await ValidateTelegramIdTokenAsync(idToken, options, cancellationToken)
                    : ValidateLegacyTelegramLogin(request, options);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Telegram login token validation threw an exception.");
                return Results.Problem(
                    title: "Telegram login failed",
                    detail: "Не удалось проверить Telegram-токен. Попробуйте ещё раз.",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            if (profile is null)
            {
                logger.LogWarning("Telegram login rejected: {Error}", error);
                return Results.Problem(
                    title: "Telegram login failed",
                    detail: error,
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            try
            {
                var (user, created) = await users.GetOrCreateTelegramAsync(profile, cancellationToken);
                await avatars.TrySaveAsync(user.Id, profile.PhotoUrl, cancellationToken);
                if (created)
                {
                    await referrals.AttachFromCookieAsync(context, user.Id, cancellationToken);
                }
                var gift = created ? await GiveWelcomeBonusAsync(billing, freeCalls, welcome.CurrentValue, user, logger, cancellationToken) : WelcomeGift.None;
                await (MetaConversions.Of(context)?.SignedInAsync(context, user.Id, created, cancellationToken) ?? Task.CompletedTask);
                await SignInUserAsync(context, user);
                return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id), welcomeCredits = gift.Credits, freeCallSeconds = gift.FreeCallSeconds, newAccount = created });
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Telegram login failed while creating or signing in user {TelegramId}.", profile.Id);
                return Results.Problem(
                    title: "Telegram login failed",
                    detail: "Telegram подтвердил вход, но сервер не смог создать сессию.",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        });

        app.MapPost("/api/auth/google", async (
            GoogleLoginRequest request,
            HttpContext context,
            IUserRepository users,
            IOptionsMonitor<GoogleAuthOptions> google,
            IBillingRepository billing,
            IOptionsMonitor<WelcomeBonusOptions> welcome,
            FreeCalls freeCalls,
            ReferralService referrals,
            WelcomeEmailService welcomeEmail,
            UserAvatars avatars,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            if (!google.CurrentValue.IsConfigured)
            {
                return Results.Problem(
                    title: "Google login is not configured",
                    detail: "Вход через Google пока не настроен.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            GoogleUserProfile? profile;
            string error;
            try
            {
                (profile, error) = string.IsNullOrWhiteSpace(request.AccessToken)
                    ? await GoogleLoginValidator.ValidateGoogleIdTokenAsync(request.Credential ?? "", google.CurrentValue, cancellationToken)
                    : await GoogleLoginValidator.ValidateGoogleAccessTokenAsync(request.AccessToken, google.CurrentValue, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Google login token validation threw an exception.");
                return Results.Problem(
                    title: "Google login failed",
                    detail: "Не удалось проверить вход через Google. Попробуйте ещё раз.",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            if (profile is null)
            {
                logger.LogWarning("Google login rejected: {Error}", error);
                return Results.Problem(title: "Google login failed", detail: error, statusCode: StatusCodes.Status401Unauthorized);
            }

            var (user, created) = await users.GetOrCreateGoogleAsync(profile, cancellationToken);
            await avatars.TrySaveAsync(user.Id, profile.Picture, cancellationToken);
            if (created)
            {
                await referrals.AttachFromCookieAsync(context, user.Id, cancellationToken);
            }
            var gift = created ? await GiveWelcomeBonusAsync(billing, freeCalls, welcome.CurrentValue, user, logger, cancellationToken) : WelcomeGift.None;
            await RememberLanguageAsync(users, user.Id, request.Language, logger, cancellationToken);
            await (MetaConversions.Of(context)?.SignedInAsync(context, user.Id, created, cancellationToken) ?? Task.CompletedTask);
            await SignInUserAsync(context, user);
            // The welcome mail goes once, in the background: sign-in never waits for it.
            welcomeEmail.Queue(user.Id);
            return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id), welcomeCredits = gift.Credits, freeCallSeconds = gift.FreeCallSeconds, newAccount = created });
        });

        app.MapPost("/api/auth/facebook", async (
            FacebookLoginRequest request,
            HttpContext context,
            IUserRepository users,
            IOptionsMonitor<FacebookAuthOptions> facebook,
            IBillingRepository billing,
            IOptionsMonitor<WelcomeBonusOptions> welcome,
            FreeCalls freeCalls,
            ReferralService referrals,
            WelcomeEmailService welcomeEmail,
            UserAvatars avatars,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            if (!facebook.CurrentValue.IsConfigured)
            {
                return Results.Problem(
                    title: "Facebook login is not configured",
                    detail: "Вход через Facebook пока не настроен.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            FacebookUserProfile? profile;
            string error;
            try
            {
                (profile, error) = await FacebookLoginValidator.ValidateAccessTokenAsync(request.AccessToken ?? "", facebook.CurrentValue, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Only the type: the message of a failed Graph call could carry the request URL with the token.
                logger.LogWarning("Facebook login token validation threw {ExceptionType}.", exception.GetType().Name);
                return Results.Problem(
                    title: "Facebook login failed",
                    detail: "Не удалось проверить вход через Facebook. Попробуйте ещё раз.",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            if (profile is null)
            {
                logger.LogWarning("Facebook login rejected: {Error}", error);
                return Results.Problem(title: "Facebook login failed", detail: error, statusCode: StatusCodes.Status401Unauthorized);
            }

            var (user, created) = await users.GetOrCreateFacebookAsync(profile, cancellationToken);
            await avatars.TrySaveAsync(user.Id, profile.Picture, cancellationToken);
            if (created)
            {
                await referrals.AttachFromCookieAsync(context, user.Id, cancellationToken);
            }
            var gift = created ? await GiveWelcomeBonusAsync(billing, freeCalls, welcome.CurrentValue, user, logger, cancellationToken) : WelcomeGift.None;
            await RememberLanguageAsync(users, user.Id, request.Language, logger, cancellationToken);
            await (MetaConversions.Of(context)?.SignedInAsync(context, user.Id, created, cancellationToken) ?? Task.CompletedTask);
            await SignInUserAsync(context, user);
            // The welcome mail goes once, in the background: sign-in never waits for it.
            welcomeEmail.Queue(user.Id);
            return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id), welcomeCredits = gift.Credits, freeCallSeconds = gift.FreeCallSeconds, newAccount = created });
        });

        // Meta calls this when someone removes the app in Facebook (Settings → Apps and websites).
        // The Facebook link and what Facebook gave us go; calls and payments stay (they are accounting records).
        // The form is read by hand: Meta posts without our antiforgery token.
        app.MapPost("/api/auth/facebook/data-deletion", async (
            HttpContext context,
            IUserRepository users,
            UserAvatars avatars,
            IOptionsMonitor<FacebookAuthOptions> facebook,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            if (!context.Request.HasFormContentType)
            {
                return Results.BadRequest();
            }

            var form = await context.Request.ReadFormAsync(cancellationToken);
            if (FacebookLoginValidator.ReadSignedRequestUserId(form["signed_request"].ToString(), facebook.CurrentValue) is not { } facebookId)
            {
                return Results.BadRequest();
            }

            var code = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
            if (await users.RemoveFacebookDataAsync(facebookId, cancellationToken) is { } removed && removed.CreatedByFacebook)
            {
                await avatars.DeleteAsync(removed.UserId, cancellationToken);
            }

            logger.LogInformation("Facebook data deletion request handled, confirmation code {Code}.", code);
            return Results.Json(new
            {
                url = $"https://callforme.xyz/privacy/#facebook-deletion?code={code}",
                confirmation_code = code
            });
        });

        app.MapPost("/api/auth/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync(UserCookieScheme);
            return Results.NoContent();
        });

        // The connection key for AI assistants (MCP). Managed only from a browser session,
        // so a leaked key cannot mint or revoke keys itself.
        app.MapGet("/api/account/mcp-key", async (HttpContext context, IUserRepository users, CancellationToken cancellationToken) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            var info = await users.GetApiKeyInfoAsync(userId, cancellationToken);
            return Results.Ok(new { exists = info is not null, hint = info?.Hint, createdAt = info?.CreatedAt });
        });

        app.MapPost("/api/account/mcp-key", async (HttpContext context, IUserRepository users, CancellationToken cancellationToken) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            var key = await users.CreateApiKeyAsync(userId, cancellationToken);
            return Results.Ok(new { key });
        });

        app.MapDelete("/api/account/mcp-key", async (HttpContext context, IUserRepository users, CancellationToken cancellationToken) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            await users.RevokeApiKeyAsync(userId, cancellationToken);
            return Results.NoContent();
        });

        // The voice the assistant speaks with on this user's calls, from the list the admin offers.
        app.MapGet("/api/account/voice", async (HttpContext context, IUserRepository users, CancellationToken cancellationToken) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            return Results.Ok(new { voice = await users.GetVoiceAsync(userId, cancellationToken) ?? "" });
        });

        app.MapPost("/api/account/voice", async (
            HttpContext context,
            SaveUserVoiceRequest request,
            IUserRepository users,
            IOptionsMonitor<TwilioOptions> twilio,
            CancellationToken cancellationToken) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            var voice = (request.Voice ?? "").Trim();
            if (voice.Length > 0 && twilio.CurrentValue.UserVoices.All(item => item.Id != voice) && !GeminiVoices.IsUserChoice(voice))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["voice"] = ["Этого голоса нет в списке."] });
            }

            await users.SetVoiceAsync(userId, voice, cancellationToken);
            return Results.Ok(new { voice });
        });

        // Invite a friend: the account's link code and how many friends came and paid.
        app.MapGet("/api/account/referral", async (HttpContext context, ReferralService referrals, CancellationToken cancellationToken) =>
            SiteSessionUserId(context) is { } userId
                ? Results.Ok(await referrals.GetStatsAsync(userId, cancellationToken))
                : UserRequired());

        // The signed-in user's profile photo (from Google, Facebook or Telegram sign-in), kept on our server.
        app.MapGet("/api/account/avatar", async (HttpContext context, UserAvatars avatars, CancellationToken cancellationToken) =>
        {
            if (CurrentUserId(context) is not { } userId ||
                await avatars.GetAsync(userId, cancellationToken) is not { } avatar)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(avatar.Data, avatar.ContentType, lastModified: avatar.UpdatedAt);
        });

        // The invite bonuses without an account: shown to visitors as a reason to sign up.
        app.MapGet("/api/referral/terms", (Microsoft.Extensions.Options.IOptionsMonitor<ReferralOptions> referral) =>
            Results.Ok(new { referral.CurrentValue.ReferrerCredits, referral.CurrentValue.InviteeCredits }));

        // Notifications on this device while the site is closed.
        app.MapGet("/api/push/key", (PushService push) => Results.Ok(new { publicKey = push.PublicKey }));

        app.MapPost("/api/push/subscribe", async (HttpContext context, PushSubscribeRequest request, PushService push, CancellationToken cancellationToken) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            // Only real push services: the server posts to this address.
            if (!Uri.TryCreate(request.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps ||
                request.Endpoint!.Length > 1000 ||
                string.IsNullOrWhiteSpace(request.P256dh) || request.P256dh.Length > 200 ||
                string.IsNullOrWhiteSpace(request.Auth) || request.Auth.Length > 100)
            {
                return Results.BadRequest();
            }

            await push.SubscribeAsync(userId, request.Endpoint, request.P256dh, request.Auth, cancellationToken);
            return Results.NoContent();
        });

        app.MapPost("/api/push/unsubscribe", async (HttpContext context, PushUnsubscribeRequest request, PushService push, CancellationToken cancellationToken) =>
        {
            if (SiteSessionUserId(context) is null)
            {
                return UserRequired();
            }

            if (!string.IsNullOrWhiteSpace(request.Endpoint))
            {
                await push.UnsubscribeAsync(request.Endpoint, cancellationToken);
            }

            return Results.NoContent();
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

    /// <summary>What a new account was given: a free first call (its free seconds), or credits when that offer is off.</summary>
    internal readonly record struct WelcomeGift(decimal Credits, int FreeCallSeconds)
    {
        public static readonly WelcomeGift None = new(0m, 0);
    }

    // A new Google, Facebook or Telegram account gets one free first call; with that offer switched off, the
    // welcome credits instead. A failed gift must not block the sign-in: the account is created either way.
    internal static async Task<WelcomeGift> GiveWelcomeBonusAsync(
        IBillingRepository billing,
        FreeCalls freeCalls,
        WelcomeBonusOptions options,
        UserAccountView user,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            if (options.EffectiveFreeCallSeconds is > 0 and var seconds)
            {
                return await freeCalls.GrantAsync(user.Id, seconds, cancellationToken) ? new WelcomeGift(0m, seconds) : WelcomeGift.None;
            }

            if (options.Credits <= 0)
            {
                return WelcomeGift.None;
            }

            await billing.CreditBalanceAsync(BalanceClientId(user.Id), options.Credits, cancellationToken);
            return new WelcomeGift(options.Credits, 0);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Could not give the welcome bonus to new user {UserId}.", user.Id);
            return WelcomeGift.None;
        }
    }
}
