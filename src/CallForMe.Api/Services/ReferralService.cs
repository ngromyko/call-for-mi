using System.Globalization;
using System.Security.Cryptography;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed record ReferralStats(string Code, int Invited, int Paid, decimal ReferrerCredits, decimal InviteeCredits);

// Invite a friend: a link with the inviter's code. When the friend's first payment with real money
// (card, TON or USDT) is confirmed, both get credits, once. Calls are not rewarded: new accounts get a
// welcome bonus, so a call proves nothing and could be farmed with fake accounts.
public sealed class ReferralService(
    SqliteDatabase database,
    IBillingRepository billing,
    IOptionsMonitor<ReferralOptions> options,
    ILogger<ReferralService> logger)
{
    /// <summary>The cookie the site sets from a ?ref= link, read when a new account is created.</summary>
    public const string CookieName = "cfm_ref";

    // No look-alike characters (0/O, 1/I/L): the code may be read aloud or typed.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public async Task<ReferralStats> GetStatsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var code = await GetOrCreateCodeAsync(userId, cancellationToken);
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*), COUNT(referral_rewarded_at) FROM users WHERE referred_by = $id
            """;
        command.Parameters.AddWithValue("$id", userId.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var settings = options.CurrentValue;
        return new ReferralStats(code, reader.GetInt32(0), reader.GetInt32(1), settings.ReferrerCredits, settings.InviteeCredits);
    }

    public async Task<string> GetOrCreateCodeAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using (var read = connection.CreateCommand())
        {
            read.CommandText = "SELECT referral_code FROM users WHERE id = $id";
            read.Parameters.AddWithValue("$id", userId.ToString());
            if (await read.ExecuteScalarAsync(cancellationToken) is string existing && existing.Length > 0)
            {
                return existing;
            }
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var code = RandomNumberGenerator.GetString(Alphabet, 7);
            await using var write = connection.CreateCommand();
            write.CommandText = """
                UPDATE users SET referral_code = $code
                WHERE id = $id AND referral_code IS NULL
                  AND NOT EXISTS (SELECT 1 FROM users WHERE referral_code = $code)
                  AND NOT EXISTS (SELECT 1 FROM partners WHERE code = $code)
                """;
            write.Parameters.AddWithValue("$code", code);
            write.Parameters.AddWithValue("$id", userId.ToString());
            if (await write.ExecuteNonQueryAsync(cancellationToken) == 1)
            {
                return code;
            }

            // Another request may have set a code first: use that one.
            await using var reread = connection.CreateCommand();
            reread.CommandText = "SELECT referral_code FROM users WHERE id = $id";
            reread.Parameters.AddWithValue("$id", userId.ToString());
            if (await reread.ExecuteScalarAsync(cancellationToken) is string current && current.Length > 0)
            {
                return current;
            }
        }

        throw new InvalidOperationException("Could not create a referral code.");
    }

    /// <summary>Links a just-created account to the inviter whose code came in the referral cookie.</summary>
    public async Task AttachFromCookieAsync(HttpContext context, Guid newUserId, CancellationToken cancellationToken)
    {
        var code = Normalize(context.Request.Cookies[CookieName]);
        context.Response.Cookies.Delete(CookieName);
        if (code is null)
        {
            return;
        }

        try
        {
            await using var connection = database.OpenConnection();
            // A partner's (sales) link: the account is the partner's, and no friend bonus is given.
            if (await PartnerService.AttachAsync(connection, code, newUserId, cancellationToken))
            {
                return;
            }

            await using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE users SET referred_by = (SELECT id FROM users WHERE referral_code = $code)
                WHERE id = $id AND referred_by IS NULL
                  AND EXISTS (SELECT 1 FROM users WHERE referral_code = $code AND id <> $id)
                """;
            command.Parameters.AddWithValue("$code", code);
            command.Parameters.AddWithValue("$id", newUserId.ToString());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // A broken invite must not block the sign-up.
            logger.LogWarning(exception, "Could not link new user {UserId} to referral code.", newUserId);
        }
    }

    /// <summary>
    /// After a confirmed payment: if this was the invited user's first real top-up of at least the minimum,
    /// both sides get their credits. Safe to call any number of times; the reward is given once.
    /// </summary>
    public async Task RewardAfterPaymentAsync(string clientId, CancellationToken cancellationToken)
    {
        if (UserIdFromClientId(clientId) is not { } userId)
        {
            return;
        }

        var settings = options.CurrentValue;
        try
        {
            string? referrer;
            await using (var connection = database.OpenConnection())
            {
                await using (var read = connection.CreateCommand())
                {
                    read.CommandText = """
                        SELECT referred_by FROM users WHERE id = $id AND referred_by IS NOT NULL AND referral_rewarded_at IS NULL
                        """;
                    read.Parameters.AddWithValue("$id", userId.ToString());
                    referrer = await read.ExecuteScalarAsync(cancellationToken) as string;
                }

                if (referrer is null || await PaidCreditsAsync(connection, clientId, cancellationToken) < settings.MinPaymentCredits)
                {
                    return;
                }

                // Claim the reward first: of two payments confirmed at once, only one gets past this.
                await using var claim = connection.CreateCommand();
                claim.CommandText = "UPDATE users SET referral_rewarded_at = $now WHERE id = $id AND referral_rewarded_at IS NULL";
                claim.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
                claim.Parameters.AddWithValue("$id", userId.ToString());
                if (await claim.ExecuteNonQueryAsync(cancellationToken) != 1)
                {
                    return;
                }
            }

            if (settings.InviteeCredits > 0)
            {
                await billing.CreditBalanceAsync(clientId, settings.InviteeCredits, cancellationToken);
            }

            if (settings.ReferrerCredits > 0 && Guid.TryParse(referrer, out var referrerId))
            {
                await billing.CreditBalanceAsync($"user-{referrerId:N}", settings.ReferrerCredits, cancellationToken);
            }

            logger.LogInformation("Referral reward: invited {UserId} +{Invitee}, inviter {Referrer} +{Inviter}.",
                userId, settings.InviteeCredits, referrer, settings.ReferrerCredits);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Referral reward failed for {ClientId}.", clientId);
        }
    }

    // Generated codes use only Alphabet; a partner's code is chosen by hand and may use any Latin letter or digit.
    public static string? Normalize(string? code)
    {
        var text = (code ?? "").Trim().ToUpperInvariant();
        return text.Length is >= 4 and <= 16 && text.All(character => character is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) ? text : null;
    }

    private static Guid? UserIdFromClientId(string clientId) =>
        clientId.StartsWith("user-", StringComparison.Ordinal) && Guid.TryParseExact(clientId[5..], "N", out var id) ? id : null;

    // Credits bought with real money and confirmed: card payments and TON or USDT transfers.
    private static async Task<decimal> PaidCreditsAsync(Microsoft.Data.Sqlite.SqliteConnection connection, string clientId, CancellationToken cancellationToken)
    {
        var total = 0m;
        foreach (var sql in new[]
                 {
                     "SELECT credits_amount FROM stripe_payments WHERE client_id = $client AND status = 'Confirmed'",
                     "SELECT credits_amount FROM ton_payments WHERE client_id = $client AND COALESCE(status, 'Confirmed') = 'Confirmed'"
                 })
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$client", clientId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (decimal.TryParse(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out var credits))
                {
                    total += credits;
                }
            }
        }

        return total;
    }
}
