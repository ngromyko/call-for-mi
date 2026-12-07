using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace CallForMe.Tests;

public class CallRepositoryQueryTests
{
    [Fact]
    public async Task History_reads_only_the_users_calls_and_billing_reads_only_live_ones()
    {
        var folder = Path.Combine(Path.GetTempPath(), "callforme-calls-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var storage = Microsoft.Extensions.Options.Options.Create(new StorageOptions { DatabasePath = Path.Combine(folder, "test.db") });
            var host = new Host(folder);
            var repository = new SqliteCallRepository(new SqliteDatabase(storage, host), storage, host);
            var (anna, boris) = (Guid.NewGuid(), Guid.NewGuid());
            var now = DateTimeOffset.UtcNow;

            var annaOld = await repository.CreateAsync(Call(anna, CallStatus.Completed, now.AddMinutes(-10)), CancellationToken.None);
            var annaLive = await repository.CreateAsync(Call(anna, CallStatus.InProgress, now), CancellationToken.None);
            var borisRinging = await repository.CreateAsync(Call(boris, CallStatus.Ringing, now.AddMinutes(-1)), CancellationToken.None);
            var hidden = Call(anna, CallStatus.InProgress, now.AddMinutes(1));
            hidden.Hidden = true;
            await repository.CreateAsync(hidden, CancellationToken.None);

            Assert.Equal([annaLive.Id, annaOld.Id], (await repository.ListForUserAsync(anna, CancellationToken.None)).Select(call => call.Id));
            Assert.Equal([borisRinging.Id], (await repository.ListForUserAsync(boris, CancellationToken.None)).Select(call => call.Id));
            Assert.Equal(
                new[] { annaLive.Id, borisRinging.Id }.Order(),
                (await repository.ListLiveAsync(CancellationToken.None)).Select(call => call.Id).Order());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private static CallSession Call(Guid userId, CallStatus status, DateTimeOffset createdAt) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        PhoneNumber = "+48123456789",
        Prompt = "Book a table",
        Status = status,
        CreatedAt = createdAt,
        UpdatedAt = createdAt
    };

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
