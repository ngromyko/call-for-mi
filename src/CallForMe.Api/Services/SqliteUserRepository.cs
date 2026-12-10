using System.Security.Cryptography;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public interface IUserRepository
{
    Task<UserAccountView?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<AdminUserStatsView>> ListWithStatsAsync(CancellationToken cancellationToken);
    Task<(UserAccountView? User, string? Error)> RegisterAsync(string username, string password, CancellationToken cancellationToken);
    Task<UserAccountView?> ValidateLoginAsync(string username, string password, CancellationToken cancellationToken);
    // Created is true only the first time this Telegram, Google or Facebook account signs in.
    Task<(UserAccountView User, bool Created)> GetOrCreateTelegramAsync(TelegramUserProfile profile, CancellationToken cancellationToken);
    Task<(UserAccountView User, bool Created)> GetOrCreateGoogleAsync(GoogleUserProfile profile, CancellationToken cancellationToken);
    Task<(UserAccountView User, bool Created)> GetOrCreateFacebookAsync(FacebookUserProfile profile, CancellationToken cancellationToken);
    /// <summary>
    /// Meta's data deletion request: unlinks the Facebook id and, for an account Facebook created, clears the name
    /// and e-mail it gave. Calls and payments stay. Returns the account, or null when no account has this id.
    /// </summary>
    Task<(Guid UserId, bool CreatedByFacebook)?> RemoveFacebookDataAsync(string facebookId, CancellationToken cancellationToken);
    /// <summary>Creates (or replaces) the account's connection key. The key itself is returned once and never stored.</summary>
    Task<string> CreateApiKeyAsync(Guid userId, CancellationToken cancellationToken);
    Task<string?> GetVoiceAsync(Guid userId, CancellationToken cancellationToken);
    Task SetVoiceAsync(Guid userId, string? voice, CancellationToken cancellationToken);
    Task<ApiKeyInfo?> GetApiKeyInfoAsync(Guid userId, CancellationToken cancellationToken);
    Task RevokeApiKeyAsync(Guid userId, CancellationToken cancellationToken);
    Task<UserAccountView?> FindByApiKeyAsync(string key, CancellationToken cancellationToken);
    /// <summary>The language the site was shown in at the last sign-in (ru, uk, en, pl, es, de).</summary>
    Task SetLanguageAsync(Guid userId, string language, CancellationToken cancellationToken);
    /// <summary>
    /// Marks the welcome mail as sent and returns where to send it, only when the account has an email
    /// and was not marked before; otherwise null. ReleaseWelcomeEmailAsync undoes the mark after a failed send.
    /// </summary>
    Task<WelcomeEmailTarget?> ClaimWelcomeEmailAsync(Guid userId, CancellationToken cancellationToken);
    Task ReleaseWelcomeEmailAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record ApiKeyInfo(string Hint, DateTimeOffset CreatedAt);

public sealed record WelcomeEmailTarget(string Email, string? DisplayName, string? Language);

public sealed class SqliteUserRepository(SqliteDatabase database, IOptionsMonitor<AdminOptions> adminOptions) : IUserRepository
{
    private const string AdminUsername = "admin";

    public const string ApiKeyPrefix = "cfm_";

    public async Task<string> CreateApiKeyAsync(Guid userId, CancellationToken cancellationToken)
    {
        var key = ApiKeyPrefix + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO api_keys (user_id, key_hash, hint, created_at)
            VALUES ($user, $hash, $hint, $created)
            ON CONFLICT(user_id) DO UPDATE SET key_hash = $hash, hint = $hint, created_at = $created
            """;
        command.Parameters.AddWithValue("$user", userId.ToString());
        command.Parameters.AddWithValue("$hash", HashApiKey(key));
        command.Parameters.AddWithValue("$hint", key[..8] + "…" + key[^4..]);
        command.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
        return key;
    }

    public async Task SetLanguageAsync(Guid userId, string language, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE users SET language = $language WHERE id = $id";
        command.Parameters.AddWithValue("$language", language);
        command.Parameters.AddWithValue("$id", userId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<WelcomeEmailTarget?> ClaimWelcomeEmailAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE users
            SET welcome_email_sent_at = $now
            WHERE id = $id AND welcome_email_sent_at IS NULL AND email IS NOT NULL AND email <> ''
            RETURNING email, display_name, language
            """;
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$id", userId.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new WelcomeEmailTarget(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2))
            : null;
    }

    public async Task ReleaseWelcomeEmailAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE users SET welcome_email_sent_at = NULL WHERE id = $id";
        command.Parameters.AddWithValue("$id", userId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<string?> GetVoiceAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT voice FROM users WHERE id = $id";
        command.Parameters.AddWithValue("$id", userId.ToString());
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }

    public async Task SetVoiceAsync(Guid userId, string? voice, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE users SET voice = $voice WHERE id = $id";
        command.Parameters.AddWithValue("$voice", string.IsNullOrWhiteSpace(voice) ? DBNull.Value : voice);
        command.Parameters.AddWithValue("$id", userId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ApiKeyInfo?> GetApiKeyInfoAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT hint, created_at FROM api_keys WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ApiKeyInfo(reader.GetString(0), DateTimeOffset.Parse(reader.GetString(1), System.Globalization.CultureInfo.InvariantCulture))
            : null;
    }

    public async Task RevokeApiKeyAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM api_keys WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<UserAccountView?> FindByApiKeyAsync(string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128 || !key.StartsWith(ApiKeyPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT u.id, u.username, u.display_name
            FROM api_keys k JOIN users u ON u.id = k.user_id
            WHERE k.key_hash = $hash
            """;
        command.Parameters.AddWithValue("$hash", HashApiKey(key));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ToView(reader) : null;
    }

    // The key is 24 random bytes, so a plain SHA-256 is enough: there is nothing to brute-force.
    private static string HashApiKey(string key) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));

    public async Task<UserAccountView?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, username, display_name FROM users WHERE id = $id";
        command.Parameters.AddWithValue("$id", id.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? ToView(reader)
            : null;
    }

    public async Task<IReadOnlyList<AdminUserStatsView>> ListWithStatsAsync(CancellationToken cancellationToken)
    {
        EnsureAdminUser();
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                u.id,
                u.username,
                u.display_name,
                u.created_at,
                COALESCE(b.balance, '0') AS balance,
                COUNT(c.id) AS total_calls,
                SUM(CASE WHEN c.status = 'Completed' THEN 1 ELSE 0 END) AS completed_calls,
                SUM(CASE WHEN c.status IN ('NoAnswer', 'Busy', 'Canceled', 'Failed') THEN 1 ELSE 0 END) AS missed_calls,
                COALESCE(SUM(COALESCE(c.duration_seconds, 0)), 0) AS total_duration_seconds,
                MAX(c.created_at) AS last_call_at,
                u.google_id,
                u.telegram_id,
                u.email,
                u.facebook_id,
                u.free_call_seconds,
                u.free_call_id,
                u.free_call_used_at
            FROM users u
            LEFT JOIN calls c ON c.user_id = u.id
            LEFT JOIN client_balances b ON b.client_id = 'user-' || lower(replace(u.id, '-', ''))
            GROUP BY u.id, u.username, u.display_name, u.created_at, b.balance, u.google_id, u.telegram_id, u.email, u.facebook_id, u.free_call_seconds, u.free_call_id, u.free_call_used_at
            ORDER BY last_call_at IS NULL, last_call_at DESC, u.created_at DESC
            """;

        var users = new List<AdminUserStatsView>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var lastCall = reader.IsDBNull(9) ? (DateTimeOffset?)null : DateTimeOffset.Parse(reader.GetString(9));
            users.Add(new AdminUserStatsView(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                DisplayName(reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)),
                DateTimeOffset.Parse(reader.GetString(3)),
                decimal.TryParse(reader.GetString(4), out var balance) ? balance : 0m,
                Convert.ToInt32(reader.GetInt64(5)),
                Convert.ToInt32(reader.GetInt64(6)),
                Convert.ToInt32(reader.GetInt64(7)),
                reader.GetInt64(8),
                lastCall,
                !reader.IsDBNull(10) ? "google" : !reader.IsDBNull(13) ? "facebook" : !reader.IsDBNull(11) ? "telegram" : "password",
                reader.IsDBNull(12) ? null : reader.GetString(12),
                reader.IsDBNull(14) || reader.GetInt64(14) <= 0 ? null
                    : !reader.IsDBNull(16) ? "used"
                    : !reader.IsDBNull(15) ? "inUse"
                    : "available",
                reader.IsDBNull(16) ? null : DateTimeOffset.Parse(reader.GetString(16))));
        }

        return users;
    }

    public async Task<(UserAccountView? User, string? Error)> RegisterAsync(
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        EnsureAdminUser();
        var normalized = NormalizeUsername(username);
        if (IsAdminUsername(normalized))
        {
            return (null, "Username admin зарезервирован.");
        }

        if (!IsValidUsername(normalized))
        {
            return (null, "Username должен быть 3-24 символа: буквы, цифры, дефис или подчёркивание.");
        }

        if (password.Length < 6)
        {
            return (null, "Пароль должен быть минимум 6 символов.");
        }

        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = HashPassword(password, salt);
        var id = Guid.NewGuid();

        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO users (id, username, password_hash, password_salt, created_at)
            VALUES ($id, $username, $password_hash, $password_salt, $created_at)
            """;
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$username", normalized);
        command.Parameters.AddWithValue("$password_hash", Convert.ToBase64String(hash));
        command.Parameters.AddWithValue("$password_salt", Convert.ToBase64String(salt));
        command.Parameters.AddWithValue("$created_at", DateTimeOffset.UtcNow.ToString("O"));
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
        {
            return (null, "Такой username уже занят.");
        }

        return (new UserAccountView(id, normalized, normalized), null);
    }

    public async Task<UserAccountView?> ValidateLoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        EnsureAdminUser();
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, username, display_name, password_hash, password_salt FROM users WHERE username = $username";
        command.Parameters.AddWithValue("$username", NormalizeUsername(username));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var expected = Convert.FromBase64String(reader.GetString(3));
        var salt = Convert.FromBase64String(reader.GetString(4));
        var actual = HashPassword(password, salt);
        return CryptographicOperations.FixedTimeEquals(actual, expected)
            ? ToView(reader)
            : null;
    }

    public async Task<(UserAccountView User, bool Created)> GetOrCreateTelegramAsync(
        TelegramUserProfile profile,
        CancellationToken cancellationToken)
    {
        EnsureAdminUser();
        var telegramId = profile.Id.ToString();
        var username = $"tg-{telegramId}";
        var displayName = TelegramDisplayName(profile);

        await using var connection = database.OpenConnection();
        await using (var findByTelegram = connection.CreateCommand())
        {
            findByTelegram.CommandText = """
                UPDATE users
                SET display_name = $display_name
                WHERE telegram_id = $telegram_id
                RETURNING id, username, display_name
                """;
            findByTelegram.Parameters.AddWithValue("$telegram_id", telegramId);
            findByTelegram.Parameters.AddWithValue("$display_name", displayName);
            await using var reader = await findByTelegram.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return (ToView(reader), false);
            }
        }

        var salt = RandomNumberGenerator.GetBytes(16);
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var hash = HashPassword(password, salt);
        var suffix = telegramId.Length > 12 ? telegramId[^12..] : telegramId;
        var usernames = new[]
        {
            username,
            $"telegram-{suffix}",
            $"tg-{Guid.NewGuid().ToString("N")[..12]}"
        };

        foreach (var candidate in usernames)
        {
            var id = Guid.NewGuid();
            await using var insert = connection.CreateCommand();
            insert.CommandText = """
                INSERT INTO users (id, username, display_name, password_hash, password_salt, telegram_id, created_at)
                VALUES ($id, $username, $display_name, $password_hash, $password_salt, $telegram_id, $created_at)
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$username", candidate);
            insert.Parameters.AddWithValue("$display_name", displayName);
            insert.Parameters.AddWithValue("$password_hash", Convert.ToBase64String(hash));
            insert.Parameters.AddWithValue("$password_salt", Convert.ToBase64String(salt));
            insert.Parameters.AddWithValue("$telegram_id", telegramId);
            insert.Parameters.AddWithValue("$created_at", DateTimeOffset.UtcNow.ToString("O"));
            try
            {
                await insert.ExecuteNonQueryAsync(cancellationToken);
                return (new UserAccountView(id, candidate, displayName), true);
            }
            catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
            {
            }
        }

        throw new InvalidOperationException("Could not create Telegram user.");
    }

    // A Google account is matched by its stable "sub" id, never by e-mail: an address can change hands.
    public async Task<(UserAccountView User, bool Created)> GetOrCreateGoogleAsync(
        GoogleUserProfile profile,
        CancellationToken cancellationToken)
    {
        EnsureAdminUser();
        var displayName = !string.IsNullOrWhiteSpace(profile.Name)
            ? profile.Name.Trim()
            : !string.IsNullOrWhiteSpace(profile.Email) ? profile.Email.Trim() : "Google";

        // Google only gives verified addresses; kept for the welcome mail.
        var email = string.IsNullOrWhiteSpace(profile.Email) ? null : profile.Email.Trim().ToLowerInvariant();

        await using var connection = database.OpenConnection();
        await using (var find = connection.CreateCommand())
        {
            find.CommandText = """
                UPDATE users
                SET display_name = $display_name, email = COALESCE($email, email)
                WHERE google_id = $google_id
                RETURNING id, username, display_name
                """;
            find.Parameters.AddWithValue("$google_id", profile.Subject);
            find.Parameters.AddWithValue("$display_name", displayName);
            find.Parameters.AddWithValue("$email", (object?)email ?? DBNull.Value);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return (ToView(reader), false);
            }
        }

        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), salt);
        var suffix = profile.Subject.Length > 12 ? profile.Subject[^12..] : profile.Subject;
        foreach (var candidate in new[] { $"g-{suffix}", $"google-{Guid.NewGuid().ToString("N")[..12]}" })
        {
            var id = Guid.NewGuid();
            await using var insert = connection.CreateCommand();
            insert.CommandText = """
                INSERT INTO users (id, username, display_name, password_hash, password_salt, google_id, email, created_at)
                VALUES ($id, $username, $display_name, $password_hash, $password_salt, $google_id, $email, $created_at)
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$username", candidate);
            insert.Parameters.AddWithValue("$display_name", displayName);
            insert.Parameters.AddWithValue("$password_hash", Convert.ToBase64String(hash));
            insert.Parameters.AddWithValue("$password_salt", Convert.ToBase64String(salt));
            insert.Parameters.AddWithValue("$google_id", profile.Subject);
            insert.Parameters.AddWithValue("$email", (object?)email ?? DBNull.Value);
            insert.Parameters.AddWithValue("$created_at", DateTimeOffset.UtcNow.ToString("O"));
            try
            {
                await insert.ExecuteNonQueryAsync(cancellationToken);
                return (new UserAccountView(id, candidate, displayName), true);
            }
            catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
            {
            }
        }

        throw new InvalidOperationException("Could not create Google user.");
    }

    // A Facebook account is matched by its app-scoped id, never by e-mail, the same way as Google's.
    public async Task<(UserAccountView User, bool Created)> GetOrCreateFacebookAsync(
        FacebookUserProfile profile,
        CancellationToken cancellationToken)
    {
        EnsureAdminUser();
        var displayName = !string.IsNullOrWhiteSpace(profile.Name)
            ? profile.Name.Trim()
            : !string.IsNullOrWhiteSpace(profile.Email) ? profile.Email.Trim() : "Facebook";

        // Facebook gives only confirmed addresses, and only if the person allowed it; kept for the welcome mail.
        var email = string.IsNullOrWhiteSpace(profile.Email) ? null : profile.Email.Trim().ToLowerInvariant();

        await using var connection = database.OpenConnection();
        await using (var find = connection.CreateCommand())
        {
            find.CommandText = """
                UPDATE users
                SET display_name = $display_name, email = COALESCE($email, email)
                WHERE facebook_id = $facebook_id
                RETURNING id, username, display_name
                """;
            find.Parameters.AddWithValue("$facebook_id", profile.Id);
            find.Parameters.AddWithValue("$display_name", displayName);
            find.Parameters.AddWithValue("$email", (object?)email ?? DBNull.Value);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return (ToView(reader), false);
            }
        }

        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), salt);
        var suffix = profile.Id.Length > 12 ? profile.Id[^12..] : profile.Id;
        foreach (var candidate in new[] { $"f-{suffix}", $"f-{Guid.NewGuid().ToString("N")[..12]}" })
        {
            var id = Guid.NewGuid();
            await using var insert = connection.CreateCommand();
            insert.CommandText = """
                INSERT INTO users (id, username, display_name, password_hash, password_salt, facebook_id, email, created_at)
                VALUES ($id, $username, $display_name, $password_hash, $password_salt, $facebook_id, $email, $created_at)
                """;
            insert.Parameters.AddWithValue("$id", id.ToString());
            insert.Parameters.AddWithValue("$username", candidate);
            insert.Parameters.AddWithValue("$display_name", displayName);
            insert.Parameters.AddWithValue("$password_hash", Convert.ToBase64String(hash));
            insert.Parameters.AddWithValue("$password_salt", Convert.ToBase64String(salt));
            insert.Parameters.AddWithValue("$facebook_id", profile.Id);
            insert.Parameters.AddWithValue("$email", (object?)email ?? DBNull.Value);
            insert.Parameters.AddWithValue("$created_at", DateTimeOffset.UtcNow.ToString("O"));
            try
            {
                await insert.ExecuteNonQueryAsync(cancellationToken);
                return (new UserAccountView(id, candidate, displayName), true);
            }
            catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
            {
            }
        }

        throw new InvalidOperationException("Could not create Facebook user.");
    }

    // The name and e-mail are cleared only on accounts Facebook created ("f-…"): on any other account they
    // came from the person or another sign-in, not from Facebook.
    public async Task<(Guid UserId, bool CreatedByFacebook)?> RemoveFacebookDataAsync(string facebookId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE users
            SET facebook_id = NULL,
                email = CASE WHEN username LIKE 'f-%' THEN NULL ELSE email END,
                display_name = CASE WHEN username LIKE 'f-%' THEN NULL ELSE display_name END
            WHERE facebook_id = $facebook_id
            RETURNING id, username
            """;
        command.Parameters.AddWithValue("$facebook_id", facebookId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return (Guid.Parse(reader.GetString(0)), reader.GetString(1).StartsWith("f-", StringComparison.Ordinal));
    }

    public static string NormalizeUsername(string? username) => (username ?? "").Trim().ToLowerInvariant();

    private static bool IsValidUsername(string username) =>
        username.Length is >= 3 and <= 24 &&
        username.All(character => char.IsLetterOrDigit(character) || character is '-' or '_');

    private static bool IsAdminUsername(string username) =>
        string.Equals(username, AdminUsername, StringComparison.Ordinal);

    private static UserAccountView ToView(SqliteDataReader reader)
    {
        var username = reader.GetString(1);
        var displayName = reader.IsDBNull(2) ? null : reader.GetString(2);
        return new UserAccountView(Guid.Parse(reader.GetString(0)), username, DisplayName(username, displayName));
    }

    private static string DisplayName(string username, string? displayName) =>
        string.IsNullOrWhiteSpace(displayName) ? username : displayName.Trim();

    private static string TelegramDisplayName(TelegramUserProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.Username))
        {
            return $"@{profile.Username.Trim().TrimStart('@')}";
        }

        var fullName = string.Join(' ', new[] { profile.FirstName, profile.LastName }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim()));
        return string.IsNullOrWhiteSpace(fullName)
            ? $"Telegram {profile.Id}"
            : fullName;
    }

    private void EnsureAdminUser()
    {
        var password = adminOptions.CurrentValue.Password;
        if (string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = HashPassword(password, salt);

        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO users (id, username, password_hash, password_salt, telegram_id, created_at)
            VALUES ($id, $username, $password_hash, $password_salt, NULL, $created_at)
            ON CONFLICT(username) DO UPDATE SET
                password_hash = excluded.password_hash,
                password_salt = excluded.password_salt
            """;
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("$username", AdminUsername);
        command.Parameters.AddWithValue("$password_hash", Convert.ToBase64String(hash));
        command.Parameters.AddWithValue("$password_salt", Convert.ToBase64String(salt));
        command.Parameters.AddWithValue("$created_at", DateTimeOffset.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    private static byte[] HashPassword(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
}
