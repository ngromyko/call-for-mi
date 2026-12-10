using System.Text.Json;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CallForMe.Tests;

public sealed class MetaConversionsTests
{
    [Fact]
    public void Only_account_balances_are_reported()
    {
        var id = Guid.NewGuid();
        Assert.True(MetaConversions.TryUserOf($"user-{id:N}", out var parsed));
        Assert.Equal(id, parsed);
        Assert.False(MetaConversions.TryUserOf("guest-123", out _));
        Assert.False(MetaConversions.TryUserOf("user-not-a-guid", out _));
    }

    [Fact]
    public void An_ad_click_becomes_fbc_when_the_pixel_has_not_set_it()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = "cfm-fbclid=IwAR123abc; _fbp=fb.1.1700000000000.42";
        context.Request.Headers.UserAgent = "Mozilla/5.0";
        context.Request.Headers.Referer = "https://callforme.xyz/?fbclid=IwAR123abc&x=1";

        var visitor = MetaConversions.Read(context);

        Assert.Matches(@"^fb\.1\.\d+\.IwAR123abc$", visitor.Fbc);
        Assert.Equal("fb.1.1700000000000.42", visitor.Fbp);
        Assert.Equal("Mozilla/5.0", visitor.UserAgent);
        // No query string: the click id is not repeated in the page address.
        Assert.Equal("https://callforme.xyz/", visitor.SourceUrl);
    }

    [Fact]
    public void Events_carry_a_hashed_account_id_and_the_shared_event_id()
    {
        var userId = Guid.NewGuid();
        var visitor = new MetaConversions.Visitor("fb.1.1.abc", null, "203.0.113.5", "UA", null);
        var item = MetaConversions.BuildEvent("Purchase", "stripe-ref1", userId, 12.5m, "PLN", visitor, DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));
        var json = JsonSerializer.Serialize(item);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("stripe-ref1", root.GetProperty("event_id").GetString());
        Assert.Equal("website", root.GetProperty("action_source").GetString());
        var external = root.GetProperty("user_data").GetProperty("external_id")[0].GetString()!;
        Assert.Equal(64, external.Length);
        Assert.DoesNotContain(userId.ToString("N"), json);
        Assert.Equal(12.5m, root.GetProperty("custom_data").GetProperty("value").GetDecimal());
        Assert.Equal("PLN", root.GetProperty("custom_data").GetProperty("currency").GetString());
        Assert.Equal($"signup-{userId:N}", MetaConversions.SignUpEventId(userId));
    }
}
