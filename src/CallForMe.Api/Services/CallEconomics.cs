using System.Globalization;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// One finished call in money: what the user was charged and what it cost us, item by item.
/// Each cost says whether it is the provider's own figure, counted tokens, or a per-minute rate.
/// </summary>
public sealed record CallMoney(
    string CallId,
    string? UserId,
    DateOnly Day,
    bool Trial,
    decimal Charged,
    decimal TwilioVoice,
    /// <summary>The line is priced by Twilio itself: its price for the call, or its price list for the exact route.</summary>
    bool TwilioVoiceActual,
    decimal TwilioRelay,
    decimal Gemini,
    decimal TextAi,
    /// <summary>No token record for this Gemini call: Gemini is Google's per-minute price, an upper estimate.</summary>
    bool GeminiEstimated = false)
{
    public decimal Cost => TwilioVoice + TwilioRelay + Gemini + TextAi;
    public decimal Margin => Charged - Cost;
}

public sealed record EconomicsDay(
    DateOnly Day,
    int Calls,
    decimal Charged,
    decimal TwilioVoice,
    decimal TwilioRelay,
    decimal Gemini,
    decimal TextAi,
    decimal OtherAi,
    decimal? TwilioBilled,
    decimal Revenue,
    decimal StripeFees);

public sealed record EconomicsReport(
    DateOnly From,
    DateOnly To,
    decimal Revenue,
    int Payments,
    decimal StripeFees,
    int PaymentsWithoutFee,
    int Calls,
    int TrialCalls,
    decimal Charged,
    decimal TwilioVoice,
    decimal TwilioVoiceTariff,
    int CallsWithTariffVoice,
    decimal TwilioRelay,
    decimal Gemini,
    decimal TextAi,
    decimal OtherAi,
    decimal CallCost,
    decimal CallMargin,
    decimal? TwilioBilled,
    decimal? TwilioBilledCalls,
    decimal? TwilioBilledNumbers,
    IReadOnlyList<TwilioCategory> TwilioCategories,
    IReadOnlyList<EconomicsDay> Days,
    CostOptions Prices,
    /// <summary>The admin's own calls: left out of every figure above, but still paid for (cash out includes them).</summary>
    AdminCalls Admin,
    /// <summary>
    /// The part of Charged covered by real money: each client's calls times the share of everything they ever spent
    /// that their real top-ups cover (as for partners). The rest was paid with bonus and promo credits.
    /// </summary>
    decimal ChargedPaid,
    decimal ChargedBonus,
    /// <summary>Real money taken for calls minus what those same calls cost (the real-money share of each call).</summary>
    decimal CallMarginPaid,
    /// <summary>
    /// What calls paid with bonus/promo credits and trial calls cost us: marketing spend, not a loss on the margin.
    /// </summary>
    decimal PromoCost,
    /// <summary>The admin's own top-ups (tests): left out of revenue.</summary>
    decimal AdminPaid,
    /// <summary>Gemini calls with no token record, priced by Google's per-minute rate (an upper estimate).</summary>
    int CallsWithGeminiEstimate);

public sealed record AdminCalls(int Calls, decimal Charged, decimal Cost, decimal TwilioVoice, decimal TwilioRelay, decimal Gemini, decimal TextAi);

public sealed record TwilioCategory(string Category, decimal Usage, string? Unit, decimal Amount);

