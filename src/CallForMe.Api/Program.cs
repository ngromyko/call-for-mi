using System.Net.WebSockets;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO;
using CallForMe.Api.Contracts;
using CallForMe.Api.Hubs;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using QRCoder;

const string UserCookieScheme = "callforme_user";
const string AdminUsername = "admin";
const decimal CallPrice = CallPricing.CreditsPerMinuteUsd;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

builder.Services.Configure<TwilioOptions>(builder.Configuration.GetSection(TwilioOptions.SectionName));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection(AiOptions.SectionName));
builder.Services.Configure<CallAgentOptions>(builder.Configuration.GetSection(CallAgentOptions.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection(AdminOptions.SectionName));
builder.Services.Configure<TelegramAuthOptions>(builder.Configuration.GetSection(TelegramAuthOptions.SectionName));
builder.Services.Configure<TonPaymentsOptions>(builder.Configuration.GetSection(TonPaymentsOptions.SectionName));
builder.Services.Configure<UsdtPaymentsOptions>(builder.Configuration.GetSection(UsdtPaymentsOptions.SectionName));
builder.Services.PostConfigure<TwilioOptions>(options =>
{
    options.AccountSid = FirstPresent(options.AccountSid, "TWILIO_ACCOUNT_SID", "TWILIO__ACCOUNT_SID");
    options.AuthToken = FirstPresent(options.AuthToken, "TWILIO_AUTH_TOKEN", "TWILIO__AUTH_TOKEN");
    options.FromNumber = FirstPresent(options.FromNumber, "TWILIO_FROM_NUMBER", "TWILIO_PHONE_NUMBER", "TWILIO__FROM_NUMBER");
    options.PublicBaseUrl = FirstPresent(options.PublicBaseUrl, "TWILIO_PUBLIC_BASE_URL", "TWILIO__PUBLIC_BASE_URL");
    if (!options.Enabled &&
        !string.IsNullOrWhiteSpace(options.AccountSid) &&
        !string.IsNullOrWhiteSpace(options.AuthToken))
    {
        options.Enabled = true;
    }
});
builder.Services.PostConfigure<AiOptions>(options =>
{
    options.ApiKey = string.Equals(options.Provider, AiOptions.Anthropic, StringComparison.OrdinalIgnoreCase)
        ? FirstPresent(options.ApiKey, "ANTHROPIC_API_KEY", "AI__APIKEY", "AI__API_KEY")
        : FirstPresent(options.ApiKey, "OPENAI_API_KEY", "AI__APIKEY", "AI__API_KEY", "ANTHROPIC_API_KEY");
    options.Normalize();
    if (!options.Enabled && !string.IsNullOrWhiteSpace(options.ApiKey))
    {
        options.Enabled = true;
    }
});
builder.Services.PostConfigure<AdminOptions>(options =>
{
    options.Password = FirstPresent(options.Password, "CALLFORME_ADMIN_PASSWORD", "ADMIN_PASSWORD", "ADMIN__PASSWORD");
});
builder.Services.PostConfigure<TelegramAuthOptions>(options =>
{
    options.ClientId = FirstPresentLong(options.ClientId, "TELEGRAM_CLIENT_ID", "TELEGRAM_AUTH_CLIENT_ID", "TELEGRAM__CLIENT_ID", "TelegramAuth__ClientId", "TELEGRAMAUTH__CLIENTID");
    options.ClientSecret = FirstPresent(options.ClientSecret, "TELEGRAM_CLIENT_SECRET", "TELEGRAM_AUTH_CLIENT_SECRET", "TELEGRAM__CLIENT_SECRET", "TelegramAuth__ClientSecret", "TELEGRAMAUTH__CLIENTSECRET");
    options.BotUsername = FirstPresent(options.BotUsername, "TELEGRAM_BOT_USERNAME", "TELEGRAM_AUTH_BOT_USERNAME", "TELEGRAM__BOT_USERNAME", "TelegramAuth__BotUsername", "TELEGRAMAUTH__BOTUSERNAME");
    options.BotToken = FirstPresent(options.BotToken, "TELEGRAM_BOT_TOKEN", "TELEGRAM_AUTH_BOT_TOKEN", "TELEGRAM__BOT_TOKEN", "TelegramAuth__BotToken", "TELEGRAMAUTH__BOTTOKEN");
    if (!options.Enabled && (options.ClientId > 0 || options.IsLegacyConfigured))
    {
        options.Enabled = true;
    }
});

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader().AllowAnyMethod().AllowCredentials()
            .SetIsOriginAllowed(_ => true));
});
builder.Services.AddAuthentication(UserCookieScheme)
    .AddCookie(UserCookieScheme, options =>
    {
        options.Cookie.Name = "callforme_user";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
    });
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHttpClient<TwilioCallService>();
builder.Services.AddHttpClient<AiConversationService>();
builder.Services.AddHttpClient<TonApiClient>();
builder.Services.AddHttpClient<TonPriceClient>();
builder.Services.AddSingleton<TwilioRequestValidator>();
builder.Services.AddSingleton<SqliteDatabase>();
builder.Services.AddSingleton<ICallRepository, SqliteCallRepository>();
builder.Services.AddSingleton<IBillingRepository, SqliteBillingRepository>();
builder.Services.AddSingleton<IUserRepository, SqliteUserRepository>();
builder.Services.AddSingleton<ActiveRelayRegistry>();
builder.Services.AddSingleton<ConversationOrchestrator>();
builder.Services.AddSingleton<ICallJournal>(provider => provider.GetRequiredService<ConversationOrchestrator>());
builder.Services.AddSingleton<ICallLine>(provider => provider.GetRequiredService<ActiveRelayRegistry>());
builder.Services.AddSingleton<ICallBrain>(provider => provider.GetRequiredService<AiConversationService>());
builder.Services.AddSingleton<ICallHangup, CallHangupService>();
builder.Services.AddSingleton<CallAgentManager>();
builder.Services.AddSingleton<CallBillingService>();
builder.Services.AddSingleton<TwilioCostRefreshService>();
builder.Services.AddSingleton<TonDepositMonitor>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<TonDepositMonitor>());
builder.Services.AddHostedService<CallMinuteBillingService>();
builder.Services.AddSingleton<LocalSettingsWriter>();

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
// A connection key ("Authorization: Bearer cfm_…") signs the request in as its account,
// so AI assistants use the same API as the site. A key never opens the admin tools,
// even the admin's own key: those need a browser session (see IsAdmin).
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated != true && McpEndpoint.BearerKey(context.Request) is { } key)
    {
        var keyUser = await context.RequestServices.GetRequiredService<IUserRepository>()
            .FindByApiKeyAsync(key, context.RequestAborted);
        if (keyUser is not null)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, keyUser.Id.ToString()),
                new Claim(ClaimTypes.Name, keyUser.Username)
            ], McpEndpoint.KeyAuthenticationType));
        }
    }

    await next();
});
app.UseWebSockets();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        context.Context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        context.Context.Response.Headers.Pragma = "no-cache";
        context.Context.Response.Headers.Expires = "0";
    }
});

app.MapGet("/health", () => Results.Ok(new
{
    service = "CallForMe.Api",
    status = "ok",
    docs = "/api"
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

app.MapGet("/api/auth/me", async (
    HttpContext context,
    IUserRepository users,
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
            balanceClientId = BalanceClientId(user.Id)
        });
});

app.MapPost("/api/auth/register", async (
    AuthRequest request,
    HttpContext context,
    IUserRepository users,
    CancellationToken cancellationToken) =>
{
    var (user, error) = await users.RegisterAsync(request.Username, request.Password, cancellationToken);
    if (user is null)
    {
        return Results.Problem(title: "Регистрация не удалась", detail: error, statusCode: StatusCodes.Status400BadRequest);
    }

    await SignInUserAsync(context, user);
    return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id) });
});

app.MapPost("/api/auth/login", async (
    AuthRequest request,
    HttpContext context,
    IUserRepository users,
    CancellationToken cancellationToken) =>
{
    var user = await users.ValidateLoginAsync(request.Username, request.Password, cancellationToken);
    if (user is null)
    {
        return Results.Problem(title: "Вход не удался", detail: "Неверный username или пароль.", statusCode: StatusCodes.Status401Unauthorized);
    }

    await SignInUserAsync(context, user);
    return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id) });
});

