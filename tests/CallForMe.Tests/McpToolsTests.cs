using System.Text.Json.Nodes;
using CallForMe.Api.Services;
using Xunit;

namespace CallForMe.Tests;

public class McpToolsTests
{
    private static JsonObject Call(string status = "InProgress", int lines = 6, string? question = null, string? secret = null) => new()
    {
        ["id"] = "8f1c1f5e-1111-4a2b-9c3d-000000000001",
        ["status"] = status,
        ["displayName"] = "Pizzeria Roma",
        ["phoneNumber"] = "+48123456789",
        ["prompt"] = "Book a table for two",
        ["language"] = "pl-PL",
        ["autoPilot"] = true,
        ["createdAt"] = "2026-12-10T10:00:00Z",
        ["durationSeconds"] = 95,
        ["twilioCallSid"] = "CA123",
        ["engine"] = "GeminiLive",
        ["usage"] = new JsonObject { ["remoteMessages"] = 3 },
        ["billing"] = new JsonObject
        {
            ["customerRatePerMinute"] = 0.35m,
            ["estimatedCustomerCost"] = 0.7m,
            ["twilioVoiceRatePerMinute"] = 0.02m,
            ["estimatedProviderCost"] = 0.1m,
            ["estimatedMargin"] = 0.6m,
            ["finalMargin"] = 0.6m,
            ["finalProviderCost"] = 0.1m
        },
        ["agent"] = new JsonObject
        {
            ["phase"] = "Talking",
            ["pendingQuestion"] = question,
            ["questionOptions"] = new JsonArray("7 pm", "8 pm"),
            ["pendingSecret"] = secret
        },
        ["transcript"] = new JsonArray(Enumerable.Range(0, lines).Select(i => (JsonNode)new JsonObject
        {
            ["id"] = $"00000000-0000-0000-0000-{i:D12}",
            ["speaker"] = i % 2 == 0 ? "Assistant" : "Remote",
            ["text"] = $"line {i}",
            ["translation"] = i == 1 ? "строка 1" : null,
            ["source"] = "relay"
        }).ToArray())
    };

    [Theory]
    [InlineData("+48 123-456-789", "+48123456789")]
    [InlineData("+1 (415) 555-0100", "+14155550100")]
    public void Accepts_international_numbers(string input, string expected) =>
        Assert.Equal(expected, McpEndpoint.NormalizeE164(input));

    [Theory]
    [InlineData("123456789")]
    [InlineData("0048123456789")]
    [InlineData("+0123456789")]
    [InlineData("+12345")]
    [InlineData("+48 12 abc 3456")]
    [InlineData("")]
    public void Rejects_numbers_without_country_code(string input) =>
        Assert.Null(McpEndpoint.NormalizeE164(input));

    [Fact]
    public void Duplicate_call_is_rejected_within_the_window()
    {
        var guard = new McpEndpoint.DuplicateGuard(TimeSpan.FromSeconds(90));
        var key = McpEndpoint.DuplicateKey("user-1", "+48123456789", "Book a table");
        var now = DateTimeOffset.UtcNow;

        Assert.True(guard.TryBegin(key, now, out _));
        guard.Complete(key, "call-1");
        Assert.False(guard.TryBegin(key, now.AddSeconds(30), out var previous));
        Assert.Equal("call-1", previous);
        Assert.Contains("call-1", McpEndpoint.DuplicateRejection(previous));

        // The same goal written differently in case and spacing is the same call; another goal is not.
        Assert.Equal(key, McpEndpoint.DuplicateKey("user-1", "+48123456789", "  book a   TABLE "));
        Assert.True(guard.TryBegin(McpEndpoint.DuplicateKey("user-1", "+48123456789", "Cancel the table"), now, out _));
        Assert.True(guard.TryBegin(McpEndpoint.DuplicateKey("user-2", "+48123456789", "Book a table"), now, out _));

        Assert.True(guard.TryBegin(key, now.AddSeconds(91), out _));
    }

