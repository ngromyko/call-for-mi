using CallForMe.Api.Models;
using CallForMe.Api.Services;
using Xunit;

namespace CallForMe.Tests;

public class MinuteBillingTimingTests
{
    private static readonly DateTimeOffset Answered = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static CallSession Call() => new()
    {
        Id = Guid.NewGuid(),
        PhoneNumber = "+48123456789",
        Prompt = "test",
        CreatedAt = Answered.AddSeconds(-20),
        AnsweredAt = Answered
    };

    [Fact]
    public void Wakes_right_after_the_next_paid_minute_starts()
    {
        var wait = CallMinuteBillingService.UntilNextMinute(Call(), 1m, Answered.AddSeconds(50));
        Assert.InRange(wait.TotalSeconds, 10.1, 10.3);
    }

    [Fact]
    public void Checks_back_within_20_seconds_when_the_minute_is_far()
    {
        Assert.Equal(TimeSpan.FromSeconds(20), CallMinuteBillingService.UntilNextMinute(Call(), 2m, Answered.AddSeconds(5)));
    }

    [Fact]
    public void An_overdue_minute_is_handled_almost_at_once()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(500), CallMinuteBillingService.UntilNextMinute(Call(), 1m, Answered.AddMinutes(3)));
    }
}