app.MapPost("/api/auth/telegram", async (
    TelegramLoginRequest request,
    HttpContext context,
    IUserRepository users,
    IOptionsMonitor<TelegramAuthOptions> telegram,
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
        (profile, error) = !string.IsNullOrWhiteSpace(request.IdToken)
            ? await ValidateTelegramIdTokenAsync(request.IdToken, options, cancellationToken)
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
        var user = await users.GetOrCreateTelegramAsync(profile, cancellationToken);
        await SignInUserAsync(context, user);
        return Results.Ok(new { authenticated = true, user, balanceClientId = BalanceClientId(user.Id) });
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

app.MapMcp();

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

app.MapGet("/api/balance/{clientId}", async (
    string clientId,
    IBillingRepository billing,
    CancellationToken cancellationToken) =>
{
    if (!IsValidClientId(clientId))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["clientId"] = ["Некорректный идентификатор клиента."]
        });
    }

    return Results.Ok(await billing.GetBalanceAsync(clientId, cancellationToken));
});

app.MapPost("/api/promocodes/redeem", async (
    RedeemPromoCodeRequest request,
    IBillingRepository billing,
    CancellationToken cancellationToken) =>
{
    var errors = ValidateRedeemPromoCode(request);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var (balance, error) = await billing.RedeemPromoCodeAsync(
        request.ClientId.Trim(),
        request.Code.Trim(),
        cancellationToken);
    return balance is null
        ? Results.Problem(title: "Промокод не применён", detail: error, statusCode: StatusCodes.Status400BadRequest)
        : Results.Ok(balance);
});

app.MapGet("/api/ton/deposits", async (
    HttpContext context,
    IBillingRepository billing,
    CancellationToken cancellationToken) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    return Results.Ok(await billing.ListTonPaymentsAsync(BalanceClientId(userId.Value), cancellationToken));
});

app.MapGet("/api/ton/deposit-info", async (
    HttpContext context,
    IOptionsMonitor<TonPaymentsOptions> ton,
    TonPriceClient tonPrice,
    CancellationToken cancellationToken) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var options = ton.CurrentValue;
    var clientId = BalanceClientId(userId.Value);
    var comment = TonDepositComment.FromClientId(clientId);
    var creditsPerTon = await tonPrice.GetTonUsdPriceAsync(options.CreditsPerTon, cancellationToken);
    if (!options.IsConfigured)
    {
        return Results.Ok(new
        {
            enabled = false,
            walletAddress = "",
            comment,
            creditsPerTon,
            minTonAmount = options.MinTonAmount,
            paymentLink = ""
        });
    }

    var wallet = options.WalletAddress.Trim();
    return Results.Ok(new
    {
        enabled = true,
        walletAddress = wallet,
        comment,
        creditsPerTon,
        minTonAmount = options.MinTonAmount,
        paymentLink = CreateTonTransferLink(wallet, options.MinTonAmount, comment)
    });
});

app.MapGet("/api/usdt/deposit-info", (
    HttpContext context,
    IOptionsMonitor<UsdtPaymentsOptions> usdt) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var options = usdt.CurrentValue;
    var clientId = BalanceClientId(userId.Value);
    var comment = TonDepositComment.FromClientId(clientId);
    if (!options.IsConfigured)
    {
        return Results.Ok(new
        {
            enabled = false,
            walletAddress = "",
            network = string.IsNullOrWhiteSpace(options.WalletAddress) ? "TON" : NormalizeUsdtNetwork(options.Network),
            comment,
            creditsPerUsdt = options.CreditsPerUsdt,
            minUsdtAmount = options.MinUsdtAmount,
            jettonMasterAddress = NormalizeUsdtJettonMaster(options.JettonMasterAddress),
            paymentLink = ""
        });
    }

    var wallet = options.WalletAddress.Trim();
    var network = NormalizeUsdtNetwork(options.Network);
    var jettonMaster = NormalizeUsdtJettonMaster(options.JettonMasterAddress);
    return Results.Ok(new
    {
        enabled = true,
        walletAddress = wallet,
        network,
        comment,
        creditsPerUsdt = options.CreditsPerUsdt,
        minUsdtAmount = options.MinUsdtAmount,
        jettonMasterAddress = jettonMaster,
        paymentLink = CreateUsdtTransferLink(wallet, network, options.MinUsdtAmount, comment, jettonMaster)
    });
});

app.MapPost("/api/ton/refresh", async (
    HttpContext context,
    TonDepositMonitor monitor,
    IBillingRepository billing,
    CancellationToken cancellationToken) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    await monitor.CheckOnceAsync(cancellationToken);
    var clientId = BalanceClientId(userId.Value);
    return Results.Ok(new
    {
        balance = await billing.GetBalanceAsync(clientId, cancellationToken),
        deposits = await billing.ListTonPaymentsAsync(clientId, cancellationToken)
    });
});

