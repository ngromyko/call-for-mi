using Xunit;
using CallForMe.Api.Services;

namespace CallForMe.Tests;

public class PlaceSearchTests
{
    [Fact]
    public void ReadsPlacesFromJsonInsideOtherText()
    {
        var text = """
            I searched the web. {"note": "not the answer"} Here is the result:
            {"goal":"Спросить цену аренды PS5 Pro на выходные","places":[
              {"name":"GameRent","phone":"+48 12 345-67-89","address":"Kraków","note":"от 60 zł","source":"https://gamerent.example/kontakt"},
              {"name":"Duplicate","phone":"+48123456789","address":"","note":"","source":""},
              {"name":"No country code","phone":"12 345 67 89","address":"","note":"","source":""},
              {"name":"Konsole24","phone":"0048 600 700 800","address":"","note":"","source":"javascript:alert(1)"}
            ]}
            """;

        var found = AiConversationService.ParsePlaceSearch(text);

        Assert.NotNull(found);
        Assert.Equal("Спросить цену аренды PS5 Pro на выходные", found.Goal);
        Assert.Equal(["+48123456789", "+48600700800"], found.Places.Select(place => place.Phone));
        Assert.Equal("https://gamerent.example/kontakt", found.Places[0].Source);
        Assert.Equal("", found.Places[1].Source);
    }

    [Fact]
    public void ReturnsNullWhenThereIsNoAnswer()
    {
        Assert.Null(AiConversationService.ParsePlaceSearch("Sorry, nothing found."));
    }
}

public class PhoneNumberTests
{
    [Theory]
    [InlineData("+48 732 786 917", null, "+48732786917")]
    [InlineData("+48 (732) 786-917", null, "+48732786917")]
    [InlineData("0048732786917", null, "+48732786917")]
    [InlineData("48732786917", null, "+48732786917")]
    [InlineData("800 702 025", null, "+48800702025")]
    [InlineData("732786917", "+48", "+48732786917")]
    [InlineData("030 1234567", "+49", "+49301234567")]
    [InlineData("380501234567", null, "+380501234567")]
    [InlineData("+1 212 555 0100", "+48", "+12125550100")]
    [InlineData("call me", null, null)]
    [InlineData("12", null, null)]
    public void A_number_typed_any_way_becomes_international(string typed, string? home, string? expected) =>
        Assert.Equal(expected, CallForMe.Api.Services.PhoneNumbers.Normalize(typed, home));
}
