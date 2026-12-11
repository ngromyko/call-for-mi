using System.Security.Claims;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace CallForMe.Tests;

public sealed class HomePageTests
{
    private static HttpContext Visit(string query = "", string? cookie = null, bool signedIn = false, string path = "/", string agent = "Mozilla/5.0 (iPhone)")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        context.Request.Headers.UserAgent = agent;
        if (cookie is not null) context.Request.Headers.Cookie = cookie;
        if (signedIn) context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "x")], "cookie"));
        return context;
    }

    [Theory]
    [InlineData("")]
    [InlineData("?utm_source=ig&utm_campaign=pl&fbclid=abc")]
    [InlineData("?gclid=abc&gad_source=1&lang=uk&to=pl")]
    [InlineData("?invite=ABCD12&campaign_id=1&ad_id=2")]
    public void A_new_visitor_is_sent_to_the_landing(string query) => Assert.True(HomePage.SendsToLanding(Visit(query)));

    [Theory]
    [InlineData("?code=1&state=2")]
    [InlineData("?payment=success&ref=1")]
    [InlineData("?call=abc")]
    [InlineData("?action=new-call&utm_source=ig")]
    [InlineData("?signin=google&fbclid=abc")]
    [InlineData("?tgWebAppStartParam=ref_ABCD")]
    [InlineData("?app=1")]
    [InlineData("?something=else")]
    public void An_address_that_asks_the_app_for_something_gets_the_app(string query) => Assert.False(HomePage.SendsToLanding(Visit(query)));

    [Fact]
    public void Known_visitors_and_other_pages_are_left_alone()
    {
        Assert.False(HomePage.SendsToLanding(Visit(cookie: "cfm_app=1")));
        Assert.False(HomePage.SendsToLanding(Visit(signedIn: true)));
        Assert.False(HomePage.SendsToLanding(Visit(path: "/admin")));
        Assert.False(HomePage.SendsToLanding(Visit(agent: "Mozilla/5.0 (compatible; Googlebot/2.1)")));
        var post = Visit();
        post.Request.Method = "POST";
        Assert.False(HomePage.SendsToLanding(post));
    }

    [Fact]
    public void Telegram_may_still_frame_the_site_and_the_microphone_still_works()
    {
        Assert.Contains("https://web.telegram.org", SecurityHeaders.Values["Content-Security-Policy"]);
        Assert.Contains("microphone=(self)", SecurityHeaders.Values["Permissions-Policy"]);
        Assert.DoesNotContain("X-Frame-Options", SecurityHeaders.Values.Keys);
    }

    [Fact]
    public async Task Steps_are_kept_as_daily_totals_and_unknown_ones_are_dropped()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-steps-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var steps = new VisitSteps(new SqliteDatabase(
                Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") }),
                new Host(folder)));
            var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
            Assert.True(await steps.CountAsync("landing_open", "meta", now, default));
            Assert.True(await steps.CountAsync("landing_open", "meta", now, default));
            Assert.True(await steps.CountAsync("landing_open", "<script>", now, default));
            Assert.True(await steps.CountAsync("landing_open", "", now.AddDays(-8), default));
            Assert.False(await steps.CountAsync("anything", "meta", now, default));

            var totals = await steps.ListAsync(7, now, default);
            Assert.Equal(
                [new VisitStepTotal("2026-12-11", "landing_open", "meta", 2), new VisitStepTotal("2026-12-11", "landing_open", "other", 1)],
                totals);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1)", true)]
    [InlineData("facebookexternalhit/1.1", true)]
    [InlineData("", true)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Instagram 350", false)]
    public void Robots_are_not_counted(string agent, bool robot) => Assert.Equal(robot, VisitSteps.IsRobot(agent));

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
