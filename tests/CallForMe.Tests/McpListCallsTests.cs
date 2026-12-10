using System.Text.Json.Nodes;
using CallForMe.Api.Services;
using Xunit;

namespace CallForMe.Tests;

public class McpListCallsTests
{
    private static List<JsonObject> Calls() =>
    [
        Call("c3", "InProgress", "+48111", "Book a table", 0, 0),
        Call("c2", "Completed", "+48222", "Ask about the advent calendar", 120, 0.98m),
        Call("c1", "Failed", "+48333", "Check the order", 0, 0)
    ];

    private static JsonObject Call(string id, string status, string phone, string prompt, int seconds, decimal cost) => new()
    {
        ["id"] = id,
        ["status"] = status,
        ["phoneNumber"] = phone,
        ["prompt"] = prompt,
        ["createdAt"] = $"2026-12-0{id[1]}T10:00:00Z",
        ["durationSeconds"] = seconds,
        ["transcript"] = new JsonArray("a long transcript"),
        ["billing"] = new JsonObject { ["estimatedCustomerCost"] = cost, ["estimatedMargin"] = 0.5m, ["destinationCountry"] = id == "c2" ? "Poland" : null }
    };

    [Fact]
    public void Stats_total_all_calls()
    {
        var stats = McpEndpoint.CallStats(Calls());

        Assert.Equal(3, stats["totalCalls"]!.GetValue<int>());
        Assert.Equal(1, stats["byStatus"]!["Failed"]!.GetValue<int>());
        Assert.Equal(2.0m, stats["totalMinutes"]!.GetValue<decimal>());
        Assert.Equal(0.98m, stats["creditsSpent"]!.GetValue<decimal>());
        Assert.Equal(1, stats["topDestinations"]!["Poland"]!.GetValue<int>());
    }

    [Fact]
    public void Lists_only_brief_fields()
    {
        var result = McpEndpoint.BriefCallList(Calls(), new JsonObject());

        var first = result["calls"]![0]!.AsObject();
        Assert.Equal("c3", first["id"]!.GetValue<string>());
        Assert.False(first.ContainsKey("transcript"));
        Assert.False(first.ContainsKey("billing"));
    }

    [Fact]
    public void Filters_and_pages()
    {
        var active = McpEndpoint.BriefCallList(Calls(), new JsonObject { ["status"] = "active" });
        Assert.Equal("c3", Assert.Single(active["calls"]!.AsArray())!["id"]!.GetValue<string>());

        var advent = McpEndpoint.BriefCallList(Calls(), new JsonObject { ["query"] = "ADVENT" });
        Assert.Equal("c2", Assert.Single(advent["calls"]!.AsArray())!["id"]!.GetValue<string>());

        var paged = McpEndpoint.BriefCallList(Calls(), new JsonObject { ["limit"] = 1, ["offset"] = 1 });
        Assert.Equal("c2", Assert.Single(paged["calls"]!.AsArray())!["id"]!.GetValue<string>());
        Assert.True(paged["hasMore"]!.GetValue<bool>());
        Assert.Equal(3, paged["matching"]!.GetValue<int>());
    }
}
