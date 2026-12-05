using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.CallHelpers;
using static CallForMe.Api.Endpoints.EndpointHelpers;
using static CallForMe.Api.Endpoints.PaymentHelpers;

namespace CallForMe.Api.Endpoints;

public static class ConfigEndpoints
{
    public static void MapConfigEndpoints(this WebApplication app)
    {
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
    }
}