    [Fact]
    public void Released_call_can_be_retried()
    {
        var guard = new McpEndpoint.DuplicateGuard(TimeSpan.FromSeconds(90));
        var now = DateTimeOffset.UtcNow;
        Assert.True(guard.TryBegin("k", now, out _));
        guard.Release("k");
        Assert.True(guard.TryBegin("k", now, out _));
    }

    [Fact]
    public void Projection_never_shows_provider_costs()
    {
        var view = McpEndpoint.CallView(Call(), "full");
        var json = view.ToJsonString();

        foreach (var hidden in new[] { "margin", "Margin", "provider", "Provider", "twilio", "Twilio", "usage", "engine", "CA123", "billing" })
        {
            Assert.DoesNotContain(hidden, json);
        }

        Assert.Equal(0.7m, view["credits"]!.GetValue<decimal>());
        Assert.Equal(0.35m, view["pricePerMinute"]!.GetValue<decimal>());
        Assert.Equal("Book a table for two", view["goal"]!.GetValue<string>());
        Assert.Equal("Talking", view["phase"]!.GetValue<string>());
    }

    [Fact]
    public void Short_projection_has_no_transcript()
    {
        var view = McpEndpoint.CallView(Call());
        Assert.False(view.ContainsKey("transcript"));
        Assert.False(view.ContainsKey("untrustedContent"));
    }

    [Fact]
    public void Transcript_after_cursor()
    {
        var view = McpEndpoint.CallView(Call(lines: 6), "new", "2");
        var lines = view["transcript"]!.AsArray();

        Assert.Equal([3, 4, 5], lines.Select(line => line!["i"]!.GetValue<int>()));
        Assert.Equal(5, view["nextSince"]!.GetValue<int>());
        Assert.Equal(McpEndpoint.UntrustedTranscript, view["untrustedContent"]!.GetValue<string>());
        Assert.Equal("other_party", lines[0]!["speaker"]!.GetValue<string>());

        var all = McpEndpoint.CallView(Call(lines: 6), "full", "4")["transcript"]!.AsArray();
        Assert.Equal(6, all.Count);
        Assert.Equal("строка 1", all[1]!["translation"]!.GetValue<string>());

        var none = McpEndpoint.CallView(Call(lines: 6), "new", "5")["transcript"]!.AsArray();
        Assert.Empty(none);
    }

    [Fact]
    public void Cursor_takes_an_entry_id_or_index()
    {
        var entries = Call(lines: 6)["transcript"]!.AsArray();
        Assert.Equal(3, McpEndpoint.SinceIndex(entries, "00000000-0000-0000-0000-000000000003"));
        Assert.Equal(-1, McpEndpoint.SinceIndex(entries, null));
        Assert.Equal(5, McpEndpoint.SinceIndex(entries, "99"));
        Assert.Throws<InvalidOperationException>(() => McpEndpoint.SinceIndex(entries, "yesterday"));
    }

    [Fact]
    public void New_transcript_without_cursor_is_the_tail()
    {
        var view = McpEndpoint.CallView(Call(lines: 45), "new");
        Assert.Equal(30, view["transcript"]!.AsArray().Count);
        Assert.Equal(15, view["earlierEntriesOmitted"]!.GetValue<int>());
    }

    [Fact]
    public void Pending_secret_is_flagged_and_refused()
    {
        var call = Call(secret: "PIN code");
        Assert.True(McpEndpoint.HasPendingSecret(call));
        var view = McpEndpoint.CallView(call);
        Assert.True(view["secretRequired"]!.GetValue<bool>());
        Assert.Contains("enterSecretUrl", view["secretNote"]!.GetValue<string>());
        Assert.StartsWith("https://callforme.xyz/?call=", view["enterSecretUrl"]!.GetValue<string>());

        Assert.False(McpEndpoint.HasPendingSecret(Call()));
        Assert.False(McpEndpoint.HasPendingSecret(Call(status: "Completed", secret: "PIN code")));
        Assert.Contains("Do not ask for the code in chat", McpEndpoint.SecretRefusal);
    }

