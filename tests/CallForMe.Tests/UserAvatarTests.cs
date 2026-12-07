using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CallForMe.Tests;

public class UserAvatarTests
{
    [Theory]
    [InlineData("https://lh3.googleusercontent.com/a/abc=s96-c", true)]
    [InlineData("https://t.me/i/userpic/320/abc.jpg", true)]
    [InlineData("https://cdn4.telegram-cdn.org/file/abc.jpg", true)]
    [InlineData("http://lh3.googleusercontent.com/a/abc", false)]
    [InlineData("https://evil.example/t.me/abc.jpg", false)]
    [InlineData("https://googleusercontent.com.evil.example/a.jpg", false)]
    [InlineData("https://127.0.0.1/a.jpg", false)]
    [InlineData(null, false)]
    public void Only_google_and_telegram_photo_hosts_are_fetched(string? url, bool allowed) =>
        Assert.Equal(allowed, UserAvatars.IsAllowedSource(url));

    [Fact]
    public async Task A_saved_photo_is_read_back()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-avatar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var database = new SqliteDatabase(storage, new Host(folder));
            var avatars = new UserAvatars(new HttpClient(), database, NullLogger<UserAvatars>.Instance);
            var userId = Guid.NewGuid();
            Assert.Null(await avatars.GetAsync(userId, CancellationToken.None));

            await avatars.SaveAsync(userId, "image/jpeg", [1, 2, 3], CancellationToken.None);
            await avatars.SaveAsync(userId, "image/png", [4, 5], CancellationToken.None);
            var stored = await avatars.GetAsync(userId, CancellationToken.None);
            Assert.Equal("image/png", stored!.Value.ContentType);
            Assert.Equal(new byte[] { 4, 5 }, stored.Value.Data);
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
