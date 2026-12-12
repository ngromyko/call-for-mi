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
    bool GeminiEstimated = false,
    /// <summary>When the call ended: orders a client's calls against their top-ups.</summary>
    DateTimeOffset CompletedAt = default,
    /// <summary>The part of the call's time that was the account's free first call (0..1): free to the client.</summary>
    decimal FreeShare = 0m)
{
    public decimal Cost => TwilioVoice + TwilioRelay + Gemini + TextAi;
    public decimal Margin => Charged - Cost;
}

/// <summary>
/// One top-up of real money: by card (Stripe) or crypto (TON, USDT). Amount and Currency are what the client paid;
/// Credits are what it bought, 1 credit = 1 USD. Fee is Stripe's fee in USD (fee_usd): null while Stripe has not
/// settled it, and always null for crypto, where no fee is recorded. Used is how much of it calls have spent so far.
/// </summary>
public sealed record CustomerPayment(
    string Id,
    string Method,
    DateTimeOffset At,
    string Currency,
    decimal? Amount,
    decimal Credits,
    decimal? Fee,
    decimal Used = 0m);

/// <summary>
/// One call of a paying client, split by who paid for it. Used: credits of it taken from the client's real money.
/// Cost: what that paid part cost us. Fee: the payment fee on those credits. Promo: the rest of the call's cost
/// (free first-call time, bonus or promo credits, a trial, a call before the first top-up, an unanswered call).
/// </summary>
public sealed record CallShare(string CallId, DateOnly Day, decimal Used, decimal Cost, decimal Fee, decimal Promo, bool Estimated)
{
    public decimal Earned => Used - Cost - Fee;
}

/// <summary>
/// A paying client, all time: what they paid, what their calls spent of it, what those calls cost us, the payment
/// fee on the spent part, what we earned on it, and what we still owe them in calls (their balance now).
/// </summary>
public sealed record CustomerMoney(
    string ClientId,
    string Label,
    DateTimeOffset FirstPaid,
    IReadOnlyList<CustomerPayment> Payments,
    decimal Received,
    decimal Fees,
    /// <summary>Card payments whose Stripe fee is not known yet.</summary>
    int FeesPending,
    /// <summary>Crypto payments: no fee is recorded for them.</summary>
    int FeesNoData,
    int PaidCalls,
    decimal Used,
    decimal UsedCost,
    /// <summary>Paid calls whose cost is partly an estimate (Twilio's rate before its price, Gemini without tokens).</summary>
    int EstimatedCalls,
    decimal FeeOnUsed,
    decimal Earned,
    /// <summary>Paid credits not spent yet: Received minus Used.</summary>
    decimal PaidLeft,
    /// <summary>The client's balance now (paid and bonus credits): what we still owe them in calls. Null: no balance row.</summary>
    decimal? Balance,
    /// <summary>The cost of this client's calls that their real money did not cover.</summary>
    decimal PromoCost);

