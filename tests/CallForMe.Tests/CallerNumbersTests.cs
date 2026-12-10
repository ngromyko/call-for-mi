using CallForMe.Api.Services;
using Xunit;

namespace CallForMe.Tests;

public class CallerNumbersTests
{
    private const string Numbers = "+15551234567, +420910928480";

    [Theory]
    [InlineData("+420777123456", "+420910928480")] // same country
    [InlineData("+48571484582", "+420910928480")]  // EU destination, EU number
    [InlineData("+4915112345678", "+420910928480")]
    [InlineData("+12125550100", "+15551234567")]   // US destination, US number
    [InlineData("+380671234567", "+15551234567")]  // outside the EU: the default (first) number
    public void PicksTheCheapestNumberForTheDestination(string destination, string expected) =>
        Assert.Equal(expected, CallerNumbers.PickFor(Numbers, destination));

    [Fact]
    public void ASingleNumberIsAlwaysUsed() =>
        Assert.Equal("+15551234567", CallerNumbers.PickFor("+15551234567", "+48571484582"));

    [Theory]
    [InlineData("+48571484582", "48")]
    [InlineData("+420910928480", "420")]
    [InlineData("+12125550100", "1")]
    [InlineData("+79161234567", "7")]
    [InlineData("+380671234567", "380")]
    public void ReadsTheCountryCode(string number, string code) =>
        Assert.Equal(code, CallerNumbers.CountryCode(number));

    [Fact]
    public void ParsesCommaSeparatedNumbers() =>
        Assert.Equal(["+15551234567", "+420910928480"], CallerNumbers.Parse(" +15551234567 ;+420910928480,+15551234567"));
}

public class ElevenLabsVoicesTests
{
    [Theory]
    [InlineData("abcdefghij0123456789", "abcdefghij0123456789-v4-1.0_0.45_0.8")]
    [InlineData("abcdefghij0123456789-flash_v2_5-1.1_0.8_0.6", "abcdefghij0123456789-v4-1.0_0.8_0.6")]
    [InlineData("abcdefghij0123456789-v4-0.35_0.8", "abcdefghij0123456789-v4-0.35_0.8")]
    public void MovesVoicesToTheModel(string voice, string expected) =>
        Assert.Equal(expected, CallForMe.Api.Services.ElevenLabsVoices.WithModel(voice, "v4"));

    [Fact]
    public void ChosenVoiceSpeaksTheCallLanguageAndNativeVoicesTheRest()
    {
        const string chosen = "abcdefghij0123456789";
        Assert.StartsWith(chosen, CallForMe.Api.Services.ElevenLabsVoices.For("pl-PL", "pl-PL", chosen, "v4"));
        Assert.Equal("AB9XsbSA4eLG12t2myjN-v4-1.0_0.45_0.8", CallForMe.Api.Services.ElevenLabsVoices.For("ru-RU", "pl-PL", chosen, "v4"));
        Assert.Equal("W0sqKm1Sfw1EzlCH14FQ-v4-1.0_0.45_0.8", CallForMe.Api.Services.ElevenLabsVoices.For("pl-PL", "pl-PL", null, "v4"));
    }

    [Fact]
    public void AVoiceWithALanguageSpeaksOnlyThatLanguage()
    {
        const string russian = "abcdefghij0123456789";
        // A Russian voice chosen for a call to Poland: Polish stays native, Russian (after a switch) uses the choice.
        Assert.Equal("W0sqKm1Sfw1EzlCH14FQ-v4-1.0_0.45_0.8", CallForMe.Api.Services.ElevenLabsVoices.For("pl-PL", "pl-PL", russian, "v4", "ru-RU"));
        Assert.StartsWith(russian, CallForMe.Api.Services.ElevenLabsVoices.For("ru-RU", "pl-PL", russian, "v4", "ru-RU"));
    }

    [Fact]
    public void EverySiteLanguageHasItsOwnVoices()
    {
        foreach (var language in new[] { "ru-RU", "uk-UA", "en-US", "pl-PL", "de-DE", "es-ES" })
        {
            Assert.True(CallForMe.Api.Services.ElevenLabsVoices.DefaultChoices.Count(item => item.Language == language) >= 4, language);
        }
    }
}

public class CallPricingTests
{
    [Theory]
    [InlineData("+48571484582", 0.35)]   // Poland: base price
    [InlineData("+12125550100", 0.35)]   // US: base price
    [InlineData("+79161234567", 1.05)]   // Russia: 2 x (0.4348 + 0.08)
    [InlineData("+77011234567", 1.20)]   // Kazakhstan shares +7
    [InlineData("+380671234567", 1.00)]  // Ukraine
    [InlineData("+375291234567", 1.45)]  // Belarus
    [InlineData("+998901234567", 0.60)]  // Uzbekistan
    public void ChargesTwiceTheCostForDearDestinations(string number, double expected) =>
        Assert.Equal((decimal)expected, CallForMe.Api.Services.CallPricing.PerMinuteFor(number));

    [Theory]
    [InlineData("+48571484582", 61, 0.36, 0.70)]   // ceil(61 x 0.35 / 60 x 100) / 100 = ceil(35.58) / 100; 2 started minutes prepaid
    [InlineData("+48571484582", 60, 0.35, 0.35)]   // exactly a minute: nothing to give back
    [InlineData("+48571484582", 1, 0.01, 0.35)]    // 0.0058 rounds up to a cent; the first minute is always prepaid
    [InlineData("+48571484582", 0, 0.00, 0.35)]
    [InlineData("+48571484582", -5, 0.00, 0.35)]   // a nonsense negative length counts as zero
    [InlineData("+12125550100", 150, 0.88, 1.05)]  // 0.875 rounds up; 3 started minutes
    [InlineData("+79161234567", 90, 1.58, 2.10)]   // Russia at 1.05: 1.575 rounds up; 2 started minutes
    public void Charges_per_second_rounded_up_to_the_cent_while_minutes_are_prepaid(string number, long seconds, double charged, double prepaid)
    {
        Assert.Equal((decimal)charged, CallForMe.Api.Services.CallPricing.ChargeForSeconds(number, seconds));
        Assert.Equal((decimal)prepaid, CallForMe.Api.Services.CallPricing.PrepaidForSeconds(number, seconds));
    }
}
