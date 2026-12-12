using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.CallHelpers;
using static CallForMe.Api.Endpoints.EndpointHelpers;
using static CallForMe.Api.Endpoints.PaymentHelpers;

namespace CallForMe.Api.Endpoints;

public static class ConfigEndpoints
{
    // Text-to-speech providers Twilio ConversationRelay plays itself; it bills them on the Twilio account.
    private static readonly HashSet<string> VoiceProviders = new(StringComparer.Ordinal) { "ElevenLabs", "Google", "Amazon" };

    public static void MapConfigEndpoints(this WebApplication app)
    {
        // Rates from USD for showing prices in the visitor's currency. Public and the same for everyone.
        // The price per minute of every destination that costs more than the base price, for the app to show the price
        // of a typed number. Outside /api: it holds nothing about the visitor, so it is compressed and cached.
        app.MapGet("/call-prices.json", (HttpContext context) =>
        {
            var groups = TwilioPriceTable.Current?.Groups
                ?? CallPricing.Surcharged
                    .GroupBy(item => item.CreditsPerMinute)
                    .Select(group => new CallPriceGroup(group.Key, group.SelectMany(item => item.Prefixes).ToArray()))
                    .ToList();
            context.Response.Headers.CacheControl = "public, max-age=3600";
            return Results.Ok(new { basePerMinute = CallPricing.CreditsPerMinuteUsd, groups });
        });

        app.MapGet("/api/fx", async (FxRates fx, CancellationToken ct) =>
        {
            var (rates, asOf) = await fx.GetAsync(ct);
            return Results.Ok(new { @base = "USD", rates, asOf });
        });

        app.MapGet("/api/config", (HttpRequest request, IOptionsMonitor<TwilioOptions> twilio, IOptionsMonitor<AiOptions> ai, IOptionsMonitor<AdminOptions> admin, IOptionsMonitor<TelegramAuthOptions> telegram, IOptionsMonitor<GoogleAuthOptions> google, IOptionsMonitor<FacebookAuthOptions> facebook, IOptionsMonitor<MetaConversionsOptions> metaConversions, IOptionsMonitor<TonPaymentsOptions> ton, IOptionsMonitor<UsdtPaymentsOptions> usdt, IOptionsMonitor<StripePaymentsOptions> stripe, IOptionsMonitor<CallEngineOptions> engine, IOptionsMonitor<GeminiLiveOptions> gemini, IOptionsMonitor<WelcomeBonusOptions> welcome, TonPriceClient tonPrice, VoicePreviewService voicePreviews) =>
        {
            var twilioOptions = twilio.CurrentValue;
            var aiOptions = ai.CurrentValue;
            var twilioCredentialsOk = twilioOptions.CredentialsValid is not false;
            var readyForRealCalls = twilioOptions.IsConfigured && aiOptions.IsConfigured && twilioCredentialsOk;
            var setupReason = SetupReason(twilioOptions, aiOptions);
            var telegramOptions = telegram.CurrentValue;
            var tonOptions = ton.CurrentValue;
            var usdtOptions = usdt.CurrentValue;
            var stripeOptions = stripe.CurrentValue;
            // Users pick from the voices of the engine calls run on: Gemini Live's own, or ElevenLabs on Twilio.
            var geminiCalls = engine.CurrentValue.EffectiveEngine(gemini.CurrentValue) == CallEngineOptions.GeminiLive;
            return Results.Ok(new
            {
                twilioEnabled = twilioOptions.IsConfigured,
                aiEnabled = aiOptions.IsConfigured,
                readyForRealCalls,
                callPricePerMinute = CallPrice,
                // What a new Google, Facebook or Telegram account gets: one free first call of this many seconds, to any
                // country (0: the offer is off). The site promises exactly this. Welcome credits are given only without it.
                freeCallSeconds = welcome.CurrentValue.EffectiveFreeCallSeconds,
                welcomeCredits = welcome.CurrentValue.EffectiveFreeCallSeconds > 0 ? 0m : Math.Max(0m, welcome.CurrentValue.Credits),
                // Destinations that cost more than the base price per minute; the client shows the price for the typed number.
                callPrices = CallPricing.Surcharged.Select(item => new { country = item.Country, code = item.Code, prefixes = item.Prefixes, perMinute = item.CreditsPerMinute }),
                setupReason,
                twilioCredentialsValid = twilioOptions.CredentialsValid,
                twilioMissing = twilioOptions.Missing(),
                aiMissing = aiOptions.Missing(),
                publicBaseUrl = twilioOptions.PublicBaseUrl,
                fromNumber = string.IsNullOrWhiteSpace(twilioOptions.FromNumber) ? "" : twilioOptions.FromNumber,
                byocTrunkSid = twilioOptions.ByocTrunkSid,
                byocCountries = twilioOptions.ByocCountries,
                byocFromNumber = twilioOptions.ByocFromNumber,
                accountSid = MaskSecret(twilioOptions.AccountSid),
                hasAuthToken = !string.IsNullOrWhiteSpace(twilioOptions.AuthToken),
                ttsProvider = twilioOptions.TtsProvider,
                voice = twilioOptions.Voice,
                voices = geminiCalls ? GeminiVoices.UserChoices : twilioOptions.UserVoices,
                voicePreview = geminiCalls ? gemini.CurrentValue.IsConfigured : voicePreviews.Enabled,
                aiModel = aiOptions.Model,
                aiProvider = aiOptions.Provider,
                hasAiKey = !string.IsNullOrWhiteSpace(aiOptions.ApiKey),
                adminConfigured = admin.CurrentValue.IsConfigured,
                adminAuthenticated = IsAdmin(request, admin.CurrentValue),
                telegramBot = new { hasToken = !string.IsNullOrWhiteSpace(telegramOptions.BotToken), hasLoginSecret = !string.IsNullOrWhiteSpace(telegramOptions.ClientSecret) },
                // The Gemini key never leaves the server: the page only learns whether it is set.
                callEngine = new
                {
                    engine = CallEngineOptions.Normalize(engine.CurrentValue.Engine),
                    effectiveEngine = engine.CurrentValue.EffectiveEngine(gemini.CurrentValue),
                    hasGeminiKey = gemini.CurrentValue.IsConfigured,
                    geminiModel = gemini.CurrentValue.ModelOrDefault,
                    geminiVoice = gemini.CurrentValue.Voice,
                    geminiVoicesByLanguage = gemini.CurrentValue.VoicesByLanguage,
                    geminiVoices = GeminiVoices.Prebuilt
                },
                telegramAuth = new
                {
                    enabled = telegramOptions.IsConfigured || telegramOptions.IsLegacyConfigured,
                    clientId = telegramOptions.IsConfigured ? telegramOptions.ClientId : 0,
                    // With the client secret the server can finish Telegram's page-based sign-in, used on phones.
                    redirect = telegramOptions.IsConfigured && !string.IsNullOrWhiteSpace(telegramOptions.ClientSecret),
                    miniAppUrl = telegramOptions.MiniAppUrl.StartsWith("https://t.me/", StringComparison.Ordinal) ? telegramOptions.MiniAppUrl.Trim() : "",
                    botUsername = telegramOptions.IsLegacyConfigured
                        ? telegramOptions.BotUsername.Trim().TrimStart('@')
                        : ""
                },
                googleAuth = new
                {
                    enabled = google.CurrentValue.IsConfigured,
                    clientId = google.CurrentValue.IsConfigured ? google.CurrentValue.ClientId.Trim() : ""
                },
                // The app ID is public; the secret never leaves the server, the page only learns whether it is set.
                facebookAuth = new
                {
                    enabled = facebook.CurrentValue.IsConfigured,
                    appId = facebook.CurrentValue.AppId.Trim(),
                    hasAppSecret = !string.IsNullOrWhiteSpace(facebook.CurrentValue.AppSecret)
                },
                // The token never leaves the server; the page only learns whether it is set.
                metaConversions = new
                {
                    pixelId = metaConversions.CurrentValue.PixelId.Trim(),
                    hasAccessToken = !string.IsNullOrWhiteSpace(metaConversions.CurrentValue.AccessToken)
                },
                tonPayments = new
                {
                    enabled = tonOptions.IsConfigured,
                    walletAddress = tonOptions.WalletAddress,
                    creditsPerTon = tonPrice.CurrentPrice(tonOptions.CreditsPerTon),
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
                },
                // The keys themselves never leave the server: the page only learns whether they are set.
                stripePayments = new
                {
                    enabled = stripeOptions.IsConfigured,
                    currency = stripeOptions.NormalizedCurrency,
                    pricePerCredit = stripeOptions.PricePerCredit,
                    // In any other currency the app shows, the card page charges this many dollars a credit at the day's rate
                    // (rounded up to a cent); 0 when everyone pays in the main currency.
                    usdPricePerCredit = stripeOptions.OffersOtherCurrencies ? stripeOptions.UsdPricePerCredit : 0m,
                    currencies = StripePaymentsOptions.SupportedCurrencies,
                    minCredits = stripeOptions.MinCredits,
                    maxCredits = stripeOptions.MaxCredits,
                    hasSecretKey = StripePaymentsOptions.IsLikelySecretKey(stripeOptions.SecretKey),
                    hasWebhookSecret = StripePaymentsOptions.IsLikelyWebhookSecret(stripeOptions.WebhookSecret),
                    liveMode = stripeOptions.IsLiveMode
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

            // Several numbers may be given, comma-separated: each call goes out from the best one for its destination.
            var fromNumbers = CallerNumbers.Parse(fromNumber);
            var fromTokens = (fromNumber ?? "").Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (fromNumbers.Count == 0 || fromTokens.Any(token => !token.StartsWith('+')))
            {
                errors["fromNumber"] = ["Twilio номер должен быть в формате +1234567890 (несколько — через запятую)."];
            }

            // BYOC (Telnyx through Twilio): null keeps what is saved, an empty value switches it off.
            var byocTrunkSid = (request.ByocTrunkSid ?? current.ByocTrunkSid).Trim();
            var byocCountries = string.Join(", ", ByocRoute.Prefixes(request.ByocCountries ?? current.ByocCountries));
            var byocFrom = string.Join(", ", CallerNumbers.Parse(request.ByocFromNumber ?? current.ByocFromNumber));
            if (byocTrunkSid.Length > 0 && !ByocRoute.IsTrunkSid(byocTrunkSid))
            {
                errors["byocTrunkSid"] = ["BYOC Trunk SID: BY и 32 символа, как в консоли Twilio (Voice → BYOC Trunks)."];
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
                string.Join(", ", fromNumbers),
                publicBaseUrl.Trim(),
                cancellationToken,
                byocTrunkSid,
                byocCountries,
                byocFrom);
            return Results.Ok(new { twilioEnabled = true, accountSid = MaskSecret(accountSid) });
        });

        app.MapPost("/api/config/call-engine", async (
            HttpRequest httpRequest,
            SaveCallEngineRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            LocalSettingsWriter writer,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var engine = CallEngineOptions.Normalize(request.Engine);
            var key = (request.GeminiApiKey ?? "").Trim();
            if (key.Length > 0 && (key.Length < 20 || key.Any(char.IsWhiteSpace)))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["geminiApiKey"] = ["Ключ Gemini выглядит как AIza… — его выдаёт Google AI Studio."]
                });
            }

            var model = request.GeminiModel?.Trim();
            if (!string.IsNullOrEmpty(model) && !System.Text.RegularExpressions.Regex.IsMatch(model, @"^[A-Za-z0-9._-]{3,100}$"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["geminiModel"] = ["Модель — это id вроде gemini-4-live, без пробелов и models/."]
                });
            }

            var voice = request.GeminiVoice?.Trim();
            if (!string.IsNullOrEmpty(voice) && !System.Text.RegularExpressions.Regex.IsMatch(voice, @"^[A-Za-z0-9_-]{2,60}$"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["geminiVoice"] = ["Голос — это имя вроде Kore или Puck."]
                });
            }

            Dictionary<string, string>? byLanguage = null;
            if (request.GeminiVoicesByLanguage is { } requested)
            {
                byLanguage = [];
                foreach (var (language, name) in requested)
                {
                    var code = language.Trim();
                    var chosen = GeminiVoices.Prebuilt.FirstOrDefault(item => string.Equals(item, name?.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (chosen is null || string.IsNullOrEmpty(code))
                    {
                        continue;
                    }

                    if (!System.Text.RegularExpressions.Regex.IsMatch(code, @"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})?$"))
                    {
                        return Results.ValidationProblem(new Dictionary<string, string[]>
                        {
                            ["geminiVoicesByLanguage"] = ["Язык — это код вроде ru или pl-PL."]
                        });
                    }

                    byLanguage[code] = chosen;
                }
            }

            if (engine == CallEngineOptions.GeminiLive && key.Length == 0 && !gemini.CurrentValue.IsConfigured)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["geminiApiKey"] = ["Для Gemini Live нужен ключ Gemini API."]
                });
            }

