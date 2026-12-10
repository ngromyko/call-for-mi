namespace CallForMe.Api.Services;

/// <summary>
/// The free first call of a new account: the first call somebody answers costs nothing for its first seconds
/// (three minutes by default), to any destination, and needs no balance to start.
/// The account holds the grant (users.free_call_seconds). Starting a call takes it (users.free_call_id) in one
/// statement, so two calls started at once cannot both be free; a call nobody answered gives it back; an answered
/// one keeps it for good (users.free_call_used_at).
/// </summary>
public sealed class FreeCalls(SqliteDatabase database)
{
    /// <summary>Gives a new account its free call. Does nothing for an account that already has or had one.</summary>
    public async Task<bool> GrantAsync(Guid userId, int seconds, CancellationToken cancellationToken)
    {
        if (seconds <= 0)
        {
            return false;
        }

        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE users SET free_call_seconds = $seconds WHERE id = $id AND free_call_seconds IS NULL";
        command.Parameters.AddWithValue("$seconds", seconds);
        command.Parameters.AddWithValue("$id", userId.ToString());
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    /// <summary>Free seconds the account's next call would get; 0 when it has no free call left (or one is in use right now).</summary>
    public async Task<int> AvailableSecondsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT free_call_seconds FROM users WHERE id = $id AND free_call_seconds > 0 AND free_call_id IS NULL";
        command.Parameters.AddWithValue("$id", userId.ToString());
        return await command.ExecuteScalarAsync(cancellationToken) is long seconds ? (int)seconds : 0;
    }

    /// <summary>
    /// Takes the account's free call for this call and returns its free seconds; 0 when there is none to take.
    /// One UPDATE with the condition in it: of two calls started at the same moment only one gets it.
    /// </summary>
    public async Task<int> TryTakeAsync(Guid userId, Guid callId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE users SET free_call_id = $call
            WHERE id = $id AND free_call_seconds > 0 AND free_call_id IS NULL
            RETURNING free_call_seconds
            """;
        command.Parameters.AddWithValue("$call", callId.ToString());
        command.Parameters.AddWithValue("$id", userId.ToString());
        return await command.ExecuteScalarAsync(cancellationToken) is long seconds ? (int)seconds : 0;
    }

    /// <summary>The call was never answered (or could not start): the free call goes back to the account.</summary>
    public async Task<bool> GiveBackAsync(Guid userId, Guid callId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE users SET free_call_id = NULL WHERE id = $id AND free_call_id = $call AND free_call_used_at IS NULL";
        command.Parameters.AddWithValue("$call", callId.ToString());
        command.Parameters.AddWithValue("$id", userId.ToString());
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    /// <summary>Somebody answered: the free call is spent, whatever happens to the call next.</summary>
    public async Task MarkUsedAsync(Guid userId, Guid callId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE users SET free_call_used_at = $now WHERE id = $id AND free_call_id = $call AND free_call_used_at IS NULL";
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$call", callId.ToString());
        command.Parameters.AddWithValue("$id", userId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
