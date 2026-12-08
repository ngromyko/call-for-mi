using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Xunit;

namespace CallForMe.Tests;

public sealed class ByocRouteTests
{
    private const string Trunk = "BY0123456789abcdef0123456789abcdef";

    [Fact]
    public void WithoutTrunkCallsStayOnTwilio()
    {
        var options = new TwilioOptions { FromNumber = "+420111222333" };
        Assert.Null(ByocRoute.For(options, "+48500100200"));
    }

    [Fact]
    public void ListedCountryGoesThroughTrunkWithCarrierNumber()
    {
        var options = new TwilioOptions
        {
            FromNumber = "+420111222333",
            ByocTrunkSid = Trunk,
            ByocCountries = "+48, 420",
            ByocFromNumber = "+48571000000"
        };

        var route = ByocRoute.For(options, "+48500100200");
        Assert.NotNull(route);
        Assert.Equal(Trunk, route.Value.TrunkSid);
        Assert.Equal("+48571000000", route.Value.From);
        Assert.Null(ByocRoute.For(options, "+380501112233"));
    }

    [Fact]
    public void EmptyCountryListSendsEverythingAndKeepsTwilioNumber()
    {
        var options = new TwilioOptions { FromNumber = "+420111222333", ByocTrunkSid = Trunk };
        var route = ByocRoute.For(options, "+380501112233");
        Assert.NotNull(route);
        Assert.Equal("+420111222333", route.Value.From);
    }

    [Fact]
    public void BrowserTrialAndBadSidNeverUseTrunk()
    {
        Assert.Null(ByocRoute.For(new TwilioOptions { FromNumber = "+420111222333", ByocTrunkSid = Trunk }, "client:trial-1"));
        Assert.Null(ByocRoute.For(new TwilioOptions { FromNumber = "+420111222333", ByocTrunkSid = "BY123" }, "+48500100200"));
    }

    [Fact]
    public void PrefixesAreCleaned()
    {
        Assert.Equal(["+48", "+420"], ByocRoute.Prefixes(" 48; +420, +48 abc"));
    }
}
