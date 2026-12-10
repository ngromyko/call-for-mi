using System.Globalization;
using System.IO;
using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using QRCoder;
using static CallForMe.Api.Endpoints.EndpointHelpers;
using static CallForMe.Api.Endpoints.PaymentHelpers;

namespace CallForMe.Api.Endpoints;

public static class PaymentEndpoints
{
    public static void MapPaymentEndpoints(this WebApplication app)
    {
        app.MapGet("/api/balance/{clientId}", async (
            string clientId,
            HttpContext context,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            FreeCalls freeCalls,
            CancellationToken cancellationToken) =>
        {
            if (!CanUseBalance(context, clientId.Trim(), admin.CurrentValue))
            {
                return Results.Problem(title: "Forbidden", detail: "Это не ваш баланс.", statusCode: StatusCodes.Status403Forbidden);
            }

            if (!IsValidClientId(clientId))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["clientId"] = ["Некорректный идентификатор клиента."]
                });
            }

            var balance = await billing.GetBalanceAsync(clientId, cancellationToken);
            // An account's free first call is shown next to its balance: a zero balance does not stop that call.
            var freeCallSeconds = clientId.StartsWith("user-", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(clientId[5..], out var owner)
                ? await freeCalls.AvailableSecondsAsync(owner, cancellationToken)
                : 0;
            return Results.Ok(new { clientId = balance.ClientId, balance = balance.Balance, freeCallSeconds });
        });

        app.MapPost("/api/promocodes/redeem", async (
            RedeemPromoCodeRequest request,
            HttpContext context,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            var errors = ValidateRedeemPromoCode(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            // A promo code goes on an account. A guest's balance can't pay for a call and isn't carried over on sign-up,
            // so redeeming one as a guest would only burn the code.
            if (CurrentUserId(context) is null)
            {
                return UserRequired();
            }

            if (!CanUseBalance(context, request.ClientId.Trim(), admin.CurrentValue))
            {
                return Results.Problem(title: "Forbidden", detail: "Промокод можно применить только к своему аккаунту.", statusCode: StatusCodes.Status403Forbidden);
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
    }
}
