using System.Globalization;
using CallForMe.Api.Models;
using Microsoft.Data.Sqlite;

namespace CallForMe.Api.Services;

public sealed record StripePaymentView(
    Guid Id,
    string ClientId,
    string Reference,
    string SessionId,
    string Currency,
    long AmountMinor,
    decimal CreditsAmount,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt);

public enum StripeConfirmOutcome
{
    /// <summary>No top-up of ours belongs to this Checkout page (for example, it was opened by another product on the same Stripe account).</summary>
    NotFound,
    /// <summary>The credits were added to the balance now.</summary>
    Credited,
    /// <summary>The credits had already been added earlier; nothing changed.</summary>
    AlreadyCredited,
    /// <summary>Stripe reports another amount or currency than the top-up was opened for; nothing was added.</summary>
    Mismatch
}

public sealed record StripeConfirmResult(StripeConfirmOutcome Outcome, StripePaymentView? Payment, BalanceView? Balance);

public interface IStripePaymentStore
{
    Task<StripePaymentView> CreateAsync(
        string clientId,
        string reference,
        string sessionId,
        string currency,
        long amountMinor,
        decimal creditsAmount,
        CancellationToken cancellationToken);

    Task<StripePaymentView?> FindByReferenceAsync(string reference, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the credits of a paid top-up to the balance, once. Safe to call again for the same page:
    /// the webhook and the "I'm back from the payment page" check may both arrive.
    /// </summary>
    Task<StripeConfirmResult> ConfirmAsync(string sessionId, string currency, long amountMinor, CancellationToken cancellationToken);

    Task<IReadOnlyList<StripePaymentView>> ListAsync(string? clientId, CancellationToken cancellationToken);
}

public sealed class SqliteStripePaymentStore : IStripePaymentStore
{
    public const string Pending = "Pending";
    public const string Confirmed = "Confirmed";

    private const string SelectPayment = """
        SELECT id, client_id, reference, session_id, currency, amount_minor, credits_amount, status, created_at, confirmed_at
        FROM stripe_payments
        """;

    private readonly SqliteDatabase _database;

    private readonly BalanceSignal? _signal;

    public SqliteStripePaymentStore(SqliteDatabase database, BalanceSignal? signal = null)
    {
        _database = database;
        _signal = signal;
    }

    public async Task<StripePaymentView> CreateAsync(
        string clientId,
        string reference,
        string sessionId,
        string currency,
        long amountMinor,
        decimal creditsAmount,
        CancellationToken cancellationToken)
    {
        var payment = new StripePaymentView(
            Guid.NewGuid(),
            clientId,
            reference,
            sessionId,
            currency.Trim().ToLowerInvariant(),
            amountMinor,
            creditsAmount,
            Pending,
            DateTimeOffset.UtcNow,
            null);

        await using var connection = _database.OpenConnection();
        await using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO stripe_payments (
                id, client_id, reference, session_id, currency, amount_minor, credits_amount, status, created_at, confirmed_at)
            VALUES (
                $id, $client_id, $reference, $session_id, $currency, $amount_minor, $credits_amount, $status, $created_at, NULL)
            """;
        insert.Parameters.AddWithValue("$id", payment.Id.ToString());
        insert.Parameters.AddWithValue("$client_id", payment.ClientId);
        insert.Parameters.AddWithValue("$reference", payment.Reference);
        insert.Parameters.AddWithValue("$session_id", payment.SessionId);
        insert.Parameters.AddWithValue("$currency", payment.Currency);
        insert.Parameters.AddWithValue("$amount_minor", payment.AmountMinor);
        insert.Parameters.AddWithValue("$credits_amount", DecimalToString(payment.CreditsAmount));
        insert.Parameters.AddWithValue("$status", payment.Status);
        insert.Parameters.AddWithValue("$created_at", payment.CreatedAt.ToString("O"));
        await insert.ExecuteNonQueryAsync(cancellationToken);
        return payment;
    }

    public async Task<StripePaymentView?> FindByReferenceAsync(string reference, CancellationToken cancellationToken)
    {
        await using var connection = _database.OpenConnection();
        return await FindAsync(connection, null, "reference", reference, cancellationToken);
    }

    public async Task<StripeConfirmResult> ConfirmAsync(
        string sessionId,
        string currency,
        long amountMinor,
        CancellationToken cancellationToken)
    {
        await using var connection = _database.OpenConnection();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        var payment = await FindAsync(connection, transaction, "session_id", sessionId, cancellationToken);
        if (payment is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new StripeConfirmResult(StripeConfirmOutcome.NotFound, null, null);
        }

        if (payment.Status == Confirmed)
        {
            var current = await ReadBalanceAsync(connection, transaction, payment.ClientId, cancellationToken);
            await transaction.RollbackAsync(cancellationToken);
            return new StripeConfirmResult(
                StripeConfirmOutcome.AlreadyCredited,
                payment,
                new BalanceView(payment.ClientId, current));
        }

        if (payment.AmountMinor != amountMinor ||
            !string.Equals(payment.Currency, (currency ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
        {
            await transaction.RollbackAsync(cancellationToken);
            return new StripeConfirmResult(StripeConfirmOutcome.Mismatch, payment, null);
        }

        var confirmedAt = DateTimeOffset.UtcNow;
        int updatedRows;
        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE stripe_payments
                SET status = $confirmed, confirmed_at = $confirmed_at
                WHERE session_id = $session_id AND status = $pending
                """;
            update.Parameters.AddWithValue("$confirmed", Confirmed);
            update.Parameters.AddWithValue("$confirmed_at", confirmedAt.ToString("O"));
            update.Parameters.AddWithValue("$session_id", sessionId);
            update.Parameters.AddWithValue("$pending", Pending);
            updatedRows = await update.ExecuteNonQueryAsync(cancellationToken);
        }

