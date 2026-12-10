using System.Globalization;

namespace CallForMe.Api.Services;

/// <summary>
/// Profile photos from Google, Facebook and Telegram sign-in. The picture is downloaded once and kept in the database:
/// Telegram's and Facebook's photo links stop working after a while, and the page then never depends on someone else's server.
/// Only images from Google's, Facebook's and Telegram's own hosts are fetched (the address comes from a checked sign-in).
/// </summary>
public sealed class UserAvatars(HttpClient httpClient, SqliteDatabase database, ILogger<UserAvatars> logger)
{
    public const int MaxBytes = 512 * 1024;
    /// <summary>A photo is fetched again at most this often (people change it rarely; sign-ins are frequent).</summary>
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromDays(3);

    private static readonly string[] AllowedHostSuffixes =
    [
        ".googleusercontent.com",
        ".fbcdn.net",
        ".fbsbx.com",
        "t.me",
        ".t.me",
        "telegram.org",
        ".telegram.org",
        ".telegram-cdn.org"
    ];

    public static bool IsAllowedSource(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        AllowedHostSuffixes.Any(suffix => suffix.StartsWith('.')
            ? uri.Host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            : uri.Host.Equals(suffix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Saves the sign-in photo; never throws, so a picture can never break signing in.</summary>
    public async Task TrySaveAsync(Guid userId, string? url, CancellationToken cancellationToken)
    {
        if (!IsAllowedSource(url))
        {
            return;
        }

        try
        {
            if (await UpdatedAtAsync(userId, cancellationToken) is { } updated && DateTimeOffset.UtcNow - updated < RefreshAfter)
            {
                return;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
            if (!response.IsSuccessStatusCode || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ||
                response.Content.Headers.ContentLength > MaxBytes)
            {
                return;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > MaxBytes)
                {
                    return;
                }

                buffer.Write(chunk, 0, read);
            }

            if (buffer.Length == 0)
            {
                return;
            }

            await SaveAsync(userId, contentType, buffer.ToArray(), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Could not save the profile photo of user {UserId}.", userId);
        }
    }

    public async Task SaveAsync(Guid userId, string contentType, byte[] data, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO user_avatars (user_id, content_type, data, updated_at)
            VALUES ($user_id, $content_type, $data, $updated_at)
            ON CONFLICT(user_id) DO UPDATE SET content_type = excluded.content_type, data = excluded.data, updated_at = excluded.updated_at;
            """;
        command.Parameters.AddWithValue("$user_id", userId.ToString());
        command.Parameters.AddWithValue("$content_type", contentType);
        command.Parameters.AddWithValue("$data", data);
        command.Parameters.AddWithValue("$updated_at", DateTimeOffset.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<(string ContentType, byte[] Data, DateTimeOffset UpdatedAt)?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT content_type, data, updated_at FROM user_avatars WHERE user_id = $user_id;";
        command.Parameters.AddWithValue("$user_id", userId.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return (reader.GetString(0), (byte[])reader["data"], DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture));
    }

    public async Task DeleteAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM user_avatars WHERE user_id = $user_id;";
        command.Parameters.AddWithValue("$user_id", userId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<DateTimeOffset?> UpdatedAtAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT updated_at FROM user_avatars WHERE user_id = $user_id;";
        command.Parameters.AddWithValue("$user_id", userId.ToString());
        return await command.ExecuteScalarAsync(cancellationToken) is string value
            ? DateTimeOffset.Parse(value, CultureInfo.InvariantCulture)
            : null;
    }
}
