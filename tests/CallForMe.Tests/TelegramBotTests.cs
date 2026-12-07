using CallForMe.Api.Services;
using Xunit;

namespace CallForMe.Tests;

public class TelegramBotTests
{
    [Fact]
    public void A_call_request_is_read_from_the_ai_answer()
    {
        var turn = AiConversationService.ParseBotTurn("""
            {"reply":"Звоню!","action":"create_call","phoneNumber":"+48221234567","goal":"Book a GP visit on Friday after 15:00 for Anna Kowalczuk","callLanguage":"pl-PL","message":null}
            """);

        Assert.NotNull(turn);
        Assert.Equal("create_call", turn!.Action);
        Assert.Equal("+48221234567", turn.PhoneNumber);
        Assert.Equal("pl-PL", turn.CallLanguage);
        Assert.Null(turn.Message);
    }

    [Fact]
    public void An_unknown_action_means_just_reply()
    {
        var turn = AiConversationService.ParseBotTurn("""{"reply":"Куда звонить?","action":"pay","phoneNumber":"","goal":null,"callLanguage":null,"message":null}""");

        Assert.Equal("none", turn!.Action);
        Assert.Null(turn.PhoneNumber);
    }

    [Fact]
    public void The_webhook_secret_depends_on_the_token_and_fits_telegram_rules()
    {
        var first = TelegramBotService.SecretFor("123456:AAA");
        Assert.Equal(first, TelegramBotService.SecretFor("123456:AAA"));
        Assert.NotEqual(first, TelegramBotService.SecretFor("123456:BBB"));
        // Telegram allows 1-256 characters of A-Z, a-z, 0-9, _ and -.
        Assert.Matches("^[A-F0-9]{48}$", first);
    }
}