        if (updatedRows != 1)
        {
            // Someone else confirmed this payment between our read and our write: do not add the credits twice.
            await transaction.RollbackAsync(cancellationToken);
            return new StripeConfirmResult(StripeConfirmOutcome.AlreadyCredited, payment, null);
        }

        var balance = await ReadBalanceAsync(connection, transaction, payment.ClientId, cancellationToken) + payment.CreditsAmount;
        await using (var upsert = connection.CreateCommand())
        {
            upsert.Transaction = transaction;
            upsert.CommandText = """
                INSERT INTO client_balances (client_id, balance, updated_at)
                VALUES ($client_id, $balance, $updated_at)
                ON CONFLICT(client_id) DO UPDATE SET
                    balance = excluded.balance,
                    updated_at = excluded.updated_at
                """;
            upsert.Parameters.AddWithValue("$client_id", payment.ClientId);
            upsert.Parameters.AddWithValue("$balance", DecimalToString(balance));
            upsert.Parameters.AddWithValue("$updated_at", confirmedAt.ToString("O"));
            await upsert.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        _signal?.Changed(payment.ClientId, balance);
        return new StripeConfirmResult(
            StripeConfirmOutcome.Credited,
            payment with { Status = Confirmed, ConfirmedAt = confirmedAt },
            new BalanceView(payment.ClientId, balance));
    }

    public async Task<IReadOnlyList<StripePaymentView>> ListAsync(string? clientId, CancellationToken cancellationToken)
    {
        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectPayment;
        if (!string.IsNullOrWhiteSpace(clientId))
        {
            command.CommandText += " WHERE client_id = $client_id";
            command.Parameters.AddWithValue("$client_id", clientId);
        }

        command.CommandText += " ORDER BY created_at DESC";

        var payments = new List<StripePaymentView>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            payments.Add(ReadPayment(reader));
        }

        return payments;
    }

    /// <param name="column">A column name written in this file, never text from a request.</param>
    private static async Task<StripePaymentView?> FindAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string column,
        string value,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"{SelectPayment} WHERE {column} = $value";
        command.Parameters.AddWithValue("$value", value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadPayment(reader) : null;
    }

    private static async Task<decimal> ReadBalanceAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string clientId,
        CancellationToken cancellationToken)
    {
        await using var select = connection.CreateCommand();
        select.Transaction = transaction;
        select.CommandText = "SELECT balance FROM client_balances WHERE client_id = $client_id";
        select.Parameters.AddWithValue("$client_id", clientId);
        var value = await select.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? 0m : StringToDecimal(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "0");
    }

    private static StripePaymentView ReadPayment(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(reader.GetOrdinal("id"))),
        reader.GetString(reader.GetOrdinal("client_id")),
        reader.GetString(reader.GetOrdinal("reference")),
        reader.GetString(reader.GetOrdinal("session_id")),
        reader.GetString(reader.GetOrdinal("currency")),
        reader.GetInt64(reader.GetOrdinal("amount_minor")),
        StringToDecimal(reader.GetString(reader.GetOrdinal("credits_amount"))),
        reader.GetString(reader.GetOrdinal("status")),
        DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("created_at")), CultureInfo.InvariantCulture),
        reader.IsDBNull(reader.GetOrdinal("confirmed_at"))
            ? null
            : DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("confirmed_at")), CultureInfo.InvariantCulture));

    private static string DecimalToString(decimal value) => value.ToString("0.#########", CultureInfo.InvariantCulture);
    private static decimal StringToDecimal(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