/// <summary>
/// What the business made over the period, in parts that do not mix:
/// customer money (received, fees, spent on calls, the cost of those calls, earned, still owed),
/// promotion (calls nobody paid for), fixed costs (phone numbers, from Twilio's bill), the admin's own calls
/// and AI outside calls. Profit = Earned − PromoCost − PhoneNumbers − AdminCost − OtherAi.
/// </summary>
public sealed record ProfitSummary(
    decimal Received,
    int Payments,
    decimal Fees,
    int FeesPending,
    int FeesNoData,
    decimal Used,
    int PaidCalls,
    decimal UsedCost,
    decimal FeeOnUsed,
    decimal Earned,
    /// <summary>Balances of paying clients now (all time, not the period).</summary>
    decimal StillOwed,
    /// <summary>Of StillOwed, paid credits not spent yet.</summary>
    decimal StillOwedPaid,
    decimal PromoCost,
    int PromoCalls,
    /// <summary>Phone numbers rental by Twilio's bill ("phonenumbers"); null while the bill is not loaded.</summary>
    decimal? PhoneNumbers,
    decimal AdminCost,
    int AdminCalls,
    decimal OtherAi,
    decimal Profit);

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
    int CallsWithGeminiEstimate,
    /// <summary>Profit over the period, its parts kept apart (see ProfitSummary).</summary>
    ProfitSummary Profit,
    /// <summary>Every paying client, all time, the most recent top-up first.</summary>
    IReadOnlyList<CustomerMoney> Customers);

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
        var rows = new List<(string Id, string? User, string Phone, bool Answered, long Seconds, bool Trial, string? Engine, DateTimeOffset CompletedAt, string? BillingJson, int? FreeSeconds, long? Duration)>();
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
                    DateTimeOffset.Parse(reader.GetString(7), CultureInfo.InvariantCulture),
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
            // The free first call: the share of its time that was free, so that part of its cost is promotion.
            var total = row.Duration ?? row.Seconds;
            var freeShare = row.FreeSeconds is > 0 && row.Answered
                ? total <= 0 ? 1m : Math.Min(1m, (decimal)row.FreeSeconds.Value / total)
                : 0m;
            result.Add(new CallMoney(
                row.Id,
                row.User,
                DateOnly.FromDateTime(row.CompletedAt.UtcDateTime),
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
                geminiEstimated,
                row.CompletedAt,
                freeShare));
        }

        return result;
    }

    /// <summary>
    /// Splits one client's calls between their real money and everything else. From the first top-up on, a call's
    /// charge is taken from paid credits first, oldest top-up first, as far as the top-ups made before the call
    /// ended reach; what is left of the charge was paid with bonus or promo credits. The paid part carries its share
    /// of the call's cost (less the free first-call time) and of the payment fee; the rest of the cost is promotion.
    /// </summary>
    public static (IReadOnlyList<CustomerPayment> Payments, IReadOnlyList<CallShare> Calls) Allocate(
        IReadOnlyList<CustomerPayment> payments, IEnumerable<CallMoney> calls)
    {
        var ordered = payments.OrderBy(payment => payment.At).ToList();
        var used = new decimal[ordered.Count];
        var shares = new List<CallShare>();
        var arrived = 0;
        var oldest = 0;
        foreach (var call in calls.OrderBy(call => call.CompletedAt))
        {
            while (arrived < ordered.Count && ordered[arrived].At <= call.CompletedAt)
            {
                arrived++;
            }

            var want = call.Charged;
            var take = 0m;
            var fee = 0m;
            while (want > 0 && oldest < arrived)
            {
                var payment = ordered[oldest];
                var left = payment.Credits - used[oldest];
                if (left <= 0)
                {
                    oldest++;
                    continue;
                }

                var part = Math.Min(left, want);
                used[oldest] += part;
                take += part;
                want -= part;
                if (payment.Fee is { } paymentFee && payment.Credits > 0)
                {
                    fee += paymentFee * part / payment.Credits;
                }
            }

            var cost = Math.Round(call.Cost, 4);
            var paidCost = call.Charged > 0 ? Math.Round(cost * (1m - call.FreeShare) * take / call.Charged, 4) : 0m;
            shares.Add(new CallShare(
                call.CallId,
                call.Day,
                take,
                paidCost,
                Math.Round(fee, 4),
                cost - paidCost,
                !call.TwilioVoiceActual || call.GeminiEstimated));
        }

        return (ordered.Select((payment, index) => payment with { Used = used[index] }).ToList(), shares);
    }

    /// <summary>Every client who paid real money (the admin left out), all time, with their calls split by Allocate.</summary>
    private async Task<(IReadOnlyList<CustomerMoney> Customers, IReadOnlyDictionary<string, CallShare> Shares)> CustomersAsync(
        IReadOnlySet<string> adminClients, CancellationToken cancellationToken)
    {
        var byClient = new Dictionary<string, List<CustomerPayment>>(StringComparer.OrdinalIgnoreCase);
        await using (var connection = database.OpenConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT 'card', id, client_id, COALESCE(confirmed_at, created_at), currency, amount_minor, credits_amount, fee_usd FROM stripe_payments
                WHERE status = 'Confirmed'
                UNION ALL
                SELECT 'crypto', id, client_id, COALESCE(confirmed_at, received_at, created_at), asset_currency, ton_amount, credits_amount, NULL FROM ton_payments
                WHERE COALESCE(status, 'Confirmed') = 'Confirmed'
                """;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var client = reader.GetString(2);
                if (adminClients.Contains(client))
                {
                    continue;
                }

                var card = reader.GetString(0) == "card";
                var amount = Money(reader.GetValue(5));
                var payment = new CustomerPayment(
                    reader.GetString(1),
                    reader.GetString(0),
                    DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
                    reader.IsDBNull(4) ? (card ? "" : "TON") : reader.GetString(4).ToUpperInvariant(),
                    card ? amount / 100m : amount,
                    Money(reader.GetValue(6)) ?? 0m,
                    reader.IsDBNull(7) ? null : Money(reader.GetValue(7)));
                if (!byClient.TryGetValue(client, out var list))
                {
                    byClient[client] = list = [];
                }

                list.Add(payment);
            }
        }

        // Balances are kept per client ("user-{id:N}"); calls per user id.
        var users = new Dictionary<string, (string UserId, string Label)>(StringComparer.OrdinalIgnoreCase);
        var balances = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var clients = byClient.Keys.ToList();
        if (clients.Count > 0)
        {
            await using var connection = database.OpenConnection();
            var ids = clients
                .Select(client => client.StartsWith("user-", StringComparison.Ordinal) && Guid.TryParseExact(client[5..], "N", out var guid) ? guid.ToString() : null)
                .Where(id => id is not null)
                .ToList();
            if (ids.Count > 0)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = $"SELECT id, username, display_name FROM users WHERE lower(id) IN ({string.Join(",", ids.Select((_, index) => $"$u{index}"))})";
                for (var index = 0; index < ids.Count; index++)
                {
                    command.Parameters.AddWithValue($"$u{index}", ids[index]);
                }

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    var id = reader.GetString(0);
                    var name = reader.GetString(1);
                    var display = reader.IsDBNull(2) ? null : reader.GetString(2);
                    users[$"user-{Guid.Parse(id):N}"] = (id, string.IsNullOrWhiteSpace(display) || display == name ? name : $"{display} ({name})");
                }
            }

            await using (var command = connection.CreateCommand())
            {
                command.CommandText = $"SELECT client_id, balance FROM client_balances WHERE client_id IN ({string.Join(",", clients.Select((_, index) => $"$c{index}"))})";
                for (var index = 0; index < clients.Count; index++)
                {
                    command.Parameters.AddWithValue($"$c{index}", clients[index]);
                }

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    balances[reader.GetString(0)] = Money(reader.GetValue(1)) ?? 0m;
                }
            }
        }

        var calls = (await ForUsersAsync(users.Values.Select(user => user.UserId).ToList(), cancellationToken))
            .ToLookup(call => call.UserId ?? "", StringComparer.OrdinalIgnoreCase);
        var customers = new List<CustomerMoney>();
        var shares = new Dictionary<string, CallShare>(StringComparer.OrdinalIgnoreCase);
        foreach (var (client, list) in byClient)
        {
            var user = users.TryGetValue(client, out var found) ? found : ((string UserId, string Label)?)null;
            var (payments, split) = Allocate(list, user is null ? [] : calls[user.Value.UserId]);
            var paid = split.Where(share => share.Used > 0).ToList();
            foreach (var share in split)
            {
                shares[share.CallId] = share;
            }

            var received = payments.Sum(payment => payment.Credits);
            var used = paid.Sum(share => share.Used);
            customers.Add(new CustomerMoney(
                client,
                user?.Label ?? client,
                payments[0].At,
                payments,
                received,
                payments.Sum(payment => payment.Fee ?? 0m),
                payments.Count(payment => payment.Method == "card" && payment.Fee is null),
                payments.Count(payment => payment.Method != "card"),
                paid.Count,
                used,
                paid.Sum(share => share.Cost),
                paid.Count(share => share.Estimated),
                paid.Sum(share => share.Fee),
                paid.Sum(share => share.Earned),
                received - used,
                balances.TryGetValue(client, out var balance) ? balance : null,
                split.Sum(share => share.Promo)));
        }

        return (customers.OrderByDescending(customer => customer.Payments[^1].At).ToList(), shares);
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

        // Profit over the period, its parts kept apart. Clients' money: top-ups made in the period, and the calls of
        // the period split by Allocate. Promotion: the cost of the period's calls that real money did not cover.
        var (customers, shares) = await CustomersAsync(adminClients, cancellationToken);
        var periodPayments = customers.SelectMany(customer => customer.Payments)
            .Where(payment => DateOnly.FromDateTime(payment.At.UtcDateTime) is var day && day >= from && day <= to)
            .ToList();
        var periodShares = calls.Select(call => shares.GetValueOrDefault(call.CallId)).OfType<CallShare>().Where(share => share.Used > 0).ToList();
        var promoParts = calls.Select(call => shares.TryGetValue(call.CallId, out var share) ? share.Promo : Math.Round(call.Cost, 4)).ToList();
        var earned = periodShares.Sum(share => share.Earned);
        var promo = promoParts.Sum();
        var numbers = Billed(category => category == "phonenumbers");
        var adminCost = admin.Sum(call => call.Cost);
        var otherAiTotal = Math.Round(otherAi.Values.Sum(), 4);
        var profit = new ProfitSummary(
            periodPayments.Sum(payment => payment.Credits),
            periodPayments.Count,
            periodPayments.Sum(payment => payment.Fee ?? 0m),
            periodPayments.Count(payment => payment.Method == "card" && payment.Fee is null),
            periodPayments.Count(payment => payment.Method != "card"),
            periodShares.Sum(share => share.Used),
            periodShares.Count,
            periodShares.Sum(share => share.Cost),
            periodShares.Sum(share => share.Fee),
            earned,
            customers.Sum(customer => customer.Balance ?? 0m),
            customers.Sum(customer => Math.Max(0m, Math.Min(customer.Balance ?? 0m, customer.PaidLeft))),
            promo,
            promoParts.Count(part => part > 0),
            numbers,
            adminCost,
            admin.Count,
            otherAiTotal,
            earned - promo - (numbers ?? 0m) - adminCost - otherAiTotal);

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
            calls.Count(call => call.GeminiEstimated),
            profit,
            customers);
    }

    private static decimal? Money(object? value) =>
        decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : null;
}
