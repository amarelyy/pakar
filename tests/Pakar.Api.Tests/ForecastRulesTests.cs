using Pakar.Application.Validation;

namespace Pakar.Api.Tests;

public class ForecastRulesTests
{
    private static readonly TimeOnly TenAm = new(10, 0);

    [Theory]
    [InlineData("Wednesday", "wednesday")]
    [InlineData(" sunday ", "sunday")]
    [InlineData("MONDAY", "monday")]
    public void DaysOfTheWeekAreNormalised(string text, string expected) =>
        Assert.Equal(expected, PredictionRules.ParseDay(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("weekday")]
    [InlineData("wed")]
    public void UnknownDaysAreRefused(string? text) => Assert.Null(PredictionRules.ParseDay(text));

    [Theory]
    [InlineData("monday", "weekday")]
    [InlineData("friday", "weekday")]
    [InlineData("saturday", "saturday")]
    [InlineData("sunday", "sunday")]
    public void DaysMapToTheModelDayType(string day, string expected) =>
        Assert.Equal(expected, PredictionRules.DayTypeOf(day));

    [Theory]
    [InlineData("10:00", 10, 0)]
    [InlineData("7:30", 7, 30)]
    [InlineData(" 23:59 ", 23, 59)]
    public void TimesUseTheTwentyFourHourClock(string text, int hour, int minute) =>
        Assert.Equal(new TimeOnly(hour, minute), PredictionRules.ParseTime(text));

    [Theory]
    [InlineData(null)]
    [InlineData("24:00")]
    [InlineData("10.00")]
    [InlineData("10 AM")]
    [InlineData("noon")]
    public void OtherTimesAreRefused(string? text) => Assert.Null(PredictionRules.ParseTime(text));

    [Fact]
    public void RateAtBlendsTheSurroundingHours()
    {
        var hourly = Hourly(hour => hour / 24.0);

        Assert.Equal(10 / 24.0, PredictionRules.RateAt(hourly, TenAm), 4);
        Assert.Equal(10.5 / 24.0, PredictionRules.RateAt(hourly, new TimeOnly(10, 30)), 4);
        // After 23:00 the rate moves toward midnight of the same day type.
        Assert.Equal(23 / 48.0, PredictionRules.RateAt(hourly, new TimeOnly(23, 30)), 4);
    }

    [Fact]
    public void ZonesAreOrderedFromTheMostLikelyToHaveSpace()
    {
        var busy = Zone("Busy", 10, 0.9);
        var quiet = Zone("Quiet", 10, 0.2);
        var unknown = new ForecastRules.ZoneInput(Guid.NewGuid(), "No model", 10, null);

        var forecast = ForecastRules.Build("wednesday", TenAm, [busy, unknown, quiet]);

        Assert.Equal(["Quiet", "Busy", "No model"], forecast.Zones.Select(zone => zone.ZoneName));
        Assert.Equal("wednesday", forecast.Day);
        Assert.Equal("10:00", forecast.Time);
    }

    [Fact]
    public void EachZoneGetsExpectedFreeSpacesAndAStatus()
    {
        var forecast = ForecastRules.Build("monday", TenAm,
            [Zone("Quiet", 10, 0.24), Zone("Busy", 10, 0.85), Zone("Packed", 10, 0.97)]);

        var byName = forecast.Zones.ToDictionary(zone => zone.ZoneName);
        Assert.Equal((8, "available"), (byName["Quiet"].ExpectedFree, byName["Quiet"].Status));
        Assert.Equal((2, "almost_full"), (byName["Busy"].ExpectedFree, byName["Busy"].Status));
        Assert.Equal((0, "full"), (byName["Packed"].ExpectedFree, byName["Packed"].Status));
    }

    [Fact]
    public void TheCampusTotalIsWeightedByCapacityAndSkipsUnknownZones()
    {
        var forecast = ForecastRules.Build("monday", TenAm,
        [
            Zone("Small", 10, 0.5),
            Zone("Large", 30, 0.1),
            new ForecastRules.ZoneInput(Guid.NewGuid(), "No model", 50, null)
        ]);

        Assert.Equal(40, forecast.OverallCapacity);
        Assert.Equal((0.5 * 10 + 0.1 * 30) / 40, forecast.OverallRate!.Value, 4);
        Assert.Equal(5 + 27, forecast.OverallExpectedFree);
    }

    [Fact]
    public void WithoutAModelThereIsNoTotal()
    {
        var forecast = ForecastRules.Build("monday", TenAm,
            [new ForecastRules.ZoneInput(Guid.NewGuid(), "No model", 10, null)]);

        Assert.Null(forecast.OverallRate);
        Assert.Null(forecast.OverallExpectedFree);
        Assert.Null(Assert.Single(forecast.Zones).Rate);
    }

    private static ForecastRules.ZoneInput Zone(string name, int capacity, double rate) =>
        new(Guid.NewGuid(), name, capacity, Hourly(_ => rate));

    private static double[] Hourly(Func<int, double> rate) => Enumerable.Range(0, 24).Select(rate).ToArray();
}
