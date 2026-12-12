using System.Net;
using System.Text;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

public class CostTrackingTests
{
    [Fact]
    public void Gemini_usage_is_split_by_modality_with_thinking_as_text_output_and_the_unlisted_rest_as_text_input()
    {
        var message = GeminiLiveProtocol.Parse(Encoding.UTF8.GetBytes("""
            {"usageMetadata":{"promptTokenCount":1000,"responseTokenCount":300,"thoughtsTokenCount":20,
              "promptTokensDetails":[{"modality":"AUDIO","tokenCount":700},{"modality":"TEXT","tokenCount":275}],
              "responseTokensDetails":[{"modality":"AUDIO","tokenCount":300}]}}
            """));

        Assert.Equal(new GeminiTurnUsage(700, 300, 300, 20), message.Usage);
    }

    [Fact]
    public void Twilio_route_price_is_read_from_the_pricing_api()
    {
        Assert.Equal(0.0715m, TwilioCallService.ReadOutboundRate("""
            {"country":"Poland","iso_country":"PL","destination_number":"+48501234567","origination_number":"+420900000000",
             "outbound_call_prices":[{"base_price":"0.0715","current_price":"0.0715"}],"price_unit":"USD"}
            """));
        Assert.Null(TwilioCallService.ReadOutboundRate("""{"outbound_call_prices":[]}"""));
    }

    [Fact]
    public async Task Text_ai_is_priced_by_the_model_the_provider_reports()
    {
        await WithDatabaseAsync(async database =>
        {
            var ledger = Ledger(database);
            var call = Guid.NewGuid();
            await ledger.AddTextAiAsync(call, 1_000_000, 0, 1_000_000, "gpt-6-luna-2026-11-20", CancellationToken.None);
            var unknown = Guid.NewGuid();
            await ledger.AddTextAiAsync(unknown, 1_000_000, 0, 0, "some-new-model", CancellationToken.None);

            var items = await ledger.ForCallsAsync([call.ToString(), unknown.ToString()], CancellationToken.None);
            Assert.Equal(0.60m, items[call.ToString()][0].Amount);     // 0.10 in + 0.50 out
            Assert.Contains("fallback", items[unknown.ToString()][0].Detail);
        });
    }

    [Fact]
    public void Stripe_fee_share_comes_from_the_balance_transaction()
    {
        Assert.Equal(0.035m, StripeCheckoutClient.ReadFeeShare("""
            {"id":"cs_1","payment_intent":{"id":"pi_1","latest_charge":{"id":"ch_1","balance_transaction":{"amount":4000,"fee":140,"currency":"pln"}}}}
            """));
        // Not settled yet: the charge has no balance transaction object.
        Assert.Null(StripeCheckoutClient.ReadFeeShare("""{"id":"cs_1","payment_intent":{"id":"pi_1","latest_charge":{"id":"ch_1","balance_transaction":"txn_1"}}}"""));
    }

    [Fact]
    public async Task OpenAI_tokens_are_kept_with_the_call_they_were_spent_on()
    {
        await WithDatabaseAsync(async database =>
        {
            var ledger = Ledger(database);
            var handler = new FixedHandler("""
                {"output":[{"type":"message","content":[{"type":"output_text","text":"Booking a table"}]}],
                 "usage":{"input_tokens":2000,"input_tokens_details":{"cached_tokens":1000},"output_tokens":100}}
                """);
            var options = new AiOptions { Enabled = true, ApiKey = "sk-proj-test", Model = "gpt-5.4-mini" };
            options.Normalize();
            var service = new AiConversationService(new HttpClient(handler), new Monitor<AiOptions>(options), NullLogger<AiConversationService>.Instance, ledger);
            var call = new CallSession { PhoneNumber = "+15550100", Prompt = "Book a table", Language = "en-US", UserLanguage = "en" };

            await service.TitleAsync(call, CancellationToken.None);
            await service.TitleAsync(call, CancellationToken.None);

            var item = Assert.Single((await ledger.ForCallsAsync([call.Id.ToString()], CancellationToken.None))[call.Id.ToString()]);
            Assert.Equal(CostComponents.TextAi, item.Component);
            Assert.Equal(4000, item.InputTokens);
            Assert.Equal(2000, item.CachedTokens);
            Assert.Equal(200, item.OutputTokens);
            // 2000 uncached × 0.75 + 2000 cached × 0.075 + 200 × 4.50, per million.
            Assert.Equal(0.00255m, item.Amount);
        });
    }