app.MapGet("/api/ton/qr", (
    HttpContext context,
    string? amount,
    IOptionsMonitor<TonPaymentsOptions> ton) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var options = ton.CurrentValue;
    if (!options.IsConfigured)
    {
        return Results.Problem(
            title: "TON payments are not configured",
            detail: "Пополнение в GRAM пока не настроено.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var tonAmount = options.MinTonAmount;
    if (!string.IsNullOrWhiteSpace(amount) &&
        decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
    {
        tonAmount = Math.Max(parsed, options.MinTonAmount);
    }

    var clientId = BalanceClientId(userId.Value);
    var comment = TonDepositComment.FromClientId(clientId);
    var transferLink = CreateTonTransferLink(options.WalletAddress.Trim(), tonAmount, comment);
    using var generator = new QRCodeGenerator();
    using var data = generator.CreateQrCode(transferLink, QRCodeGenerator.ECCLevel.Q);
    var qrCode = new PngByteQRCode(data);
    var bytes = qrCode.GetGraphic(8);
    return Results.File(bytes, "image/png");
});

app.MapGet("/api/usdt/qr", (
    HttpContext context,
    string? amount,
    IOptionsMonitor<UsdtPaymentsOptions> usdt) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var options = usdt.CurrentValue;
    if (!options.IsConfigured)
    {
        return Results.Problem(
            title: "USDT payments are not configured",
            detail: "USDT-пополнение пока не настроено.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var usdtAmount = options.MinUsdtAmount;
    if (!string.IsNullOrWhiteSpace(amount) &&
        decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
    {
        usdtAmount = Math.Max(parsed, options.MinUsdtAmount);
    }

    var clientId = BalanceClientId(userId.Value);
    var comment = TonDepositComment.FromClientId(clientId);
    var network = NormalizeUsdtNetwork(options.Network);
    var paymentText = UsdtPaymentsOptions.IsTonNetworkValue(network)
        ? CreateUsdtTransferLink(options.WalletAddress.Trim(), network, usdtAmount, comment, NormalizeUsdtJettonMaster(options.JettonMasterAddress))
        : CreateUsdtPaymentText(options.WalletAddress.Trim(), network, usdtAmount, comment);
    using var generator = new QRCodeGenerator();
    using var data = generator.CreateQrCode(paymentText, QRCodeGenerator.ECCLevel.Q);
    var qrCode = new PngByteQRCode(data);
    var bytes = qrCode.GetGraphic(8);
    return Results.File(bytes, "image/png");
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

app.MapGet("/api/config", (HttpRequest request, IOptionsMonitor<TwilioOptions> twilio, IOptionsMonitor<AiOptions> ai, IOptionsMonitor<AdminOptions> admin, IOptionsMonitor<TelegramAuthOptions> telegram, IOptionsMonitor<TonPaymentsOptions> ton, IOptionsMonitor<UsdtPaymentsOptions> usdt) =>
{
    var twilioOptions = twilio.CurrentValue;
    var aiOptions = ai.CurrentValue;
    var twilioCredentialsOk = twilioOptions.CredentialsValid is not false;
    var readyForRealCalls = twilioOptions.IsConfigured && aiOptions.IsConfigured && twilioCredentialsOk;
    var setupReason = SetupReason(twilioOptions, aiOptions);
    var telegramOptions = telegram.CurrentValue;
    var tonOptions = ton.CurrentValue;
    var usdtOptions = usdt.CurrentValue;
    return Results.Ok(new
    {
        twilioEnabled = twilioOptions.IsConfigured,
        aiEnabled = aiOptions.IsConfigured,
        readyForRealCalls,
        callPricePerMinute = CallPrice,
        setupReason,
        twilioCredentialsValid = twilioOptions.CredentialsValid,
        twilioMissing = twilioOptions.Missing(),
        aiMissing = aiOptions.Missing(),
        publicBaseUrl = twilioOptions.PublicBaseUrl,
        fromNumber = string.IsNullOrWhiteSpace(twilioOptions.FromNumber) ? "" : twilioOptions.FromNumber,
        accountSid = MaskSecret(twilioOptions.AccountSid),
        hasAuthToken = !string.IsNullOrWhiteSpace(twilioOptions.AuthToken),
        aiModel = aiOptions.Model,
        aiProvider = aiOptions.Provider,
        hasAiKey = !string.IsNullOrWhiteSpace(aiOptions.ApiKey),
        adminConfigured = admin.CurrentValue.IsConfigured,
        adminAuthenticated = IsAdmin(request, admin.CurrentValue),
        telegramAuth = new
        {
            enabled = telegramOptions.IsConfigured || telegramOptions.IsLegacyConfigured,
            clientId = telegramOptions.IsConfigured ? telegramOptions.ClientId : 0,
            botUsername = telegramOptions.IsLegacyConfigured
                ? telegramOptions.BotUsername.Trim().TrimStart('@')
                : ""
        },
        tonPayments = new
        {
            enabled = tonOptions.IsConfigured,
            walletAddress = tonOptions.WalletAddress,
            creditsPerTon = tonOptions.CreditsPerTon,
            minTonAmount = tonOptions.MinTonAmount
        },
        usdtPayments = new
        {
            enabled = usdtOptions.IsConfigured,
            walletAddress = usdtOptions.WalletAddress,
            network = string.IsNullOrWhiteSpace(usdtOptions.WalletAddress) ? "TON" : NormalizeUsdtNetwork(usdtOptions.Network),
            creditsPerUsdt = usdtOptions.CreditsPerUsdt,
            minUsdtAmount = usdtOptions.MinUsdtAmount,
            jettonMasterAddress = NormalizeUsdtJettonMaster(usdtOptions.JettonMasterAddress)
        }
    });
});

app.MapPost("/api/config/openai", async (
    HttpRequest httpRequest,
    SaveOpenAiSettingsRequest request,
    IOptionsMonitor<AdminOptions> admin,
    LocalSettingsWriter writer,
    CancellationToken cancellationToken) =>
{
    if (!IsAdmin(httpRequest, admin.CurrentValue))
    {
        return AdminRequired();
    }

    var provider = string.Equals(request.Provider?.Trim(), AiOptions.Anthropic, StringComparison.OrdinalIgnoreCase)
        ? AiOptions.Anthropic
        : AiOptions.OpenAi;
    var apiKey = request.ApiKey?.Trim() ?? "";
    var isClaudeKey = apiKey.StartsWith("sk-ant-", StringComparison.Ordinal);
    if (provider == AiOptions.Anthropic ? !isClaudeKey : !apiKey.StartsWith("sk-", StringComparison.Ordinal) || isClaudeKey)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["apiKey"] = [provider == AiOptions.Anthropic
                ? "Ключ Claude должен начинаться с sk-ant-."
                : "Ключ OpenAI должен начинаться с sk- (ключ sk-ant- — это Claude, выберите его в списке)."]
        });
    }

    await writer.SaveAiAsync(provider, apiKey, request.Model?.Trim(), cancellationToken);
    return Results.Ok(new { aiEnabled = true, aiProvider = provider, message = "AI key saved locally." });
});

app.MapPost("/api/config/twilio", async (
    HttpRequest httpRequest,
    SaveTwilioSettingsRequest request,
    IOptionsMonitor<TwilioOptions> twilio,
    IOptionsMonitor<AdminOptions> admin,
    LocalSettingsWriter writer,
    CancellationToken cancellationToken) =>
{
    if (!IsAdmin(httpRequest, admin.CurrentValue))
    {
        return AdminRequired();
    }

    var current = twilio.CurrentValue;
    var accountSid = KeepCurrentIfBlankOrMasked(request.AccountSid, current.AccountSid);
    var authToken = KeepCurrentIfBlankOrMasked(request.AuthToken, current.AuthToken);
    var fromNumber = KeepCurrentIfBlankOrMasked(request.FromNumber, current.FromNumber);
    var publicBaseUrl = KeepCurrentIfBlankOrMasked(request.PublicBaseUrl, current.PublicBaseUrl);
    var errors = new Dictionary<string, string[]>();
    if (string.IsNullOrWhiteSpace(accountSid) || !accountSid.StartsWith("AC", StringComparison.Ordinal))
    {
        errors["accountSid"] = ["Вставьте полный Twilio Account SID."];
    }

    if (string.IsNullOrWhiteSpace(authToken) || authToken.Length < 16)
    {
        errors["authToken"] = ["Вставьте Twilio Auth Token."];
    }

    if (string.IsNullOrWhiteSpace(fromNumber) || !fromNumber.Trim().StartsWith('+'))
    {
        errors["fromNumber"] = ["Twilio номер должен быть в формате +1234567890."];
    }

    if (!TwilioOptions.IsUsablePublicBaseUrl(publicBaseUrl))
    {
        errors["publicBaseUrl"] = ["Нужен публичный HTTPS URL, не localhost."];
    }

    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    await writer.SaveTwilioAsync(
        accountSid,
        authToken,
        fromNumber.Trim(),
        publicBaseUrl.Trim(),
        cancellationToken);
    return Results.Ok(new { twilioEnabled = true, accountSid = MaskSecret(accountSid) });
});

app.MapPost("/api/config/twilio/check", async (
    HttpRequest httpRequest,
    TwilioCallService twilio,
    IOptionsMonitor<AdminOptions> admin,
    LocalSettingsWriter writer,
    CancellationToken cancellationToken) =>
{
    if (!IsAdmin(httpRequest, admin.CurrentValue))
    {
        return AdminRequired();
    }

    try
    {
        await twilio.CheckCredentialsAsync(cancellationToken);
        await writer.SaveTwilioCredentialCheckAsync(true, null, cancellationToken);
        return Results.Ok(new { ok = true, message = "Twilio credentials are valid." });
    }
    catch (TwilioApiException exception)
    {
        await writer.SaveTwilioCredentialCheckAsync(false, exception.Message, cancellationToken);
        return Results.Problem(
            title: "Twilio credentials failed",
            detail: exception.Message,
            statusCode: StatusCodes.Status400BadRequest);
    }
});

app.MapPost("/api/config/ton", async (
    HttpRequest httpRequest,
    SaveTonPaymentsSettingsRequest request,
    IOptionsMonitor<AdminOptions> admin,
    LocalSettingsWriter writer,
    CancellationToken cancellationToken) =>
{
    if (!IsAdmin(httpRequest, admin.CurrentValue))
    {
        return AdminRequired();
    }

    var wallet = request.WalletAddress?.Trim() ?? "";
    var errors = new Dictionary<string, string[]>();
    if (!TonPaymentsOptions.IsLikelyTonAddress(wallet))
    {
        errors["walletAddress"] = ["Введите TON wallet address."];
    }

    if (request.CreditsPerTon <= 0)
    {
        errors["creditsPerTon"] = ["Курс должен быть больше нуля."];
    }

    if (request.MinTonAmount <= 0)
    {
        errors["minTonAmount"] = ["Минимальная сумма должна быть больше нуля."];
    }

    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    await writer.SaveTonPaymentsAsync(wallet, request.CreditsPerTon, request.MinTonAmount, cancellationToken);
    return Results.Ok(new { tonPaymentsEnabled = true });
});

app.MapPost("/api/config/usdt", async (
    HttpRequest httpRequest,
    SaveUsdtPaymentsSettingsRequest request,
    IOptionsMonitor<AdminOptions> admin,
    LocalSettingsWriter writer,
    CancellationToken cancellationToken) =>
{
    if (!IsAdmin(httpRequest, admin.CurrentValue))
    {
        return AdminRequired();
    }

    var wallet = request.WalletAddress?.Trim() ?? "";
    var network = string.IsNullOrWhiteSpace(request.Network) ? "TON" : request.Network.Trim();
    var errors = new Dictionary<string, string[]>();
    if (UsdtPaymentsOptions.IsTonNetworkValue(network) && !TonPaymentsOptions.IsLikelyTonAddress(wallet))
    {
        errors["walletAddress"] = ["Введите TON wallet address для USDT on TON."];
    }
    else if (!UsdtPaymentsOptions.IsTonNetworkValue(network) && !UsdtPaymentsOptions.IsLikelyWalletAddress(wallet))
    {
        errors["walletAddress"] = ["Введите USDT wallet address."];
    }

    if (string.IsNullOrWhiteSpace(network) || network.Length > 32)
    {
        errors["network"] = ["Введите сеть USDT, например TON."];
    }

    if (request.CreditsPerUsdt <= 0)
    {
        errors["creditsPerUsdt"] = ["Курс должен быть больше нуля."];
    }

    if (request.MinUsdtAmount <= 0)
    {
        errors["minUsdtAmount"] = ["Минимальная сумма должна быть больше нуля."];
    }

    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    await writer.SaveUsdtPaymentsAsync(wallet, network, request.CreditsPerUsdt, request.MinUsdtAmount, cancellationToken);
    return Results.Ok(new { usdtPaymentsEnabled = true });
});

app.MapGet("/api/calls", async (HttpContext context, ICallRepository repository, CancellationToken cancellationToken) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var calls = await repository.ListAsync(cancellationToken);
    return Results.Ok(calls.Where(call => CanAccessCall(call, userId)));
});

app.MapGet("/api/calls/{id:guid}", async (Guid id, HttpContext context, ICallRepository repository, CancellationToken cancellationToken) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var call = await repository.GetAsync(id, cancellationToken);
    return call is null || !CanAccessCall(call, userId) ? Results.NotFound() : Results.Ok(call);
});

app.MapPost("/api/calls", async (
    CreateCallRequest request,
    HttpContext context,
    ICallRepository repository,
    IBillingRepository billing,
    TwilioCallService twilio,
    CallAgentManager agents,
    ConversationOrchestrator orchestrator,
    ILoggerFactory loggerFactory,
    IOptionsMonitor<AiOptions> ai,
    CancellationToken cancellationToken) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var errors = RequestValidation.Validate(request);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var balanceClientId = BalanceClientId(userId.Value);
    var balance = await billing.GetBalanceAsync(balanceClientId, cancellationToken);
    if (balance.Balance < CallPrice)
    {
        return Results.Problem(
            title: "Balance required",
            detail: $"Одна минута стоит {CallPrice:0.00} USD (кредиты). Пополните баланс, чтобы начать звонок.",
            statusCode: StatusCodes.Status402PaymentRequired);
    }

    if (!twilio.IsConfigured)
    {
        return Results.Problem(
            title: "Twilio is not configured",
            detail: "Set Twilio:Enabled=true, AccountSid, AuthToken, FromNumber, and PublicBaseUrl to start real calls.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    if (!ai.CurrentValue.IsConfigured)
    {
        return Results.Problem(
            title: "AI is not configured",
            detail: "Set AI:Enabled=true and AI:ApiKey to translate and answer real calls.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var call = new CallSession
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        DisplayName = CreateDisplayName(request.DisplayName, request.Prompt),
        NamedByUser = !string.IsNullOrWhiteSpace(request.DisplayName),
        PhoneNumber = request.PhoneNumber.Trim(),
        Prompt = request.Prompt.Trim(),
        Language = NormalizeCallLanguage(request.Language, request.PhoneNumber),
        UserLanguage = string.IsNullOrWhiteSpace(request.UserLanguage) ? "ru-RU" : request.UserLanguage.Trim(),
        AutoPilot = request.AutoPilot,
        RecordingConsentConfirmed = request.RecordingConsentConfirmed,
        Status = CallStatus.Queued,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    var debit = await billing.DebitBalanceAsync(balanceClientId, CallPrice, cancellationToken);
    if (debit.Balance is null)
    {
        return Results.Problem(
            title: "Balance required",
            detail: debit.Error ?? $"Одна минута стоит {CallPrice:0.00} USD (кредиты).",
            statusCode: StatusCodes.Status402PaymentRequired);
    }

    await repository.CreateAsync(call, cancellationToken);

    try
    {
        var sid = await twilio.StartCallAsync(call, cancellationToken);
        call = (await repository.MutateAsync(call.Id, stored =>
        {
            stored.TwilioCallSid = sid;
            // The status webhook may already have moved the call further along.
            if (stored.Status is CallStatus.Queued or CallStatus.Created)
            {
                stored.Status = CallStatus.Calling;
            }

            stored.Error = null;
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken))!;
        agents.PrepareOpening(call);
    }
    catch (TwilioApiException exception)
    {
        await billing.CreditBalanceAsync(balanceClientId, CallPrice, CancellationToken.None);
        await repository.MutateAsync(call.Id, stored =>
        {
            stored.Status = CallStatus.Failed;
            stored.Error = exception.Message;
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);

        return Results.Problem(
            title: "Twilio call failed",
            detail: exception.Message,
            statusCode: StatusCodes.Status400BadRequest);
    }
    catch (Exception exception)
    {
        await billing.CreditBalanceAsync(balanceClientId, CallPrice, CancellationToken.None);
        await repository.MutateAsync(call.Id, stored =>
        {
            stored.Status = CallStatus.Failed;
            stored.Error = exception.Message;
            stored.UpdatedAt = DateTimeOffset.UtcNow;
        }, cancellationToken);
        throw;
    }

    if (string.IsNullOrWhiteSpace(request.DisplayName))
    {
        // Nobody named the call: the AI names it from the goal, the way chat apps title a conversation.
        var unnamed = call;
        _ = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await orchestrator.NameCallAsync(unnamed, timeout.Token);
            }
            catch (Exception exception)
            {
                loggerFactory.CreateLogger("CallNaming").LogWarning(exception, "Could not name call {CallId}.", unnamed.Id);
            }
        });
    }

    return Results.Created($"/api/calls/{call.Id}", call);
});

// "Find places and call them all": the AI searches the web and returns places with phone numbers.
// Nothing is called here; the client shows the list and starts ordinary calls for the places the user keeps.
app.MapPost("/api/place-search", async (
    PlaceSearchRequest request,
    HttpContext context,
    IBillingRepository billing,
    AiConversationService aiService,
    IOptionsMonitor<AiOptions> ai,
    ILoggerFactory loggerFactory,
    CancellationToken cancellationToken) =>
{
    var userId = CurrentUserId(context);
    if (userId is null)
    {
        return UserRequired();
    }

    var query = (request.Query ?? "").Trim();
    if (query.Length is < 10 or > 600)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["query"] = ["Describe what to find and what to ask, in 10 to 600 characters."]
        });
    }

    if (!ai.CurrentValue.IsConfigured)
    {
        return Results.Problem(title: "AI is not configured", statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    // A search costs the service money, so it is for accounts that can pay for at least one call.
    var balance = await billing.GetBalanceAsync(BalanceClientId(userId.Value), cancellationToken);
    if (balance.Balance < CallPrice)
    {
        return Results.Problem(
            title: "Balance required",
            detail: $"Одна минута стоит {CallPrice:0.00} USD (кредиты). Пополните баланс, чтобы искать и звонить.",
            statusCode: StatusCodes.Status402PaymentRequired);
    }

    if (!PlaceSearchThrottle.TryEnter(userId.Value))
    {
        return Results.Problem(title: "Too many searches", detail: "Подождите несколько секунд и повторите поиск.", statusCode: StatusCodes.Status429TooManyRequests);
    }

    try
    {
        var language = string.IsNullOrWhiteSpace(request.UserLanguage) ? "ru-RU" : request.UserLanguage.Trim();
        var found = await aiService.FindPlacesAsync(query, language, cancellationToken);
        return Results.Ok(found ?? new AiPlaceSearch("", []));
    }
    catch (Exception exception) when (exception is not OperationCanceledException)
    {
        loggerFactory.CreateLogger("PlaceSearch").LogWarning(exception, "Place search failed.");
        return Results.Problem(title: "Search failed", detail: "Поиск не удался. Попробуйте ещё раз.", statusCode: StatusCodes.Status502BadGateway);
    }
});

app.MapPost("/api/calls/{id:guid}/messages", async (
    Guid id,
    HttpContext context,
    SendMessageRequest request,
    ICallRepository repository,
    ConversationOrchestrator orchestrator,
    CallAgentManager agents,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Text))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["text"] = ["Message text is required."]
        });
    }

    if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
    {
        return Results.NotFound();
    }

    var call = await orchestrator.SendOperatorMessageAsync(
        id,
        request.Text.Trim(),
        request.SpokenText?.Trim(),
        cancellationToken);
    if (call is not null)
    {
        var spoken = call.Transcript.LastOrDefault(entry => entry.Source == "operator")?.Text ?? request.Text;
        agents.Post(id, AgentSignal.OperatorSpoke(spoken));
    }

    return call is null ? Results.NotFound() : Results.Ok(call);
});

