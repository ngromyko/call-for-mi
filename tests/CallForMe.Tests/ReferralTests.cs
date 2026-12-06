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
