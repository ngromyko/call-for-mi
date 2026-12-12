using CallForMe.Api.Services.GeminiLive;
using System.Security.Claims;
using System.Text.Json.Serialization;
using CallForMe.Api.Hubs;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using CallForMe.Api.Endpoints;
using static CallForMe.Api.Endpoints.EndpointHelpers;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

builder.Services.Configure<TwilioOptions>(builder.Configuration.GetSection(TwilioOptions.SectionName));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection(AiOptions.SectionName));
builder.Services.Configure<CallAgentOptions>(builder.Configuration.GetSection(CallAgentOptions.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection(AdminOptions.SectionName));
builder.Services.Configure<ReferralOptions>(builder.Configuration.GetSection(ReferralOptions.SectionName));
builder.Services.Configure<CostOptions>(builder.Configuration.GetSection(CostOptions.SectionName));
builder.Services.Configure<WelcomeBonusOptions>(builder.Configuration.GetSection(WelcomeBonusOptions.SectionName));
builder.Services.Configure<TelegramAuthOptions>(builder.Configuration.GetSection(TelegramAuthOptions.SectionName));
builder.Services.Configure<GoogleAuthOptions>(builder.Configuration.GetSection(GoogleAuthOptions.SectionName));
builder.Services.Configure<FacebookAuthOptions>(builder.Configuration.GetSection(FacebookAuthOptions.SectionName));
builder.Services.Configure<MetaConversionsOptions>(builder.Configuration.GetSection(MetaConversionsOptions.SectionName));
builder.Services.Configure<TonPaymentsOptions>(builder.Configuration.GetSection(TonPaymentsOptions.SectionName));
builder.Services.Configure<UsdtPaymentsOptions>(builder.Configuration.GetSection(UsdtPaymentsOptions.SectionName));
builder.Services.Configure<StripePaymentsOptions>(builder.Configuration.GetSection(StripePaymentsOptions.SectionName));
builder.Services.Configure<MailOptions>(builder.Configuration.GetSection(MailOptions.SectionName));
builder.Services.Configure<CallEngineOptions>(builder.Configuration.GetSection(CallEngineOptions.SectionName));
builder.Services.Configure<GeminiLiveOptions>(builder.Configuration.GetSection(GeminiLiveOptions.SectionName));
builder.Services.PostConfigure<GeminiLiveOptions>(options =>
{
    options.ApiKey = FirstPresent(options.ApiKey, "GEMINI_API_KEY", "GEMINI__APIKEY");
});
builder.Services.PostConfigure<MailOptions>(options =>
{
    options.ServiceUrl = FirstPresent(options.ServiceUrl, "MAILER_URL", "Mail__ServiceUrl");
    options.ProjectKey = FirstPresent(options.ProjectKey, "MAILER_KEY", "Mail__ProjectKey");
});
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
builder.Services.PostConfigure<GoogleAuthOptions>(options =>
    options.ClientId = FirstPresent(options.ClientId, "GOOGLE_CLIENT_ID", "GoogleAuth__ClientId"));
builder.Services.PostConfigure<FacebookAuthOptions>(options =>
{
    options.AppId = FirstPresent(options.AppId, "FACEBOOK_APP_ID", "FacebookAuth__AppId");
    options.AppSecret = FirstPresent(options.AppSecret, "FACEBOOK_APP_SECRET", "FacebookAuth__AppSecret");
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
builder.Services.PostConfigure<StripePaymentsOptions>(options =>
{
    options.SecretKey = FirstPresent(options.SecretKey, "STRIPE_SECRET_KEY", "CALLFORME_STRIPE_SECRET_KEY");
    options.WebhookSecret = FirstPresent(options.WebhookSecret, "STRIPE_WEBHOOK_SECRET", "CALLFORME_STRIPE_WEBHOOK_SECRET");
    if (!options.Enabled && StripePaymentsOptions.IsLikelySecretKey(options.SecretKey))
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
    {
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.PayloadSerializerOptions.TypeInfoResolver = CallForMe.Api.Contracts.PublicJson.Resolver();
    });
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.TypeInfoResolver = CallForMe.Api.Contracts.PublicJson.Resolver();
});
builder.Services.AddHttpClient<TwilioCallService>();
builder.Services.AddHttpClient<TwilioBrowserCalls>();
builder.Services.AddHttpClient<UserAvatars>();
builder.Services.AddSingleton<TrialCalls>();
builder.Services.AddHttpClient<AiConversationService>();
builder.Services.AddHttpClient<TonApiClient>();
// One shared instance, so its price cache is shared too.
builder.Services.AddHttpClient(nameof(TonPriceClient));
builder.Services.AddHttpClient(nameof(FxRates));
builder.Services.AddSingleton<FxRates>();
builder.Services.AddHttpClient(nameof(TwilioPriceTable));
builder.Services.AddHostedService<TwilioPriceTable>();
builder.Services.AddRequestLimits();
builder.Services.AddSingleton<TonPriceClient>();
builder.Services.AddHttpClient<StripeCheckoutClient>();
builder.Services.AddHttpClient<VoicePreviewService>();
builder.Services.AddSingleton<TwilioRequestValidator>();
builder.Services.AddSingleton<SqliteDatabase>();
builder.Services.AddSingleton<ICallRepository, SqliteCallRepository>();
builder.Services.AddSingleton<IBillingRepository, SqliteBillingRepository>();
builder.Services.AddSingleton<IUserRepository, SqliteUserRepository>();
builder.Services.AddSingleton<FreeCalls>();
builder.Services.AddSingleton<ReferralService>();
builder.Services.AddSingleton<PartnerService>();
builder.Services.AddSingleton<VisitSteps>();
builder.Services.AddSingleton<CallCostLedger>();
builder.Services.AddSingleton<CallEconomics>();
builder.Services.AddSingleton<CostSweepService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<CostSweepService>());
builder.Services.AddHttpClient(nameof(HttpMailSender));
builder.Services.AddSingleton<IMailSender, HttpMailSender>();
builder.Services.AddSingleton<WelcomeEmailService>();
builder.Services.AddSingleton<IStripePaymentStore, SqliteStripePaymentStore>();
builder.Services.AddHttpClient(nameof(MetaConversions));
builder.Services.AddSingleton<MetaConversions>();
builder.Services.AddSingleton<ActiveRelayRegistry>();
builder.Services.AddSingleton<PushService>();
builder.Services.AddSingleton<BalanceSignal>();
builder.Services.AddHttpClient(nameof(TelegramBotService));
builder.Services.AddSingleton<TelegramBotService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<TelegramBotService>());
builder.Services.AddSingleton<ConversationOrchestrator>();
builder.Services.AddSingleton<ICallJournal>(provider => provider.GetRequiredService<ConversationOrchestrator>());
builder.Services.AddSingleton<ICallLine>(provider => provider.GetRequiredService<ActiveRelayRegistry>());
builder.Services.AddSingleton<ICallBrain>(provider => provider.GetRequiredService<AiConversationService>());
builder.Services.AddSingleton<ICallHangup, CallHangupService>();
builder.Services.AddSingleton<CallAgentManager>();
builder.Services.AddSingleton<CallBillingService>();
builder.Services.AddSingleton<UnansweredCallRefund>();
builder.Services.AddSingleton<TwilioCostRefreshService>();
builder.Services.AddSingleton<TonDepositMonitor>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<TonDepositMonitor>());
builder.Services.AddSingleton<CallMinuteBillingService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<CallMinuteBillingService>());
builder.Services.AddSingleton<LocalSettingsWriter>();
builder.Services.AddSingleton<GeminiBridgeRegistry>();
builder.Services.AddSingleton<IGeminiLiveConnector, GeminiLiveConnector>();
builder.Services.AddSingleton<GeminiVoicePreview>();
builder.Services.AddSingleton<DemoCallRecording>();
builder.Services.AddSingleton(provider =>
{
    var database = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<StorageOptions>>().Value.DatabasePath;
    var root = provider.GetRequiredService<IHostEnvironment>().ContentRootPath;
    var path = Path.Combine(root, string.IsNullOrWhiteSpace(database) ? "data/callforme.db" : database);
    return new CallTraceStore(Path.Combine(Path.GetDirectoryName(path)!, "call-traces"));
});
builder.Services.AddOAuthServer();

