using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

public class ReferralTests
{
    [Fact]
    public async Task Both_get_credits_once_after_the_friends_first_real_payment()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-referral-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var database = new SqliteDatabase(
                Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") }),
                new Host(folder));
            var users = new SqliteUserRepository(database, new Monitor<AdminOptions>(new AdminOptions()));
            var billing = new SqliteBillingRepository(database);
            var payments = new SqliteStripePaymentStore(database);
            var referrals = new ReferralService(database, billing, new Monitor<ReferralOptions>(new ReferralOptions()), NullLogger<ReferralService>.Instance);

            var (inviter, _) = await users.RegisterAsync("inviter_user", "a-long-password-1", CancellationToken.None);
            var code = await referrals.GetOrCreateCodeAsync(inviter!.Id, CancellationToken.None);
            Assert.Equal(code, await referrals.GetOrCreateCodeAsync(inviter.Id, CancellationToken.None));

            var (friend, _) = await users.RegisterAsync("friend_user", "a-long-password-2", CancellationToken.None);
            var context = new DefaultHttpContext();
            context.Request.Headers.Cookie = $"{ReferralService.CookieName}={code.ToLowerInvariant()}";
            await referrals.AttachFromCookieAsync(context, friend!.Id, CancellationToken.None);

            var inviterClient = $"user-{inviter.Id:N}";
            var friendClient = $"user-{friend.Id:N}";

            // Signing up alone earns nothing.
            await referrals.RewardAfterPaymentAsync(friendClient, CancellationToken.None);
            Assert.Equal(0m, (await billing.GetBalanceAsync(inviterClient, CancellationToken.None)).Balance);

            await payments.CreateAsync(friendClient, "CFM-R1", "cs_ref_1", "pln", 4000, 10m, CancellationToken.None);
            await payments.ConfirmAsync("cs_ref_1", "pln", 4000, CancellationToken.None);
            await referrals.RewardAfterPaymentAsync(friendClient, CancellationToken.None);
            await referrals.RewardAfterPaymentAsync(friendClient, CancellationToken.None);

            Assert.Equal(2m, (await billing.GetBalanceAsync(inviterClient, CancellationToken.None)).Balance);
            Assert.Equal(12m, (await billing.GetBalanceAsync(friendClient, CancellationToken.None)).Balance);

            var stats = await referrals.GetStatsAsync(inviter.Id, CancellationToken.None);
            Assert.Equal(1, stats.Invited);
            Assert.Equal(1, stats.Paid);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Ones_own_code_and_garbage_codes_link_nothing()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-referral-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var database = new SqliteDatabase(
                Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") }),
                new Host(folder));
            var users = new SqliteUserRepository(database, new Monitor<AdminOptions>(new AdminOptions()));
            var referrals = new ReferralService(database, new SqliteBillingRepository(database), new Monitor<ReferralOptions>(new ReferralOptions()), NullLogger<ReferralService>.Instance);

            var (user, _) = await users.RegisterAsync("lonely_user", "a-long-password-3", CancellationToken.None);
            var code = await referrals.GetOrCreateCodeAsync(user!.Id, CancellationToken.None);

            foreach (var cookie in new[] { code, "x' OR 1=1 --", "" })
            {
                var context = new DefaultHttpContext();
                context.Request.Headers.Cookie = $"{ReferralService.CookieName}={Uri.EscapeDataString(cookie)}";
                await referrals.AttachFromCookieAsync(context, user.Id, CancellationToken.None);
            }