    [Fact]
    public async Task The_report_adds_up_income_costs_by_item_and_Twilio_s_own_bill()
    {
        await WithDatabaseAsync(async database =>
        {
            var ledger = Ledger(database);
            var day = DateOnly.FromDateTime(DateTime.UtcNow);
            var when = DateTimeOffset.UtcNow.ToString("O");

            // A Gemini call to Belarus, 90 s at 1.45 per minute, per second: 2.175, rounded up to 2.18; with Twilio's price and Gemini tokens.
            var gemini = await AddCallAsync(database, "+375291234567", 90, "GeminiLive", null);
            await ledger.SetAsync(gemini, CostComponents.TwilioVoice, 1.242m, CostSources.Actual, null, CancellationToken.None);
            await ledger.SetGeminiAsync(gemini, new GeminiTokenUsage { AudioInput = 100_000, AudioOutput = 10_000 }, "gemini-4-live", CancellationToken.None);
            // A ConversationRelay call to the US, 40 s at 0.35 per minute: 0.2333, rounded up to 0.24; no price from Twilio: its rate is used.
            var usCall = await AddCallAsync(database, "+12025550100", 40, "ConversationRelay", """{"twilioVoiceRatePerMinute":0.014}""");
            // Its client paid 0.12 of real money for 0.24 spent: half of that call was paid for, the rest is bonus.
            var payer = Guid.NewGuid();
            await ledger.AddTextAiAsync(CallCostLedger.OtherKey(DateTimeOffset.UtcNow), 1_000_000, 0, 0, "gpt-5.4-mini", CancellationToken.None);
            // The admin's own test call: left out of the figures, shown apart.
            var adminCall = await AddCallAsync(database, "+48501234567", 60, "GeminiLive", null);
            await ledger.SetAsync(adminCall, CostComponents.TwilioVoice, 0.0715m, CostSources.PriceList, null, CancellationToken.None);

            var adminId = Guid.NewGuid();
            await ExecuteAsync(database, $"""
                INSERT INTO users (id, username, password_hash, password_salt, created_at) VALUES ('{adminId}', 'admin', 'h', 's', '{when}');
                UPDATE calls SET user_id = '{adminId}' WHERE id = '{adminCall}';
                UPDATE calls SET user_id = '{payer}' WHERE id = '{usCall}';
                INSERT INTO stripe_payments (id, client_id, reference, session_id, currency, amount_minor, credits_amount, status, created_at, confirmed_at)
                VALUES ('p0', 'user-{payer:N}', 'R0', 'cs0', 'usd', 12, '0.12', 'Confirmed', '2020-01-01T00:00:00Z', '2020-01-01T00:00:00Z');
                INSERT INTO stripe_payments (id, client_id, reference, session_id, currency, amount_minor, credits_amount, status, created_at, confirmed_at, fee_usd)
                VALUES ('p1', 'user-x', 'R1', 'cs1', 'usd', 1000, '10', 'Confirmed', '{when}', '{when}', '0.59');
                INSERT INTO ton_payments (id, client_id, external_id, comment, wallet_address, ton_amount, credits_amount, status, created_at, received_at)
                VALUES ('t1', 'user-x', 'e1', 'c', 'w', '5', '5', 'Confirmed', '{when}', '{when}');
                INSERT INTO provider_daily_costs (provider, day, category, usage, usage_unit, amount, updated_at) VALUES
                  ('twilio', '{day:yyyy-MM-dd}', 'totalprice', 3.5, 'usd', 3.5, '{when}'),
                  ('twilio', '{day:yyyy-MM-dd}', 'calls', 3, 'minutes', 1.312, '{when}'),
                  ('twilio', '{day:yyyy-MM-dd}', 'phonenumbers', 1, 'numbers', 1.15, '{when}');
                """);

            var report = await new CallEconomics(database, ledger).ReportAsync(day.AddDays(-1), day, CancellationToken.None);

            Assert.Equal(15m, report.Revenue);
            Assert.Equal(0.59m, report.StripeFees);
            Assert.Equal(2, report.Calls);
            Assert.Equal(2.42m, report.Charged);              // 2.18 + 0.24
            Assert.Equal(1.256m, report.TwilioVoice);            // 1.242 actual + 0.014 by rate
            Assert.Equal(0.014m, report.TwilioVoiceTariff);
            Assert.Equal(1, report.CallsWithTariffVoice);
            Assert.Equal(0.078m, report.TwilioRelay);            // relay 0.07 on the ConversationRelay call, a 2-minute stream 0.008 on Gemini
            Assert.Equal(0.42m, report.Gemini);                  // 100k × 3 + 10k × 12, per million
            Assert.Equal(0.75m, report.OtherAi);
            Assert.Equal(2.42m - 1.256m - 0.078m - 0.42m, report.CallMargin);
            Assert.Equal(3.5m, report.TwilioBilled);
            Assert.Equal(1.312m, report.TwilioBilledCalls);
            Assert.Equal(1.15m, report.TwilioBilledNumbers);
            Assert.Equal(0.12m, report.ChargedPaid);
            Assert.Equal(2.30m, report.ChargedBonus);
            // The US call (cost 0.014 voice + 0.07 relay) is half real money: 0.12 − 0.042 is margin, the rest promo.
            Assert.Equal(0.078m, report.CallMarginPaid);
            Assert.Equal(1.256m + 0.078m + 0.42m - 0.042m, report.PromoCost);
            Assert.Equal(1, report.Admin.Calls);
            Assert.Equal(0.35m, report.Admin.Charged);        // 60 s to Poland at 0.35
            Assert.Equal(0.0715m, report.Admin.TwilioVoice);
            Assert.Equal(0.023m, report.Admin.Gemini);              // no tokens recorded: Google's per-minute estimate
        });
    }