            await writer.SaveCallEngineAsync(engine, key, model, voice, cancellationToken, byLanguage);
            return Results.Ok(new { saved = true, engine });
        });

        app.MapPost("/api/config/google", async (
            HttpRequest httpRequest,
            SaveGoogleAuthRequest request,
            IOptionsMonitor<AdminOptions> admin,
            LocalSettingsWriter writer,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            // Empty switches Google sign-in off.
            var clientId = (request.ClientId ?? "").Trim();
            if (clientId.Length > 0 && !new GoogleAuthOptions { ClientId = clientId }.IsConfigured)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["clientId"] = ["Client ID выглядит как 1234-abc.apps.googleusercontent.com."]
                });
            }

            await writer.SaveGoogleAuthAsync(clientId, cancellationToken);
            return Results.Ok(new { saved = true, enabled = clientId.Length > 0 });
        });

        app.MapPost("/api/config/facebook", async (
            HttpRequest httpRequest,
            SaveFacebookAuthRequest request,
            IOptionsMonitor<AdminOptions> admin,
            LocalSettingsWriter writer,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            // Empty App ID switches Facebook sign-in off; an empty secret keeps the saved one.
            var appId = (request.AppId ?? "").Trim();
            var appSecret = (request.AppSecret ?? "").Trim();
            if (appId.Length > 0 && (appId.Length > 32 || !appId.All(char.IsAsciiDigit)))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["appId"] = ["App ID — это только цифры, например 1857952342792112."]
                });
            }

            if (appSecret.Length > 0 && (appSecret.Length is < 16 or > 64 || !appSecret.All(char.IsAsciiHexDigit)))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["appSecret"] = ["App Secret — 32 символа 0-9 и a-f (Meta → App settings → Basic)."]
                });
            }

            await writer.SaveFacebookAuthAsync(appId, appSecret.Length > 0 ? appSecret : null, cancellationToken);
            return Results.Ok(new { saved = true, enabled = appId.Length > 0 });
        });

        app.MapPost("/api/config/meta-conversions", async (
            HttpRequest httpRequest,
            SaveMetaConversionsRequest request,
            IOptionsMonitor<AdminOptions> admin,
            LocalSettingsWriter writer,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var token = (request.AccessToken ?? "").Trim();
            if (token.Length > 0 && (token.Length is < 40 or > 512 || !token.All(char.IsAsciiLetterOrDigit)))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["accessToken"] = ["Маркер доступа — длинная строка из букв и цифр (Events Manager → набор данных → Настройки → Conversions API)."]
                });
            }

            await writer.SaveMetaConversionsTokenAsync(token, cancellationToken);
            return Results.Ok(new { saved = true, enabled = token.Length > 0 });
        });

                app.MapPost("/api/config/voice", async (
            HttpRequest httpRequest,
            SaveVoiceSettingsRequest request,
            IOptionsMonitor<AdminOptions> admin,
            LocalSettingsWriter writer,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            // Empty provider means Twilio's default voice; then a voice name means nothing.
            var provider = (request.TtsProvider ?? "").Trim();
            var voice = provider.Length == 0 ? "" : (request.Voice ?? "").Trim();
            if (provider.Length > 0 && !VoiceProviders.Contains(provider))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["ttsProvider"] = ["Неизвестный провайдер голоса."]
                });
            }

            if (voice.Length > 120 || voice.Any(char.IsWhiteSpace))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["voice"] = ["Голос — это один идентификатор без пробелов."]
                });
            }

            var voices = (request.Voices ?? [])
                .Select(item => new VoiceChoice { Name = (item.Name ?? "").Trim(), Id = (item.Id ?? "").Trim() })
                .Where(item => item.Id.Length > 0)
                .DistinctBy(item => item.Id)
                .ToList();
            if (voices.Count > 20 || voices.Any(item => item.Id.Length > 120 || item.Id.Any(char.IsWhiteSpace) || item.Name.Length > 40))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["voices"] = ["До 20 голосов: «Имя = ID», ID без пробелов."]
                });
            }

            foreach (var item in voices.Where(item => item.Name.Length == 0))
            {
                item.Name = item.Id;
            }

            await writer.SaveVoiceAsync(provider, voice, voices, cancellationToken);
            return Results.Ok(new { ttsProvider = provider, voice, voices });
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

        app.MapPost("/api/config/stripe", async (
            HttpRequest httpRequest,
            SaveStripePaymentsSettingsRequest request,
            IOptionsMonitor<StripePaymentsOptions> stripe,
            IOptionsMonitor<AdminOptions> admin,
            LocalSettingsWriter writer,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            // An empty field means "keep the key that is already saved".
            var current = stripe.CurrentValue;
            var secretKey = KeepCurrentIfBlankOrMasked(request.SecretKey, current.SecretKey).Trim();
            var webhookSecret = KeepCurrentIfBlankOrMasked(request.WebhookSecret, current.WebhookSecret).Trim();
            var currency = StripePaymentsOptions.NormalizeCurrency(request.Currency);
            var errors = new Dictionary<string, string[]>();
            if (!StripePaymentsOptions.IsLikelySecretKey(secretKey))
            {
                errors["secretKey"] = ["Вставьте секретный ключ Stripe: он начинается с sk_ или rk_."];
            }

            if (webhookSecret.Length > 0 && !StripePaymentsOptions.IsLikelyWebhookSecret(webhookSecret))
            {
                errors["webhookSecret"] = ["Секрет вебхука Stripe начинается с whsec_."];
            }

            if (!StripePaymentsOptions.IsSupportedCurrency(currency))
            {
                errors["currency"] = [$"Валюта должна быть одной из: {string.Join(", ", StripePaymentsOptions.SupportedCurrencies)}."];
            }

            if (request.PricePerCredit <= 0)
            {
                errors["pricePerCredit"] = ["Цена кредита должна быть больше нуля."];
            }

            if (request.MinCredits <= 0)
            {
                errors["minCredits"] = ["Минимальная покупка должна быть больше нуля."];
            }

            if (request.MaxCredits < request.MinCredits)
            {
                errors["maxCredits"] = ["Максимальная покупка не может быть меньше минимальной."];
            }

            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            await writer.SaveStripePaymentsAsync(
                secretKey,
                webhookSecret,
                currency,
                request.PricePerCredit,
                request.MinCredits,
                request.MaxCredits,
                cancellationToken);
            return Results.Ok(new { stripePaymentsEnabled = true });
        });
    }
}