    [Fact]
    public void Wait_stops_for_the_right_reason()
    {
        Assert.Equal("secret", McpEndpoint.WaitReason(Call(secret: "PIN"), 5, false));
        Assert.Equal("question", McpEndpoint.WaitReason(Call(question: "Which time?"), 5, false));
        Assert.Equal("ended", McpEndpoint.WaitReason(Call(status: "Busy"), 5, false));
        Assert.Equal("progress", McpEndpoint.WaitReason(Call(lines: 10), 5, false));
        Assert.Null(McpEndpoint.WaitReason(Call(lines: 8), 5, false));
        Assert.Equal("timeout", McpEndpoint.WaitReason(Call(lines: 8), 5, true));
    }

    [Fact]
    public void Tool_errors_are_results_not_protocol_errors()
    {
        var result = McpEndpoint.ToolResult("Argument 'id' is required.", isError: true);
        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Equal("Argument 'id' is required.", result["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public void Api_errors_get_an_english_lead()
    {
        Assert.StartsWith("Not enough credits: use get_balance and top_up",
            McpEndpoint.ApiErrorText(402, "Одна минута стоит 0.35 USD"));
        Assert.Contains("Одна минута", McpEndpoint.ApiErrorText(402, "Одна минута стоит 0.35 USD"));
        Assert.StartsWith("Too many calls at once", McpEndpoint.ApiErrorText(429, "Сейчас идёт 3 звонка"));
        Assert.StartsWith("Not found", McpEndpoint.ApiErrorText(404, ""));
        Assert.StartsWith("Invalid request", McpEndpoint.ApiErrorText(400, "{\"phoneNumber\":[\"bad\"]}"));
        Assert.StartsWith("Conflict", McpEndpoint.ApiErrorText(409, "Звонок уже не на линии."));
    }

    [Fact]
    public void Schemas_are_closed_and_typed()
    {
        var schema = McpEndpoint.Schema(["id"],
            new McpEndpoint.Prop("id", "string", "Call id"),
            new McpEndpoint.Prop("limit", "integer", "How many", Minimum: 1, Maximum: 100),
            new McpEndpoint.Prop("status", "string", "Status", Enum: ["active", "Completed"]));

        Assert.False(schema["additionalProperties"]!.GetValue<bool>());
        Assert.Equal(100m, schema["properties"]!["limit"]!["maximum"]!.GetValue<decimal>());
        Assert.Equal(2, schema["properties"]!["status"]!["enum"]!.AsArray().Count);
    }
}

public class McpChatGptTests
{
    [Theory]
    [InlineData("chatgpt.com", false)]
    [InlineData("CHATGPT.COM", false)]
    [InlineData("platform.openai.com", false)]
    [InlineData("claude.ai", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public void Only_a_connection_from_ChatGPT_goes_without_payment_tools(string? redirectHost, bool offersPayments) =>
        Assert.Equal(offersPayments, McpEndpoint.OffersPaymentsTo(redirectHost));

    [Fact]
    public void ChatGPT_gets_every_tool_but_the_payment_ones()
    {
        static string[] Names(JsonArray tools) => tools.Select(tool => tool!["name"]!.GetValue<string>()).ToArray();

        var all = Names(McpEndpoint.ToolsFor(offersPayments: true));
        var chatGpt = Names(McpEndpoint.ToolsFor(offersPayments: false));
        Assert.Contains("top_up", all);
        Assert.DoesNotContain("top_up", chatGpt);
        Assert.DoesNotContain("check_payment", chatGpt);
        Assert.Equal(all.Length - 2, chatGpt.Length);
        Assert.Contains("callforme.xyz", McpEndpoint.ApiErrorText(402, "", offersPayments: false));
        Assert.DoesNotContain("top_up", McpEndpoint.ApiErrorText(402, "", offersPayments: false));
    }

    [Fact]
    public void A_call_and_a_message_said_on_it_are_marked_irreversible()
    {
        var tools = McpEndpoint.ToolsFor(offersPayments: true).ToDictionary(tool => tool!["name"]!.GetValue<string>(), tool => tool!["annotations"]!);
        Assert.True(tools["create_call"]["destructiveHint"]!.GetValue<bool>());
        Assert.True(tools["send_call_message"]["destructiveHint"]!.GetValue<bool>());
        Assert.True(tools["top_up"]["readOnlyHint"]!.GetValue<bool>());
    }
}

public class McpNumberCountryTests
{
    [Theory]
    [InlineData("+48 123 456 789", null, "+48123456789")]
    [InlineData("030 1234567", "DE", "+49301234567")]
    [InlineData("123 456 789", "pl", "+48123456789")]
    [InlineData("0048123456789", "DE", "+48123456789")]
    public void Resolves_international_or_national_with_country(string number, string? country, string expected) =>
        Assert.Equal(expected, CallForMe.Api.Services.McpEndpoint.ResolveNumber(number, country));

    [Theory]
    [InlineData("030 1234567", null)]
    [InlineData("030 1234567", "XX")]
    public void Never_guesses_the_country(string number, string? country) =>
        Assert.Null(CallForMe.Api.Services.McpEndpoint.ResolveNumber(number, country));

    [Fact]
    public void Preview_prices_a_call_without_starting_it()
    {
        var poland = McpEndpoint.CallPreview("+48123456789", balance: 1.00m, freeCallSeconds: 0);
        Assert.Equal(0.35m, poland["pricePerMinute"]!.GetValue<decimal>());
        Assert.Equal("pl-PL", poland["startLanguage"]!.GetValue<string>());
        Assert.Equal(2, poland["paidMinutesCovered"]!.GetValue<int>());
        Assert.True(poland["canStart"]!.GetValue<bool>());
        Assert.Null(poland["freeCallSeconds"]);
        Assert.Contains("comes back if nobody answers", poland["note"]!.GetValue<string>());

        // Calls to Ukraine cost more; a country with no language of its own in the table starts in English.
        var ukraine = McpEndpoint.CallPreview("+380441234567", balance: 0.50m, freeCallSeconds: 0);
        Assert.Equal(CallPricing.PerMinuteFor("+380441234567"), ukraine["pricePerMinute"]!.GetValue<decimal>());
        Assert.True(ukraine["pricePerMinute"]!.GetValue<decimal>() > 0.50m);
        Assert.False(ukraine["canStart"]!.GetValue<bool>());
        Assert.Contains("cannot start", ukraine["note"]!.GetValue<string>());
        Assert.Equal("en-US", McpEndpoint.CallPreview("+81312345678", 5m, 0)["startLanguage"]!.GetValue<string>());
    }

    [Fact]
    public void Preview_says_when_the_free_first_call_covers_it()
    {
        // The free first call needs no balance, to any destination.
        var preview = McpEndpoint.CallPreview("+380441234567", balance: 0m, freeCallSeconds: 180);
        Assert.True(preview["canStart"]!.GetValue<bool>());
        Assert.Equal(180, preview["freeCallSeconds"]!.GetValue<int>());
        Assert.Equal(0, preview["paidMinutesCovered"]!.GetValue<int>());
        Assert.Contains("first 180 seconds", preview["note"]!.GetValue<string>());
    }

    [Fact]
    public void Call_view_links_to_the_call_and_the_code_field()
    {
        var call = new System.Text.Json.Nodes.JsonObject
        {
            ["id"] = "abc", ["status"] = "InProgress",
            ["agent"] = new System.Text.Json.Nodes.JsonObject { ["pendingSecret"] = "PIN" }
        };
        var view = CallForMe.Api.Services.McpEndpoint.CallView(call, siteUrl: "https://callforme.xyz");
        Assert.Equal("https://callforme.xyz/?call=abc", view["callUrl"]!.GetValue<string>());
        Assert.Equal("https://callforme.xyz/?call=abc", view["enterSecretUrl"]!.GetValue<string>());
    }
}
