using System.Security.Cryptography;
using System.Text;
using CallForMe.Api.Endpoints;
using Xunit;

namespace CallForMe.Tests;

public sealed class TelegramWebAppTests
{
    private const string BotToken = "123456789:AAFakeTokenForTestsOnly_abcdefghijklmn";
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private const string UserJson =
        """{"id":424242,"first_name":"Ivan","last_name":"Petrov","username":"ivan_p","language_code":"uk","photo_url":"https://t.me/i/userpic/320/x.jpg"}""";

    // Signs the fields the way Telegram does and encodes them the way the Mini App receives them.
    private static string InitData(IDictionary<string, string> fields, string botToken = BotToken)
    {
        var dataCheckString = string.Join('\n', fields.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}"));
        var secretKey = HMACSHA256.HashData(Encoding.UTF8.GetBytes("WebAppData"), Encoding.UTF8.GetBytes(botToken));
        var hash = Convert.ToHexString(HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString))).ToLowerInvariant();
        return string.Join('&', fields.Append(new("hash", hash)).Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));
    }

    private static Dictionary<string, string> Fields(DateTimeOffset authDate) => new()
    {
        ["query_id"] = "AAHdF6IQAAAAAN0XohDhrOrc",
        ["user"] = UserJson,
        ["auth_date"] = authDate.ToUnixTimeSeconds().ToString(),
        ["start_param"] = "ref_ABC2345"
    };

    [Fact]
    public void ValidInitDataGivesTheProfile()
    {
        var (user, error) = TelegramWebAppValidator.Validate(InitData(Fields(Now.AddMinutes(-5))), BotToken, MaxAge, Now);

        Assert.True(user is not null, error);
        Assert.Equal(424242, user.Profile.Id);
        Assert.Equal("ivan_p", user.Profile.Username);
        Assert.Equal("Ivan", user.Profile.FirstName);
        Assert.Equal("Petrov", user.Profile.LastName);
        Assert.Equal("https://t.me/i/userpic/320/x.jpg", user.Profile.PhotoUrl);
        Assert.Equal("uk", user.LanguageCode);
        Assert.Equal("ref_ABC2345", user.StartParam);
    }

    [Fact]
    public void TamperedUserIsRejected()
    {
        var initData = InitData(Fields(Now.AddMinutes(-5)))
            .Replace(Uri.EscapeDataString("\"id\":424242"), Uri.EscapeDataString("\"id\":1"));

        var (user, error) = TelegramWebAppValidator.Validate(initData, BotToken, MaxAge, Now);

        Assert.Null(user);
        Assert.Contains("Подпись", error);
    }

    [Fact]
    public void AnotherBotsSignatureIsRejected()
    {
        var initData = InitData(Fields(Now.AddMinutes(-5)), "987654321:AAAnotherBotTokenForTestsOnly_zyxwvu");

        var (user, _) = TelegramWebAppValidator.Validate(initData, BotToken, MaxAge, Now);

        Assert.Null(user);
    }

    [Fact]
    public void MissingHashIsRejected()
    {
        var initData = string.Join('&', Fields(Now).Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));

        var (user, _) = TelegramWebAppValidator.Validate(initData, BotToken, MaxAge, Now);

        Assert.Null(user);
    }

    [Fact]
    public void ExpiredInitDataIsRejected()
    {
        var (user, error) = TelegramWebAppValidator.Validate(InitData(Fields(Now.AddHours(-25))), BotToken, MaxAge, Now);

        Assert.Null(user);
        Assert.Contains("устарела", error);
    }

    [Fact]
    public void NoBotTokenMeansNotConfigured()
    {
        var (user, _) = TelegramWebAppValidator.Validate(InitData(Fields(Now)), "", MaxAge, Now);

        Assert.Null(user);
    }
}
