using System.Net;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

public sealed class WelcomeEmailTests : IDisposable
{
    private static readonly MailOptions Configured = new() { ServiceUrl = "https://mail.test", ProjectKey = "project-key-0123456789" };

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "callforme-welcome-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteUserRepository _users;

    public WelcomeEmailTests()
    {
        Directory.CreateDirectory(_folder);
        var database = new SqliteDatabase(
            Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(_folder, "test.db") }),
            new Host(_folder));
        _users = new SqliteUserRepository(database, new Monitor<AdminOptions>(new AdminOptions()));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_folder, true); } catch (IOException) { }
    }

    private WelcomeEmailService Service(IMailSender sender, MailOptions? options = null) =>
        new(_users, sender, new Monitor<MailOptions>(options ?? Configured), NullLogger<WelcomeEmailService>.Instance);

    [Fact]
    public async Task First_google_sign_in_sends_the_welcome_once_in_the_users_language()
    {
        var (user, created) = await _users.GetOrCreateGoogleAsync(new GoogleUserProfile("sub-1", "Olena@Example.com", "Olena Kovalenko"), CancellationToken.None);
        Assert.True(created);
        await _users.SetLanguageAsync(user.Id, "uk", CancellationToken.None);
        var sender = new FakeSender();
        var service = Service(sender);

        Assert.True(await service.SendAsync(user.Id, CancellationToken.None));
        // A second sign-in, the same account found again: no second mail.
        var (again, createdAgain) = await _users.GetOrCreateGoogleAsync(new GoogleUserProfile("sub-1", "olena@example.com", "Olena Kovalenko"), CancellationToken.None);
        Assert.False(createdAgain);
        Assert.False(await service.SendAsync(again.Id, CancellationToken.None));

        var mail = Assert.Single(sender.Sent);
        Assert.Equal("welcome", mail.Template);
        Assert.Equal("olena@example.com", mail.To);
        Assert.Equal("uk", mail.Language);
        Assert.Equal("Olena", mail.Data["name"]);
        Assert.Equal($"welcome-{user.Id:N}", mail.IdempotencyKey);
    }

    [Fact]
    public async Task Nothing_is_sent_or_marked_when_mail_is_not_configured()
    {
        var (user, _) = await _users.GetOrCreateGoogleAsync(new GoogleUserProfile("sub-2", "a@b.com", "A"), CancellationToken.None);
        var sender = new FakeSender();

        Assert.False(await Service(sender, new MailOptions()).SendAsync(user.Id, CancellationToken.None));
        Service(sender, new MailOptions { ServiceUrl = "https://mail.test" }).Queue(user.Id);
        Assert.Empty(sender.Sent);

        // Once mail is set up, the account still gets its welcome.
        Assert.True(await Service(sender).SendAsync(user.Id, CancellationToken.None));
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task An_account_without_an_email_gets_nothing()
    {
        var (user, _) = await _users.RegisterAsync("plain_user", "a-long-password-1", CancellationToken.None);
        var (google, _) = await _users.GetOrCreateGoogleAsync(new GoogleUserProfile("sub-3", null, "No Mail"), CancellationToken.None);
        var sender = new FakeSender();

        Assert.False(await Service(sender).SendAsync(user!.Id, CancellationToken.None));
        Assert.False(await Service(sender).SendAsync(google.Id, CancellationToken.None));
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task A_failed_send_does_not_throw_and_is_tried_again_next_time()
    {
        var (user, _) = await _users.GetOrCreateGoogleAsync(new GoogleUserProfile("sub-4", "c@d.com", "Carl"), CancellationToken.None);
        var sender = new FakeSender { FailNext = true };
        var service = Service(sender);

        Assert.False(await service.SendAsync(user.Id, CancellationToken.None));
        Assert.True(await service.SendAsync(user.Id, CancellationToken.None));
        Assert.Single(sender.Sent);
        Assert.Equal("en", sender.Sent[0].Language);
    }

    [Fact]
    public async Task Queue_returns_at_once_and_sends_in_the_background()
    {
        var (user, _) = await _users.GetOrCreateGoogleAsync(new GoogleUserProfile("sub-5", "q@r.com", "Quinn"), CancellationToken.None);
        var gate = new TaskCompletionSource();
        var sender = new FakeSender { Gate = gate.Task };

        Service(sender).Queue(user.Id); // would hang here if it waited for the mail
        gate.SetResult();
        await sender.FirstSent.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task Http_sender_posts_to_the_mail_service_with_the_project_key()
    {
        var handler = new RecordingHandler();
        var sender = new HttpMailSender(new Factory(handler), new Monitor<MailOptions>(new MailOptions { ServiceUrl = "https://mail.test/", ProjectKey = "k-0123456789abcdef" }));

        await sender.SendAsync(new MailRequest("welcome", "a@b.com", "ru", new Dictionary<string, string> { ["name"] = "Ольга" }, "welcome-1"), CancellationToken.None);

        Assert.Equal("https://mail.test/send", handler.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer k-0123456789abcdef", handler.Request.Headers.Authorization!.ToString());
        Assert.Contains("\"template\":\"welcome\"", handler.Body);
        Assert.Contains("\"language\":\"ru\"", handler.Body);
        Assert.Contains("\"idempotencyKey\":\"welcome-1\"", handler.Body);

        handler.Status = HttpStatusCode.BadGateway;
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            sender.SendAsync(new MailRequest("welcome", "a@b.com", "ru", new Dictionary<string, string>()), CancellationToken.None));
    }

    [Theory]
    [InlineData("ru", "ru")]
    [InlineData("uk-UA", "uk")]
    [InlineData("DE", "de")]
    [InlineData("fr", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Only_the_six_site_languages_are_kept(string? given, string? expected) =>
        Assert.Equal(expected, WelcomeEmailService.NormalizeLanguage(given));

    [Theory]
    [InlineData("Olena Kovalenko", "Olena")]
    [InlineData("olena@example.com", null)]
    [InlineData("Google", null)]
    [InlineData("  ", null)]
    public void The_greeting_uses_a_first_name_only(string displayName, string? expected) =>
        Assert.Equal(expected, WelcomeEmailService.FirstName(displayName, "olena@example.com"));

    private sealed class FakeSender : IMailSender
    {
        public List<MailRequest> Sent { get; } = [];
        public bool FailNext { get; set; }
        public Task? Gate { get; init; }
        public TaskCompletionSource FirstSent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task SendAsync(MailRequest request, CancellationToken cancellationToken)
        {
            if (Gate is not null)
            {
                await Gate;
            }

            if (FailNext)
            {
                FailNext = false;
                throw new HttpRequestException("mail service down");
            }

            lock (Sent)
            {
                Sent.Add(request);
            }

            FirstSent.TrySetResult();
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string Body { get; private set; } = "";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(Status) { Content = new StringContent("{\"sent\":true}") };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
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