            Assert.Equal(0, (await referrals.GetStatsAsync(user.Id, CancellationToken.None)).Invited);
            Assert.Null(ReferralService.Normalize("x' OR 1=1 --"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task A_partner_earns_a_share_of_our_margin_on_calls_paid_with_real_money()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-partner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var database = new SqliteDatabase(
                Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") }),
                new Host(folder));
            var users = new SqliteUserRepository(database, new Monitor<AdminOptions>(new AdminOptions()));
            var billing = new SqliteBillingRepository(database);
            var payments = new SqliteStripePaymentStore(database);
            var referrals = new ReferralService(database, billing, new Monitor<ReferralOptions>(new ReferralOptions()), NullLogger<ReferralService>.Instance);
            var partners = new PartnerService(database, new CallEconomics(database, Ledger(database)));

            var (created, error) = await partners.CreateAsync("Vasya", "vasya", 50m, CancellationToken.None);
            Assert.Null(error);
            Assert.Equal("VASYA", created!.Code);
            Assert.NotNull((await partners.CreateAsync("Other", "VASYA", 10m, CancellationToken.None)).Error);

            var (client, _) = await users.RegisterAsync("partner_client", "a-long-password-4", CancellationToken.None);
            var context = new DefaultHttpContext();
            context.Request.Headers.Cookie = $"{ReferralService.CookieName}=vasya";
            await referrals.AttachFromCookieAsync(context, client!.Id, CancellationToken.None);
            await users.RegisterAsync("someone_else", "a-long-password-5", CancellationToken.None);

            var clientId = $"user-{client.Id:N}";
            await payments.CreateAsync(clientId, "CFM-P1", "cs_partner_1", "usd", 2000, 20m, CancellationToken.None);
            await payments.ConfirmAsync("cs_partner_1", "usd", 2000, CancellationToken.None);
            await payments.CreateAsync(clientId, "CFM-P2", "cs_partner_2", "usd", 1000, 10m, CancellationToken.None);
            await payments.ConfirmAsync("cs_partner_2", "usd", 1000, CancellationToken.None);
            await payments.CreateAsync(clientId, "CFM-P3", "cs_partner_3", "usd", 5000, 50m, CancellationToken.None); // never paid
            await referrals.RewardAfterPaymentAsync(clientId, CancellationToken.None);

            // No friend bonus: a partner's client is not someone's invited friend.
            Assert.Equal(30m, (await billing.GetBalanceAsync(clientId, CancellationToken.None)).Balance);

            // Topping up alone earns nothing: the share comes from calls.
            Assert.Equal(0m, Assert.Single(await partners.ListAsync(CancellationToken.None)).Earned);

            // 150 s to a US number, charged per second: 150 x 0.35 / 60 = 0.875, rounded up to 0.88; 0.30 our cost, 0.58 margin.
            // An unanswered call and a trial call earn nothing.
            await AddCallAsync(database, client.Id, "+12025550100", answered: true, seconds: 150, cost: 0.288m);   // + 3 min of Media Stream 0.012 = 0.30
            await AddCallAsync(database, client.Id, "+12025550100", answered: false, seconds: 0, cost: 0m);
            await AddCallAsync(database, client.Id, "+12025550100", answered: true, seconds: 300, cost: 0.50m, testMode: "browser");

            // A client of the partner who never paid and called on bonus credits only (60 s = 0.35): no share.
            var (bonusOnly, _) = await users.RegisterAsync("bonus_only", "a-long-password-7", CancellationToken.None);
            var bonusContext = new DefaultHttpContext();
            bonusContext.Request.Headers.Cookie = $"{ReferralService.CookieName}=VASYA";
            await referrals.AttachFromCookieAsync(bonusContext, bonusOnly!.Id, CancellationToken.None);
            await AddCallAsync(database, bonusOnly.Id, "+12025550100", answered: true, seconds: 60, cost: 0.10m);

            await partners.AddPayoutAsync(created.Id, 0.25m, "card", CancellationToken.None);
            var report = Assert.Single(await partners.ListAsync(CancellationToken.None));
            Assert.Equal(2, report.SignedUp);
            Assert.Equal(1, report.Paying);
            Assert.Equal(30m, report.Paid);
            Assert.Equal(1.23m, report.Spent);     // 0.88 + the bonus-only client's 0.35
            Assert.Equal(0.58m, report.Counted);   // all of the paying client's margin: 30 paid covers 0.88 spent
            Assert.Equal(0.29m, report.Earned);    // 50% of 0.58
            Assert.Equal(0.04m, report.Due);       // 0.29 - 0.25 paid out
            Assert.Equal("partner_client", report.Clients[0].Label);
            Assert.Equal(0m, report.Clients[1].Share);

            var own = await partners.FindByTokenAsync(report.Token, CancellationToken.None);
            Assert.Equal("#1", own!.Clients[0].Label);
            Assert.Equal("", own.Token);
            Assert.Null(await partners.FindByTokenAsync("not-a-real-token-at-all", CancellationToken.None));

            // A switched-off link brings no one.
            await partners.UpdateAsync(created.Id, false, null, CancellationToken.None);
            var (late, _) = await users.RegisterAsync("late_client", "a-long-password-6", CancellationToken.None);
            var lateContext = new DefaultHttpContext();
            lateContext.Request.Headers.Cookie = $"{ReferralService.CookieName}=VASYA";
            await referrals.AttachFromCookieAsync(lateContext, late!.Id, CancellationToken.None);
            Assert.Equal(2, (await partners.ListAsync(CancellationToken.None))[0].SignedUp);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Margin_on_calls_beyond_what_was_paid_with_real_money_is_not_counted()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-partner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var database = new SqliteDatabase(
                Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") }),
                new Host(folder));
            var users = new SqliteUserRepository(database, new Monitor<AdminOptions>(new AdminOptions()));
            var payments = new SqliteStripePaymentStore(database);
            var referrals = new ReferralService(database, new SqliteBillingRepository(database), new Monitor<ReferralOptions>(new ReferralOptions()), NullLogger<ReferralService>.Instance);
            var partners = new PartnerService(database, new CallEconomics(database, Ledger(database)));
            await partners.CreateAsync("Petya", "PETYA", 50m, CancellationToken.None);

            var (client, _) = await users.RegisterAsync("half_bonus", "a-long-password-8", CancellationToken.None);
            var context = new DefaultHttpContext();
            context.Request.Headers.Cookie = $"{ReferralService.CookieName}=PETYA";
            await referrals.AttachFromCookieAsync(context, client!.Id, CancellationToken.None);

            // Paid 1.40, spent 2.80 (480 s x 0.35 / 60; the rest came from a bonus): half of the 2.00 margin counts.
            await payments.CreateAsync($"user-{client.Id:N}", "CFM-H1", "cs_half_1", "usd", 140, 1.40m, CancellationToken.None);
            await payments.ConfirmAsync("cs_half_1", "usd", 140, CancellationToken.None);
            await AddCallAsync(database, client.Id, "+12025550100", answered: true, seconds: 480, cost: 0.768m);   // + 8 min of Media Stream 0.032 = 0.80

            var report = Assert.Single(await partners.ListAsync(CancellationToken.None));
            Assert.Equal(2.80m, report.Spent);
            Assert.Equal(1.00m, report.Counted);   // (2.80 - 0.80) x 1.40 / 2.80
            Assert.Equal(0.50m, report.Earned);

            // Stripe's fee for that payment comes off, for the part of it already spent (all of it here).
            await using (var connection = database.OpenConnection())
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE stripe_payments SET fee_usd = '0.10' WHERE session_id = 'cs_half_1'";
                await command.ExecuteNonQueryAsync();
            }

            report = Assert.Single(await partners.ListAsync(CancellationToken.None));
            Assert.Equal(0.90m, report.Counted);   // 1.00 - the whole 0.10 fee
            Assert.Equal(0.45m, report.Earned);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private static async Task AddCallAsync(SqliteDatabase database, Guid userId, string phone, bool answered, int seconds, decimal cost, string? testMode = null)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO calls (id, user_id, phone_number, prompt, language, user_language, auto_pilot, recording_consent_confirmed,
                hidden, status, created_at, updated_at, answered_at, completed_at, billed_seconds, final_provider_cost, test_mode,
                engine, transcript_json, suggestions_json)
            VALUES ($id, $user, $phone, 'x', 'en-US', 'en', 1, 1, 0, 'Completed', $now, $now, $answered, $now, $seconds, $cost, $test,
                'GeminiLive', '[]', '[]')
            """;
        var now = DateTimeOffset.UtcNow.ToString("O");
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("$user", userId.ToString());
        command.Parameters.AddWithValue("$phone", phone);
        command.Parameters.AddWithValue("$now", now);
        command.Parameters.AddWithValue("$answered", answered ? now : DBNull.Value);
        command.Parameters.AddWithValue("$seconds", seconds);
        command.Parameters.AddWithValue("$cost", cost.ToString(System.Globalization.CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$test", (object?)testMode ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
        // Twilio's own price for the line; the call ran on Gemini Live, so there is no ConversationRelay.
        await Ledger(database).SetAsync(Guid.Parse((string)command.Parameters["$id"].Value!), CostComponents.TwilioVoice, cost, CostSources.Actual, null, CancellationToken.None);
        // Gemini tokens recorded (none here), so no per-minute estimate is added.
        await Ledger(database).SetAsync(Guid.Parse((string)command.Parameters["$id"].Value!), CostComponents.Gemini, 0m, CostSources.Tokens, null, CancellationToken.None);
    }

    private static CallCostLedger Ledger(SqliteDatabase database) => new(database, new Monitor<CostOptions>(new CostOptions()));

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