public sealed class CallEconomics(SqliteDatabase database, CallCostLedger ledger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// What a call is charged, the way the minute billing charges it: each started minute of an answered call at the
    /// destination's price. An unanswered call is refunded; a trial call is free.
    /// </summary>
    public static decimal ChargedFor(string phone, bool answered, long seconds, bool trial) =>
        !answered || trial ? 0m : CallPricing.ChargeForSeconds(phone, seconds);

    private static long StartedMinutes(long seconds) => Math.Max(1L, (seconds + 59) / 60);

    public Task<IReadOnlyList<CallMoney>> ForUsersAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken) =>
        userIds.Count == 0
            ? Task.FromResult<IReadOnlyList<CallMoney>>([])
            : LoadAsync($"user_id IN ({string.Join(",", userIds.Select((_, index) => $"$u{index}"))})",
                command =>
                {
                    var index = 0;
                    foreach (var id in userIds)
                    {
                        command.Parameters.AddWithValue($"$u{index++}", id);
                    }
                }, cancellationToken);

    public Task<IReadOnlyList<CallMoney>> BetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        LoadAsync("completed_at >= $from AND completed_at < $to", command =>
        {
            command.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$to", to.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }, cancellationToken);

    private async Task<IReadOnlyList<CallMoney>> LoadAsync(string where, Action<Microsoft.Data.Sqlite.SqliteCommand> bind, CancellationToken cancellationToken)
    {
        var rows = new List<(string Id, string? User, string Phone, bool Answered, long Seconds, bool Trial, string? Engine, DateOnly Day, string? BillingJson, int? FreeSeconds, long? Duration)>();
        await using (var connection = database.OpenConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"""
                SELECT id, user_id, phone_number, answered_at, COALESCE(billed_seconds, duration_seconds, 0), test_mode, engine, completed_at, billing_json, free_seconds, duration_seconds
                FROM calls WHERE completed_at IS NOT NULL AND ({where})
                """;
            bind(command);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add((
                    reader.GetString(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.GetString(2),
                    !reader.IsDBNull(3),
                    reader.GetInt64(4),
                    !reader.IsDBNull(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    DateOnly.FromDateTime(DateTimeOffset.Parse(reader.GetString(7), CultureInfo.InvariantCulture).UtcDateTime),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.IsDBNull(9) ? null : reader.GetInt32(9),
                    reader.IsDBNull(10) ? null : reader.GetInt64(10)));
            }
        }

        var items = await ledger.ForCallsAsync(rows.Select(row => row.Id).ToList(), cancellationToken);
        var prices = ledger.Prices;
        var result = new List<CallMoney>(rows.Count);
        foreach (var row in rows)
        {
            var costs = items.TryGetValue(row.Id, out var list) ? list : [];
            decimal Sum(string component) => costs.Where(item => item.Component == component).Sum(item => item.Amount);
            var minutes = row.Answered ? StartedMinutes(row.Seconds) : 0;

            // The line: Twilio's own price when it gave one; otherwise its per-minute rate for the destination.
            // Then the route's price list times Twilio's minutes; only before the sweep has run, our own rate table.
            var actualVoice = costs.FirstOrDefault(item => item.Component == CostComponents.TwilioVoice && item.Source == CostSources.Actual)
                ?? costs.FirstOrDefault(item => item.Component == CostComponents.TwilioVoice && item.Source == CostSources.PriceList);
            var voice = actualVoice?.Amount ?? (row.Answered ? minutes * VoiceRate(row.BillingJson) : 0m);
            // Twilio's part beyond the line, per started minute of an answered call: ConversationRelay on the text
            // engine, a Media Stream on Gemini Live.
            var relay = !row.Answered ? 0m
                : string.Equals(row.Engine, CallEngineOptions.GeminiLive, StringComparison.Ordinal)
                    ? minutes * prices.MediaStreamPerMinute
                    : minutes * prices.RelayPerMinute;
            // Tokens from Gemini itself; a Gemini call with none recorded (older calls) gets the per-minute estimate.
            var geminiRecorded = costs.Any(item => item.Component == CostComponents.Gemini);
            var geminiEstimated = !geminiRecorded && row.Answered && string.Equals(row.Engine, CallEngineOptions.GeminiLive, StringComparison.Ordinal);
            var gemini = geminiEstimated
                ? minutes * (prices.GeminiAudioInputPerMinute + prices.GeminiAudioOutputPerMinute)
                : Sum(CostComponents.Gemini);
            result.Add(new CallMoney(
                row.Id,
                row.User,
                row.Day,
                row.Trial,
                // An account's free first call is charged only for what ran past its free seconds.
                row.FreeSeconds is > 0
                    ? ChargedFor(row.Phone, row.Answered, CallPricing.BillableSeconds(row.Duration ?? row.Seconds, row.FreeSeconds), row.Trial)
                    : ChargedFor(row.Phone, row.Answered, row.Seconds, row.Trial),
                Math.Round(voice, 4),
                actualVoice is not null || !row.Answered,
                relay,
                Math.Round(gemini, 4),
                Math.Round(Sum(CostComponents.TextAi), 4),
                geminiEstimated));
        }

        return result;
    }

    private static decimal VoiceRate(string? billingJson)
    {
        if (string.IsNullOrWhiteSpace(billingJson))
        {
            return 0m;
        }

        try
        {
            return JsonSerializer.Deserialize<CallBilling>(billingJson, Json)?.TwilioVoiceRatePerMinute ?? 0m;
        }
        catch (JsonException)
        {
            return 0m;
        }
    }

    /// <summary>Money in, money out and what is left, for the days from..to (UTC), with Twilio's own bill to check against.</summary>
    public async Task<EconomicsReport> ReportAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var all = await BetweenAsync(from, to, cancellationToken);
        var fromText = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toText = to.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var payments = new List<(DateOnly Day, decimal Amount, decimal? Fee, string Client)>();
        var otherAi = new Dictionary<DateOnly, decimal>();
        var twilio = new List<(DateOnly Day, string Category, decimal Usage, string? Unit, decimal Amount)>();
        await using (var connection = database.OpenConnection())
        {
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    SELECT COALESCE(confirmed_at, created_at), credits_amount, fee_usd, client_id FROM stripe_payments
                    WHERE status = 'Confirmed' AND COALESCE(confirmed_at, created_at) >= $from AND COALESCE(confirmed_at, created_at) < $to
                    UNION ALL
                    SELECT COALESCE(confirmed_at, received_at, created_at), credits_amount, '0', client_id FROM ton_payments
                    WHERE COALESCE(status, 'Confirmed') = 'Confirmed'
                      AND COALESCE(confirmed_at, received_at, created_at) >= $from AND COALESCE(confirmed_at, received_at, created_at) < $to
                    """;
                command.Parameters.AddWithValue("$from", fromText);
                command.Parameters.AddWithValue("$to", toText);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    payments.Add((
                        DateOnly.FromDateTime(DateTimeOffset.Parse(reader.GetString(0), CultureInfo.InvariantCulture).UtcDateTime),
                        Money(reader.GetValue(1)) ?? 0m,
                        reader.IsDBNull(2) ? null : Money(reader.GetValue(2)),
                        reader.GetString(3)));
                }
            }

            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT call_id, amount FROM call_costs WHERE call_id >= $from AND call_id < $to";
                command.Parameters.AddWithValue("$from", "other:" + fromText);
                command.Parameters.AddWithValue("$to", "other:" + toText);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    var day = DateOnly.ParseExact(reader.GetString(0)["other:".Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    otherAi[day] = otherAi.GetValueOrDefault(day) + (decimal)reader.GetDouble(1);
                }
            }

            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT day, category, usage, usage_unit, amount FROM provider_daily_costs WHERE provider = 'twilio' AND day >= $from AND day < $to";
                command.Parameters.AddWithValue("$from", fromText);
                command.Parameters.AddWithValue("$to", toText);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    twilio.Add((
                        DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                        reader.GetString(1),
                        (decimal)reader.GetDouble(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        (decimal)reader.GetDouble(4)));
                }
            }
        }

        // The admin's own calls are tests, not business: shown apart.
        var adminIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var connection = database.OpenConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id FROM users WHERE lower(username) = 'admin'";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                adminIds.Add(reader.GetString(0));
            }
        }

        bool IsAdmin(CallMoney call) => call.UserId is not null && adminIds.Contains(call.UserId);
        var adminClients = adminIds.Select(id => Guid.TryParse(id, out var guid) ? $"user-{guid:N}" : id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var adminPaid = payments.Where(payment => adminClients.Contains(payment.Client)).Sum(payment => payment.Amount);
        payments = payments.Where(payment => !adminClients.Contains(payment.Client)).ToList();
        var calls = all.Where(call => !IsAdmin(call)).ToList();
        var admin = all.Where(IsAdmin).ToList();

        // How much of each client's spending real money covers, over all their history.
        var clientIds = calls.Where(call => call.UserId is not null).Select(call => call.UserId!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var paidShare = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (clientIds.Count > 0)
        {
            var paidBy = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            await using (var connection = database.OpenConnection())
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    SELECT client_id, credits_amount FROM stripe_payments WHERE status = 'Confirmed'
                    UNION ALL
                    SELECT client_id, credits_amount FROM ton_payments WHERE COALESCE(status, 'Confirmed') = 'Confirmed'
                    """;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    var client = reader.GetString(0);
                    paidBy[client] = paidBy.GetValueOrDefault(client) + (Money(reader.GetValue(1)) ?? 0m);
                }
            }

            var spentBy = (await ForUsersAsync(clientIds, cancellationToken))
                .Where(call => !call.Trial)
                .GroupBy(call => call.UserId!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Sum(call => call.Charged), StringComparer.OrdinalIgnoreCase);
            foreach (var id in clientIds)
            {
                var paid = Guid.TryParse(id, out var guid) ? paidBy.GetValueOrDefault($"user-{guid:N}") : 0m;
                var spent = spentBy.GetValueOrDefault(id);
                paidShare[id] = spent <= 0 || paid <= 0 ? 0m : Math.Min(1m, paid / spent);
            }
        }

        // A trial call is free, so it is promotion whoever makes it.
        decimal ShareOf(CallMoney call) => call.Trial || call.UserId is null ? 0m : paidShare.GetValueOrDefault(call.UserId);
        var chargedPaid = Math.Round(calls.Sum(call => call.Charged * ShareOf(call)), 2, MidpointRounding.AwayFromZero);
        var costPaid = calls.Sum(call => call.Cost * ShareOf(call));
        var promoCost = calls.Sum(call => call.Cost) - costPaid;
        var chargedAll = calls.Sum(call => call.Charged);

        // Twilio's categories nest ("calls" holds "calls-outbound"); "totalprice" is the whole bill of the day.
        var haveTwilio = twilio.Count > 0;
        decimal? Billed(Func<string, bool> category) => haveTwilio ? twilio.Where(row => category(row.Category)).Sum(row => row.Amount) : null;
        var days = new List<EconomicsDay>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var today = calls.Where(call => call.Day == day).ToList();
            var paid = payments.Where(payment => payment.Day == day).ToList();
            days.Add(new EconomicsDay(
                day,
                today.Count,
                today.Sum(call => call.Charged),
                today.Sum(call => call.TwilioVoice),
                today.Sum(call => call.TwilioRelay),
                today.Sum(call => call.Gemini),
                today.Sum(call => call.TextAi),
                Math.Round(otherAi.GetValueOrDefault(day), 4),
                haveTwilio ? twilio.Where(row => row.Day == day && row.Category == "totalprice").Sum(row => row.Amount) : null,
                paid.Sum(payment => payment.Amount),
                paid.Sum(payment => payment.Fee ?? 0m)));
        }

        var callCost = calls.Sum(call => call.Cost);
        return new EconomicsReport(
            from,
            to,
            payments.Sum(payment => payment.Amount),
            payments.Count,
            payments.Sum(payment => payment.Fee ?? 0m),
            payments.Count(payment => payment.Fee is null),
            calls.Count,
            calls.Count(call => call.Trial),
            calls.Sum(call => call.Charged),
            calls.Sum(call => call.TwilioVoice),
            calls.Where(call => !call.TwilioVoiceActual).Sum(call => call.TwilioVoice),
            calls.Count(call => !call.TwilioVoiceActual),
            calls.Sum(call => call.TwilioRelay),
            calls.Sum(call => call.Gemini),
            calls.Sum(call => call.TextAi),
            Math.Round(otherAi.Values.Sum(), 4),
            callCost,
            calls.Sum(call => call.Charged) - callCost,
            Billed(category => category == "totalprice"),
            // "calls" is every call item of the bill, ConversationRelay included.
            Billed(category => category == "calls"),
            Billed(category => category == "phonenumbers"),
            twilio.Where(row => row.Category != "totalprice")
                .GroupBy(row => row.Category)
                .Select(group => new TwilioCategory(group.Key, group.Sum(row => row.Usage), group.First().Unit, group.Sum(row => row.Amount)))
                .Where(category => category.Amount != 0)
                .OrderByDescending(category => category.Amount)
                .ToList(),
            days,
            ledger.Prices,
            new AdminCalls(
                admin.Count,
                admin.Sum(call => call.Charged),
                admin.Sum(call => call.Cost),
                admin.Sum(call => call.TwilioVoice),
                admin.Sum(call => call.TwilioRelay),
                admin.Sum(call => call.Gemini),
                admin.Sum(call => call.TextAi)),
            chargedPaid,
            chargedAll - chargedPaid,
            Math.Round(chargedPaid - costPaid, 4),
            Math.Round(promoCost, 4),
            adminPaid,
            calls.Count(call => call.GeminiEstimated));
    }

    private static decimal? Money(object? value) =>
        decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : null;
}
