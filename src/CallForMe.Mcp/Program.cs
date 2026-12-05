using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var baseUrl = Environment.GetEnvironmentVariable("CALLFORME_API_URL")?.TrimEnd('/') ?? "http://localhost:5226";
// The API needs a signed-in account. CALLFORME_USERNAME / CALLFORME_PASSWORD name it;
// with only an admin password set, the server signs in as the admin account.
var adminPassword = Environment.GetEnvironmentVariable("CALLFORME_ADMIN_PASSWORD") ??
    Environment.GetEnvironmentVariable("ADMIN_PASSWORD");
var username = Environment.GetEnvironmentVariable("CALLFORME_USERNAME");
var password = Environment.GetEnvironmentVariable("CALLFORME_PASSWORD");
if (string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(adminPassword))
{
    username = "admin";
    password = adminPassword;
}

// Simplest setup: CALLFORME_API_KEY, the connection key from the site (Account → Connect an AI assistant).
var apiKey = Environment.GetEnvironmentVariable("CALLFORME_API_KEY");

var signedIn = false;
string? balanceClientId = null;
var cookies = new CookieContainer();
using var http = new HttpClient(new HttpClientHandler { CookieContainer = cookies })
{
    BaseAddress = new Uri(baseUrl)
};

if (!string.IsNullOrWhiteSpace(apiKey))
{
    http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey.Trim());
}

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    WriteIndented = false
};

while (await Console.In.ReadLineAsync() is { } line)
{
    if (string.IsNullOrWhiteSpace(line))
    {
        continue;
    }

    JsonNode? request;
    try
    {
        request = JsonNode.Parse(line);
    }
    catch
    {
        continue;
    }

    var id = request?["id"]?.DeepClone();
    var method = request?["method"]?.GetValue<string>();
    if (id is null)
    {
        continue;
    }

    try
    {
        var result = method switch
        {
            "initialize" => InitializeResult(),
            "tools/list" => ToolsListResult(),
            "tools/call" => await CallToolAsync(request?["params"] as JsonObject),
            _ => throw new InvalidOperationException($"Unknown method: {method}")
        };
        await WriteResponseAsync(id, result);
    }
    catch (Exception exception)
    {
        await WriteErrorAsync(id, exception);
    }
}

JsonObject InitializeResult() => new()
{
    ["protocolVersion"] = "2024-11-05",
    ["serverInfo"] = new JsonObject
    {
        ["name"] = "call-for-me",
        ["version"] = "0.2.0"
    },
    ["capabilities"] = new JsonObject
    {
        ["tools"] = new JsonObject()
    }
};

JsonObject ToolsListResult() => new()
{
    ["tools"] = new JsonArray
    {
        Tool("list_calls", "List recent calls.", new JsonObject()),
        Tool("get_call", "Get one call by id.", Schema(("id", "string", "Call id"))),
        Tool("create_call", "Start a new outbound call.", Schema(
            ("phoneNumber", "string", "E.164 phone number"),
            ("prompt", "string", "Call goal"),
            ("displayName", "string", "Optional display name"),
            ("userLanguage", "string", "User language, default ru-RU"),
            ("language", "string", "Language of the call, e.g. pl-PL; default auto (chosen from the phone number)"),
            ("recordingConsentConfirmed", "boolean", "Optional: the user confirmed the call may be transcribed"),
            ("autoPilot", "boolean", "Whether AI may answer automatically"))),
        Tool("send_call_message", "Send an operator message into a live call.", Schema(
            ("id", "string", "Call id"),
            ("text", "string", "Message in user's language"),
            ("spokenText", "string", "Optional message already translated to call language"))),
        Tool("end_call", "End a live call.", Schema(("id", "string", "Call id"))),
        Tool("set_autopilot", "Turn the AI autopilot of a live call on or off.", Schema(
            ("id", "string", "Call id"),
            ("enabled", "boolean", "true = the AI answers by itself"))),
        Tool("get_balance", "Get the credit balance of the signed-in account.", Schema(
            ("clientId", "string", "Optional client id; defaults to the signed-in account"))),
        Tool("redeem_promo_code", "Redeem a promo code for the signed-in account.", Schema(
            ("clientId", "string", "Optional client id; defaults to the signed-in account"),
            ("code", "string", "Promo code"))),
        Tool("list_promo_codes", "Admin: list promo codes.", new JsonObject()),
        Tool("create_promo_code", "Admin: create or update a promo code.", Schema(
            ("code", "string", "Promo code"),
            ("amount", "number", "Balance amount to add"),
            ("maxRedemptions", "number", "Optional activation limit")))
    }
};

