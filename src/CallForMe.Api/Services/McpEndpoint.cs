using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CallForMe.Api.Endpoints;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace CallForMe.Api.Services;

/// <summary>
/// Remote MCP server (JSON-RPC over HTTP POST) for AI assistants. An account's connection key
/// identifies the user: either as "Authorization: Bearer cfm_…" on /mcp, or inside the address,
/// /mcp/cfm_…, for clients that only take a URL. Claude and ChatGPT can instead sign in with OAuth
/// (see OAuthEndpoints) and send the access token they get as the Bearer on /mcp. Every tool goes through the ordinary HTTP API
/// with that key, so the tools can do exactly what the account can do on the site and no more.
/// Secret codes (PIN, telecode) are deliberately not reachable from here.
/// </summary>
public static class McpEndpoint
{
    public const string KeyAuthenticationType = "callforme_key";
    private const string DefaultProtocolVersion = "2025-03-26";
    private static readonly string[] KnownProtocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string? BearerKey(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var value = header["Bearer ".Length..].Trim();
        return value.StartsWith(SqliteUserRepository.ApiKeyPrefix, StringComparison.Ordinal) ? value : null;
    }

    public static void MapMcp(this WebApplication app)
    {
        // The cast keeps this a route handler: a bare HttpContext lambda would bind as a
        // RequestDelegate and the returned result would be dropped.
        app.MapPost("/mcp", (Delegate)(async (HttpContext context) =>
            await ResolveBearerAsync(context) is { } caller ? await HandleAsync(context, caller) : SignInRequired(context)));
        app.MapPost("/mcp/{key}", async (HttpContext context, string key) =>
        {
            var users = context.RequestServices.GetRequiredService<IUserRepository>();
            var user = await users.FindByApiKeyAsync(key, context.RequestAborted);
            if (user is null)
            {
                // A key in the address is not OAuth: no pointer to the sign-in metadata here.
                context.Response.Headers.WWWAuthenticate = "Bearer";
                return KeyRejected();
            }

            return await HandleAsync(context, new Caller(user.Id, () => key));
        });
        // No server-initiated stream: clients that probe with GET are told so (after the same sign-in check).
        app.MapGet("/mcp", async (HttpContext context) =>
            await ResolveBearerAsync(context) is null ? SignInRequired(context) : Results.StatusCode(StatusCodes.Status405MethodNotAllowed));
        app.MapGet("/mcp/{key}", (string key) => Results.StatusCode(StatusCodes.Status405MethodNotAllowed));
    }

    /// <summary>Who is calling, and the credential the tools use on the HTTP API as that account.</summary>
    private sealed record Caller(Guid UserId, Func<string> ApiCredential);

    /// <summary>
    /// "Authorization: Bearer …" on /mcp: a connection key (cfm_…), or an OAuth access token issued by this
    /// site for this very resource. OAuth tokens are not accepted by the HTTP API itself, so the tools call it
    /// with the short-lived internal key the server also uses for the Telegram bot.
    /// </summary>
    private static async Task<Caller?> ResolveBearerAsync(HttpContext context)
    {
        if (BearerKey(context.Request) is { } key)
        {
            var user = await context.RequestServices.GetRequiredService<IUserRepository>().FindByApiKeyAsync(key, context.RequestAborted);
            return user is null ? null : new Caller(user.Id, () => key);
        }

        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var access = await context.RequestServices.GetRequiredService<OAuthStore>()
            .FindAccessTokenAsync(header["Bearer ".Length..].Trim(), context.RequestAborted);
        if (access is null || access.Resource != OAuthEndpoints.ResourceUrl(context) ||
            await context.RequestServices.GetRequiredService<IUserRepository>().GetAsync(access.UserId, context.RequestAborted) is null)
        {
            return null;
        }

        var userId = access.UserId;
        return new Caller(userId, () => context.RequestServices.GetRequiredService<TelegramBotService>().InternalKey(userId));
    }