// A secret code (identifier, PIN, phone-banking code) typed by the user. It goes to the line as keypad tones
// and is held only in memory for that moment: it is not stored, logged or shown to the AI.
app.MapPost("/api/calls/{id:guid}/secret-digits", async (
    Guid id,
    HttpContext context,
    SendSecretDigitsRequest request,
    ICallRepository repository,
    ActiveRelayRegistry line,
    CallAgentManager agents,
    CancellationToken cancellationToken) =>
{
    var digits = new string((request.Digits ?? "").Where(ch => !char.IsWhiteSpace(ch) && ch != '-').ToArray());
    if (digits.Length is 0 or > 32 || digits.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('*' or '#')))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["digits"] = ["Только цифры, * и #, не больше 32 знаков."]
        });
    }

    if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
    {
        return Results.NotFound();
    }

    if (!line.IsConnected(id))
    {
        return Results.Conflict(new { message = "Звонок уже не на линии." });
    }

    agents.Post(id, AgentSignal.SecretDigits(digits));
    return Results.Ok(new { sent = true });
});

app.MapPost("/api/calls/{id:guid}/autopilot", async (
    Guid id,
    HttpContext context,
    SetAutoPilotRequest request,
    ICallRepository repository,
    ConversationOrchestrator orchestrator,
    CancellationToken cancellationToken) =>
{
    if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
    {
        return Results.NotFound();
    }

    var call = await orchestrator.SetAutoPilotAsync(id, request.Enabled, cancellationToken);
    return call is null ? Results.NotFound() : Results.Ok(call);
});

