using System.Text.Json.Serialization.Metadata;
using CallForMe.Api.Models;

namespace CallForMe.Api.Contracts;

/// <summary>
/// What the site's API and live updates send about a call's cost: the price the user pays, never what the call costs
/// us or the margin. The database keeps all of it (it writes with its own serializer options); only replies are cut.
/// </summary>
public static class PublicJson
{
    private static readonly HashSet<string> InternalCostFields =
    [
        nameof(CallBilling.TwilioVoiceRatePerMinute),
        nameof(CallBilling.TwilioConversationRelayRatePerMinute),
        nameof(CallBilling.AiEstimatedRatePerMinute),
        nameof(CallBilling.TwilioVoiceActualCost),
        nameof(CallBilling.TwilioVoiceActualCostUnit),
        nameof(CallBilling.TwilioVoiceActualCostFetchedAt),
        nameof(CallBilling.TwilioVoiceActualCostError),
        nameof(CallBilling.EstimatedProviderCost),
        nameof(CallBilling.EstimatedMargin),
        nameof(CallBilling.FinalProviderCost),
        nameof(CallBilling.FinalMargin)
    ];

    public static IJsonTypeInfoResolver Resolver() =>
        new DefaultJsonTypeInfoResolver { Modifiers = { HideInternalCosts } };

    public static void HideInternalCosts(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type != typeof(CallBilling)) return;
        for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
        {
            var property = typeInfo.Properties[i];
            if (property.AttributeProvider is System.Reflection.MemberInfo member && InternalCostFields.Contains(member.Name))
            {
                typeInfo.Properties.RemoveAt(i);
            }
        }
    }
}