    /// <summary>401 that starts OAuth in Claude and ChatGPT: it points to the resource metadata (RFC 9728).</summary>
    private static IResult SignInRequired(HttpContext context)
    {
        var hadToken = context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
        context.Response.Headers.WWWAuthenticate =
            $"Bearer resource_metadata=\"{OAuthEndpoints.ResourceMetadataUrl(context)}\", scope=\"{OAuthEndpoints.Scope}\"" +
            (hadToken ? ", error=\"invalid_token\"" : "");
        return KeyRejected();
    }

    private static IResult KeyRejected() => Results.Json(
        RpcError(null, -32001, "Connection key is missing or no longer valid. Create one on the CallForMe site: Account → Connect an AI assistant."),
        statusCode: StatusCodes.Status401Unauthorized);

    private static async Task<IResult> HandleAsync(HttpContext context, Caller caller)
    {
        context.Items["mcp-user-id"] = caller.UserId;
        JsonNode? body;
        try
        {
            body = await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        }
        catch (JsonException)
        {
            return Results.Json(RpcError(null, -32700, "Parse error"), statusCode: StatusCodes.Status400BadRequest);
        }

        var api = new ApiCaller(context, caller.ApiCredential);
        if (body is JsonArray batch)
        {
            var replies = new JsonArray();
            foreach (var item in batch)
            {
                if (await DispatchAsync(item as JsonObject, api) is { } reply)
                {
                    replies.Add(reply);
                }
            }

            return replies.Count == 0 ? Results.Accepted() : JsonResult(replies);
        }

        var single = await DispatchAsync(body as JsonObject, api);
        return single is null ? Results.Accepted() : JsonResult(single);
    }

    private static IResult JsonResult(JsonNode node) =>
        Results.Content(node.ToJsonString(Json), "application/json", Encoding.UTF8);

    private static async Task<JsonObject?> DispatchAsync(JsonObject? request, ApiCaller api)
    {
        if (request is null)
        {
            return RpcError(null, -32600, "Invalid request");
        }

        var id = request["id"]?.DeepClone();
        var method = request["method"]?.GetValue<string>();
        if (id is null)
        {
            // A notification (for example notifications/initialized) gets no reply.
            return null;
        }

        try
        {
            JsonObject result;
            switch (method)
            {
                case "initialize":
                    result = InitializeResult(request["params"]?["protocolVersion"]?.GetValue<string>());
                    break;
                case "ping":
                    result = new JsonObject();
                    break;
                case "tools/list":
                    result = new JsonObject { ["tools"] = Tools() };
                    break;
                case "tools/call":
                    result = await CallToolAsync(request["params"] as JsonObject, api);
                    break;
                default:
                    return RpcError(id, -32601, $"Unknown method: {method}");
            }

            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException or JsonException)
        {
            return RpcError(id, -32602, exception.Message);
        }
    }

    private static JsonObject InitializeResult(string? requested) => new()
    {
        ["protocolVersion"] = KnownProtocolVersions.Contains(requested) ? requested : DefaultProtocolVersion,
        ["serverInfo"] = new JsonObject { ["name"] = "call-for-me", ["version"] = "1.0.0" },
        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
        ["instructions"] =
            "CallForMe makes phone calls on the user's behalf: an AI assistant talks on the line in the callee's language. " +
            "Start with create_call, then poll get_call to follow the transcript and the summary. If get_call shows the " +
            "assistant is waiting for the user, relay the question and answer with send_call_message. Calls cost credits " +
            "(1 credit is about 1 USD): check get_balance, and use top_up to get payment details when the balance is low. " +
            "Secret codes (PIN, telecode) can only be entered by the user on the site, never through these tools."
    };

