using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace CallForMe.Api.Services;

/// <summary>
/// One client of a partner. Paid: real money topped up. Spent: credits charged for their calls. Margin: what we
/// kept on those calls (charged minus our cost). Counted: the part of that margin earned on real money, which is
/// what the partner's percentage applies to.
/// </summary>
public sealed record PartnerClient(string Label, DateTimeOffset JoinedAt, decimal Paid, int Payments, decimal Spent, int Calls, decimal OurMargin, decimal Fees, decimal Counted, decimal Share);

public sealed record PartnerPayout(Guid Id, decimal Amount, string? Note, DateTimeOffset CreatedAt);

public sealed record PartnerReport(
    Guid Id,
    string Name,
    string Code,
    string Token,
    decimal Percent,
    bool Active,
    DateTimeOffset CreatedAt,
    int SignedUp,
    int Paying,
    decimal Paid,
    decimal Spent,
    decimal Counted,
    decimal Earned,
    decimal PaidOut,
    decimal Due,
    decimal OurMargin,
    IReadOnlyList<PartnerClient> Clients,
    IReadOnlyList<PartnerPayout> Payouts);

// Partners (sales people): each has an invite link (?invite=CODE, the same link as a friend's invite).
// Accounts created through it are theirs. Nothing is credited automatically: the partner earns a percentage of
// our margin on those accounts' calls (what we charged minus what the call cost us), counting only calls paid
// for with real money (card, TON, USDT), not with a welcome bonus or promo code. The admin records payouts by hand.
public sealed class PartnerService(SqliteDatabase database, CallEconomics economics)
{
    private const string TokenAlphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    public async Task<IReadOnlyList<PartnerReport>> ListAsync(CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        var ids = new List<Guid>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id FROM partners ORDER BY created_at DESC";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                ids.Add(Guid.Parse(reader.GetString(0)));
            }
        }

        var reports = new List<PartnerReport>();
        foreach (var id in ids)
        {
            if (await ReportAsync(connection, "id", id.ToString(), true, cancellationToken) is { } report)
            {
                reports.Add(report);
            }
        }

        return reports;
    }

    /// <summary>The partner's own page: no names of the people they brought, and no figures of ours.</summary>
    public async Task<PartnerReport?> FindByTokenAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length is < 16 or > 64)
        {
            return null;
        }

        await using var connection = database.OpenConnection();
        return await ReportAsync(connection, "token", token.Trim(), false, cancellationToken);
    }

    public async Task<(PartnerReport? Partner, string? Error)> CreateAsync(string name, string code, decimal percent, CancellationToken cancellationToken)
    {
        name = (name ?? "").Trim();
        var normalized = ReferralService.Normalize(code);
        if (name.Length is 0 or > 80)
        {
            return (null, "Укажите имя партнёра (до 80 символов).");
        }

        if (normalized is null)
        {
            return (null, "Код: 4–16 латинских букв или цифр.");
        }

        if (percent is <= 0 or > 100)
        {
            return (null, "Процент должен быть от 0 до 100.");
        }

        var id = Guid.NewGuid();
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        // A code may not be one a user already shares as a friend's invite: the link would be ambiguous.
        command.CommandText = """
            INSERT INTO partners (id, name, code, token, percent, active, created_at)
            SELECT $id, $name, $code, $token, $percent, 1, $now
            WHERE NOT EXISTS (SELECT 1 FROM users WHERE referral_code = $code)
              AND NOT EXISTS (SELECT 1 FROM partners WHERE code = $code)
            """;
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$code", normalized);
        command.Parameters.AddWithValue("$token", RandomNumberGenerator.GetString(TokenAlphabet, 24));
        command.Parameters.AddWithValue("$percent", Money(percent));
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            return (null, "Такой код уже занят.");
        }

        return (await ReportAsync(connection, "id", id.ToString(), true, cancellationToken), null);
    }

    public async Task<PartnerReport?> UpdateAsync(Guid id, bool? active, decimal? percent, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE partners SET active = COALESCE($active, active), percent = COALESCE($percent, percent) WHERE id = $id
            """;
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$active", active is null ? DBNull.Value : active.Value ? 1 : 0);
        command.Parameters.AddWithValue("$percent", percent is > 0 and <= 100 ? Money(percent.Value) : DBNull.Value);
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            return null;
        }

        return await ReportAsync(connection, "id", id.ToString(), true, cancellationToken);
    }

    /// <summary>Records money paid to the partner outside the app (a negative amount corrects a mistake).</summary>
    public async Task<PartnerReport?> AddPayoutAsync(Guid id, decimal amount, string? note, CancellationToken cancellationToken)
    {
        if (amount == 0 || Math.Abs(amount) > 1_000_000m)
        {
            return null;
        }

        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO partner_payouts (id, partner_id, amount, note, created_at)
            SELECT $id, $partner, $amount, $note, $now WHERE EXISTS (SELECT 1 FROM partners WHERE id = $partner)
            """;
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("$partner", id.ToString());
        command.Parameters.AddWithValue("$amount", Money(amount));
        command.Parameters.AddWithValue("$note", string.IsNullOrWhiteSpace(note) ? DBNull.Value : note.Trim()[..Math.Min(note.Trim().Length, 200)]);
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            return null;
        }

        return await ReportAsync(connection, "id", id.ToString(), true, cancellationToken);
    }

    /// <summary>Links a just-created account to the partner with this code. True if one was found.</summary>
    public static async Task<bool> AttachAsync(SqliteConnection connection, string code, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE users SET partner_id = (SELECT id FROM partners WHERE code = $code AND active = 1), partner_joined_at = $now
            WHERE id = $id AND partner_id IS NULL AND referred_by IS NULL
              AND EXISTS (SELECT 1 FROM partners WHERE code = $code AND active = 1)
            """;
        command.Parameters.AddWithValue("$code", code);
        command.Parameters.AddWithValue("$id", userId.ToString());
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private async Task<PartnerReport?> ReportAsync(SqliteConnection connection, string column, string value, bool forAdmin, CancellationToken cancellationToken)
    {
        Guid id;
        string name, code, token;
        decimal percent;
        bool active;
        DateTimeOffset createdAt;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT id, name, code, token, percent, active, created_at FROM partners WHERE {column} = $value";
            command.Parameters.AddWithValue("$value", value);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            id = Guid.Parse(reader.GetString(0));
            name = reader.GetString(1);
            code = reader.GetString(2);
            token = reader.GetString(3);
            percent = ParseMoney(reader.GetValue(4));
            active = reader.GetInt64(5) == 1;
            createdAt = DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture);
        }

        // The accounts the partner brought and what each paid with real money.
        var accounts = new List<(string Id, string Label, DateTimeOffset JoinedAt, List<decimal> Payments, decimal Fees)>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT u.id, u.username, u.display_name, COALESCE(u.partner_joined_at, u.created_at),
                    (SELECT GROUP_CONCAT(credits_amount, '|') FROM stripe_payments
                        WHERE client_id = 'user-' || REPLACE(u.id, '-', '') AND status = 'Confirmed'),
                    (SELECT GROUP_CONCAT(credits_amount, '|') FROM ton_payments
                        WHERE client_id = 'user-' || REPLACE(u.id, '-', '') AND COALESCE(status, 'Confirmed') = 'Confirmed'),
                    (SELECT GROUP_CONCAT(fee_usd, '|') FROM stripe_payments
                        WHERE client_id = 'user-' || REPLACE(u.id, '-', '') AND status = 'Confirmed' AND fee_usd IS NOT NULL)
                FROM users u WHERE u.partner_id = $id
                ORDER BY COALESCE(u.partner_joined_at, u.created_at)
                """;
            command.Parameters.AddWithValue("$id", id.ToString());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var label = forAdmin
                    ? (reader.IsDBNull(2) || reader.GetString(2).Length == 0 ? reader.GetString(1) : $"{reader.GetString(2)} ({reader.GetString(1)})")
                    : $"#{accounts.Count + 1}";
                accounts.Add((
                    reader.GetString(0),
                    label,
                    DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
                    SplitMoney(reader, 4).Concat(SplitMoney(reader, 5)).ToList(),
                    SplitMoney(reader, 6).Sum()));
            }
        }

        var money = (await economics.ForUsersAsync(accounts.Select(account => account.Id).ToList(), cancellationToken))
            .Where(call => !call.Trial)
            .ToLookup(call => call.UserId ?? "", StringComparer.OrdinalIgnoreCase);
        var clients = new List<PartnerClient>();
        foreach (var account in accounts)
        {
            var calls = money[account.Id].ToList();
            var spent = calls.Sum(call => call.Charged);
            var cost = calls.Sum(call => call.Cost);
            var paid = account.Payments.Sum();
            var margin = spent - cost;
            // Calls paid with bonus or promo credits earn nothing: only the share of spending covered by real money
            // counts. Card fees come off, for the part of the top-ups already spent.
            var counted = spent <= 0 || paid <= 0
                ? 0m
                : Math.Max(0m, Math.Round(margin * Math.Min(1m, paid / spent) - account.Fees * Math.Min(1m, spent / paid), 2, MidpointRounding.AwayFromZero));
            clients.Add(new PartnerClient(
                account.Label,
                account.JoinedAt,
                paid,
                account.Payments.Count,
                spent,
                calls.Count,
                forAdmin ? Math.Round(margin, 2) : 0m,
                forAdmin ? Math.Round(account.Fees, 2) : 0m,
                forAdmin ? counted : 0m,
                Math.Round(counted * percent / 100m, 2, MidpointRounding.AwayFromZero)));
        }

        var payouts = new List<PartnerPayout>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, amount, note, created_at FROM partner_payouts WHERE partner_id = $id ORDER BY created_at DESC";
            command.Parameters.AddWithValue("$id", id.ToString());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                payouts.Add(new PartnerPayout(
                    Guid.Parse(reader.GetString(0)),
                    ParseMoney(reader.GetValue(1)),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture)));
            }
        }

        var earned = clients.Sum(client => client.Share);
        var paidOut = payouts.Sum(payout => payout.Amount);
        return new PartnerReport(
            id,
            name,
            code,
            forAdmin ? token : "",
            percent,
            active,
            createdAt,
            clients.Count,
            clients.Count(client => client.Paid > 0),
            clients.Sum(client => client.Paid),
            clients.Sum(client => client.Spent),
            forAdmin ? clients.Sum(client => client.Counted) : 0m,
            earned,
            paidOut,
            earned - paidOut,
            forAdmin ? clients.Sum(client => client.OurMargin) : 0m,
            clients,
            payouts);
    }

    private static IEnumerable<decimal> SplitMoney(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? []
            : reader.GetString(ordinal).Split('|', StringSplitOptions.RemoveEmptyEntries).Select(ParseMoney);

    private static decimal ParseMoney(object? value) =>
        decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? amount
            : 0m;

    private static string Money(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
