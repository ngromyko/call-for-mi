using System.Globalization;
using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

internal static class PaymentHelpers
{
    internal static string CreateTonTransferLink(string walletAddress, decimal tonAmount, string comment)
    {
        var nanotons = decimal.ToInt64(decimal.Round(tonAmount * 1_000_000_000m, 0));
        return $"https://app.tonkeeper.com/transfer/{Uri.EscapeDataString(walletAddress)}?amount={nanotons}&text={Uri.EscapeDataString(comment)}";
    }

    internal static string CreateUsdtTransferLink(string walletAddress, string network, decimal usdtAmount, string comment, string jettonMasterAddress)
    {
        if (!UsdtPaymentsOptions.IsTonNetworkValue(network))
        {
            return "";
        }

        var micros = decimal.ToInt64(decimal.Round(usdtAmount * 1_000_000m, 0));
        return $"https://app.tonkeeper.com/transfer/{Uri.EscapeDataString(walletAddress)}?jetton={Uri.EscapeDataString(jettonMasterAddress)}&amount={micros}&text={Uri.EscapeDataString(comment)}";
    }

    internal static string CreateUsdtPaymentText(string walletAddress, string network, decimal usdtAmount, string comment)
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

    internal static string NormalizeUsdtNetwork(string? network) =>
        UsdtPaymentsOptions.IsTonNetworkValue(network) ? "TON" : network!.Trim();

    internal static string NormalizeUsdtJettonMaster(string? jettonMasterAddress) =>
        string.IsNullOrWhiteSpace(jettonMasterAddress)
            ? UsdtPaymentsOptions.TetherUsdtTonJettonMaster
            : jettonMasterAddress.Trim();

    internal static Dictionary<string, string[]> ValidateRedeemPromoCode(RedeemPromoCodeRequest request)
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

    internal static Dictionary<string, string[]> ValidateCreatePromoCode(CreatePromoCodeRequest request)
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
}