    private static JsonArray Tools() =>
    [
        Tool("create_call", "Start a phone call. The AI assistant phones the number and pursues the goal. Returns the call with its id.",
            Schema(["phoneNumber", "prompt"],
                ("phoneNumber", "string", "Number to call, best with the country code, e.g. +48123456789"),
                ("prompt", "string", "What to achieve on the call, with every detail the assistant needs (names, dates, order numbers)"),
                ("language", "string", "Language to speak on the call, e.g. pl-PL. Default: chosen from the phone number"),
                ("userLanguage", "string", "Language of the user, for translations and the summary. Default ru-RU"),
                ("autoPilot", "boolean", "true (default): the assistant talks by itself. false: it only speaks what send_call_message sends"))),
        Tool("get_call", "Get one call: status, live transcript, questions the assistant has for the user, summary.",
            Schema(["id"], ("id", "string", "Call id"))),
        Tool("list_calls", "List the account's calls, newest first, without transcripts (get_call has them).",
            Schema([],
                ("limit", "number", "How many calls to return, 1-100. Default 20"),
                ("offset", "number", "How many of the newest matching calls to skip, for paging. Default 0"),
                ("status", "string", "Only calls with this status: active (still going), Completed, Failed, Busy, NoAnswer or Canceled"),
                ("query", "string", "Only calls whose number, name, goal or summary contains this text"))),
        Tool("send_call_message", "Tell the assistant on a live call what to say or answer its question to the user.",
            Schema(["id", "text"],
                ("id", "string", "Call id"),
                ("text", "string", "Message in the user's language"))),
        Tool("set_autopilot", "Turn the assistant's autopilot on a live call on or off.",
            Schema(["id", "enabled"], ("id", "string", "Call id"), ("enabled", "boolean", "true = the assistant talks by itself"))),
        Tool("end_call", "Hang up a live call.", Schema(["id"], ("id", "string", "Call id"))),
        Tool("get_balance", "Credit balance of the account.", Schema([])),
        Tool("get_stats", "Totals over all the account's calls: how many, by status, minutes talked, credits spent, " +
                          "busiest destinations, first and last call.", Schema([])),
        Tool("top_up", "Payment details to add credits: crypto transfer in GRAM (Toncoin) or USDT on the TON network. " +
                       "Show the user the link or the address with the comment; the comment is mandatory. Credits arrive within a minute or two after the transfer.",
            Schema([],
                ("credits", "number", "How many credits to buy (1 credit ≈ 1 USD). Default: the minimum amount"))),
        Tool("check_payment", "Look for the user's incoming payment right now and return the balance and recent top-ups.", Schema([])),
        Tool("redeem_promo_code", "Apply a promo code to the account.", Schema(["code"], ("code", "string", "Promo code")))
    ];