    [Fact]
    public void A_top_up_is_earned_only_as_far_as_calls_spend_it_less_their_cost_and_the_fee_on_the_spent_part()
    {
        // The US client of 11 Dec 2026: $10 (40 zł) by card, Stripe's fee 0.575, a free trial and three paid calls.
        var paidAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
        var payment = new CustomerPayment("p1", "card", paidAt, "PLN", 40m, 10m, 0.575m);
        var calls = new[]
        {
            Call("trial", paidAt.AddMinutes(30), charged: 0m, voice: 0.02m, relay: 0.004m, gemini: 0.03m, trial: true),
            Call("a", paidAt.AddHours(1), charged: 0.53m, voice: 0.02m, relay: 0.008m, gemini: 0.07m, textAi: 0.01m),
            Call("b", paidAt.AddHours(2), charged: 0.70m, voice: 0.03m, relay: 0.008m, gemini: 0.08m, textAi: 0.004m),
            Call("c", paidAt.AddHours(3), charged: 0.21m, voice: 0.01m, relay: 0.004m, gemini: 0.04m, textAi: 0.002m),
        };

        var (payments, shares) = CallEconomics.Allocate([payment], calls);

        Assert.Equal(1.44m, payments[0].Used);                       // 8.56 of the 10 is still owed in calls
        var paid = shares.Where(share => share.Used > 0).ToList();
        Assert.Equal(3, paid.Count);
        Assert.Equal(1.44m, paid.Sum(share => share.Used));
        Assert.Equal(0.286m, paid.Sum(share => share.Cost));
        Assert.Equal(0.0828m, paid.Sum(share => share.Fee));          // 0.575 × 1.44 / 10, per call
        Assert.Equal(1.44m - 0.286m - 0.0828m, paid.Sum(share => share.Earned));
        // The trial is free: all of its cost is promotion.
        var trial = shares.Single(share => share.CallId == "trial");
        Assert.Equal(0m, trial.Used);
        Assert.Equal(0.054m, trial.Promo);
    }

    [Fact]
    public void Calls_take_paid_credits_oldest_top_up_first_and_the_rest_is_promotion()
    {
        var start = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var first = new CustomerPayment("p1", "card", start, "USD", 1m, 1m, 0.10m);
        var second = new CustomerPayment("p2", "card", start.AddHours(2), "USD", 5m, 5m, null);   // Stripe's fee not known yet
        var calls = new[]
        {
            // Before any top-up: welcome bonus credits.
            Call("bonus", start.AddHours(-1), charged: 1.00m, voice: 0.2m),
            // 1.50 charged, only 1.00 of paid credits so far: two thirds paid, a third bonus.
            Call("over", start.AddHours(1), charged: 1.50m, voice: 0.3m),
            // The free first call ran past its free time: half its time was free.
            Call("free", start.AddHours(3), charged: 0.40m, voice: 0.2m, freeShare: 0.5m),
        };

        var (payments, shares) = CallEconomics.Allocate([second, first], calls);

        Assert.Equal(["p1", "p2"], payments.Select(payment => payment.Id));
        Assert.Equal(1m, payments[0].Used);
        Assert.Equal(0.40m, payments[1].Used);
        var bonus = shares.Single(share => share.CallId == "bonus");
        Assert.Equal((0m, 0m, 0.2m), (bonus.Used, bonus.Cost, bonus.Promo));
        var over = shares.Single(share => share.CallId == "over");
        Assert.Equal((1m, 0.2m, 0.1m, 0.1m), (over.Used, over.Cost, over.Fee, over.Promo));
        var free = shares.Single(share => share.CallId == "free");
        Assert.Equal((0.40m, 0.1m, 0m, 0.1m), (free.Used, free.Cost, free.Fee, free.Promo));
    }

