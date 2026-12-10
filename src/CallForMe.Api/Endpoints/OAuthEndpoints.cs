using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CallForMe.Api.Services;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

/// <summary>
/// OAuth 2.1 for the MCP server, so Claude and ChatGPT connect with "Sign in" instead of a pasted key
/// (MCP authorization spec: RFC 9728 resource metadata, RFC 8414 server metadata, PKCE S256, RFC 8707
/// resource binding, RFC 9207 iss, Client ID Metadata Documents and RFC 7591 registration). The site is its
/// own authorization server: the user signs in on the site as usual and allows the app on a consent page.
/// Tokens work only on /mcp; the connection keys keep working as before.
/// </summary>
public static partial class OAuthEndpoints
{
    public const string Scope = "calls";

    public static IServiceCollection AddOAuthServer(this IServiceCollection services)
    {
        services.AddSingleton<OAuthStore>(provider => new OAuthStore(provider.GetRequiredService<SqliteDatabase>()));
        services.AddHttpClient(OAuthClientMetadata.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(OAuthClientMetadata.CreateHandler);
        services.AddSingleton<OAuthClientMetadata>();
        return services;
    }

    /// <summary>
    /// The site's public address, which is also the issuer. The app runs behind a proxy that talks plain http
    /// to it, so any host other than this computer is taken as https. Mcp:PublicUrl overrides it.
    /// </summary>
    public static string Issuer(HttpContext context)
    {
        var configured = context.RequestServices.GetService<IConfiguration>()?["Mcp:PublicUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim().TrimEnd('/');
        }

        var host = context.Request.Host;
        var local = host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.Host is "127.0.0.1" or "[::1]" or "::1";
        return $"{(local ? context.Request.Scheme : "https")}://{host.Value?.ToLowerInvariant()}";
    }

    /// <summary>The MCP server's canonical address, the audience every token is bound to.</summary>
    public static string ResourceUrl(HttpContext context) => Issuer(context) + "/mcp";

    public static string ResourceMetadataUrl(HttpContext context) => Issuer(context) + "/.well-known/oauth-protected-resource";

    public static void MapOAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/.well-known/oauth-protected-resource", ProtectedResource);
        // Clients that build the address from the resource's path (RFC 9728 section 3.1) look here.
        app.MapGet("/.well-known/oauth-protected-resource/mcp", ProtectedResource);
        app.MapGet("/.well-known/oauth-authorization-server", (HttpContext context) =>
        {
            var issuer = Issuer(context);
            return Results.Json(new JsonObject
            {
                ["issuer"] = issuer,
                ["authorization_endpoint"] = issuer + "/oauth/authorize",
                ["token_endpoint"] = issuer + "/oauth/token",
                ["registration_endpoint"] = issuer + "/oauth/register",
                ["revocation_endpoint"] = issuer + "/oauth/revoke",
                ["response_types_supported"] = new JsonArray("code"),
                ["response_modes_supported"] = new JsonArray("query"),
                ["grant_types_supported"] = new JsonArray("authorization_code", "refresh_token"),
                ["code_challenge_methods_supported"] = new JsonArray("S256"),
                ["token_endpoint_auth_methods_supported"] = new JsonArray("none"),
                ["revocation_endpoint_auth_methods_supported"] = new JsonArray("none"),
                ["scopes_supported"] = new JsonArray(Scope),
                ["client_id_metadata_document_supported"] = true,
                ["authorization_response_iss_parameter_supported"] = true,
                ["service_documentation"] = issuer + "/"
            });
        });

        // Domain checks of the MCP catalogs: the official MCP Registry reads a public-key line, OpenAI's app review a
        // challenge token. Both are public values set in configuration (static files without an extension are not served).
        app.MapGet("/.well-known/mcp-registry-auth", (IConfiguration configuration) => PlainSetting(configuration["Mcp:RegistryAuth"]));
        app.MapGet("/.well-known/openai-apps-challenge", (IConfiguration configuration) => PlainSetting(configuration["Mcp:OpenAiAppsChallenge"]));

        app.MapPost("/oauth/register", RegisterAsync);
        app.MapGet("/oauth/authorize", AuthorizeAsync);
        app.MapPost("/oauth/token", TokenAsync);
        app.MapPost("/oauth/revoke", async (HttpContext context, OAuthStore store) =>
        {
            if (context.Request.HasFormContentType)
            {
                var form = await context.Request.ReadFormAsync(context.RequestAborted);
                if (form["token"].ToString() is { Length: > 0 and <= 128 } token)
                {
                    await store.RevokeTokenAsync(token, ClientIdOf(context, form), context.RequestAborted);
                }
            }

            // RFC 7009: unknown tokens are not an error.
            return Results.Ok();
        });

        // The consent page is the React app; it must never be framed, so nobody can trick a click on "Allow".
        var indexPath = Path.Combine(app.Environment.WebRootPath ?? "", "index.html");
        app.MapGet("/oauth/consent", (HttpContext context) =>
        {
            context.Response.Headers.XFrameOptions = "DENY";
            context.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'none'";
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            return File.Exists(indexPath) ? Results.File(indexPath, "text/html") : Results.NotFound();
        });

        app.MapGet("/api/oauth/requests/{id}", async (string id, HttpContext context, OAuthStore store) =>
        {
            var request = await store.GetPendingRequestAsync(id, context.RequestAborted);
            if (request is null)
            {
                return Results.Problem(title: "Expired", detail: "This sign-in request has expired. Start again from the app.", statusCode: StatusCodes.Status404NotFound);
            }

            var client = await store.GetClientAsync(request.ClientId, context.RequestAborted);
            var redirect = new Uri(request.RedirectUri);
            return Results.Ok(new
            {
                clientName = client?.ClientName ?? redirect.Host,
                redirectHost = redirect.Host,
                loopback = OAuthRedirects.IsLoopback(redirect),
                scope = request.Scope
            });
        });

        app.MapPost("/api/oauth/requests/{id}/decision", async (string id, OAuthDecision decision, HttpContext context, OAuthStore store) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            // Only the site's own page may answer (CORS here lets any origin call the API).
            var origin = context.Request.Headers.Origin.ToString();
            if (origin.Length > 0 && !string.Equals(origin, Issuer(context), StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(origin, $"{context.Request.Scheme}://{context.Request.Host}", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Problem(title: "Forbidden", statusCode: StatusCodes.Status403Forbidden);
            }

            var request = await store.GetPendingRequestAsync(id, context.RequestAborted);
            if (request is null)
            {
                return Results.Problem(title: "Expired", detail: "This sign-in request has expired. Start again from the app.", statusCode: StatusCodes.Status404NotFound);
            }

            if (!decision.Allow)
            {
                await store.DeleteRequestAsync(id, context.RequestAborted);
                return Results.Ok(new { redirectUrl = ErrorRedirect(context, request.RedirectUri, request.State, "access_denied", "The user declined.") });
            }

            var code = await store.ApproveAsync(id, userId, context.RequestAborted);
            return code is null
                ? Results.Problem(title: "Expired", detail: "This sign-in request has expired. Start again from the app.", statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(new { redirectUrl = WithQuery(request.RedirectUri, ("code", code), ("state", request.State), ("iss", Issuer(context))) });
        });

        // Connected apps, next to the connection key on the account page. Browser session only, like the key.
        app.MapGet("/api/account/oauth-apps", async (HttpContext context, OAuthStore store) =>
            SiteSessionUserId(context) is { } userId
                ? Results.Ok(await store.ListGrantsAsync(userId, context.RequestAborted))
                : UserRequired());

        app.MapDelete("/api/account/oauth-apps/{id:guid}", async (Guid id, HttpContext context, OAuthStore store) =>
        {
            if (SiteSessionUserId(context) is not { } userId)
            {
                return UserRequired();
            }

            return await store.RevokeGrantAsync(userId, id, context.RequestAborted) ? Results.NoContent() : Results.NotFound();
        });
    }

    private static IResult PlainSetting(string? value) =>
        string.IsNullOrWhiteSpace(value) ? Results.NotFound() : Results.Text(value.Trim(), "text/plain");

    private static IResult ProtectedResource(HttpContext context)
    {
        var issuer = Issuer(context);
        return Results.Json(new JsonObject
        {
            ["resource"] = ResourceUrl(context),
            ["authorization_servers"] = new JsonArray(issuer),
            ["scopes_supported"] = new JsonArray(Scope),
            ["bearer_methods_supported"] = new JsonArray("header"),
            ["resource_name"] = "CallForMe",
            ["resource_documentation"] = issuer + "/"
        });
    }

    private static async Task<IResult> RegisterAsync(HttpContext context, OAuthStore store)
    {
        JsonObject? body;
        try
        {
            body = await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            body = null;
        }

        if (body is null)
        {
            return RegistrationError("invalid_client_metadata", "The body must be a JSON object.");
        }

        if (body["redirect_uris"] is not JsonArray uris || uris.Count is 0 or > 10)
        {
            return RegistrationError("invalid_redirect_uri", "redirect_uris must list 1 to 10 addresses.");
        }

        var redirects = new List<string>();
        foreach (var item in uris)
        {
            if (item is not JsonValue value || !value.TryGetValue<string>(out var uri) || !OAuthRedirects.IsAllowed(uri))
            {
                return RegistrationError("invalid_redirect_uri", "Redirect addresses must be https, or http on localhost.");
            }

            redirects.Add(uri);
        }

        if (!OnlyAllowed(body["grant_types"], "authorization_code", "refresh_token") || !OnlyAllowed(body["response_types"], "code"))
        {
            return RegistrationError("invalid_client_metadata", "Only the authorization_code and refresh_token grants with response type code are supported.");
        }

        var name = Text(body, "client_name") is { Length: > 0 } given ? given[..Math.Min(given.Length, 100)] : new Uri(redirects[0]).Host;
        var clientId = "cfmc_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        await store.PurgeAsync(context.RequestAborted);
        await store.SaveClientAsync(new OAuthClient(clientId, name, redirects, "dcr", null), context.RequestAborted);

        // Every client is public: it proves itself with PKCE, so no secret is issued whatever was asked for.
        return Results.Json(new JsonObject
        {
            ["client_id"] = clientId,
            ["client_id_issued_at"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["client_name"] = name,
            ["redirect_uris"] = new JsonArray(redirects.Select(item => (JsonNode)item).ToArray()),
            ["grant_types"] = new JsonArray("authorization_code", "refresh_token"),
            ["response_types"] = new JsonArray("code"),
            ["token_endpoint_auth_method"] = "none",
            ["scope"] = Scope
        }, statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> AuthorizeAsync(HttpContext context, OAuthStore store, OAuthClientMetadata metadata)
    {
        var query = context.Request.Query;
        var clientId = query["client_id"].ToString();
        var redirectUri = query["redirect_uri"].ToString();
        var state = query["state"].ToString() is { Length: > 0 } given ? given : null;

        // Until the client and its redirect address check out, errors are shown here, never sent anywhere.
        var client = clientId.Length == 0 ? null
            : OAuthClientMetadata.IsMetadataClientId(clientId)
                ? await metadata.GetAsync(clientId, context.RequestAborted)
                : await store.GetClientAsync(clientId, context.RequestAborted);
        if (client is null)
        {
            return Results.Text("Unknown client: register it first (client_id).", statusCode: StatusCodes.Status400BadRequest);
        }

        if (redirectUri.Length == 0 && client.RedirectUris.Count == 1)
        {
            redirectUri = client.RedirectUris[0];
        }

        if (!client.RedirectUris.Any(registered => OAuthRedirects.Matches(registered, redirectUri)))
        {
            return Results.Text("This redirect_uri is not registered for the client.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (state is { Length: > 1024 })
        {
            return Results.Text("state is too long.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (query["response_type"].ToString() != "code")
        {
            return Results.Redirect(ErrorRedirect(context, redirectUri, state, "unsupported_response_type", "Only response_type=code is supported."));
        }

        var challenge = query["code_challenge"].ToString();
        if (query["code_challenge_method"].ToString() != "S256" || !PkceValue().IsMatch(challenge) || challenge.Length != 43)
        {
            return Results.Redirect(ErrorRedirect(context, redirectUri, state, "invalid_request", "PKCE with code_challenge_method=S256 is required."));
        }

        var resource = NormalizeResource(context, query["resource"].ToString());
        if (resource is null)
        {
            return Results.Redirect(ErrorRedirect(context, redirectUri, state, "invalid_target", $"The resource must be {ResourceUrl(context)}."));
        }

        var id = await store.CreateRequestAsync(client.ClientId, redirectUri, challenge, Scope, state, resource, context.RequestAborted);
        return Results.Redirect($"/oauth/consent?request={id}");
    }

    private static async Task<IResult> TokenAsync(HttpContext context, OAuthStore store)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
        if (!context.Request.HasFormContentType)
        {
            return TokenError("invalid_request", "Send the request as application/x-www-form-urlencoded.");
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var clientId = ClientIdOf(context, form);
        if (string.IsNullOrEmpty(clientId))
        {
            return TokenError("invalid_client", "client_id is required.", StatusCodes.Status401Unauthorized);
        }

        string? resource = null;
        if (form["resource"].ToString() is { Length: > 0 } requestedResource)
        {
            resource = NormalizeResource(context, requestedResource);
            if (resource is null)
            {
                return TokenError("invalid_target", $"The resource must be {ResourceUrl(context)}.");
            }
        }

        switch (form["grant_type"].ToString())
        {
            case "authorization_code":
            {
                var request = await store.TakeCodeAsync(form["code"].ToString(), context.RequestAborted);
                var verifier = form["code_verifier"].ToString();
                if (request is null ||
                    request.ClientId != clientId ||
                    request.RedirectUri != form["redirect_uri"].ToString() ||
                    (resource is not null && resource != request.Resource) ||
                    !VerifierMatches(verifier, request.CodeChallenge))
                {
                    return TokenError("invalid_grant", "The code is invalid, expired, used, or does not match the client, redirect_uri or code_verifier.");
                }

                var client = await store.GetClientAsync(clientId, context.RequestAborted)
                    ?? new OAuthClient(clientId, new Uri(request.RedirectUri).Host, [request.RedirectUri], "unknown", null);
                return TokenResult(await store.CreateGrantAsync(request, client, context.RequestAborted));
            }
            case "refresh_token":
            {
                var tokens = await store.RefreshAsync(form["refresh_token"].ToString(), clientId, resource, context.RequestAborted);
                return tokens is null
                    ? TokenError("invalid_grant", "The refresh token is invalid, expired or revoked.")
                    : TokenResult(tokens);
            }
            default:
                return TokenError("unsupported_grant_type", "Use authorization_code or refresh_token.");
        }
    }

    /// <summary>
    /// The resource a client asks for, as the canonical /mcp address. The site's root counts too, since it
    /// is the same server; no resource at all (older clients) means /mcp. Anything else is refused.
    /// </summary>
    public static string? NormalizeResource(HttpContext context, string? requested)
    {
        var canonical = ResourceUrl(context);
        if (string.IsNullOrWhiteSpace(requested))
        {
            return canonical;
        }

        if (!Uri.TryCreate(requested.Trim(), UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.Fragment) ||
            !Uri.TryCreate(Issuer(context), UriKind.Absolute, out var issuer))
        {
            return null;
        }

        var sameOrigin = string.Equals(uri.Scheme, issuer.Scheme, StringComparison.OrdinalIgnoreCase) &&
                         string.Equals(uri.Host, issuer.Host, StringComparison.OrdinalIgnoreCase) &&
                         uri.Port == issuer.Port;
        var path = uri.AbsolutePath.TrimEnd('/');
        return sameOrigin && string.IsNullOrEmpty(uri.Query) && (path.Length == 0 || path == "/mcp") ? canonical : null;
    }

    private static bool VerifierMatches(string verifier, string challenge)
    {
        if (verifier.Length is < 43 or > 128 || !PkceValue().IsMatch(verifier))
        {
            return false;
        }

        var computed = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    // Public clients send client_id in the form; some send it as the Basic user name with an empty secret.
    private static string? ClientIdOf(HttpContext context, IFormCollection form)
    {
        if (form["client_id"].ToString() is { Length: > 0 } fromForm)
        {
            return fromForm;
        }

        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..].Trim()));
            var name = decoded.Split(':', 2)[0];
            return name.Length > 0 ? Uri.UnescapeDataString(name) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static IResult TokenResult(OAuthTokens tokens) => Results.Json(new JsonObject
    {
        ["access_token"] = tokens.AccessToken,
        ["token_type"] = "Bearer",
        ["expires_in"] = tokens.ExpiresIn,
        ["refresh_token"] = tokens.RefreshToken,
        ["scope"] = tokens.Scope
    });

    private static IResult TokenError(string error, string description, int status = StatusCodes.Status400BadRequest) =>
        Results.Json(new JsonObject { ["error"] = error, ["error_description"] = description }, statusCode: status);

    private static IResult RegistrationError(string error, string description) =>
        Results.Json(new JsonObject { ["error"] = error, ["error_description"] = description }, statusCode: StatusCodes.Status400BadRequest);

    private static string ErrorRedirect(HttpContext context, string redirectUri, string? state, string error, string description) =>
        WithQuery(redirectUri, ("error", error), ("error_description", description), ("state", state), ("iss", Issuer(context)));

    private static string WithQuery(string uri, params (string Name, string? Value)[] parameters)
    {
        var builder = new StringBuilder(uri);
        var separator = uri.Contains('?') ? '&' : '?';
        foreach (var (name, value) in parameters)
        {
            if (value is null)
            {
                continue;
            }

            builder.Append(separator).Append(name).Append('=').Append(Uri.EscapeDataString(value));
            separator = '&';
        }

        return builder.ToString();
    }

    private static bool OnlyAllowed(JsonNode? node, params string[] allowed) =>
        node is null || (node is JsonArray array && array.All(item =>
            item is JsonValue value && value.TryGetValue<string>(out var text) && allowed.Contains(text)));

    private static string? Text(JsonObject body, string name) =>
        body[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : null;

    [GeneratedRegex("^[A-Za-z0-9._~-]+$")]
    private static partial Regex PkceValue();
}

public sealed record OAuthDecision(bool Allow);
