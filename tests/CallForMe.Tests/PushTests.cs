using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CallForMe.Tests;

public class PushTests
{
    [Fact]
    public async Task Signing_keys_are_made_once_and_a_device_belongs_to_its_last_user()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-push-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var database = new SqliteDatabase(storage, new Host(folder));

            var first = new PushService(database, NullLogger<PushService>.Instance);
            var key = first.PublicKey;
            Assert.Equal(65, Decode(key).Length);
            Assert.Equal(key, new PushService(database, NullLogger<PushService>.Instance).PublicKey);

            var (anna, boris) = (Guid.NewGuid(), Guid.NewGuid());
            await first.SubscribeAsync(anna, "https://push.example/device", "p", "a", CancellationToken.None);
            await first.SubscribeAsync(boris, "https://push.example/device", "p2", "a2", CancellationToken.None);
            Assert.Equal([boris.ToString()], Owners(database));

            await first.UnsubscribeAsync("https://push.example/device", CancellationToken.None);
            Assert.Empty(Owners(database));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private static byte[] Decode(string base64Url)
    {
        var text = base64Url.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(text + new string('=', (4 - text.Length % 4) % 4));
    }

    private static List<string> Owners(SqliteDatabase database)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT user_id FROM push_subscriptions";
        using var reader = command.ExecuteReader();
        var owners = new List<string>();
        while (reader.Read())
        {
            owners.Add(reader.GetString(0));
        }

        return owners;
    }

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