app.MapPost("/api/calls/{id:guid}/end", async (
    Guid id,
    HttpContext context,
    ICallRepository repository,
    ConversationOrchestrator orchestrator,
    TwilioCallService twilio,
    TwilioCostRefreshService costRefresh,
    CancellationToken cancellationToken) =>
{
    if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
    {
        return Results.NotFound();
    }

    var call = await orchestrator.EndAsync(id, cancellationToken);
    if (call is null)
    {
        return Results.NotFound();
    }

    try
    {
        await twilio.EndCallAsync(call, cancellationToken);
    }
    catch (TwilioApiException exception) when (IsAlreadyEndedTwilioError(exception))
    {
    }
    costRefresh.Queue(call.Id);
    return Results.Ok(call);
});

app.MapPost("/api/calls/{id:guid}/summary", async (
    Guid id,
    HttpContext context,
    ICallRepository repository,
    ConversationOrchestrator orchestrator,
    CancellationToken cancellationToken) =>
{
    if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
    {
        return Results.NotFound();
    }

    var call = await orchestrator.EnsureSummaryAsync(id, cancellationToken);
    return call is null ? Results.NotFound() : Results.Ok(call);
});

app.MapPost("/api/calls/{id:guid}/hide", async (
    Guid id,
    HttpContext context,
    ICallRepository repository,
    CancellationToken cancellationToken) =>
{
    if (!await CanAccessCallAsync(id, context, repository, cancellationToken))
    {
        return Results.NotFound();
    }

    var call = await repository.MutateAsync(id, stored =>
    {
        stored.Hidden = true;
        stored.UpdatedAt = DateTimeOffset.UtcNow;
    }, cancellationToken);
    return call is null ? Results.NotFound() : Results.NoContent();
});

app.MapPost("/twilio/voice", async (
    HttpRequest request,
    ICallRepository repository,
    TwilioRequestValidator validator,
    IOptionsMonitor<TwilioOptions> options,
    CancellationToken cancellationToken) =>
{
    var form = await request.ReadFormAsync(cancellationToken);
    if (!validator.IsValid(request, form))
    {
        return Results.Unauthorized();
    }

    if (!Guid.TryParse(request.Query["callId"], out var callId))
    {
        return Results.BadRequest("Missing callId.");
    }

    var call = await repository.GetAsync(callId, cancellationToken);
    if (call is null)
    {
        return Results.NotFound();
    }

    var xml = TwimlFactory.CreateConversationRelay(call, options.CurrentValue);
    return Results.Text(xml, "application/xml", Encoding.UTF8);
});

app.MapPost("/twilio/status", async (
    HttpRequest request,
    ICallRepository repository,
    TwilioRequestValidator validator,
    ConversationOrchestrator orchestrator,
    CallBillingService billing,
    TwilioCostRefreshService costRefresh,
    Microsoft.AspNetCore.SignalR.IHubContext<CallHub> hub,
    CancellationToken cancellationToken) =>
{
    var form = await request.ReadFormAsync(cancellationToken);
    if (!validator.IsValid(request, form))
    {
        return Results.Unauthorized();
    }

    if (!Guid.TryParse(request.Query["callId"], out var callId))
    {
        return Results.BadRequest("Missing callId.");
    }

    var status = form["CallStatus"].ToString();
    var sid = form["CallSid"].ToString();
    long? duration = long.TryParse(form["CallDuration"], out var parsedDuration) ? parsedDuration : null;
    var call = await repository.MutateAsync(callId, stored =>
    {
        var now = DateTimeOffset.UtcNow;
        var mapped = TwilioStatusMapper.Map(status);
        // Webhooks can arrive late or out of order: never reopen a finished call or step backwards.
        if (IsLiveStatus(stored.Status) && (!IsLiveStatus(mapped) || StatusRank(mapped) >= StatusRank(stored.Status)))
        {
            stored.Status = mapped;
        }

        if (!IsLiveStatus(stored.Status))
        {
            stored.Agent.Phase = CallPhase.Ended;
            stored.Agent.PendingQuestion = null;
        }

        if (!string.IsNullOrWhiteSpace(sid))
        {
            stored.TwilioCallSid = sid;
        }

        if (stored.Status == CallStatus.Ringing)
        {
            stored.RingingAt ??= now;
        }
        else if (stored.Status == CallStatus.InProgress)
        {
            stored.AnsweredAt ??= now;
        }
        else if (!IsLiveStatus(stored.Status))
        {
            stored.CompletedAt ??= now;
        }

        AddTerminalStatusMessage(stored, now);

        if (ShouldClearCallError(stored.Status))
        {
            stored.Error = null;
        }

        stored.DurationSeconds = duration ?? stored.DurationSeconds;
        stored.Usage = CallUsageMetrics.From(stored);
        if (!IsLiveStatus(stored.Status))
        {
            stored.Billing = billing.Calculate(stored);
        }

        stored.UpdatedAt = now;
    }, cancellationToken);

    if (call is null)
    {
        return Results.NotFound();
    }

    await hub.Clients.Group(CallHub.GroupName(call.Id)).SendAsync("CallUpdated", call, cancellationToken);

    if (!IsLiveStatus(call.Status))
    {
        costRefresh.Queue(call.Id);
    }

    if (call.Status == CallStatus.Completed)
    {
        await orchestrator.EnsureSummaryAsync(call.Id, cancellationToken);
    }

    return Results.NoContent();
});

