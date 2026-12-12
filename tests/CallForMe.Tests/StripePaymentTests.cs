using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace CallForMe.Tests;

public class StripePaymentTests
{
    private const string Secret = "whsec_test_secret_for_unit_tests_only";

    [Fact]
    public void A_webhook_signed_with_our_secret_is_accepted_and_anything_else_is_not()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        const string payload = "{\"type\":\"checkout.session.completed\"}";
        var signature = StripeSignature.Compute(payload, now.ToUnixTimeSeconds(), Secret);
        var header = $"t={now.ToUnixTimeSeconds()},v1={signature}";

        Assert.True(StripeSignature.IsValid(payload, header, Secret, now));
        // Stripe may send several signatures while a secret is being rotated: one good one is enough.
        Assert.True(StripeSignature.IsValid(payload, $"t={now.ToUnixTimeSeconds()},v1={new string('0', 64)},v1={signature}", Secret, now));

        Assert.False(StripeSignature.IsValid(payload + " ", header, Secret, now));
        Assert.False(StripeSignature.IsValid(payload, header, Secret + "x", now));
        Assert.False(StripeSignature.IsValid(payload, header, Secret, now.AddMinutes(6)));
        Assert.False(StripeSignature.IsValid(payload, $"v1={signature}", Secret, now));
        Assert.False(StripeSignature.IsValid(payload, $"t={now.ToUnixTimeSeconds()}", Secret, now));
        Assert.False(StripeSignature.IsValid(payload, "", Secret, now));
        Assert.False(StripeSignature.IsValid(payload, null, Secret, now));
    }

    [Fact]
    public void The_charge_follows_the_price_of_a_credit()
    {
        var options = new StripePaymentsOptions { Currency = "PLN", PricePerCredit = 4.2m };

        Assert.Equal(4200, options.AmountMinorFor(10m));
        Assert.Equal(2310, options.AmountMinorFor(5.5m));
        Assert.Equal("pln", options.NormalizedCurrency);
    }

    [Fact]
    public void A_customer_pays_in_the_currency_their_app_shows_and_the_main_currency_keeps_its_own_price()
    {
        var rates = new Dictionary<string, decimal> { ["USD"] = 1m, ["EUR"] = 0.926505m, ["GBP"] = 0.77391m, ["PLN"] = 4.136775m };
        var options = new StripePaymentsOptions { Currency = "pln", PricePerCredit = 4m, UsdPricePerCredit = 1m };

        Assert.Equal(("usd", 1m), options.ChargeFor("USD", rates));
        // A dollar at the day's rate, rounded up to a cent so the charge never falls under the dollar price.
        Assert.Equal(("eur", 0.93m), options.ChargeFor("eur", rates));
        Assert.Equal(("gbp", 0.78m), options.ChargeFor("gbp", rates));
        // Złoty keep the admin's price (and BLIK), not the day's rate.
        Assert.Equal(("pln", 4m), options.ChargeFor("pln", rates));
        Assert.Equal(("pln", 4m), options.ChargeFor(null, rates));
        // A currency the card page can't charge in, or one with no rate, falls back to the main currency.
        Assert.Equal(("pln", 4m), options.ChargeFor("jpy", rates));
        Assert.Equal(("pln", 4m), options.ChargeFor("sek", rates));
        Assert.Equal(930, StripePaymentsOptions.AmountMinor(10m, options.ChargeFor("eur", rates).PricePerCredit));

        // Switched off: everyone pays in the main currency.
        options.UsdPricePerCredit = 0;
        Assert.Equal(("pln", 4m), options.ChargeFor("usd", rates));
    }

    [Fact]
    public void Card_payments_stay_off_until_a_key_and_a_sane_price_are_set()
    {
        var options = new StripePaymentsOptions();
        Assert.False(options.IsConfigured);

        options.Enabled = true;
        options.SecretKey = "sk_test_" + new string('a', 24);
        Assert.True(options.IsConfigured);
        Assert.False(options.IsLiveMode);

        options.Currency = "jpy";
        Assert.False(options.IsConfigured);

        options.Currency = "eur";
        options.PricePerCredit = 0;
        Assert.False(options.IsConfigured);
    }

    [Fact]
    public void A_checkout_page_is_read_from_stripes_answer()
    {
        var session = StripeCheckoutClient.ParseSession(
            "{\"id\":\"cs_test_1\",\"url\":\"https://checkout.stripe.com/c/pay/cs_test_1\",\"payment_status\":\"paid\",\"amount_total\":4000,\"currency\":\"PLN\"}");

        Assert.NotNull(session);
        Assert.Equal("cs_test_1", session!.Id);
        Assert.True(session.IsPaid);
        Assert.Equal(4000, session.AmountTotal);
        Assert.Equal("pln", session.Currency);

        Assert.Null(StripeCheckoutClient.ParseSession("{\"object\":\"list\"}"));
        Assert.Null(StripeCheckoutClient.ParseSession("not json"));
    }

    [Fact]
    public async Task A_paid_top_up_adds_its_credits_exactly_once()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-stripe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var database = new SqliteDatabase(storage, new Host(folder));
            var payments = new SqliteStripePaymentStore(database);
            var billing = new SqliteBillingRepository(database);
            const string client = "user-0123456789abcdef0123456789abcdef";

            await billing.CreditBalanceAsync(client, 1.5m, CancellationToken.None);
            var created = await payments.CreateAsync(client, "CFM-1", "cs_test_1", "PLN", 4000, 10m, CancellationToken.None);
            Assert.Equal(SqliteStripePaymentStore.Pending, created.Status);
            Assert.Equal("pln", created.Currency);

            // A page we never opened (another product on the same Stripe account) changes nothing.
            var unknown = await payments.ConfirmAsync("cs_test_other", "pln", 4000, CancellationToken.None);
            Assert.Equal(StripeConfirmOutcome.NotFound, unknown.Outcome);

            // Another amount or currency than the top-up was opened for is refused.
            Assert.Equal(StripeConfirmOutcome.Mismatch, (await payments.ConfirmAsync("cs_test_1", "pln", 100, CancellationToken.None)).Outcome);
            Assert.Equal(StripeConfirmOutcome.Mismatch, (await payments.ConfirmAsync("cs_test_1", "eur", 4000, CancellationToken.None)).Outcome);
            Assert.Equal(1.5m, (await billing.GetBalanceAsync(client, CancellationToken.None)).Balance);

            var first = await payments.ConfirmAsync("cs_test_1", "PLN", 4000, CancellationToken.None);
            Assert.Equal(StripeConfirmOutcome.Credited, first.Outcome);
            Assert.Equal(11.5m, first.Balance!.Balance);

            // The webhook and the return-from-payment check may both arrive: the second one must not pay out again.
            var second = await payments.ConfirmAsync("cs_test_1", "pln", 4000, CancellationToken.None);
            Assert.Equal(StripeConfirmOutcome.AlreadyCredited, second.Outcome);
            Assert.Equal(11.5m, (await billing.GetBalanceAsync(client, CancellationToken.None)).Balance);

            var stored = await payments.FindByReferenceAsync("CFM-1", CancellationToken.None);
            Assert.Equal(SqliteStripePaymentStore.Confirmed, stored!.Status);
            Assert.NotNull(stored.ConfirmedAt);
            Assert.Single(await payments.ListAsync(client, CancellationToken.None));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task A_first_top_up_creates_the_balance()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-stripe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var database = new SqliteDatabase(storage, new Host(folder));
            var payments = new SqliteStripePaymentStore(database);
            const string client = "user-fedcba9876543210fedcba9876543210";

            await payments.CreateAsync(client, "CFM-2", "cs_test_2", "eur", 500, 5m, CancellationToken.None);
            var result = await payments.ConfirmAsync("cs_test_2", "eur", 500, CancellationToken.None);

            Assert.Equal(StripeConfirmOutcome.Credited, result.Outcome);
            Assert.Equal(5m, (await new SqliteBillingRepository(database).GetBalanceAsync(client, CancellationToken.None)).Balance);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
