using System.Security.Cryptography;
using System.Text;
using CallForMe.Api.Endpoints;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

public sealed class FacebookLoginTests : IDisposable
{
    private static readonly FacebookAuthOptions Options = new() { AppId = "1857952342792112", AppSecret = "0123456789abcdef0123456789abcdef" };

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "callforme-facebook-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteUserRepository _users;

    public FacebookLoginTests()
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

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string SignedRequest(string json, string secret)
    {
        var payload = Base64Url(Encoding.UTF8.GetBytes(json));
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes(payload));
        return $"{Base64Url(signature)}.{payload}";
    }

    [Fact]
    public void Signed_request_with_our_secret_gives_the_user_id()
    {
        var request = SignedRequest("""{"algorithm":"HMAC-SHA256","issued_at":1765360000,"user_id":"218471"}""", Options.AppSecret);
        Assert.Equal("218471", FacebookLoginValidator.ReadSignedRequestUserId(request, Options));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-dot")]
    [InlineData("abc.def")]
    public void Malformed_signed_requests_are_refused(string request) =>
        Assert.Null(FacebookLoginValidator.ReadSignedRequestUserId(request, Options));

    [Fact]
    public void Signed_request_with_another_secret_or_algorithm_is_refused()
    {
        var foreign = SignedRequest("""{"algorithm":"HMAC-SHA256","user_id":"218471"}""", "ffffffffffffffffffffffffffffffff");
        Assert.Null(FacebookLoginValidator.ReadSignedRequestUserId(foreign, Options));
        var otherAlgorithm = SignedRequest("""{"algorithm":"none","user_id":"218471"}""", Options.AppSecret);
        Assert.Null(FacebookLoginValidator.ReadSignedRequestUserId(otherAlgorithm, Options));
    }

    [Fact]
    public void App_id_must_be_digits_and_a_secret_is_needed()
    {
        Assert.True(Options.IsConfigured);
        Assert.False(new FacebookAuthOptions { AppId = "1857952342792112" }.IsConfigured);
        Assert.False(new FacebookAuthOptions { AppId = "abc", AppSecret = Options.AppSecret }.IsConfigured);
    }

    [Fact]
    public async Task Facebook_account_is_found_by_its_id_and_deletion_clears_what_facebook_gave()
    {
        var (user, created) = await _users.GetOrCreateFacebookAsync(new FacebookUserProfile("10229876543210987", "Anna@Example.com", "Anna"), CancellationToken.None);
        Assert.True(created);
        Assert.StartsWith("f-", user.Username);

        var (again, createdAgain) = await _users.GetOrCreateFacebookAsync(new FacebookUserProfile("10229876543210987", null, "Anna K"), CancellationToken.None);
        Assert.False(createdAgain);
        Assert.Equal(user.Id, again.Id);

        var listed = Assert.Single(await _users.ListWithStatsAsync(CancellationToken.None), item => item.Id == user.Id);
        Assert.Equal("facebook", listed.SignIn);
        Assert.Equal("anna@example.com", listed.Email);

        var removed = await _users.RemoveFacebookDataAsync("10229876543210987", CancellationToken.None);
        Assert.Equal((user.Id, true), removed);
        var after = Assert.Single(await _users.ListWithStatsAsync(CancellationToken.None), item => item.Id == user.Id);
        Assert.Equal("password", after.SignIn);
        Assert.Null(after.Email);
        Assert.Equal(user.Username, after.DisplayName);
        Assert.Null(await _users.RemoveFacebookDataAsync("10229876543210987", CancellationToken.None));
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
