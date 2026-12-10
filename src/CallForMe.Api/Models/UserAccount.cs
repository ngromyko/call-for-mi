namespace CallForMe.Api.Models;

public sealed class UserAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Username { get; set; }
    public string? DisplayName { get; set; }
    public required string PasswordHash { get; set; }
    public required string PasswordSalt { get; set; }
    public long? TelegramId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record UserAccountView(Guid Id, string Username, string DisplayName);

public sealed record TelegramUserProfile(
    long Id,
    string? Username,
    string? FirstName,
    string? LastName,
    string? PhotoUrl);

public sealed record GoogleUserProfile(
    string Subject,
    string? Email,
    string? Name,
    string? Picture = null);

// Id is the app-scoped Facebook user id: stable for our app, and the same one Meta names in deletion requests.
public sealed record FacebookUserProfile(
    string Id,
    string? Email,
    string? Name,
    string? Picture = null);

public sealed record AdminUserStatsView(
    Guid Id,
    string Username,
    string DisplayName,
    DateTimeOffset CreatedAt,
    decimal Balance,
    int TotalCalls,
    int CompletedCalls,
    int MissedCalls,
    long TotalDurationSeconds,
    DateTimeOffset? LastCallAt,
    // How the account signs in: "google", "facebook", "telegram" or "password"; Email only for Google and Facebook accounts.
    string SignIn = "password",
    string? Email = null,
    // The free first call: "available" (given, not used), "inUse" (a call holds it now), "used"; null when never given.
    string? FreeCall = null,
    DateTimeOffset? FreeCallUsedAt = null);
