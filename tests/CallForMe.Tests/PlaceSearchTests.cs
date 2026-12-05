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
