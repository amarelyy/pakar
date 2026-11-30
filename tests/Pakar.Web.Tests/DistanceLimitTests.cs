using Pakar.Web.Services;

namespace Pakar.Web.Tests;

public class DistanceLimitTests
{
    [Theory]
    [InlineData("0.01", 10)]
    [InlineData("0.5", 500)]
    [InlineData(".25", 250)]
    [InlineData("1.2345", 1235)]
    [InlineData("50", 50_000)]
    [InlineData("1.", 1_000)]
    [InlineData(" 2 ", 2_000)]
    public void ConvertsValidKilometresToWholeMetres(string text, int expected)
    {
        Assert.True(DistanceLimit.TryParseMeters(text, out var meters, out var error));
        Assert.Equal(expected, meters);
        Assert.Null(error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TreatsAnEmptyFieldAsNoLimit(string? text)
    {
        Assert.True(DistanceLimit.TryParseMeters(text, out var meters, out _));
        Assert.Null(meters);
    }

    [Theory]
    [InlineData("1,5")]
    [InlineData("1e3")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("1.2.3")]
    [InlineData(".")]
    [InlineData("abc")]
    [InlineData("2 km")]
    public void RejectsAnythingButDigitsAndOneDot(string text)
    {
        Assert.False(DistanceLimit.TryParseMeters(text, out var meters, out _));
        Assert.Null(meters);
        Assert.Equal("Use numbers and one dot only, for example 0.5.", DistanceLimit.Validate(text));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.009")]
    [InlineData("50.01")]
    [InlineData("120")]
    public void RejectsDistancesOutsideTheRange(string text)
    {
        Assert.False(DistanceLimit.TryParseMeters(text, out _, out _));
        Assert.Equal("Enter a distance from 0.01 to 50 km.", DistanceLimit.Validate(text));
    }
}