async Task<JsonObject> CallToolAsync(JsonObject? parameters)
{
    var name = parameters?["name"]?.GetValue<string>() ?? throw new InvalidOperationException("Tool name is required.");
    var arguments = parameters?["arguments"] as JsonObject ?? new JsonObject();
    var result = name switch
    {
        "list_calls" => await GetJsonAsync("/api/calls"),
        "get_call" => await GetJsonAsync($"/api/calls/{Required(arguments, "id")}"),
        "create_call" => await PostJsonAsync("/api/calls", new
        {
            phoneNumber = Required(arguments, "phoneNumber"),
            prompt = Required(arguments, "prompt"),
            displayName = Optional(arguments, "displayName"),
            userLanguage = Optional(arguments, "userLanguage") ?? "ru-RU",
            language = Optional(arguments, "language") ?? "auto",
            autoPilot = OptionalBool(arguments, "autoPilot") ?? true,
            recordingConsentConfirmed = OptionalBool(arguments, "recordingConsentConfirmed") ?? false
        }),
        "send_call_message" => await PostJsonAsync($"/api/calls/{Required(arguments, "id")}/messages", new
        {
            text = Required(arguments, "text"),
            spokenText = Optional(arguments, "spokenText")
        }),
        "end_call" => await PostJsonAsync($"/api/calls/{Required(arguments, "id")}/end", new { }),
        "set_autopilot" => await PostJsonAsync($"/api/calls/{Required(arguments, "id")}/autopilot", new
        {
            enabled = OptionalBool(arguments, "enabled") ?? throw new InvalidOperationException("Argument 'enabled' is required.")
        }),
        "get_balance" => await GetJsonAsync($"/api/balance/{await ClientIdAsync(arguments)}"),
        "redeem_promo_code" => await PostJsonAsync("/api/promocodes/redeem", new
        {
            clientId = await ClientIdAsync(arguments),
            code = Required(arguments, "code")
        }),
        "list_promo_codes" => await AdminGetJsonAsync("/api/admin/promocodes"),
        "create_promo_code" => await AdminPostJsonAsync("/api/admin/promocodes", new
        {
            code = Required(arguments, "code"),
            amount = RequiredDecimal(arguments, "amount"),
            maxRedemptions = OptionalInt(arguments, "maxRedemptions")
        }),
        _ => throw new InvalidOperationException($"Unknown tool: {name}")
    };

    return ToolTextResult(result.ToJsonString(jsonOptions));
}

async Task<JsonNode> GetJsonAsync(string path) =>
    await SendAsync(() => http.GetAsync(path));

async Task<JsonNode> PostJsonAsync(string path, object body) =>
    await SendAsync(() => http.PostAsJsonAsync(path, body, jsonOptions));

// Signs in on first use, and once more if the session cookie expired in the meantime.
async Task<JsonNode> SendAsync(Func<Task<HttpResponseMessage>> send)
{
    await EnsureSignedInAsync();
    var response = await send();
    if (response.StatusCode == HttpStatusCode.Unauthorized)
    {
        response.Dispose();
        signedIn = false;
        await EnsureSignedInAsync();
        response = await send();
    }

    using (response)
    {
        return await ReadJsonResponseAsync(response);
    }
}

async Task<JsonNode> AdminGetJsonAsync(string path)
{
    EnsureAdminAccount();
    return await GetJsonAsync(path);
}

async Task<JsonNode> AdminPostJsonAsync(string path, object body)
{
    EnsureAdminAccount();
    return await PostJsonAsync(path, body);
}

void EnsureAdminAccount()
{
    if (!string.Equals(username, "admin", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "Admin tools need the admin account: set CALLFORME_USERNAME=admin with its password, or only CALLFORME_ADMIN_PASSWORD.");
    }
}

