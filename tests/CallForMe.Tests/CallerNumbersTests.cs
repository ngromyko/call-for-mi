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
