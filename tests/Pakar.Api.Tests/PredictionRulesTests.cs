using Pakar.Application.Validation;

namespace Pakar.Api.Tests;

public class PredictionRulesTests
{
    // Same expected values as tests/ai/test_occupancy_svr.py, so training and the API build equal inputs.
    [Fact]
    public void FeaturesMatchTheTrainingScript()
    {
        var values = PredictionRules.Features(2, 1, 6, "saturday");
        float[] expected = [0, 1, 1, 0, 0, 1, 0];
        Assert.Equal(expected.Length, values.Length);
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], values[i], 5);
    }

    [Theory]
    [InlineData(null, "weekday")]
    [InlineData("", "weekday")]
    [InlineData(" Sunday ", "sunday")]
    [InlineData("saturday", "saturday")]
    public void DayTypesAreNormalised(string? text, string expected) =>
        Assert.Equal(expected, PredictionRules.ParseDayType(text));

    [Fact]
    public void UnknownDayTypesAreRefused() => Assert.Null(PredictionRules.ParseDayType("holiday"));

    [Fact]
    public void AZoneOutsideTheModelIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PredictionRules.Features(2, 2, 0, "weekday"));
}