    [Fact]
    public async Task Profit_keeps_client_money_promotion_phone_numbers_and_the_admin_s_calls_apart()
    {
        await WithDatabaseAsync(async database =>
        {
            var ledger = Ledger(database);
            var day = DateOnly.FromDateTime(DateTime.UtcNow);
            var when = DateTimeOffset.UtcNow.ToString("O");
            var paidAt = DateTimeOffset.UtcNow.AddHours(-2).ToString("O");
            var john = Guid.NewGuid();
            var anna = Guid.NewGuid();
            var adminId = Guid.NewGuid();

            // John's calls to the US at 0.35 a minute, per second: 90 s 0.53, 120 s 0.70, 36 s 0.21; and a free trial.
            async Task<Guid> PaidCall(int seconds, decimal voice, decimal gemini)
            {
                var id = await AddCallAsync(database, "+12025550100", seconds, "GeminiLive", null);
                await ledger.SetAsync(id, CostComponents.TwilioVoice, voice, CostSources.Actual, null, CancellationToken.None);
                await ledger.SetAsync(id, CostComponents.Gemini, gemini, CostSources.Tokens, null, CancellationToken.None);
                await ExecuteAsync(database, $"UPDATE calls SET user_id = '{john}' WHERE id = '{id}'");
                return id;
            }

            await PaidCall(90, 0.02m, 0.07m);     // + a 2-minute Media Stream 0.008: 0.098
            await PaidCall(120, 0.03m, 0.08m);    // 0.118
            await PaidCall(36, 0.01m, 0.04m);     // 0.054
            var trial = await PaidCall(60, 0.02m, 0.03m);
            var adminCall = await AddCallAsync(database, "+48501234567", 60, "GeminiLive", null);
            await ledger.SetAsync(adminCall, CostComponents.TwilioVoice, 0.0715m, CostSources.PriceList, null, CancellationToken.None);

            await ExecuteAsync(database, $"""
                UPDATE calls SET test_mode = 'trial' WHERE id = '{trial}';
                INSERT INTO users (id, username, display_name, password_hash, password_salt, created_at) VALUES ('{john}', 'john', 'John', 'h', 's', '{when}');
                INSERT INTO users (id, username, password_hash, password_salt, created_at) VALUES ('{anna}', 'anna', 'h', 's', '{when}');
                INSERT INTO users (id, username, password_hash, password_salt, created_at) VALUES ('{adminId}', 'admin', 'h', 's', '{when}');
                UPDATE calls SET user_id = '{adminId}' WHERE id = '{adminCall}';
                INSERT INTO stripe_payments (id, client_id, reference, session_id, currency, amount_minor, credits_amount, status, created_at, confirmed_at, fee_usd)
                VALUES ('p1', 'user-{john:N}', 'R1', 'cs1', 'pln', 4000, '10', 'Confirmed', '{paidAt}', '{paidAt}', '0.575');
                INSERT INTO stripe_payments (id, client_id, reference, session_id, currency, amount_minor, credits_amount, status, created_at, confirmed_at)
                VALUES ('p2', 'user-{adminId:N}', 'R2', 'cs2', 'usd', 500, '5', 'Confirmed', '{paidAt}', '{paidAt}');
                INSERT INTO ton_payments (id, client_id, external_id, comment, wallet_address, asset_currency, ton_amount, credits_amount, status, created_at, received_at)
                VALUES ('t1', 'user-{anna:N}', 'e1', 'c', 'w', 'usdt', '5', '5', 'Confirmed', '{paidAt}', '{paidAt}');
                INSERT INTO client_balances (client_id, balance, updated_at) VALUES ('user-{john:N}', '8.56', '{when}'), ('user-{anna:N}', '5', '{when}');
                INSERT INTO provider_daily_costs (provider, day, category, usage, usage_unit, amount, updated_at) VALUES
                  ('twilio', '{day:yyyy-MM-dd}', 'totalprice', 1.5, 'usd', 1.5, '{when}'),
                  ('twilio', '{day:yyyy-MM-dd}', 'phonenumbers', 1, 'numbers', 1.15, '{when}');
                """);

            var report = await new CallEconomics(database, ledger).ReportAsync(day.AddDays(-1), day, CancellationToken.None);

            Assert.Equal(2, report.Customers.Count);                  // the admin's own top-up is not a client's
            var client = report.Customers.Single(customer => customer.ClientId == $"user-{john:N}");
            Assert.Equal("John (john)", client.Label);
            var payment = Assert.Single(client.Payments);
            Assert.Equal(("card", "PLN", 40m, 10m, 0.575m), (payment.Method, payment.Currency, payment.Amount, payment.Credits, payment.Fee));
            Assert.Equal(3, client.PaidCalls);
            Assert.Equal(1.44m, client.Used);
            Assert.Equal(0.27m, client.UsedCost);
            Assert.Equal(0.0828m, client.FeeOnUsed);
            Assert.Equal(1.44m - 0.27m - 0.0828m, client.Earned);
            Assert.Equal(8.56m, client.PaidLeft);
            Assert.Equal(8.56m, client.Balance);
            Assert.Equal(0.054m, client.PromoCost);                    // the trial
            var crypto = report.Customers.Single(customer => customer.ClientId == $"user-{anna:N}");
            Assert.Equal(("crypto", "USDT", (decimal?)null), (crypto.Payments[0].Method, crypto.Payments[0].Currency, crypto.Payments[0].Fee));
            Assert.Equal(1, crypto.FeesNoData);

            var profit = report.Profit;
            Assert.Equal(15m, profit.Received);
            Assert.Equal(2, profit.Payments);
            Assert.Equal(0.575m, profit.Fees);
            Assert.Equal(1, profit.FeesNoData);
            Assert.Equal(1.44m, profit.Used);
            Assert.Equal(1.0872m, profit.Earned);
            Assert.Equal(13.56m, profit.StillOwed);
            Assert.Equal(13.56m, profit.StillOwedPaid);
            Assert.Equal(0.054m, profit.PromoCost);
            Assert.Equal(1, profit.PromoCalls);
            Assert.Equal(1.15m, profit.PhoneNumbers);
            Assert.Equal(1, profit.AdminCalls);
            Assert.Equal(0.0985m, profit.AdminCost);                  // 0.0715 line + 0.004 stream + 0.023 Gemini estimate
            Assert.Equal(1.0872m - 0.054m - 1.15m - 0.0985m, profit.Profit);
        });
    }

