using System.Globalization;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// Collects what providers say we really paid, once they know it:
/// Twilio's price of each call (it is often set hours later, or never), Twilio's bill per day and category,
/// and Stripe's fee for each card payment.
/// </summary>
public sealed class CostSweepService(
    IServiceScopeFactory scopes,
    SqliteDatabase database,
    CallCostLedger ledger,
    ICallRepository calls,
    CallBillingService billing,
    IOptionsMonitor<StripePaymentsOptions> stripe,
    ILogger<CostSweepService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan UsageInterval = TimeSpan.FromHours(6);
    private DateTimeOffset _usageFetchedAt = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync(stoppingToken);
            await Task.Delay(Interval, stoppingToken);
        }
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken, bool force = false)
    {
        using var scope = scopes.CreateScope();
        var twilio = scope.ServiceProvider.GetRequiredService<TwilioCallService>();
        await Guard("Twilio call prices", () => CallPricesAsync(twilio, cancellationToken));
        if (force || DateTimeOffset.UtcNow - _usageFetchedAt > UsageInterval)
        {
            await Guard("Twilio daily usage", () => DailyUsageAsync(twilio, cancellationToken));
        }

        if (stripe.CurrentValue.IsConfigured)
        {
            var client = scope.ServiceProvider.GetRequiredService<StripeCheckoutClient>();
            await Guard("Stripe fees", () => StripeFeesAsync(client, cancellationToken));
        }
    }

    private async Task Guard(string what, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Cost sweep: {What} failed.", what);
        }
    }

    // Finished calls of the last 14 days without Twilio's own price yet. Twilio often leaves a call's price empty
    // for good, so meanwhile the line is priced from Twilio's price list for the exact route (our number to theirs)
    // and the minutes Twilio reports; a price Twilio sets later replaces it.
    private async Task CallPricesAsync(TwilioCallService twilio, CancellationToken cancellationToken)
    {
        if (!twilio.IsConfigured)
        {
            return;
        }

        var pending = new List<(Guid Id, string Sid, bool Priced)>();
        await using (var connection = database.OpenConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT c.id, c.twilio_call_sid,
                    EXISTS (SELECT 1 FROM call_costs k WHERE k.call_id = c.id AND k.component = 'twilio_voice' AND k.source = 'price_list')
                FROM calls c
                WHERE c.twilio_call_sid IS NOT NULL AND c.twilio_call_sid <> '' AND c.completed_at IS NOT NULL
                  AND c.completed_at >= $since
                  AND NOT EXISTS (SELECT 1 FROM call_costs k WHERE k.call_id = c.id AND k.component = 'twilio_voice' AND k.source = 'actual')
                ORDER BY c.completed_at DESC LIMIT 60
                """;
            command.Parameters.AddWithValue("$since", DateTimeOffset.UtcNow.AddDays(-14).ToString("O"));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                pending.Add((Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetInt64(2) == 1));
            }
        }

        var rates = new Dictionary<(string, string), decimal?>();
        foreach (var (id, sid, priced) in pending)
        {
            var record = await twilio.GetCallRecordAsync(sid, cancellationToken);
            if (record is null)
            {
                continue;
            }

            if (record.Price is { } price)
            {
                await ledger.SetAsync(id, CostComponents.TwilioVoice, price, CostSources.Actual,
                    $"Twilio price {price.ToString(CultureInfo.InvariantCulture)} {record.PriceUnit}, {record.DurationSeconds}s", cancellationToken);
                await calls.MutateAsync(id, stored =>
                {
                    stored.Billing = billing.ApplyTwilioActualCost(stored, new TwilioCallCost(price, record.PriceUnit, record.DurationSeconds.ToString(CultureInfo.InvariantCulture), record.Status));
                    stored.UpdatedAt = DateTimeOffset.UtcNow;
                }, cancellationToken);
                continue;
            }

            if (priced || !record.To.StartsWith('+'))
            {
                continue;
            }

            // Twilio bills a call that connected per started minute; one that did not connect costs nothing.
            var minutes = record.DurationSeconds <= 0 ? 0 : (record.DurationSeconds + 59) / 60;
            var key = (record.From, record.To);
            if (!rates.TryGetValue(key, out var rate))
            {
                rates[key] = rate = await twilio.GetOutboundRateAsync(record.From, record.To, cancellationToken);
            }

            if (rate is null)
            {
                continue;
            }

            await ledger.SetAsync(id, CostComponents.TwilioVoice, minutes * rate.Value, CostSources.PriceList,
                string.Create(CultureInfo.InvariantCulture, $"{minutes} min × {rate} USD (Twilio price list, {Mask(record.From)} → {Mask(record.To)}), {record.DurationSeconds}s"),
                cancellationToken);
        }
    }

    // Enough of a number to see the route, not the whole number.
    private static string Mask(string number) => number.Length > 6 ? number[..5] + "…" : number;

    // The last 45 days of Twilio's bill, day by day: usage records are revised for a while, so they are rewritten.
    private async Task DailyUsageAsync(TwilioCallService twilio, CancellationToken cancellationToken)
    {
        if (!twilio.IsConfigured)
        {
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var records = await twilio.GetDailyUsageAsync(today.AddDays(-45), today, cancellationToken);
        await using var connection = database.OpenConnection();
        await using var transaction = connection.BeginTransaction();
        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM provider_daily_costs WHERE provider = 'twilio' AND day >= $from";
            clear.Parameters.AddWithValue("$from", today.AddDays(-45).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var record in records)
        {
            await using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT OR REPLACE INTO provider_daily_costs (provider, day, category, usage, usage_unit, amount, updated_at)
                VALUES ('twilio', $day, $category, $usage, $unit, $amount, $now)
                """;
            insert.Parameters.AddWithValue("$day", record.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            insert.Parameters.AddWithValue("$category", record.Category);
            insert.Parameters.AddWithValue("$usage", (double)record.Usage);
            insert.Parameters.AddWithValue("$unit", (object?)record.UsageUnit ?? DBNull.Value);
            insert.Parameters.AddWithValue("$amount", (double)record.Price);
            insert.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        _usageFetchedAt = DateTimeOffset.UtcNow;
    }

    // Confirmed card payments of the last 60 days without Stripe's fee yet.
    private async Task StripeFeesAsync(StripeCheckoutClient client, CancellationToken cancellationToken)
    {
        var pending = new List<(string SessionId, decimal Credits)>();
        await using (var connection = database.OpenConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT session_id, credits_amount FROM stripe_payments
                WHERE status = 'Confirmed' AND fee_usd IS NULL AND COALESCE(confirmed_at, created_at) >= $since
                ORDER BY created_at DESC LIMIT 40
                """;
            command.Parameters.AddWithValue("$since", DateTimeOffset.UtcNow.AddDays(-60).ToString("O"));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (decimal.TryParse(Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out var credits))
                {
                    pending.Add((reader.GetString(0), credits));
                }
            }
        }

        foreach (var (sessionId, credits) in pending)
        {
            if (await client.GetFeeShareAsync(sessionId, cancellationToken) is not { } share)
            {
                continue;
            }

            await using var connection = database.OpenConnection();
            await using var update = connection.CreateCommand();
            update.CommandText = "UPDATE stripe_payments SET fee_usd = $fee WHERE session_id = $session";
            update.Parameters.AddWithValue("$fee", Math.Round(credits * share, 4).ToString(CultureInfo.InvariantCulture));
            update.Parameters.AddWithValue("$session", sessionId);
            await update.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