app.Map("/twilio/conversation-relay", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var validator = context.RequestServices.GetRequiredService<TwilioRequestValidator>();
    if (!validator.IsValidWebSocket(context.Request))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    var socket = await context.WebSockets.AcceptWebSocketAsync();
    var registry = context.RequestServices.GetRequiredService<ActiveRelayRegistry>();
    var orchestrator = context.RequestServices.GetRequiredService<ConversationOrchestrator>();
    var agents = context.RequestServices.GetRequiredService<CallAgentManager>();
    var relayLogger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ConversationRelay");
    var relayHub = context.RequestServices.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<CallHub>>();
    Guid? callId = null;
    CallAgentSession? session = null;
    var buffer = new byte[32 * 1024];

    try
    {
        while (socket.State == WebSocketState.Open)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer, context.RequestAborted);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed", context.RequestAborted);
                    return;
                }

                message.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            // The loop only listens and forwards: the agent session does the thinking, so a slow or
            // failed AI request can never block the line or drop the call.
            try
            {
                using var document = JsonDocument.Parse(message.ToArray());
                var root = document.RootElement;
                var type = root.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : null;

                if (type == "setup")
                {
                    callId = ConversationRelayMessageParser.GetCallId(root);
                    if (callId is not null)
                    {
                        registry.Register(callId.Value, socket);
                        await orchestrator.MarkConnectedAsync(callId.Value, context.RequestAborted);
                        session = agents.Start(callId.Value);
                    }
                }
                else if (session is null)
                {
                    continue;
                }
                else if (type == "prompt")
                {
                    var text = ConversationRelayMessageParser.GetVoicePrompt(root);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        var final = ConversationRelayMessageParser.IsFinal(root);
                        session.Post(final ? AgentSignal.Final(text) : AgentSignal.Partial(text));
                        if (!final && callId is { } liveCallId)
                        {
                            // Words as they are being said, so the screen fills in live instead of jumping a sentence at a time.
                            _ = relayHub.Clients.Group(CallHub.GroupName(liveCallId))
                                .SendAsync("RemotePartial", new { callId = liveCallId, text }, context.RequestAborted);
                        }
                    }
                }
                else if (type == "interrupt")
                {
                    session.Post(AgentSignal.Interrupted(ConversationRelayMessageParser.GetHeardUntilInterrupt(root)));
                }
                else if (type == "dtmf")
                {
                    var digit = ConversationRelayMessageParser.GetDigit(root);
                    if (!string.IsNullOrWhiteSpace(digit))
                    {
                        session.Post(AgentSignal.Digit(digit));
                    }
                }
                else if (type == "error")
                {
                    relayLogger.LogWarning("ConversationRelay error for call {CallId}: {Message}", callId, root.GetRawText());
                }
            }
            catch (JsonException exception)
            {
                relayLogger.LogWarning(exception, "Ignored a malformed ConversationRelay message for call {CallId}.", callId);
            }
        }
    }
    catch (OperationCanceledException)
    {
    }
    catch (WebSocketException exception)
    {
        relayLogger.LogInformation(exception, "ConversationRelay socket closed for call {CallId}.", callId);
    }
    finally
    {
        if (callId is not null)
        {
            if (session is not null)
            {
                agents.Stop(callId.Value, session);
            }

            registry.Unregister(callId.Value, socket);
        }
    }
});

app.MapHub<CallHub>("/hubs/calls");
var adminHtmlPath = Path.Combine(app.Environment.WebRootPath, "index.html");
app.MapGet("/admin", () => File.Exists(adminHtmlPath)
    ? Results.File(adminHtmlPath, "text/html")
    : Results.Problem(
        title: "Admin page is unavailable",
        detail: "Не найден файл wwwroot/index.html.",
        statusCode: StatusCodes.Status500InternalServerError));
app.MapGet("/admin.html", () => Results.Redirect("/admin", permanent: false));
app.MapGet("/admin/{*path}", () => File.Exists(adminHtmlPath)
    ? Results.File(adminHtmlPath, "text/html")
    : Results.Problem(
        title: "Admin page is unavailable",
        detail: "Не найден файл wwwroot/index.html.",
        statusCode: StatusCodes.Status500InternalServerError));

app.Run();