    private static CallMoney Call(string id, DateTimeOffset completedAt, decimal charged, decimal voice = 0m, decimal relay = 0m, decimal gemini = 0m,
        decimal textAi = 0m, bool trial = false, decimal freeShare = 0m) =>
        new(id, "u", DateOnly.FromDateTime(completedAt.UtcDateTime), trial, charged, voice, true, relay, gemini, textAi, false, completedAt, freeShare);

    private static async Task<Guid> AddCallAsync(SqliteDatabase database, string phone, int seconds, string engine, string? billingJson)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow.ToString("O");
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO calls (id, phone_number, prompt, language, user_language, auto_pilot, recording_consent_confirmed, hidden, status,
                created_at, updated_at, answered_at, completed_at, billed_seconds, engine, billing_json, transcript_json, suggestions_json)
            VALUES ($id, $phone, 'x', 'en-US', 'en', 1, 1, 0, 'Completed', $now, $now, $now, $now, $seconds, $engine, $billing, '[]', '[]')
            """;
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$phone", phone);
        command.Parameters.AddWithValue("$now", now);
        command.Parameters.AddWithValue("$seconds", seconds);
        command.Parameters.AddWithValue("$engine", engine);
        command.Parameters.AddWithValue("$billing", (object?)billingJson ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
        return id;
    }

    private static async Task ExecuteAsync(SqliteDatabase database, string sql)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static CallCostLedger Ledger(SqliteDatabase database) => new(database, new Monitor<CostOptions>(new CostOptions()));

    private static async Task WithDatabaseAsync(Func<SqliteDatabase, Task> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-costs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var database = new SqliteDatabase(
                Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") }),
                new Host(folder));
            await test(database);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private sealed class FixedHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    private sealed class Monitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