async Task EnsureSignedInAsync()
{
    if (signedIn)
    {
        return;
    }

    if (!string.IsNullOrWhiteSpace(apiKey))
    {
        using var me = await http.GetAsync("/api/auth/me");
        var account = JsonNode.Parse(await me.Content.ReadAsStringAsync());
        if (account?["authenticated"]?.GetValue<bool>() != true)
        {
            throw new InvalidOperationException("CALLFORME_API_KEY is not valid. Create a new connection key on the site.");
        }

        balanceClientId = account["balanceClientId"]?.GetValue<string>();
        signedIn = true;
        return;
    }

    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
    {
        throw new InvalidOperationException(
            "Set CALLFORME_API_KEY (connection key from the site), or CALLFORME_USERNAME and CALLFORME_PASSWORD, for the MCP server.");
    }

    using var response = await http.PostAsJsonAsync("/api/auth/login", new { username, password }, jsonOptions);
    var text = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
    {
        throw new InvalidOperationException($"Sign-in as '{username}' failed (HTTP {(int)response.StatusCode}). Check CALLFORME_USERNAME / CALLFORME_PASSWORD.");
    }

    balanceClientId = JsonNode.Parse(text)?["balanceClientId"]?.GetValue<string>();
    signedIn = true;
}

async Task<string> ClientIdAsync(JsonObject arguments)
{
    if (Optional(arguments, "clientId") is { Length: > 0 } explicitId)
    {
        return explicitId;
    }

    await EnsureSignedInAsync();
    return balanceClientId ?? throw new InvalidOperationException("The signed-in account has no balance id.");
}

async Task<JsonNode> ReadJsonResponseAsync(HttpResponseMessage response)
{
    var text = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
    {
        throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {text}");
    }

    if (string.IsNullOrWhiteSpace(text))
    {
        return new JsonObject();
    }

    return JsonNode.Parse(text) ?? new JsonObject();
}

JsonObject Tool(string name, string description, JsonObject schema) => new()
{
    ["name"] = name,
    ["description"] = description,
    ["inputSchema"] = schema
};

JsonObject Schema(params (string Name, string Type, string Description)[] properties)
{
    var required = new JsonArray();
    var props = new JsonObject();
    foreach (var property in properties)
    {
        props[property.Name] = new JsonObject
        {
            ["type"] = property.Type,
            ["description"] = property.Description
        };
        if (!property.Description.StartsWith("Optional", StringComparison.OrdinalIgnoreCase) &&
            !property.Name.StartsWith("display", StringComparison.OrdinalIgnoreCase) &&
            property.Name is not "spokenText" and not "maxRedemptions" and not "language" and not "userLanguage" and not "autoPilot")
        {
            required.Add(property.Name);
        }
    }

    return new JsonObject
    {
        ["type"] = "object",
        ["properties"] = props,
        ["required"] = required
    };
}

JsonObject ToolTextResult(string text) => new()
{
    ["content"] = new JsonArray
    {
        new JsonObject
        {
            ["type"] = "text",
            ["text"] = text
        }
    }
};

string Required(JsonObject arguments, string name) =>
    Optional(arguments, name) ?? throw new InvalidOperationException($"Argument '{name}' is required.");

string? Optional(JsonObject arguments, string name) =>
    arguments.TryGetPropertyValue(name, out var value) ? value?.GetValue<string>() : null;

bool? OptionalBool(JsonObject arguments, string name) =>
    arguments.TryGetPropertyValue(name, out var value) && value is not null ? value.GetValue<bool>() : null;

int? OptionalInt(JsonObject arguments, string name) =>
    arguments.TryGetPropertyValue(name, out var value) && value is not null ? value.GetValue<int>() : null;

decimal RequiredDecimal(JsonObject arguments, string name)
{
    if (!arguments.TryGetPropertyValue(name, out var value) || value is null)
    {
        throw new InvalidOperationException($"Argument '{name}' is required.");
    }

    return value.GetValue<decimal>();
}

async Task WriteResponseAsync(JsonNode id, JsonObject result) =>
    await WriteJsonLineAsync(new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["result"] = result
    });

async Task WriteErrorAsync(JsonNode id, Exception exception) =>
    await WriteJsonLineAsync(new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject
        {
            ["code"] = -32000,
            ["message"] = exception.Message
        }
    });

async Task WriteJsonLineAsync(JsonObject payload)
{
    var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString(jsonOptions) + Environment.NewLine);
    await Console.OpenStandardOutput().WriteAsync(bytes);
    await Console.OpenStandardOutput().FlushAsync();
}