// Text (JS, CSS, HTML, JSON, SVG) goes out compressed: the app bundle shrinks to about a third.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    options.MimeTypes = Microsoft.AspNetCore.ResponseCompression.ResponseCompressionDefaults.MimeTypes
        .Concat(["image/svg+xml", "application/manifest+json"]);
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(options =>
    options.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(options =>
    options.Level = System.IO.Compression.CompressionLevel.Fastest);

var app = builder.Build();

app.UseSecurityHeaders();

// API answers and OAuth tokens carry session data, so they stay uncompressed (no BREACH-style guessing); pages and files are compressed.
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/hubs") && !context.Request.Path.StartsWithSegments("/oauth"),
    branch => branch.UseResponseCompression());

app.UseCors();
app.UseAuthentication();
// A connection key ("Authorization: Bearer cfm_…") signs the request in as its account,
// so AI assistants use the same API as the site. A key never opens the admin tools,
// even the admin's own key: those need a browser session (see IsAdmin).
app.Use(async (context, next) =>
{
    // The Telegram bot calls the API as the person writing to it, with a two-minute key only this server can make.
    if (context.User.Identity?.IsAuthenticated != true &&
        context.Request.Headers.Authorization.ToString() is { } botHeader &&
        botHeader.StartsWith("Bearer " + TelegramBotService.InternalKeyPrefix, StringComparison.Ordinal) &&
        botHeader["Bearer ".Length..].Trim() is { } botKey)
    {
        if (context.RequestServices.GetRequiredService<TelegramBotService>().ReadInternalKey(botKey) is { } botUserId &&
            await context.RequestServices.GetRequiredService<IUserRepository>().GetAsync(botUserId, context.RequestAborted) is { } botUser)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, botUser.Id.ToString()),
                new Claim(ClaimTypes.Name, botUser.Username)
            ], McpEndpoint.KeyAuthenticationType));
        }
    }
    else if (context.User.Identity?.IsAuthenticated != true && McpEndpoint.BearerKey(context.Request) is { } key)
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
// Password, sign-up and promo code tries are limited per visitor (see RequestLimits).
app.UseRateLimiter();
app.UseWebSockets();
// The landing page at /welcome; "/" is the app and sends new visitors there.
app.UseHomePage(app.Environment);
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
        context.Context.Response.Headers.CacheControl = StaticCachePolicy.For(context.Context.Request.Path, context.Context.Request.QueryString)
});

app.MapSystemEndpoints();
app.MapAuthEndpoints();
app.MapTelegramWebAppEndpoints();
app.MapMcp();
app.MapOAuthEndpoints();
app.MapTelegramBotEndpoints();
app.MapAdminEndpoints();
app.MapPartnerEndpoints();
app.MapVisitStepEndpoints();
app.MapEconomicsEndpoints();
app.MapPaymentEndpoints();
app.MapStripeEndpoints();
app.MapConfigEndpoints();
app.MapVoicePreviewEndpoints();
app.MapDictationEndpoints();
app.MapCallEndpoints();
app.MapPlaceIconEndpoints();
app.MapTrialCallEndpoints();
app.MapTwilioWebhookEndpoints();
app.MapHub<CallHub>("/hubs/calls");
app.MapAdminPageEndpoints();

app.Run();

public partial class Program;
