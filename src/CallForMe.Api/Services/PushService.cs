using System.Net;
using System.Text.Json;
using CallForMe.Api.Models;
using Microsoft.Data.Sqlite;
using WebPush;

namespace CallForMe.Api.Services;

/// <summary>
/// Notifications to the user's devices while the site is closed: the assistant is waiting for an answer,
/// a code is needed, the call is over. The signing keys are made on first use and kept in the database,
/// so nothing has to be configured.
/// </summary>
public sealed class PushService(SqliteDatabase database, ILogger<PushService> logger)
{
    private const string Subject = "https://callforme.xyz";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly WebPushClient _client = new();
    private readonly object _keysLock = new();
    private VapidDetails? _keys;

    public string PublicKey => Keys().PublicKey;

    public async Task SubscribeAsync(Guid userId, string endpoint, string p256dh, string auth, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO push_subscriptions (endpoint, user_id, p256dh, auth, created_at)
            VALUES ($endpoint, $user, $p256dh, $auth, $now)
            ON CONFLICT(endpoint) DO UPDATE SET user_id = $user, p256dh = $p256dh, auth = $auth
            """;
        command.Parameters.AddWithValue("$endpoint", endpoint);
        command.Parameters.AddWithValue("$user", userId.ToString());
        command.Parameters.AddWithValue("$p256dh", p256dh);
        command.Parameters.AddWithValue("$auth", auth);
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UnsubscribeAsync(string endpoint, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM push_subscriptions WHERE endpoint = $endpoint";
        command.Parameters.AddWithValue("$endpoint", endpoint);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>The assistant asked the user something and is waiting.</summary>
    public void Question(CallSession call, string question) =>
        Notify(call, Russian(call) ? $"Ассистент спрашивает: {question}" : $"The assistant asks: {question}");

    /// <summary>The line asked for a secret code the user types on the keypad.</summary>
    public void SecretNeeded(CallSession call, string label) =>
        Notify(call, Russian(call) ? $"Нужно ввести код: {label}" : $"A code is needed: {label}");

    /// <summary>The call is over; <paramref name="outcome"/> is what came of it, if known.</summary>
    public void Ended(CallSession call, string? outcome) =>
        Notify(call, !string.IsNullOrWhiteSpace(outcome)
            ? outcome
            : Russian(call) ? "Звонок завершён." : "The call is over.");

    /// <summary>The call never became a conversation.</summary>
    public void NotConnected(CallSession call)
    {
        var russian = Russian(call);
        var text = call.Status switch
        {
            CallStatus.NoAnswer => russian ? "Никто не ответил." : "Nobody answered.",
            CallStatus.Busy => russian ? "Линия занята." : "The line is busy.",
            CallStatus.Failed => russian ? "Не удалось дозвониться." : "The call did not go through.",
            _ => null
        };
        if (text is not null)
        {
            Notify(call, text);
        }
    }

    private static bool Russian(CallSession call) =>
        call.UserLanguage.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ||
        call.UserLanguage.StartsWith("uk", StringComparison.OrdinalIgnoreCase) ||
        call.UserLanguage.StartsWith("be", StringComparison.OrdinalIgnoreCase);

    /// <summary>Raised with every notification, so other channels (the Telegram bot) can pass it on.</summary>
    public event Action<CallSession, string>? Notified;

    // Sent in the background: a slow push service must never hold up the call.
    private void Notify(CallSession call, string body)
    {
        try
        {
            Notified?.Invoke(call, body);
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "A notification listener failed.");
        }

        if (call.UserId is not { } userId)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            title = string.IsNullOrWhiteSpace(call.DisplayName) ? "CallForMe" : call.DisplayName,
            body = body.Length > 240 ? body[..240] + "…" : body,
            callId = call.Id,
            url = $"/?call={call.Id}"
        }, Json);
        _ = Task.Run(() => SendAsync(userId, payload));
    }

    private async Task SendAsync(Guid userId, string payload)
    {
        try
        {
            var keys = Keys();
            foreach (var subscription in await SubscriptionsAsync(userId))
            {
                try
                {
                    await _client.SendNotificationAsync(subscription, payload, keys);
                }
                catch (WebPushException error) when (error.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    // The browser dropped this subscription.
                    await UnsubscribeAsync(subscription.Endpoint, CancellationToken.None);
                }
                catch (Exception error)
                {
                    logger.LogWarning(error, "Push notification was not delivered.");
                }
            }
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Push notifications could not be sent.");
        }
    }

    private async Task<List<PushSubscription>> SubscriptionsAsync(Guid userId)
    {
        var result = new List<PushSubscription>();
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT endpoint, p256dh, auth FROM push_subscriptions WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId.ToString());
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Add(new PushSubscription(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        return result;
    }

    private VapidDetails Keys()
    {
        lock (_keysLock)
        {
            if (_keys is not null)
            {
                return _keys;
            }

            using var connection = database.OpenConnection();
            var publicKey = Setting(connection, "push_public_key");
            var privateKey = Setting(connection, "push_private_key");
            if (publicKey is null || privateKey is null)
            {
                var generated = VapidHelper.GenerateVapidKeys();
                publicKey = generated.PublicKey;
                privateKey = generated.PrivateKey;
                SaveSetting(connection, "push_public_key", publicKey);
                SaveSetting(connection, "push_private_key", privateKey);
            }

            return _keys = new VapidDetails(Subject, publicKey, privateKey);
        }
    }

    private static string? Setting(SqliteConnection connection, string key)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM app_settings WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    private static void SaveSetting(SqliteConnection connection, string key, string value)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO app_settings (key, value) VALUES ($key, $value)";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }
}