    private static async Task<JsonObject> CallToolAsync(JsonObject? parameters, ApiCaller api)
    {
        var name = parameters?["name"]?.GetValue<string>() ?? throw new InvalidOperationException("Tool name is required.");
        var arguments = parameters?["arguments"] as JsonObject ?? new JsonObject();
        ApiReply reply;
        switch (name)
        {
            case "create_call":
                reply = await api.PostAsync("/api/calls", new JsonObject
                {
                    ["phoneNumber"] = Required(arguments, "phoneNumber"),
                    ["prompt"] = Required(arguments, "prompt"),
                    ["userLanguage"] = Text(arguments, "userLanguage") ?? "ru-RU",
                    ["language"] = Text(arguments, "language") ?? "auto",
                    ["autoPilot"] = Flag(arguments, "autoPilot") ?? true,
                    ["recordingConsentConfirmed"] = false
                });
                break;
            case "get_call":
                reply = await api.GetAsync($"/api/calls/{CallId(arguments)}");
                break;
            case "list_calls":
                reply = await api.GetAsync("/api/calls");
                if (reply.Ok && reply.Body is JsonArray calls)
                {
                    var brief = BriefCallList(calls.OfType<JsonObject>().ToList(), arguments);
                    reply = reply with { Body = brief, Text = brief.ToJsonString(RelaxedJson) };
                }

                break;
            case "send_call_message":
                reply = await api.PostAsync($"/api/calls/{CallId(arguments)}/messages", new JsonObject
                {
                    ["text"] = Required(arguments, "text")
                });
                break;
            case "set_autopilot":
                reply = await api.PostAsync($"/api/calls/{CallId(arguments)}/autopilot", new JsonObject
                {
                    ["enabled"] = Flag(arguments, "enabled") ?? throw new InvalidOperationException("Argument 'enabled' is required.")
                });
                break;
            case "end_call":
                reply = await api.PostAsync($"/api/calls/{CallId(arguments)}/end", new JsonObject());
                break;
            case "get_stats":
                reply = await api.GetAsync("/api/calls");
                if (reply.Ok && reply.Body is JsonArray allCalls)
                {
                    var stats = CallStats(allCalls.OfType<JsonObject>().ToList());
                    reply = reply with { Body = stats, Text = stats.ToJsonString(RelaxedJson) };
                }

                break;
            case "get_balance":
                reply = await api.GetAsync($"/api/balance/{api.ClientId}");
                break;
            case "top_up":
                reply = await TopUpAsync(arguments, api);
                break;
            case "check_payment":
                reply = await api.PostAsync("/api/ton/refresh", new JsonObject());
                break;
            case "redeem_promo_code":
                reply = await api.PostAsync("/api/promocodes/redeem", new JsonObject
                {
                    ["clientId"] = api.ClientId,
                    ["code"] = Required(arguments, "code")
                });
                break;
            default:
                throw new InvalidOperationException($"Unknown tool: {name}");
        }

        return new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject { ["type"] = "text", ["text"] = reply.Text }
            },
            ["isError"] = !reply.Ok
        };
    }

    private static async Task<ApiReply> TopUpAsync(JsonObject arguments, ApiCaller api)
    {
        var credits = Number(arguments, "credits");
        if (credits is <= 0 or > 10_000)
        {
            throw new InvalidOperationException("Argument 'credits' must be between 0 and 10000.");
        }

        var gram = await api.GetAsync("/api/ton/deposit-info");
        var usdt = await api.GetAsync("/api/usdt/deposit-info");
        if (!gram.Ok)
        {
            return gram;
        }

        var options = new JsonArray();
        if (gram.Body?["enabled"]?.GetValue<bool>() == true)
        {
            var wallet = gram.Body["walletAddress"]!.GetValue<string>();
            var comment = gram.Body["comment"]!.GetValue<string>();
            var rate = gram.Body["creditsPerTon"]!.GetValue<decimal>();
            var minimum = gram.Body["minTonAmount"]!.GetValue<decimal>();
            var amount = credits is null || rate <= 0
                ? minimum
                : Math.Max(minimum, Math.Ceiling(credits.Value / rate * 100m) / 100m);
            var nano = decimal.ToInt64(decimal.Round(amount * 1_000_000_000m, 0));
            options.Add(new JsonObject
            {
                ["currency"] = "GRAM",
                ["network"] = "TON",
                ["amount"] = amount,
                ["credits"] = decimal.Round(amount * rate, 2),
                ["address"] = wallet,
                ["comment"] = comment,
                ["walletLink"] = $"ton://transfer/{Uri.EscapeDataString(wallet)}?amount={nano}&text={Uri.EscapeDataString(comment)}",
                ["webLink"] = $"https://app.tonkeeper.com/transfer/{Uri.EscapeDataString(wallet)}?amount={nano}&text={Uri.EscapeDataString(comment)}"
            });
        }

        if (usdt.Ok && usdt.Body?["enabled"]?.GetValue<bool>() == true)
        {
            var wallet = usdt.Body["walletAddress"]!.GetValue<string>();
            var comment = usdt.Body["comment"]!.GetValue<string>();
            var rate = usdt.Body["creditsPerUsdt"]!.GetValue<decimal>();
            var minimum = usdt.Body["minUsdtAmount"]!.GetValue<decimal>();
            var jetton = usdt.Body["jettonMasterAddress"]?.GetValue<string>() ?? "";
            var amount = credits is null || rate <= 0
                ? minimum
                : Math.Max(minimum, Math.Ceiling(credits.Value / rate * 100m) / 100m);
            var micros = decimal.ToInt64(decimal.Round(amount * 1_000_000m, 0));
            var option = new JsonObject
            {
                ["currency"] = "USDT",
                ["network"] = usdt.Body["network"]?.GetValue<string>() ?? "TON",
                ["amount"] = amount,
                ["credits"] = decimal.Round(amount * rate, 2),
                ["address"] = wallet,
                ["comment"] = comment
            };
            if (jetton.Length > 0 && string.Equals(option["network"]!.GetValue<string>(), "TON", StringComparison.OrdinalIgnoreCase))
            {
                option["webLink"] =
                    $"https://app.tonkeeper.com/transfer/{Uri.EscapeDataString(wallet)}?jetton={Uri.EscapeDataString(jetton)}&amount={micros}&text={Uri.EscapeDataString(comment)}";
            }

            options.Add(option);
        }

        if (options.Count == 0)
        {
            return new ApiReply(false, null, "Payments are not set up on this server yet.");
        }

        var result = new JsonObject
        {
            ["options"] = options,
            ["note"] = "Send exactly to the address with the comment, or open a link in a TON wallet (Tonkeeper, Telegram Wallet). " +
                       "Without the comment the payment cannot be matched to the account. Then call check_payment.",
            ["payOnSite"] = api.PublicBaseUrl
        };
        return new ApiReply(true, result, result.ToJsonString(Json));
    }

    private static string CallId(JsonObject arguments) =>
        Guid.TryParse(Required(arguments, "id"), out var id)
            ? id.ToString()
            : throw new InvalidOperationException("Argument 'id' must be a call id.");

    private static string Required(JsonObject arguments, string name) =>
        Text(arguments, name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Argument '{name}' is required.");

    private static readonly System.Text.Json.JsonSerializerOptions RelaxedJson =
        new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly string[] ActiveStatuses = ["Created", "Queued", "Calling", "Ringing", "InProgress"];

    /// <summary>get_stats: totals over all the account's calls.</summary>
    internal static JsonObject CallStats(List<JsonObject> calls)
    {
        var byStatus = new JsonObject();
        foreach (var group in calls.GroupBy(call => Str(call, "status")).OrderByDescending(group => group.Count()))
        {
            byStatus[group.Key == "" ? "Unknown" : group.Key] = group.Count();
        }

        var destinations = new JsonObject();
        foreach (var group in calls.GroupBy(call => Str(call["billing"]?.AsObject(), "destinationCountry"))
                     .Where(group => group.Key != "").OrderByDescending(group => group.Count()).Take(5))
        {
            destinations[group.Key] = group.Count();
        }

        return new JsonObject
        {
            ["totalCalls"] = calls.Count,
            ["byStatus"] = byStatus,
            ["totalMinutes"] = Math.Round(calls.Sum(call => Num(call["durationSeconds"])) / 60m, 1),
            ["creditsSpent"] = Math.Round(calls.Sum(call => Num(call["billing"]?["estimatedCustomerCost"])), 2),
            ["topDestinations"] = destinations,
            ["firstCallAt"] = calls.Count == 0 ? null : calls.Min(call => Str(call, "createdAt")),
            ["lastCallAt"] = calls.Count == 0 ? null : calls.Max(call => Str(call, "createdAt"))
        };
    }

    private static string Str(JsonObject? call, string key) =>
        call?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : "";

    private static decimal Num(JsonNode? node) => node is JsonValue value ? DecimalOf(value) ?? 0m : 0m;

    /// <summary>
    /// list_calls: the full call list is huge (transcripts, billing details), so only what tells the calls apart goes
    /// out, filtered and paged.
    /// </summary>
    internal static JsonObject BriefCallList(List<JsonObject> calls, JsonObject arguments)
    {

        IEnumerable<JsonObject> matching = calls;
        var status = Text(arguments, "status");
        if (!string.IsNullOrEmpty(status))
        {
            matching = status.Equals("active", StringComparison.OrdinalIgnoreCase)
                ? matching.Where(call => ActiveStatuses.Contains(Str(call, "status")))
                : matching.Where(call => Str(call, "status").Equals(status, StringComparison.OrdinalIgnoreCase));
        }

        var query = Text(arguments, "query");
        if (!string.IsNullOrEmpty(query))
        {
            matching = matching.Where(call =>
                new[] { Str(call, "phoneNumber"), Str(call, "displayName"), Str(call, "prompt"), call["summary"]?.ToJsonString() ?? "" }
                    .Any(field => field.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        var filtered = matching.ToList();
        var limit = (int)Math.Clamp(Number(arguments, "limit") ?? 20, 1, 100);
        var offset = (int)Math.Max(Number(arguments, "offset") ?? 0, 0);
        string[] keep = ["id", "displayName", "phoneNumber", "prompt", "language", "status", "createdAt", "durationSeconds", "summary", "error"];
        var items = new JsonArray();
        foreach (var call in filtered.Skip(offset).Take(limit))
        {
            var item = new JsonObject();
            foreach (var key in keep)
            {
                if (call[key] is { } value) item[key] = value.DeepClone();
            }

            if (call["billing"]?["estimatedCustomerCost"] is { } cost) item["credits"] = cost.DeepClone();
            items.Add(item);
        }

        return new JsonObject
        {
            ["matching"] = filtered.Count,
            ["offset"] = offset,
            ["returned"] = items.Count,
            ["hasMore"] = offset + items.Count < filtered.Count,
            ["calls"] = items
        };
    }

    private static string? Text(JsonObject arguments, string name) =>
        arguments[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : null;

    private static bool? Flag(JsonObject arguments, string name) =>
        arguments[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    // A number held as decimal, int, long or double (parsed from JSON or built in code).
    private static decimal? DecimalOf(JsonValue value) =>
        value.TryGetValue<decimal>(out var d) ? d
        : value.TryGetValue<long>(out var l) ? l
        : value.TryGetValue<int>(out var i) ? i
        : value.TryGetValue<double>(out var f) ? (decimal)f
        : null;

    private static decimal? Number(JsonObject arguments, string name)
    {
        if (arguments[name] is not JsonValue value)
        {
            return null;
        }

        if (DecimalOf(value) is { } number)
        {
            return number;
        }

        return value.TryGetValue<string>(out var text) &&
               decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Argument '{name}' must be a number.");
    }

    // Titles and behaviour hints for each tool: Claude's and ChatGPT's directories require them, and clients use
    // them to decide what to confirm with the user. Calls reach real phones, hence openWorldHint.
    private static readonly Dictionary<string, (string Title, bool ReadOnly, bool Destructive, bool Idempotent, bool OpenWorld)> Hints = new()
    {
        ["create_call"] = ("Start a phone call", false, false, false, true),
        ["get_call"] = ("Get a call", true, false, true, false),
        ["list_calls"] = ("List calls", true, false, true, false),
        ["send_call_message"] = ("Message the assistant on a call", false, false, false, true),
        ["set_autopilot"] = ("Turn autopilot on or off", false, false, true, true),
        ["end_call"] = ("Hang up a call", false, true, true, true),
        ["get_balance"] = ("Get credit balance", true, false, true, false),
        ["get_stats"] = ("Get call statistics", true, false, true, false),
        ["top_up"] = ("Get top-up payment details", true, false, true, false),
        ["check_payment"] = ("Check for a payment", false, false, true, false),
        ["redeem_promo_code"] = ("Redeem a promo code", false, false, false, false)
    };

    private static JsonObject Tool(string name, string description, JsonObject schema)
    {
        var hint = Hints[name];
        return new JsonObject
        {
            ["name"] = name,
            ["title"] = hint.Title,
            ["description"] = description,
            ["inputSchema"] = schema,
            ["annotations"] = new JsonObject
            {
                ["title"] = hint.Title,
                ["readOnlyHint"] = hint.ReadOnly,
                ["destructiveHint"] = hint.Destructive,
                ["idempotentHint"] = hint.Idempotent,
                ["openWorldHint"] = hint.OpenWorld
            }
        };
    }

    private static JsonObject Schema(string[] required, params (string Name, string Type, string Description)[] properties)
    {
        var props = new JsonObject();
        foreach (var (name, type, description) in properties)
        {
            props[name] = new JsonObject { ["type"] = type, ["description"] = description };
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = props,
            ["required"] = new JsonArray(required.Select(item => (JsonNode)item).ToArray())
        };
    }

    private static JsonObject RpcError(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message }
    };

    private sealed record ApiReply(bool Ok, JsonNode? Body, string Text);

    /// <summary>Calls this server's own HTTP API as the key's account.</summary>
    private sealed class ApiCaller(HttpContext context, Func<string> credential)
    {
        private readonly IHttpClientFactory _clients = context.RequestServices.GetRequiredService<IHttpClientFactory>();
        private readonly string _baseUrl = LoopbackUrl(context);
        private string? _clientId;

        public string PublicBaseUrl { get; } = OAuthEndpoints.Issuer(context);

        public string ClientId => _clientId ??= ReadClientId();

        public Task<ApiReply> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null);

        public Task<ApiReply> PostAsync(string path, JsonObject body) => SendAsync(HttpMethod.Post, path, body);

        private string ReadClientId()
        {
            var id = context.Items["mcp-user-id"] as Guid?;
            return id is null
                ? throw new InvalidOperationException("Account not found.")
                : $"user-{id.Value:N}";
        }

        private async Task<ApiReply> SendAsync(HttpMethod method, string path, JsonObject? body)
        {
            using var request = new HttpRequestMessage(method, _baseUrl + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential());
            if (body is not null)
            {
                request.Content = new StringContent(body.ToJsonString(Json), Encoding.UTF8, "application/json");
            }

            using var client = _clients.CreateClient();
            using var response = await client.SendAsync(request, context.RequestAborted);
            var text = await response.Content.ReadAsStringAsync(context.RequestAborted);
            JsonNode? node = null;
            try
            {
                node = string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
            }
            catch (JsonException)
            {
            }

            if (response.IsSuccessStatusCode)
            {
                return new ApiReply(true, node, node?.ToJsonString(Json) ?? "{\"ok\":true}");
            }

            // Problem details carry the readable reason in "detail" (or per-field "errors").
            var reason = node?["detail"]?.GetValue<string>()
                ?? node?["errors"]?.ToJsonString(Json)
                ?? node?["title"]?.GetValue<string>()
                ?? text;
            return new ApiReply(false, node, $"Error {(int)response.StatusCode}: {reason}".Trim());
        }

        private static string LoopbackUrl(HttpContext context)
        {
            var configured = context.RequestServices.GetRequiredService<IConfiguration>()["Mcp:LoopbackUrl"];
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured.TrimEnd('/');
            }

            var addresses = context.RequestServices.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
            var address = addresses.FirstOrDefault(item => item.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                ?? addresses.FirstOrDefault();
            if (address is null)
            {
                return $"{context.Request.Scheme}://{context.Request.Host}";
            }

            return address
                .Replace("://+", "://127.0.0.1", StringComparison.Ordinal)
                .Replace("://*", "://127.0.0.1", StringComparison.Ordinal)
                .Replace("://[::]", "://127.0.0.1", StringComparison.Ordinal)
                .Replace("://0.0.0.0", "://127.0.0.1", StringComparison.Ordinal)
                .TrimEnd('/');
        }
    }
}
