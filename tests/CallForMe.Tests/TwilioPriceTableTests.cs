using System.Text.Json;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Xunit;

namespace CallForMe.Tests;

public class TwilioPriceTableTests
{
    // Shaped like pricing.twilio.com/v2/Voice/Countries/{iso}: an "ALL" price list and a cheaper one for callers in the EEA.
    private const string Poland = """
        {"country":"Poland","iso_country":"PL","outbound_prefix_prices":[
          {"current_price":"0.22020","destination_prefixes":["4860","4873"],"origination_prefixes":["ALL"],"friendly_name":"Poland - Mobile"},
          {"current_price":"0.0715","destination_prefixes":["4860","4873"],"origination_prefixes":["30","420","48"],"friendly_name":"Poland - Mobile - From Eea"},
          {"current_price":"0.0315","destination_prefixes":["48"],"origination_prefixes":["420"],"friendly_name":"Poland - From Eea"},
          {"current_price":"0.1114","destination_prefixes":["48"],"origination_prefixes":["ALL"],"friendly_name":"Poland"}]}
        """;

    private const string Britain = """
        {"country":"United Kingdom","iso_country":"GB","outbound_prefix_prices":[
          {"current_price":"0.0161","destination_prefixes":["44"],"origination_prefixes":["ALL"]},
          {"current_price":"0.32","destination_prefixes":["447700"],"origination_prefixes":["ALL"]},
          {"current_price":"0.04","destination_prefixes":["4477001"],"origination_prefixes":["ALL"]},
          {"current_price":"1.048","destination_prefixes":["44870"],"origination_prefixes":["ALL"]}]}
        """;

    private static IReadOnlyDictionary<string, PrefixRate> Build(string fromNumbers, params string[] countries) =>
        TwilioPriceTable.Build(countries.Select(json => JsonDocument.Parse(json).RootElement), new TwilioOptions { FromNumber = fromNumbers });

    [Fact]
    public void Each_prefix_gets_the_price_from_the_caller_number_we_would_use_for_it()
    {
        // A Czech and a US number: Poland is called from the Czech one, so the EEA prices apply.
        var rates = Build("+15551234567, +420228880000", Poland);
        Assert.Equal(0.0715m, rates["4860"].TwilioRatePerMinute);
        Assert.Equal(0.0315m, rates["48"].TwilioRatePerMinute);
        Assert.Equal("Poland", rates["48"].Country);
        // A territory's copy of the list (Jersey's of the UK's) is named after the country its rows are for.
        var jersey = """{"country":"Jersey","outbound_prefix_prices":[{"current_price":"0.32","destination_prefixes":["447"],"origination_prefixes":["ALL"],"friendly_name":"Programmable Outbound Minute - United Kingdom - Mobile"}]}""";
        Assert.Equal("United Kingdom", Build("+420228880000", jersey)["447"].Country);

        // With only the US number, the "ALL" prices apply.
        rates = Build("+15551234567", Poland);
        Assert.Equal(0.2202m, rates["4860"].TwilioRatePerMinute);
        Assert.Equal(0.1114m, rates["48"].TwilioRatePerMinute);
    }

    [Fact]
    public void A_number_is_priced_by_its_longest_prefix_and_only_dear_ones_cost_more()
    {
        var table = new TwilioPriceSnapshot(Build("+15551234567, +420228880000", Poland, Britain), "", DateTimeOffset.UtcNow);

        Assert.Equal(0.35m, CallPricing.PerMinuteFor("+48601234567", table));
        Assert.Equal(0.35m, CallPricing.PerMinuteFor("+442071234567", table));
        // 0.32 + 0.08 for the AI and the line's audio, doubled, rounded up to 0.05.
        Assert.Equal(0.80m, CallPricing.PerMinuteFor("+447700900123", table));
        // A cheaper prefix inside a dear one wins.
        Assert.Equal(0.35m, CallPricing.PerMinuteFor("+447700123456", table));
        Assert.Equal(2.30m, CallPricing.PerMinuteFor("+44 870 123 4567", table));
        // A country the table doesn't have keeps the built-in list.
        Assert.Equal(CallPricing.PerMinuteFor("+380501234567", null), CallPricing.PerMinuteFor("+380501234567", table));
    }

    [Fact]
    public void The_app_gets_only_the_prefixes_whose_price_differs_from_the_prefix_they_belong_to()
    {
        var table = new TwilioPriceSnapshot(Build("+15551234567, +420228880000", Poland, Britain), "", DateTimeOffset.UtcNow);

        var groups = table.Groups.ToDictionary(group => group.PerMinute, group => group.Prefixes);
        Assert.Equal(["+447700"], groups[0.80m]);
        Assert.Equal(["+44870"], groups[2.30m]);
        // Inside a dear prefix a cheaper one has to be listed, or the app would show the dear price for it.
        Assert.Equal(["+4477001"], groups[0.35m]);
        Assert.Equal(3, groups.Count);
    }

    [Fact]
    public void Destinations_sent_over_the_byoc_trunk_are_left_to_the_built_in_prices()
    {
        var options = new TwilioOptions
        {
            FromNumber = "+420228880000",
            ByocTrunkSid = "BY" + new string('a', 32),
            ByocCountries = "+48"
        };

        var rates = TwilioPriceTable.Build([JsonDocument.Parse(Poland).RootElement, JsonDocument.Parse(Britain).RootElement], options);
        Assert.DoesNotContain("48", rates.Keys);
        Assert.Contains("447700", rates.Keys);
    }
}
