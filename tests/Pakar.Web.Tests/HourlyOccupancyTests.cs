using Pakar.Application.DTOs;
using Pakar.Web.Services;

namespace Pakar.Web.Tests;

public class HourlyOccupancyTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);
    private static readonly DateTime TenThirty = new(2026, 12, 1, 10, 30, 0);

    private static double?[] Flat(double? value) => Enumerable.Repeat(value, 24).ToArray();

    [Theory]
    [InlineData(9, HourKind.Past)]
    [InlineData(10, HourKind.Now)]
    [InlineData(11, HourKind.Future)]
    public void HoursAreSplitAroundTheCurrentTime(int hour, HourKind expected) =>
        Assert.Equal(expected, HourlyOccupancy.KindOf(Day, hour, TenThirty));

    [Fact]
    public void ALocalDayStartsSevenHoursBeforeUtcMidnight()
    {
        var (from, to) = HourlyOccupancy.UtcWindow(Day);
        Assert.Equal(new DateTime(2026, 11, 30, 17, 0, 0, DateTimeKind.Utc), from);
        Assert.Equal(from.AddDays(1), to);
    }

    [Fact]
    public void RecordedPointsAreShownAtTheLocalHour()
    {
        var rates = HourlyOccupancy.Recorded(Day,
        [
            new ZoneHistoryPointDto(new DateTime(2026, 11, 30, 17, 0, 0), 20, 10, 0.5, 10),
            new ZoneHistoryPointDto(new DateTime(2026, 12, 1, 17, 0, 0), 20, 20, 1, 10)
        ]);

        Assert.Equal(0.5, rates[0]);
        // The second point belongs to the next local day.
        Assert.Equal(23, rates.Count(rate => rate is null));
    }

    [Fact]
    public void ZonesAreAveragedBySlotsAndMissingOnesLeftOut()
    {
        var combined = HourlyOccupancy.Combine([(30, Flat(1.0)), (10, Flat(0.2)), (10, Flat(null))]);
        Assert.Equal(0.8, combined[5]!.Value, 6);
        Assert.Null(HourlyOccupancy.Combine([(10, Flat(null))])[5]);
    }

    [Fact]
    public void PastShowsHistoryNowShowsLiveAndFutureShowsThePrediction()
    {
        var cells = HourlyOccupancy.Build(Day, TenThirty, Flat(0.4), Flat(0.9), 0.6);

        Assert.Equal(0.4, cells[9].Shown);
        Assert.False(cells[9].IsEstimate);
        Assert.Equal(0.6, cells[10].Shown);
        Assert.Equal(0.9, cells[11].Shown);
        Assert.True(cells[11].IsEstimate);
        Assert.Null(cells[11].Recorded);
    }

    [Fact]
    public void APastHourWithoutHistoryStaysEmpty()
    {
        var cell = HourlyOccupancy.Build(Day, TenThirty, Flat(null), Flat(0.9), null)[8];
        Assert.Null(cell.Shown);
    }

    [Fact]
    public void TheCurrentHourFallsBackToThePredictionWithoutReadings()
    {
        var cell = HourlyOccupancy.Build(Day, TenThirty, Flat(null), Flat(0.9), null)[10];
        Assert.Equal(0.9, cell.Shown);
        Assert.True(cell.IsEstimate);
    }
}
