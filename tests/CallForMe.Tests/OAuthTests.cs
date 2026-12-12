using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CallForMe.Api.Endpoints;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CallForMe.Tests;

/// <summary>
/// OAuth on /mcp end to end, against a small real server (Kestrel on a free port) with the same endpoints
/// and a throwaway database: metadata, registration, the code + PKCE flow, refresh rotation and revocation.
/// </summary>
public sealed class OAuthTests : IAsyncLifetime
{
    private const string Redirect = "https://claude.ai/api/mcp/auth_callback";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cfm-oauth-" + Guid.NewGuid().ToString("N"));
    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private string _base = "";
    private Guid _userId;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _directory, EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.Configure<StorageOptions>(options => options.DatabasePath = Path.Combine(_directory, "test.db"));
        builder.Services.Configure<AdminOptions>(_ => { });
        builder.Services.AddSingleton<SqliteDatabase>();
        builder.Services.AddSingleton<IUserRepository, SqliteUserRepository>();
        builder.Services.AddHttpClient();
        builder.Services.AddOAuthServer();
        builder.Services.AddAuthentication(EndpointHelpers.UserCookieScheme).AddCookie(EndpointHelpers.UserCookieScheme);
        _app = builder.Build();
        _app.UseAuthentication();
        _app.MapMcp();
        _app.MapOAuthEndpoints();
        // Stands in for the site's sign-in: opens the same browser session cookie.
        _app.MapPost("/test/sign-in/{id:guid}", async (Guid id, HttpContext context) =>
        {
            await context.SignInAsync(EndpointHelpers.UserCookieScheme, new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Name, "tester")],
                EndpointHelpers.UserCookieScheme)));
            return Results.Ok();
        });
        await _app.StartAsync();
        _base = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true, CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(_base)
        };

        var (user, error) = await _app.Services.GetRequiredService<IUserRepository>().RegisterAsync("oauth_tester", "secret123", CancellationToken.None);
        Assert.Null(error);
        _userId = user!.Id;
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, true); } catch (IOException) { }
    }

    [Fact]
    public async Task Metadata_documents_point_to_the_site_as_authorization_server()
    {
        var resource = await _http.GetFromJsonAsync<JsonObject>("/.well-known/oauth-protected-resource");
        Assert.Equal($"{_base}/mcp", resource!["resource"]!.GetValue<string>());
        Assert.Equal(_base, resource["authorization_servers"]![0]!.GetValue<string>());
        var withPath = await _http.GetFromJsonAsync<JsonObject>("/.well-known/oauth-protected-resource/mcp");
        Assert.Equal(resource.ToJsonString(), withPath!.ToJsonString());

        var server = await _http.GetFromJsonAsync<JsonObject>("/.well-known/oauth-authorization-server");
        Assert.Equal(_base, server!["issuer"]!.GetValue<string>());
        Assert.Equal($"{_base}/oauth/authorize", server["authorization_endpoint"]!.GetValue<string>());
        Assert.Equal($"{_base}/oauth/token", server["token_endpoint"]!.GetValue<string>());
        Assert.Equal($"{_base}/oauth/register", server["registration_endpoint"]!.GetValue<string>());
        Assert.Equal(["S256"], Strings(server["code_challenge_methods_supported"]));
        Assert.Equal(["authorization_code", "refresh_token"], Strings(server["grant_types_supported"]));
        Assert.Contains("none", Strings(server["token_endpoint_auth_methods_supported"]));
        Assert.True(server["client_id_metadata_document_supported"]!.GetValue<bool>());
        Assert.True(server["authorization_response_iss_parameter_supported"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Mcp_without_a_token_answers_401_with_the_resource_metadata()
    {
        var response = await _http.PostAsync("/mcp", Json("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}"""));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var header = response.Headers.WwwAuthenticate.ToString();
        Assert.StartsWith("Bearer ", header);
        Assert.Contains($"resource_metadata=\"{_base}/.well-known/oauth-protected-resource\"", header);

        var probe = await _http.GetAsync("/mcp");
        Assert.Equal(HttpStatusCode.Unauthorized, probe.StatusCode);

        using var bad = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = Json("""{"jsonrpc":"2.0","id":1,"method":"ping"}""") };
        bad.Headers.Authorization = new("Bearer", "cfmat_not-a-real-token");
        var rejected = await _http.SendAsync(bad);
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.Contains("error=\"invalid_token\"", rejected.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Registration_accepts_https_and_localhost_and_refuses_the_rest()
    {
        var client = await RegisterAsync();
        Assert.StartsWith("cfmc_", client);

        var local = await _http.PostAsync("/oauth/register", Json("""{"client_name":"Inspector","redirect_uris":["http://localhost:6274/oauth/callback"]}"""));
        Assert.Equal(HttpStatusCode.Created, local.StatusCode);
        var body = await local.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("none", body!["token_endpoint_auth_method"]!.GetValue<string>());

        var plainHttp = await _http.PostAsync("/oauth/register", Json("""{"redirect_uris":["http://evil.example/cb"]}"""));
        Assert.Equal(HttpStatusCode.BadRequest, plainHttp.StatusCode);
        Assert.Equal("invalid_redirect_uri", (await plainHttp.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>());

        var machine = await _http.PostAsync("/oauth/register", Json("""{"redirect_uris":["https://x.example/cb"],"grant_types":["client_credentials"]}"""));
        Assert.Equal(HttpStatusCode.BadRequest, machine.StatusCode);
    }

    [Fact]
    public async Task Full_flow_gives_a_token_that_opens_mcp()
    {
        var client = await RegisterAsync();
        var (verifier, challenge) = Pkce();
        var code = await AuthorizeAndAllowAsync(client, challenge, "xyz");

        var tokens = await TokenAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Redirect,
            ["client_id"] = client, ["code_verifier"] = verifier, ["resource"] = $"{_base}/mcp"
        });
        Assert.Equal(HttpStatusCode.OK, tokens.Status);
        Assert.Equal("Bearer", tokens.Body["token_type"]!.GetValue<string>());
        Assert.Equal(3600, tokens.Body["expires_in"]!.GetValue<int>());
        var access = tokens.Body["access_token"]!.GetValue<string>();

        var list = await McpAsync(access, """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var listed = await list.Content.ReadAsStringAsync();
        Assert.Contains("create_call", listed);
        // Directory listings require a title and read-only/destructive hints on every tool.
        Assert.Contains("\"destructiveHint\":true", listed);
        Assert.Contains("wait_for_call", listed);
        Assert.Contains("preview_call", listed);
        Assert.Contains("\"additionalProperties\":false", listed);

        // Bad arguments come back as a tool result with isError, not as a protocol error.
        var missing = JsonNode.Parse(await (await McpAsync(access,
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_call","arguments":{}}}""")).Content.ReadAsStringAsync())!;
        Assert.True(missing["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("'id'", missing["result"]!["content"]![0]!["text"]!.GetValue<string>());

        var local = JsonNode.Parse(await (await McpAsync(access,
            """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"create_call","arguments":{"phoneNumber":"123 45 67","prompt":"Hi"}}}""")).Content.ReadAsStringAsync())!;
        Assert.True(local["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("country code", local["result"]!["content"]![0]!["text"]!.GetValue<string>());

        // A preview refuses the same numbers a call would.
        var preview = JsonNode.Parse(await (await McpAsync(access,
            """{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"preview_call","arguments":{"phoneNumber":"123 45 67"}}}""")).Content.ReadAsStringAsync())!;
        Assert.True(preview["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("country code", preview["result"]!["content"]![0]!["text"]!.GetValue<string>());

        // A method that is not a string is an invalid request, not a server error.
        var odd = await McpAsync(access, """{"jsonrpc":"2.0","id":5,"method":42}""");
        Assert.Equal(HttpStatusCode.OK, odd.StatusCode);
        Assert.Equal(-32600, JsonNode.Parse(await odd.Content.ReadAsStringAsync())!["error"]!["code"]!.GetValue<int>());

        // The code works once.
        var again = await TokenAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Redirect,
            ["client_id"] = client, ["code_verifier"] = verifier
        });
        Assert.Equal("invalid_grant", again.Body["error"]!.GetValue<string>());

        // The account page lists the connection.
        var apps = await _http.GetFromJsonAsync<JsonArray>("/api/account/oauth-apps");
        Assert.Single(apps!);
        Assert.Equal("Claude", apps![0]!["clientName"]!.GetValue<string>());
    }

    [Fact]
    public async Task Wrong_verifier_redirect_or_client_is_rejected()
    {
        var client = await RegisterAsync();
        var (_, challenge) = Pkce();
        var (otherVerifier, _) = Pkce();

        var code = await AuthorizeAndAllowAsync(client, challenge, null);
        var wrongVerifier = await TokenAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Redirect,
            ["client_id"] = client, ["code_verifier"] = otherVerifier
        });
        Assert.Equal(HttpStatusCode.BadRequest, wrongVerifier.Status);
        Assert.Equal("invalid_grant", wrongVerifier.Body["error"]!.GetValue<string>());

        var (verifier, challenge2) = Pkce();
        var code2 = await AuthorizeAndAllowAsync(client, challenge2, null);
        var wrongRedirect = await TokenAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code2, ["redirect_uri"] = "https://claude.ai/other",
            ["client_id"] = client, ["code_verifier"] = verifier
        });
        Assert.Equal("invalid_grant", wrongRedirect.Body["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Authorize_requires_pkce_and_a_registered_redirect()
    {
        var client = await RegisterAsync();
        var noPkce = await _http.GetAsync($"/oauth/authorize?response_type=code&client_id={client}&redirect_uri={Uri.EscapeDataString(Redirect)}&state=s1");
        Assert.Equal(HttpStatusCode.Redirect, noPkce.StatusCode);
        var location = noPkce.Headers.Location!.ToString();
        Assert.StartsWith(Redirect + "?error=invalid_request", location);
        Assert.Contains("state=s1", location);
        Assert.Contains("iss=" + Uri.EscapeDataString(_base), location);

        var (_, challenge) = Pkce();
        var foreign = await _http.GetAsync($"/oauth/authorize?response_type=code&client_id={client}&redirect_uri={Uri.EscapeDataString("https://evil.example/cb")}&code_challenge={challenge}&code_challenge_method=S256");
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);

        var otherResource = await _http.GetAsync($"/oauth/authorize?response_type=code&client_id={client}&redirect_uri={Uri.EscapeDataString(Redirect)}&code_challenge={challenge}&code_challenge_method=S256&resource={Uri.EscapeDataString("https://other.example/mcp")}");
        Assert.Contains("error=invalid_target", otherResource.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Deny_sends_access_denied_back()
    {
        var client = await RegisterAsync();
        var (_, challenge) = Pkce();
        var requestId = await StartAsync(client, challenge, "st");
        await _http.PostAsync($"/test/sign-in/{_userId}", null);
        var decision = await _http.PostAsJsonAsync($"/api/oauth/requests/{requestId}/decision", new { allow = false });
        var url = (await decision.Content.ReadFromJsonAsync<JsonObject>())!["redirectUrl"]!.GetValue<string>();
        Assert.StartsWith(Redirect + "?error=access_denied", url);
        Assert.Contains("state=st", url);
    }

    [Fact]
    public async Task Refresh_rotates_and_a_reused_refresh_token_ends_the_connection()
    {
        var client = await RegisterAsync();
        var (verifier, challenge) = Pkce();
        var code = await AuthorizeAndAllowAsync(client, challenge, null);
        var first = await TokenAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Redirect,
            ["client_id"] = client, ["code_verifier"] = verifier
        });
        var refresh1 = first.Body["refresh_token"]!.GetValue<string>();
        var access1 = first.Body["access_token"]!.GetValue<string>();

        var second = await TokenAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh1, ["client_id"] = client });
        Assert.Equal(HttpStatusCode.OK, second.Status);
        var refresh2 = second.Body["refresh_token"]!.GetValue<string>();
        var access2 = second.Body["access_token"]!.GetValue<string>();
        Assert.NotEqual(refresh1, refresh2);
        Assert.Equal(HttpStatusCode.Unauthorized, (await McpAsync(access1, Ping)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await McpAsync(access2, Ping)).StatusCode);

        // Another client cannot use it.
        var stranger = await TokenAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh2, ["client_id"] = "cfmc_other" });
        Assert.Equal("invalid_grant", stranger.Body["error"]!.GetValue<string>());

        // The old one coming back means a leak: everything of this connection stops working.
        var reused = await TokenAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh1, ["client_id"] = client });
        Assert.Equal("invalid_grant", reused.Body["error"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await McpAsync(access2, Ping)).StatusCode);
        var afterTheft = await TokenAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh2, ["client_id"] = client });
        Assert.Equal("invalid_grant", afterTheft.Body["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Revoked_connection_is_rejected()
    {
        var client = await RegisterAsync();
        var (verifier, challenge) = Pkce();
        var code = await AuthorizeAndAllowAsync(client, challenge, null);
        var tokens = await TokenAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Redirect,
            ["client_id"] = client, ["code_verifier"] = verifier
        });
        var access = tokens.Body["access_token"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.OK, (await McpAsync(access, Ping)).StatusCode);

        var apps = await _http.GetFromJsonAsync<JsonArray>("/api/account/oauth-apps");
        var id = apps![0]!["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync($"/api/account/oauth-apps/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await McpAsync(access, Ping)).StatusCode);
        var refresh = await TokenAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = tokens.Body["refresh_token"]!.GetValue<string>(), ["client_id"] = client });
        Assert.Equal("invalid_grant", refresh.Body["error"]!.GetValue<string>());
    }

    [Fact]
    public void Redirects_and_metadata_urls_are_checked()
    {
        Assert.True(OAuthRedirects.Matches("http://localhost/callback", "http://localhost:3118/callback"));
        Assert.True(OAuthRedirects.Matches("http://127.0.0.1/callback", "http://127.0.0.1:50000/callback"));
        Assert.False(OAuthRedirects.Matches("http://localhost/callback", "http://localhost:3118/other"));
        Assert.False(OAuthRedirects.Matches("https://claude.ai/api/mcp/auth_callback", "https://claude.ai:8443/api/mcp/auth_callback"));

        Assert.True(OAuthClientMetadata.IsUsableClientIdUrl("https://claude.ai/oauth/claude-code-client-metadata"));
        Assert.False(OAuthClientMetadata.IsUsableClientIdUrl("https://127.0.0.1/client.json"));
        Assert.False(OAuthClientMetadata.IsUsableClientIdUrl("https://example.com/"));
        Assert.False(OAuthClientMetadata.IsUsableClientIdUrl("http://example.com/client.json"));
        Assert.False(OAuthClientMetadata.IsPublicAddress(IPAddress.Parse("10.1.2.3")));
        Assert.False(OAuthClientMetadata.IsPublicAddress(IPAddress.Parse("169.254.169.254")));
        Assert.False(OAuthClientMetadata.IsPublicAddress(IPAddress.Parse("::ffff:192.168.1.1")));
        Assert.False(OAuthClientMetadata.IsPublicAddress(IPAddress.Parse("fd00::1")));
        Assert.True(OAuthClientMetadata.IsPublicAddress(IPAddress.Parse("160.79.104.10")));

        var parsed = OAuthClientMetadata.Parse("https://chatgpt.com/oauth/client.json", JsonNode.Parse("""
            {"client_id":"https://chatgpt.com/oauth/client.json","client_name":"ChatGPT",
             "redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect"],"token_endpoint_auth_method":"none"}
            """) as JsonObject);
        Assert.Equal("ChatGPT", parsed!.ClientName);
        Assert.Null(OAuthClientMetadata.Parse("https://chatgpt.com/oauth/client.json", JsonNode.Parse("""
            {"client_id":"https://evil.example/client.json","redirect_uris":["https://evil.example/cb"]}
            """) as JsonObject));
    }

    private const string Ping = """{"jsonrpc":"2.0","id":9,"method":"ping"}""";

    private async Task<string> RegisterAsync()
    {
        var response = await _http.PostAsync("/oauth/register", Json($$"""{"client_name":"Claude","redirect_uris":["{{Redirect}}"],"grant_types":["authorization_code","refresh_token"],"response_types":["code"],"token_endpoint_auth_method":"none"}"""));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!["client_id"]!.GetValue<string>();
    }

    private async Task<string> StartAsync(string client, string challenge, string? state)
    {
        var url = $"/oauth/authorize?response_type=code&client_id={client}&redirect_uri={Uri.EscapeDataString(Redirect)}" +
                  $"&code_challenge={challenge}&code_challenge_method=S256&scope=calls&resource={Uri.EscapeDataString(_base + "/mcp")}" +
                  (state is null ? "" : $"&state={state}");
        var response = await _http.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.ToString();
        Assert.StartsWith("/oauth/consent?request=", location);
        return location["/oauth/consent?request=".Length..];
    }

    private async Task<string> AuthorizeAndAllowAsync(string client, string challenge, string? state)
    {
        var requestId = await StartAsync(client, challenge, state);
        var info = await _http.GetFromJsonAsync<JsonObject>($"/api/oauth/requests/{requestId}");
        Assert.Equal("claude.ai", info!["redirectHost"]!.GetValue<string>());

        // Without a site session the answer is refused.
        using (var anonymous = new HttpClient { BaseAddress = new Uri(_base) })
        {
            var refused = await anonymous.PostAsJsonAsync($"/api/oauth/requests/{requestId}/decision", new { allow = true });
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        await _http.PostAsync($"/test/sign-in/{_userId}", null);
        var decision = await _http.PostAsJsonAsync($"/api/oauth/requests/{requestId}/decision", new { allow = true });
        Assert.Equal(HttpStatusCode.OK, decision.StatusCode);
        var redirect = new Uri((await decision.Content.ReadFromJsonAsync<JsonObject>())!["redirectUrl"]!.GetValue<string>());
        Assert.StartsWith(Redirect, redirect.GetLeftPart(UriPartial.Path));
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(redirect.Query);
        Assert.Equal(_base, query["iss"].ToString());
        if (state is not null)
        {
            Assert.Equal(state, query["state"].ToString());
        }

        return query["code"].ToString();
    }

    private async Task<(HttpStatusCode Status, JsonObject Body)> TokenAsync(Dictionary<string, string> form)
    {
        var response = await _http.PostAsync("/oauth/token", new FormUrlEncodedContent(form));
        return (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonObject>())!);
    }

    private async Task<HttpResponseMessage> McpAsync(string token, string body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = Json(body) };
        request.Headers.Authorization = new("Bearer", token);
        return await _http.SendAsync(request);
    }

    private static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (verifier, challenge);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static string[] Strings(JsonNode? node) => node!.AsArray().Select(item => item!.GetValue<string>()).ToArray();
}
