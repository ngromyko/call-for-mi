using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace CallForMe.Api.Services;

public sealed record OAuthClient(string ClientId, string ClientName, IReadOnlyList<string> RedirectUris, string Source, DateTimeOffset? FetchedAt);

public sealed record OAuthRequest(
    string Id,
    string ClientId,
    string RedirectUri,
    string CodeChallenge,
    string Scope,
    string? State,
    string Resource,
    Guid? UserId,
    DateTimeOffset ExpiresAt);

public sealed record OAuthTokens(string AccessToken, string RefreshToken, int ExpiresIn, string Scope);

/// <summary>A live access token: whose it is, for which resource, and the host the client was sent back to at sign-in.</summary>
public sealed record OAuthAccess(Guid GrantId, Guid UserId, string Resource, string RedirectHost = "");

public sealed record OAuthGrantView(Guid Id, string ClientName, string RedirectHost, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

/// <summary>
/// Clients, sign-ins in progress and connected apps for OAuth on /mcp. Codes and tokens are random strings
/// handed out once; only their SHA-256 hashes are kept, like the connection keys.
/// </summary>
public sealed class OAuthStore(SqliteDatabase database, TimeProvider? clock = null)
{
    public const string AccessTokenPrefix = "cfmat_";
    public const string RefreshTokenPrefix = "cfmrt_";
    private const string CodePrefix = "cfmac_";
    public static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(60);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    private DateTimeOffset Now => _clock.GetUtcNow();

    public static string NewSecret(string prefix) =>
        prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    public async Task<OAuthClient?> GetClientAsync(string clientId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT client_id, client_name, redirect_uris_json, source, fetched_at FROM oauth_clients WHERE client_id = $id";
        command.Parameters.AddWithValue("$id", clientId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new OAuthClient(
                reader.GetString(0),
                reader.GetString(1),
                JsonSerializer.Deserialize<string[]>(reader.GetString(2)) ?? [],
                reader.GetString(3),
                reader.IsDBNull(4) ? null : ParseTime(reader.GetString(4)))
            : null;
    }

    public async Task SaveClientAsync(OAuthClient client, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO oauth_clients (client_id, client_name, redirect_uris_json, source, created_at, fetched_at)
            VALUES ($id, $name, $uris, $source, $now, $fetched)
            ON CONFLICT(client_id) DO UPDATE SET client_name = $name, redirect_uris_json = $uris, fetched_at = $fetched
            """;
        command.Parameters.AddWithValue("$id", client.ClientId);
        command.Parameters.AddWithValue("$name", client.ClientName);
        command.Parameters.AddWithValue("$uris", JsonSerializer.Serialize(client.RedirectUris));
        command.Parameters.AddWithValue("$source", client.Source);
        command.Parameters.AddWithValue("$now", Format(Now));
        command.Parameters.AddWithValue("$fetched", client.FetchedAt is { } fetched ? Format(fetched) : DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Clears what is no longer usable. Registration is open to anyone (that is what DCR is), so clients
    /// that never got a connected app go after 30 days, and expired sign-ins and grants go right away.
    /// </summary>
    public async Task PurgeAsync(CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM oauth_requests WHERE expires_at < $now;
            DELETE FROM oauth_grants WHERE refresh_expires_at < $now;
            DELETE FROM oauth_clients WHERE created_at < $old
                AND NOT EXISTS (SELECT 1 FROM oauth_grants g WHERE g.client_id = oauth_clients.client_id);
            """;
        command.Parameters.AddWithValue("$now", Format(Now));
        command.Parameters.AddWithValue("$old", Format(Now.AddDays(-30)));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<string> CreateRequestAsync(
        string clientId, string redirectUri, string codeChallenge, string scope, string? state, string resource,
        CancellationToken cancellationToken)
    {
        await PurgeAsync(cancellationToken);
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO oauth_requests (id, client_id, redirect_uri, code_challenge, scope, state, resource, created_at, expires_at)
            VALUES ($id, $client, $redirect, $challenge, $scope, $state, $resource, $now, $expires)
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$client", clientId);
        command.Parameters.AddWithValue("$redirect", redirectUri);
        command.Parameters.AddWithValue("$challenge", codeChallenge);
        command.Parameters.AddWithValue("$scope", scope);
        command.Parameters.AddWithValue("$state", (object?)state ?? DBNull.Value);
        command.Parameters.AddWithValue("$resource", resource);
        command.Parameters.AddWithValue("$now", Format(Now));
        command.Parameters.AddWithValue("$expires", Format(Now + RequestLifetime));
        await command.ExecuteNonQueryAsync(cancellationToken);
        return id;
    }

    /// <summary>A sign-in still waiting for the user's answer (not expired, not answered yet).</summary>
    public async Task<OAuthRequest?> GetPendingRequestAsync(string id, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {RequestColumns} FROM oauth_requests WHERE id = $id AND code_hash IS NULL AND expires_at > $now";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$now", Format(Now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadRequest(reader) : null;
    }

    /// <summary>Allow: the request becomes a one-time code for this user. Null if it was answered or expired meanwhile.</summary>
    public async Task<string?> ApproveAsync(string id, Guid userId, CancellationToken cancellationToken)
    {
        var code = NewSecret(CodePrefix);
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE oauth_requests SET user_id = $user, code_hash = $hash, expires_at = $expires
            WHERE id = $id AND code_hash IS NULL AND expires_at > $now
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$user", userId.ToString());
        command.Parameters.AddWithValue("$hash", Hash(code));
        command.Parameters.AddWithValue("$expires", Format(Now + CodeLifetime));
        command.Parameters.AddWithValue("$now", Format(Now));
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1 ? code : null;
    }

    public async Task DeleteRequestAsync(string id, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM oauth_requests WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Takes a code once: the row is deleted whether or not the caller then accepts it.</summary>
    public async Task<OAuthRequest?> TakeCodeAsync(string code, CancellationToken cancellationToken)
    {
        if (!code.StartsWith(CodePrefix, StringComparison.Ordinal) || code.Length > 128)
        {
            return null;
        }

        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DELETE FROM oauth_requests WHERE code_hash = $hash RETURNING {RequestColumns}";
        command.Parameters.AddWithValue("$hash", Hash(code));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var request = ReadRequest(reader);
        return request.ExpiresAt > Now && request.UserId is not null ? request : null;
    }

    public async Task<OAuthTokens> CreateGrantAsync(OAuthRequest request, OAuthClient client, CancellationToken cancellationToken)
    {
        var access = NewSecret(AccessTokenPrefix);
        var refresh = NewSecret(RefreshTokenPrefix);
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO oauth_grants (id, user_id, client_id, client_name, redirect_host, scope, resource,
                access_hash, access_expires_at, refresh_hash, refresh_expires_at, created_at)
            VALUES ($id, $user, $client, $name, $host, $scope, $resource, $access, $accessExpires, $refresh, $refreshExpires, $now)
            """;
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("$user", request.UserId!.Value.ToString());
        command.Parameters.AddWithValue("$client", client.ClientId);
        command.Parameters.AddWithValue("$name", client.ClientName);
        command.Parameters.AddWithValue("$host", Uri.TryCreate(request.RedirectUri, UriKind.Absolute, out var redirect) ? redirect.Host : "");
        command.Parameters.AddWithValue("$scope", request.Scope);
        command.Parameters.AddWithValue("$resource", request.Resource);
        command.Parameters.AddWithValue("$access", Hash(access));
        command.Parameters.AddWithValue("$accessExpires", Format(Now + AccessLifetime));
        command.Parameters.AddWithValue("$refresh", Hash(refresh));
        command.Parameters.AddWithValue("$refreshExpires", Format(Now + RefreshLifetime));
        command.Parameters.AddWithValue("$now", Format(Now));
        await command.ExecuteNonQueryAsync(cancellationToken);
        return new OAuthTokens(access, refresh, (int)AccessLifetime.TotalSeconds, request.Scope);
    }

    /// <summary>
    /// Swaps a refresh token for a new pair (rotation, as OAuth 2.1 asks for public clients). An old refresh
    /// token coming back means one of the two copies leaked, so the whole connection is cut off.
    /// </summary>
    public async Task<OAuthTokens?> RefreshAsync(string refreshToken, string clientId, string? resource, CancellationToken cancellationToken)
    {
        if (!refreshToken.StartsWith(RefreshTokenPrefix, StringComparison.Ordinal) || refreshToken.Length > 128)
        {
            return null;
        }

        var hash = Hash(refreshToken);
        var access = NewSecret(AccessTokenPrefix);
        var refresh = NewSecret(RefreshTokenPrefix);
        await using var connection = database.OpenConnection();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using (var reuse = connection.CreateCommand())
        {
            reuse.Transaction = transaction;
            reuse.CommandText = "DELETE FROM oauth_grants WHERE previous_refresh_hash = $hash";
            reuse.Parameters.AddWithValue("$hash", hash);
            if (await reuse.ExecuteNonQueryAsync(cancellationToken) > 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE oauth_grants SET
                access_hash = $access, access_expires_at = $accessExpires,
                previous_refresh_hash = refresh_hash, refresh_hash = $refresh, refresh_expires_at = $refreshExpires
            WHERE refresh_hash = $hash AND client_id = $client AND refresh_expires_at > $now
                AND ($resource IS NULL OR resource = $resource)
            RETURNING scope
            """;
        command.Parameters.AddWithValue("$hash", hash);
        command.Parameters.AddWithValue("$client", clientId);
        command.Parameters.AddWithValue("$resource", (object?)resource ?? DBNull.Value);
        command.Parameters.AddWithValue("$access", Hash(access));
        command.Parameters.AddWithValue("$accessExpires", Format(Now + AccessLifetime));
        command.Parameters.AddWithValue("$refresh", Hash(refresh));
        command.Parameters.AddWithValue("$refreshExpires", Format(Now + RefreshLifetime));
        command.Parameters.AddWithValue("$now", Format(Now));
        var scope = await command.ExecuteScalarAsync(cancellationToken) as string;
        await transaction.CommitAsync(cancellationToken);
        return scope is null ? null : new OAuthTokens(access, refresh, (int)AccessLifetime.TotalSeconds, scope);
    }

    /// <summary>The account behind a live access token, or null (unknown, expired or revoked).</summary>
    public async Task<OAuthAccess?> FindAccessTokenAsync(string token, CancellationToken cancellationToken)
    {
        if (!token.StartsWith(AccessTokenPrefix, StringComparison.Ordinal) || token.Length > 128)
        {
            return null;
        }

        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        // "Last used" for the account page; written at most every few minutes, not on every request.
        command.CommandText = """
            UPDATE oauth_grants SET last_used_at = $now
            WHERE access_hash = $hash AND access_expires_at > $now AND (last_used_at IS NULL OR last_used_at < $stale);
            SELECT id, user_id, resource, redirect_host FROM oauth_grants WHERE access_hash = $hash AND access_expires_at > $now;
            """;
        command.Parameters.AddWithValue("$hash", Hash(token));
        command.Parameters.AddWithValue("$now", Format(Now));
        command.Parameters.AddWithValue("$stale", Format(Now.AddMinutes(-5)));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new OAuthAccess(Guid.Parse(reader.GetString(0)), Guid.Parse(reader.GetString(1)), reader.GetString(2),
                reader.IsDBNull(3) ? "" : reader.GetString(3))
            : null;
    }

    public async Task<IReadOnlyList<OAuthGrantView>> ListGrantsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, client_name, redirect_host, created_at, last_used_at FROM oauth_grants
            WHERE user_id = $user AND refresh_expires_at > $now ORDER BY created_at DESC
            """;
        command.Parameters.AddWithValue("$user", userId.ToString());
        command.Parameters.AddWithValue("$now", Format(Now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var grants = new List<OAuthGrantView>();
        while (await reader.ReadAsync(cancellationToken))
        {
            grants.Add(new OAuthGrantView(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2),
                ParseTime(reader.GetString(3)),
                reader.IsDBNull(4) ? null : ParseTime(reader.GetString(4))));
        }

        return grants;
    }

    public async Task<bool> RevokeGrantAsync(Guid userId, Guid grantId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM oauth_grants WHERE id = $id AND user_id = $user";
        command.Parameters.AddWithValue("$id", grantId.ToString());
        command.Parameters.AddWithValue("$user", userId.ToString());
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    /// <summary>RFC 7009: either token of a connection ends the whole connection.</summary>
    public async Task RevokeTokenAsync(string token, string? clientId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM oauth_grants WHERE (access_hash = $hash OR refresh_hash = $hash)
                AND ($client IS NULL OR client_id = $client)
            """;
        command.Parameters.AddWithValue("$hash", Hash(token));
        command.Parameters.AddWithValue("$client", (object?)clientId ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private const string RequestColumns = "id, client_id, redirect_uri, code_challenge, scope, state, resource, user_id, expires_at";

    private static OAuthRequest ReadRequest(SqliteDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        reader.GetString(6),
        reader.IsDBNull(7) ? null : Guid.Parse(reader.GetString(7)),
        ParseTime(reader.GetString(8)));

    // One fixed UTC format, so the times compare correctly as text in SQL.
    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTime(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
