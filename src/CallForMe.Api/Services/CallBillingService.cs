using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed class CallBillingService
{
    private readonly IOptionsMonitor<TwilioOptions> _twilio;

    public CallBillingService(IOptionsMonitor<TwilioOptions> twilio)
    {
        _twilio = twilio;
    }

    public CallBilling Calculate(CallSession call)
    {
        // A trial run (typed or in the browser) is free for the user.
        if (call.TestMode is not null)
        {
            return new CallBilling { Currency = "USD", DestinationCountry = "test", PricingTier = "test" };
        }

        var destination = DestinationPricing.FromPhoneNumber(
            call.PhoneNumber,
            CallerNumbers.IsEuropean(CallerNumbers.PickFor(_twilio.CurrentValue.FromNumber, call.PhoneNumber)));
        // A call nobody answered costs the user nothing (its prepaid minute is refunded), and Twilio does not bill it either.
        var durationSeconds = call.AnsweredAt is null ? 0 : call.DurationSeconds ?? EstimateDurationSeconds(call);
        var billedSeconds = durationSeconds <= 0 ? 0 : Math.Max(60, durationSeconds);
        // Twilio bills per started minute; users pay per second (rounded up to the cent).
        var billedMinutes = billedSeconds <= 0 ? 0 : (billedSeconds + 59) / 60;
        // ConversationRelay runs only on the text engine; the AI is counted from tokens (see CallEconomics).
        if (string.Equals(call.Engine, CallEngineOptions.GeminiLive, StringComparison.Ordinal))
        {
            destination = destination with { TwilioConversationRelayRatePerMinute = 0m, AiEstimatedRatePerMinute = 0m };
        }

        var providerRate = destination.TwilioVoiceRatePerMinute +
            destination.TwilioConversationRelayRatePerMinute +
            destination.AiEstimatedRatePerMinute;
        var providerCost = Money(providerRate * billedMinutes);
        // The account's free first call: its free seconds cost the user nothing (they still cost us), the rest per second.
        var customerCost = call.FreeSeconds is > 0
            ? CallPricing.ChargeForSeconds(call.PhoneNumber, CallPricing.BillableSeconds(durationSeconds, call.FreeSeconds))
            : billedSeconds <= 0 ? 0m : Math.Ceiling(destination.CustomerRatePerMinute * billedSeconds / 60m * 100m) / 100m;

        return new CallBilling
        {
            Currency = "USD",
            DestinationCountry = destination.Country,
            PricingTier = destination.Tier,
            BilledSeconds = billedSeconds,
            BilledMinutes = billedMinutes,
            CustomerRatePerMinute = destination.CustomerRatePerMinute,
            EstimatedCustomerCost = customerCost,
            TwilioVoiceRatePerMinute = destination.TwilioVoiceRatePerMinute,
            TwilioConversationRelayRatePerMinute = destination.TwilioConversationRelayRatePerMinute,
            AiEstimatedRatePerMinute = destination.AiEstimatedRatePerMinute,
            EstimatedProviderCost = providerCost,
            EstimatedMargin = Money(customerCost - providerCost),
            FinalProviderCost = providerCost,
            FinalMargin = Money(customerCost - providerCost),
            CalculatedAt = DateTimeOffset.UtcNow
        };
    }

    public CallBilling ApplyTwilioActualCost(CallSession call, TwilioCallCost cost)
    {
        var billing = call.Billing ?? Calculate(call);
        var twilioVoiceCost = Money(Math.Abs(cost.Price));
        var relayAndAiCost = Money(
            (billing.TwilioConversationRelayRatePerMinute + billing.AiEstimatedRatePerMinute) *
            billing.BilledMinutes);
        var finalProviderCost = Money(twilioVoiceCost + relayAndAiCost);

        billing.TwilioVoiceActualCost = twilioVoiceCost;
        billing.TwilioVoiceActualCostUnit = string.IsNullOrWhiteSpace(cost.PriceUnit) ? billing.Currency : cost.PriceUnit;
        billing.TwilioVoiceActualCostFetchedAt = DateTimeOffset.UtcNow;
        billing.TwilioVoiceActualCostError = null;
        billing.FinalProviderCost = finalProviderCost;
        billing.FinalMargin = Money(billing.EstimatedCustomerCost - finalProviderCost);
        billing.CalculatedAt = DateTimeOffset.UtcNow;
        return billing;
    }

    public CallBilling MarkTwilioActualCostError(CallSession call, string error)
    {
        var billing = call.Billing ?? Calculate(call);
        billing.TwilioVoiceActualCostError = error;
        billing.TwilioVoiceActualCostFetchedAt = DateTimeOffset.UtcNow;
        billing.FinalProviderCost = billing.EstimatedProviderCost;
        billing.FinalMargin = billing.EstimatedMargin;
        billing.CalculatedAt = DateTimeOffset.UtcNow;
        return billing;
    }

    private static long EstimateDurationSeconds(CallSession call)
    {
        var start = call.AnsweredAt ?? call.CreatedAt;
        var end = call.CompletedAt ?? DateTimeOffset.UtcNow;
        return Math.Max(0, (long)Math.Ceiling((end - start).TotalSeconds));
    }

    private static decimal Money(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    private sealed record DestinationPricing(
        string Country,
        string Tier,
        decimal CustomerRatePerMinute,
        decimal TwilioVoiceRatePerMinute,
        decimal TwilioConversationRelayRatePerMinute,
        decimal AiEstimatedRatePerMinute)
    {
        private const decimal ConversationRelayRate = CallPricing.ConversationRelayRatePerMinute;
        private const decimal AiEstimatedRate = CallPricing.AiRatePerMinute;

        public static DestinationPricing FromPhoneNumber(string phoneNumber, bool fromEea)
        {
            var normalized = phoneNumber.Replace(" ", "", StringComparison.Ordinal);
            if (TwilioPriceTable.Current?.For(normalized) is { } rate)
            {
                var perMinute = CallPricing.FromTwilioRate(rate.TwilioRatePerMinute);
                return new(rate.Country, perMinute > CallPricing.CreditsPerMinuteUsd ? "surcharged" : "standard", perMinute,
                    rate.TwilioRatePerMinute, ConversationRelayRate, AiEstimatedRate);
            }

            if (CallPricing.SurchargedDestination(normalized) is { } surcharged)
            {
                return new(surcharged.Country, "surcharged", surcharged.CreditsPerMinute, surcharged.TwilioRatePerMinute, ConversationRelayRate, AiEstimatedRate);
            }

            if (normalized.StartsWith("+1", StringComparison.Ordinal))
            {
                return new("US/Canada", "standard", CallPricing.CreditsPerMinuteUsd, 0.014m, ConversationRelayRate, AiEstimatedRate);
            }

            if (normalized.StartsWith("+48", StringComparison.Ordinal))
            {
                var mobile = IsPolishMobile(normalized);
                var voiceRate = mobile
                    ? (fromEea ? 0.0715m : 0.2202m)
                    : (fromEea ? 0.0315m : 0.1114m);
                return new("Poland", mobile ? "premium" : "standard", CallPricing.CreditsPerMinuteUsd, voiceRate, ConversationRelayRate, AiEstimatedRate);
            }

            return new("unknown", "premium", CallPricing.CreditsPerMinuteUsd, 0.22m, ConversationRelayRate, AiEstimatedRate);
        }

        private static bool IsPolishMobile(string normalized)
        {
            if (normalized.Length < 5)
            {
                return false;
            }

            var prefix = normalized[3..5];
            return prefix is "45" or "50" or "51" or "53" or "57" or "60" or "66" or "69" or
                "72" or "73" or "78" or "79" or "88";
        }
    }
}