static async Task<(TelegramUserProfile? Profile, string Error)> ValidateTelegramIdTokenAsync(
    string idToken,
    TelegramAuthOptions options,
    CancellationToken cancellationToken)
{
    if (!options.IsConfigured)
    {
        return (null, "Новый Telegram Login не настроен.");
    }

    var parts = idToken.Split('.');
    if (parts.Length != 3)
    {
        return (null, "Некорректный Telegram id_token.");
    }

    JsonDocument header;
    JsonDocument payload;
    try
    {
        header = JsonDocument.Parse(Base64UrlDecode(parts[0]));
        payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
    }
    catch
    {
        return (null, "Некорректный Telegram id_token.");
    }

    using (header)
    using (payload)
    {
        var rootHeader = header.RootElement;
        var alg = rootHeader.TryGetProperty("alg", out var algElement) ? algElement.GetString() : "";
        var kid = rootHeader.TryGetProperty("kid", out var kidElement) ? kidElement.GetString() : "";
        if (!string.Equals(alg, "RS256", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(kid))
        {
            return (null, "Неподдерживаемая подпись Telegram id_token.");
        }

        var root = payload.RootElement;
        var issuer = GetJsonString(root, "iss") ?? "";
        if (!string.Equals(issuer, "https://oauth.telegram.org", StringComparison.Ordinal))
        {
            return (null, "Некорректный issuer Telegram id_token.");
        }

        var clientId = options.ClientId.ToString(CultureInfo.InvariantCulture);
        if (!JsonClaimEquals(root, "aud", clientId))
        {
            return (null, "Telegram id_token выпущен не для этого приложения.");
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var exp = GetJsonInt64(root, "exp") ?? 0;
        if (exp <= now)
        {
            return (null, "Telegram id_token устарел.");
        }

        var iat = GetJsonInt64(root, "iat") ?? now;
        var maxAge = Math.Max(options.MaxAuthAgeSeconds, 60);
        if (now - iat > maxAge)
        {
            return (null, "Telegram-сессия устарела. Повторите вход.");
        }

        var signedData = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        var signature = Base64UrlDecode(parts[2]);
        if (!await VerifyTelegramRs256SignatureAsync(kid, signedData, signature, cancellationToken))
        {
            return (null, "Подпись Telegram id_token не прошла проверку.");
        }

        var id = GetJsonInt64(root, "id") ?? 0;
        if (id <= 0)
        {
            var subject = GetJsonString(root, "sub") ?? "";
            if (!long.TryParse(subject, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
            {
                return (null, "Telegram не вернул user id.");
            }
        }

        var username = GetJsonString(root, "preferred_username") ?? GetJsonString(root, "username");
        var firstName = GetJsonString(root, "given_name") ?? GetJsonString(root, "first_name");
        var lastName = GetJsonString(root, "family_name") ?? GetJsonString(root, "last_name");
        var name = GetJsonString(root, "name");
        if (string.IsNullOrWhiteSpace(firstName) && string.IsNullOrWhiteSpace(lastName))
        {
            (firstName, lastName) = SplitTelegramName(name);
        }

        var picture = GetJsonString(root, "picture") ?? GetJsonString(root, "photo_url");
        return (new TelegramUserProfile(id, username, firstName, lastName, picture), "");
    }
}

static async Task<bool> VerifyTelegramRs256SignatureAsync(
    string kid,
    byte[] signedData,
    byte[] signature,
    CancellationToken cancellationToken)
{
    using var http = new HttpClient();
    using var response = await http.GetAsync("https://oauth.telegram.org/.well-known/jwks.json", cancellationToken);
    if (!response.IsSuccessStatusCode)
    {
        return false;
    }

    await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
    using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    foreach (var key in document.RootElement.GetProperty("keys").EnumerateArray())
    {
        var keyId = key.TryGetProperty("kid", out var kidElement) ? kidElement.GetString() : "";
        var alg = key.TryGetProperty("alg", out var algElement) ? algElement.GetString() : "";
        var kty = key.TryGetProperty("kty", out var ktyElement) ? ktyElement.GetString() : "";
        if (!string.Equals(keyId, kid, StringComparison.Ordinal) ||
            !string.Equals(alg, "RS256", StringComparison.Ordinal) ||
            !string.Equals(kty, "RSA", StringComparison.Ordinal))
        {
            continue;
        }

        var modulus = Base64UrlDecode(key.GetProperty("n").GetString() ?? "");
        var exponent = Base64UrlDecode(key.GetProperty("e").GetString() ?? "");
        using var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters
        {
            Modulus = modulus,
            Exponent = exponent
        });
        return rsa.VerifyData(signedData, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    return false;
}

static byte[] Base64UrlDecode(string value)
{
    var base64 = value.Replace('-', '+').Replace('_', '/');
    base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
    return Convert.FromBase64String(base64);
}

static string? GetJsonString(JsonElement root, string propertyName)
{
    if (!root.TryGetProperty(propertyName, out var element))
    {
        return null;
    }

    return element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null
    };
}

static long? GetJsonInt64(JsonElement root, string propertyName)
{
    if (!root.TryGetProperty(propertyName, out var element))
    {
        return null;
    }

    if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var number))
    {
        return number;
    }

    if (element.ValueKind == JsonValueKind.String &&
        long.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
    {
        return parsed;
    }

    return null;
}

static bool JsonClaimEquals(JsonElement root, string propertyName, string expected)
{
    if (!root.TryGetProperty(propertyName, out var element))
    {
        return false;
    }

    if (element.ValueKind == JsonValueKind.Array)
    {
        return element.EnumerateArray().Any(item => JsonElementEquals(item, expected));
    }

    return JsonElementEquals(element, expected);
}

static bool JsonElementEquals(JsonElement element, string expected)
{
    var value = element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetRawText(),
        _ => null
    };

    return string.Equals(value, expected, StringComparison.Ordinal);
}

static (string? FirstName, string? LastName) SplitTelegramName(string? name)
{
    if (string.IsNullOrWhiteSpace(name))
    {
        return (null, null);
    }

    var parts = name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    return parts.Length == 1 ? (parts[0], null) : (parts[0], parts[1]);
}

static (TelegramUserProfile? Profile, string Error) ValidateLegacyTelegramLogin(
    TelegramLoginRequest request,
    TelegramAuthOptions options)
{
    if (!options.IsLegacyConfigured)
    {
        return (null, "Legacy Telegram Login не настроен.");
    }

    if (request.Id <= 0 ||
        request.AuthDate <= 0 ||
        string.IsNullOrWhiteSpace(request.Hash))
    {
        return (null, "Некорректные данные Telegram.");
    }

    var authDate = DateTimeOffset.FromUnixTimeSeconds(request.AuthDate);
    var maxAge = TimeSpan.FromSeconds(Math.Max(options.MaxAuthAgeSeconds, 60));
    if (DateTimeOffset.UtcNow - authDate > maxAge)
    {
        return (null, "Telegram-сессия устарела. Повторите вход.");
    }

    var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
    {
        ["auth_date"] = request.AuthDate.ToString(CultureInfo.InvariantCulture),
        ["id"] = request.Id.ToString(CultureInfo.InvariantCulture)
    };
    AddTelegramField(fields, "first_name", request.FirstName);
    AddTelegramField(fields, "last_name", request.LastName);
    AddTelegramField(fields, "photo_url", request.PhotoUrl);
    AddTelegramField(fields, "username", request.Username);

    var dataCheckString = string.Join('\n', fields.Select(pair => $"{pair.Key}={pair.Value}"));
    var secretKey = SHA256.HashData(Encoding.UTF8.GetBytes(options.BotToken.Trim()));
    using var hmac = new HMACSHA256(secretKey);
    var computed = hmac.ComputeHash(Encoding.UTF8.GetBytes(dataCheckString));
    var provided = HexToBytes(request.Hash.Trim());
    if (provided is null ||
        provided.Length != computed.Length ||
        !CryptographicOperations.FixedTimeEquals(provided, computed))
    {
        return (null, "Подпись Telegram не прошла проверку.");
    }

    return (new TelegramUserProfile(
        request.Id,
        request.Username,
        request.FirstName,
        request.LastName,
        request.PhotoUrl), "");
}

static void AddTelegramField(SortedDictionary<string, string> fields, string name, string? value)
{
    if (!string.IsNullOrWhiteSpace(value))
    {
        fields[name] = value;
    }
}

static byte[]? HexToBytes(string value)
{
    if (value.Length % 2 != 0)
    {
        return null;
    }

    var bytes = new byte[value.Length / 2];
    for (var index = 0; index < bytes.Length; index++)
    {
        var span = value.AsSpan(index * 2, 2);
        if (!byte.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[index]))
        {
            return null;
        }
    }

    return bytes;
}

static string MaskSecret(string value)
{
    if (string.IsNullOrWhiteSpace(value))
    {
        return "";
    }

    return value.Length <= 8 ? "••••" : $"{value[..4]}…{value[^4..]}";
}

static IResult AdminRequired() => Results.Problem(
    title: "Admin required",
    detail: "Войдите под пользователем admin.",
    statusCode: StatusCodes.Status401Unauthorized);

static IResult UserRequired() => Results.Problem(
    title: "Login required",
    detail: "Войдите в аккаунт, чтобы видеть и создавать свои звонки.",
    statusCode: StatusCodes.Status401Unauthorized);

static bool IsAdmin(HttpRequest request, AdminOptions admin)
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

static async Task SignInUserAsync(HttpContext context, UserAccountView user)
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

static Guid? CurrentUserId(HttpContext context)
{
    var value = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
    return Guid.TryParse(value, out var id) ? id : null;
}

static Guid? SiteSessionUserId(HttpContext context) =>
    context.User.Identity?.AuthenticationType == UserCookieScheme ? CurrentUserId(context) : null;

static string BalanceClientId(Guid userId) => $"user-{userId:N}";

static bool CanAccessCall(CallSession call, Guid? userId) =>
    userId is not null && call.UserId == userId;

static async Task<bool> CanAccessCallAsync(
    Guid callId,
    HttpContext context,
    ICallRepository repository,
    CancellationToken cancellationToken)
{
    var call = await repository.GetAsync(callId, cancellationToken);
    return call is not null && CanAccessCall(call, CurrentUserId(context));
}

static bool IsValidClientId(string? clientId) =>
    !string.IsNullOrWhiteSpace(clientId) &&
    clientId.Length <= 96 &&
    clientId.All(character => char.IsLetterOrDigit(character) || character is '-' or '_');

static string CreateTonTransferLink(string walletAddress, decimal tonAmount, string comment)
{
    var nanotons = decimal.ToInt64(decimal.Round(tonAmount * 1_000_000_000m, 0));
    return $"https://app.tonkeeper.com/transfer/{Uri.EscapeDataString(walletAddress)}?amount={nanotons}&text={Uri.EscapeDataString(comment)}";
}

static string CreateUsdtTransferLink(string walletAddress, string network, decimal usdtAmount, string comment, string jettonMasterAddress)
{
    if (!UsdtPaymentsOptions.IsTonNetworkValue(network))
    {
        return "";
    }

    var micros = decimal.ToInt64(decimal.Round(usdtAmount * 1_000_000m, 0));
    return $"https://app.tonkeeper.com/transfer/{Uri.EscapeDataString(walletAddress)}?jetton={Uri.EscapeDataString(jettonMasterAddress)}&amount={micros}&text={Uri.EscapeDataString(comment)}";
}

static string CreateUsdtPaymentText(string walletAddress, string network, decimal usdtAmount, string comment)
{
    return string.Join('\n', new[]
    {
        "USDT payment",
        $"Network: {(string.IsNullOrWhiteSpace(network) ? "TRC20" : network.Trim())}",
        $"Address: {walletAddress}",
        $"Amount: {usdtAmount.ToString(CultureInfo.InvariantCulture)} USDT",
        $"Comment: {comment}"
    });
}

static string NormalizeUsdtNetwork(string? network) =>
    UsdtPaymentsOptions.IsTonNetworkValue(network) ? "TON" : network!.Trim();

static string NormalizeUsdtJettonMaster(string? jettonMasterAddress) =>
    string.IsNullOrWhiteSpace(jettonMasterAddress)
        ? UsdtPaymentsOptions.TetherUsdtTonJettonMaster
        : jettonMasterAddress.Trim();

static Dictionary<string, string[]> ValidateRedeemPromoCode(RedeemPromoCodeRequest request)
{
    var errors = new Dictionary<string, string[]>();
    if (!IsValidClientId(request.ClientId))
    {
        errors["clientId"] = ["Некорректный идентификатор клиента."];
    }

    if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Trim().Length < 3)
    {
        errors["code"] = ["Введите промокод."];
    }

    return errors;
}

