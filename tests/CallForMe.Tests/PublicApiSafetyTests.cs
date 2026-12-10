using System.Security.Claims;
using System.Text.Json;
using CallForMe.Api.Contracts;
using CallForMe.Api.Endpoints;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CallForMe.Tests;

public class PublicApiSafetyTests
{
    private static HttpContext SignedIn(Guid? userId)
    {
        var context = new DefaultHttpContext();
        if (userId is not null)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString())], "test"));
        }

        return context;
    }

    [Fact]
    public void Account_balance_is_only_for_its_owner()
    {
        var owner = Guid.NewGuid();
        var account = EndpointHelpers.BalanceClientId(owner);
        var admin = new AdminOptions();

        Assert.True(EndpointHelpers.CanUseBalance(SignedIn(owner), account, admin));
        Assert.False(EndpointHelpers.CanUseBalance(SignedIn(Guid.NewGuid()), account, admin));
        Assert.False(EndpointHelpers.CanUseBalance(SignedIn(null), account, admin));
        // A guest's random device id stays usable without signing in.
        Assert.True(EndpointHelpers.CanUseBalance(SignedIn(null), Guid.NewGuid().ToString(), admin));
    }

    [Fact]
    public void Replies_show_the_price_but_not_our_costs()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = PublicJson.Resolver() };
        var json = JsonSerializer.Serialize(new CallBilling { EstimatedCustomerCost = 0.98m, EstimatedMargin = 0.5m, TwilioVoiceRatePerMinute = 0.07m }, options);

        Assert.Contains("estimatedCustomerCost", json);
        Assert.DoesNotContain("Margin", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("twilio", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ProviderCost", json, StringComparison.OrdinalIgnoreCase);
    }
}