static Dictionary<string, string[]> ValidateCreatePromoCode(CreatePromoCodeRequest request)
{
    var errors = new Dictionary<string, string[]>();
    var code = request.Code?.Trim();
    if (string.IsNullOrWhiteSpace(code) || code.Length < 3 || code.Length > 32 ||
        !code.All(character => char.IsLetterOrDigit(character) || character is '-' or '_'))
    {
        errors["code"] = ["Код должен быть 3-32 символа: буквы, цифры, дефис или подчёркивание."];
    }

    if (request.Amount <= 0)
    {
        errors["amount"] = ["Сумма должна быть больше нуля."];
    }

    if (request.MaxRedemptions is <= 0)
    {
        errors["maxRedemptions"] = ["Лимит активаций должен быть больше нуля."];
    }

    return errors;
}

static string FirstPresent(string configured, params string[] envNames)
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

static long FirstPresentLong(long configured, params string[] envNames)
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

static string KeepCurrentIfBlankOrMasked(string? incoming, string current)
{
    if (string.IsNullOrWhiteSpace(incoming) ||
        incoming.Contains('…') ||
        incoming.Contains("...", StringComparison.Ordinal))
    {
        return current;
    }

    return incoming;
}

static string NormalizeCallLanguage(string? language, string? phoneNumber)
{
    if (!string.IsNullOrWhiteSpace(language) &&
        !language.Equals("auto", StringComparison.OrdinalIgnoreCase))
    {
        return language.Trim();
    }

    // "Auto": speech recognition and the voice both need one concrete language, otherwise Twilio
    // falls back to English and mishears everything else. The country code is the best first guess.
    var phone = phoneNumber?.Trim() ?? "";
    (string Prefix, string Language)[] byCountry =
    [
        ("+48", "pl-PL"), ("+49", "de-DE"), ("+43", "de-DE"), ("+380", "uk-UA"), ("+7", "ru-RU"),
        ("+34", "es-ES"), ("+33", "fr-FR"), ("+39", "it-IT"), ("+420", "cs-CZ"),
        ("+44", "en-US"), ("+1", "en-US"), ("+61", "en-US"), ("+353", "en-US")
    ];
    foreach (var (prefix, guessed) in byCountry.OrderByDescending(item => item.Prefix.Length))
    {
        if (phone.StartsWith(prefix, StringComparison.Ordinal))
        {
            return guessed;
        }
    }

    return "auto";
}

static bool ShouldClearCallError(CallStatus status) => status is
    CallStatus.Queued or
    CallStatus.Calling or
    CallStatus.Ringing or
    CallStatus.InProgress or
    CallStatus.Completed;

static bool IsAlreadyEndedTwilioError(TwilioApiException exception) =>
    (exception.StatusCode == StatusCodes.Status400BadRequest ||
     exception.StatusCode == StatusCodes.Status404NotFound) &&
    (exception.Message.Contains("completed", StringComparison.OrdinalIgnoreCase) ||
     exception.Message.Contains("not in-progress", StringComparison.OrdinalIgnoreCase) ||
     exception.Message.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
     exception.TwilioCode is 20001 or 21220);

static int StatusRank(CallStatus status) => status switch
{
    CallStatus.Created => 0,
    CallStatus.Queued => 1,
    CallStatus.Calling => 2,
    CallStatus.Ringing => 3,
    CallStatus.InProgress => 4,
    _ => 5
};

static bool IsLiveStatus(CallStatus status) => status is
    CallStatus.Created or
    CallStatus.Queued or
    CallStatus.Calling or
    CallStatus.Ringing or
    CallStatus.InProgress;

static void AddTerminalStatusMessage(CallSession call, DateTimeOffset timestamp)
{
    if (IsLiveStatus(call.Status) || call.Status == CallStatus.Completed)
    {
        return;
    }

    var text = call.Status switch
    {
        CallStatus.NoAnswer => "Собеседник не поднял трубку.",
        CallStatus.Busy => "Линия была занята.",
        CallStatus.Canceled => "Звонок отменён до разговора.",
        CallStatus.Failed => string.IsNullOrWhiteSpace(call.Error)
            ? "Звонок не удалось выполнить."
            : $"Звонок не удалось выполнить: {call.Error}",
        _ => ""
    };
    if (string.IsNullOrWhiteSpace(text) ||
        call.Transcript.Any(entry => entry.Speaker == TranscriptSpeaker.System && entry.Text == text))
    {
        return;
    }

    call.Transcript.Add(new TranscriptEntry
    {
        Speaker = TranscriptSpeaker.System,
        Text = text,
        Source = "twilio-status",
        Timestamp = timestamp
    });
}

static string CreateDisplayName(string? displayName, string prompt)
{
    if (!string.IsNullOrWhiteSpace(displayName))
    {
        return displayName.Trim();
    }

    var lower = prompt.ToLowerInvariant();
    if (lower.Contains("врач") || lower.Contains("клиник") || lower.Contains("doctor") || lower.Contains("clinic"))
    {
        return "Клиника";
    }

    if (lower.Contains("банк") || lower.Contains("bank"))
    {
        return "Банк";
    }

    if (lower.Contains("достав") || lower.Contains("delivery") || lower.Contains("courier"))
    {
        return "Доставка";
    }

    if (lower.Contains("документ") || lower.Contains("карта") || lower.Contains("urząd") || lower.Contains("office"))
    {
        return "Документы";
    }

    if (lower.Contains("поддерж") || lower.Contains("support") || lower.Contains("сервис"))
    {
        return "Сервис";
    }

    var words = prompt.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(word => word.Length > 1)
        .Take(4)
        .ToArray();
    return words.Length == 0 ? "Звонок" : string.Join(' ', words);
}

static string SetupReason(TwilioOptions twilio, AiOptions ai)
{
    if (!ai.IsConfigured && !twilio.IsConfigured)
    {
        return "Нужно настроить OpenAI и Twilio.";
    }

    if (!ai.IsConfigured)
    {
        return "Нужно настроить OpenAI key.";
    }

    if (!twilio.IsConfigured)
    {
        return "Нужно заполнить Twilio параметры.";
    }

    if (twilio.CredentialsValid is false)
    {
        return "Twilio Account SID/Auth Token не прошли проверку.";
    }

    if (twilio.CredentialsValid is null)
    {
        return "Twilio поля заполнены. Нажмите «Проверить Twilio».";
    }

    return "Готово к реальным звонкам.";
}

public partial class Program;

public sealed record SendSecretDigitsRequest(string? Digits);
public sealed record SaveOpenAiSettingsRequest(string ApiKey, string? Model, string? Provider = null);

public sealed record AdminLoginRequest(string Password);

public sealed record AuthRequest(string Username, string Password);

public sealed record TelegramLoginRequest(
    [property: JsonPropertyName("id_token")] string? IdToken,
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("username")] string? Username,
    [property: JsonPropertyName("photo_url")] string? PhotoUrl,
    [property: JsonPropertyName("auth_date")] long AuthDate,
    [property: JsonPropertyName("hash")] string? Hash);

public sealed record SaveTwilioSettingsRequest(
    string AccountSid,
    string AuthToken,
    string FromNumber,
    string PublicBaseUrl);

public sealed record SaveTonPaymentsSettingsRequest(
    string WalletAddress,
    decimal CreditsPerTon,
    decimal MinTonAmount);

public sealed record SaveUsdtPaymentsSettingsRequest(
    string WalletAddress,
    string Network,
    decimal CreditsPerUsdt,
    decimal MinUsdtAmount);
