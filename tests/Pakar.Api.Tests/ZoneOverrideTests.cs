using Pakar.Application.DTOs;
using Pakar.Application.Validation;
using Pakar.Domain.Services;

namespace Pakar.Api.Tests;

public class ZoneOverrideTests
{
    [Fact]
    public void WithoutAnOverrideTheComputedStatusIsUsed()
    {
        var (status, available, overridden) = OccupancyCalculator.Resolve(capacity: 10, occupied: 4, manual: null);
        Assert.Equal(ZoneOccupancyStatus.Available, status);
        Assert.Equal(6, available);
        Assert.False(overridden);
    }

    [Theory]
    [InlineData(ZoneOccupancyStatus.Full, 0)]
    [InlineData(ZoneOccupancyStatus.AlmostFull, 6)]
    [InlineData(ZoneOccupancyStatus.Available, 6)]
    public void AnOverrideReplacesTheStatusAndAFullZoneOffersNoSpots(ZoneOccupancyStatus manual, int expectedAvailable)
    {
        var (status, available, overridden) = OccupancyCalculator.Resolve(capacity: 10, occupied: 4, manual);
        Assert.Equal(manual, status);
        Assert.Equal(expectedAvailable, available);
        Assert.True(overridden);
    }

    [Theory]
    [InlineData(0, ZoneOccupancyStatus.Full)]
    [InlineData(1, ZoneOccupancyStatus.AlmostFull)]
    [InlineData(2, ZoneOccupancyStatus.AlmostFull)]
    [InlineData(3, ZoneOccupancyStatus.Available)]
    [InlineData(10, ZoneOccupancyStatus.Available)]
    public void TheStatusFollowsFromTheFreeSpaces(int free, ZoneOccupancyStatus expected)
    {
        var (spots, status, note, errors) = ZoneOverrideRules.Validate(new SetZoneOverrideRequest(free, "  Camera 2 is offline  "), 10);
        Assert.Empty(errors);
        Assert.Equal(free, spots);
        Assert.Equal(expected, status);
        Assert.Equal("Camera 2 is offline", note);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(11)]
    public void MissingOrImpossibleNumbersAreRejected(int? free)
    {
        var (_, status, _, errors) = ZoneOverrideRules.Validate(new SetZoneOverrideRequest(free, null), 10);
        Assert.Null(status);
        Assert.Contains(nameof(SetZoneOverrideRequest.AvailableSpots), errors.Keys);
    }

    [Fact]
    public void AnEnteredCountReplacesTheReadings()
    {
        var zone = ObservedOccupancy.Resolve(capacity: 15, occupied: 0, available: 0, ZoneOccupancyStatus.AlmostFull, manualFree: 3);
        Assert.Equal(("almost_full", 3, 0, 12), zone);
    }

    [Fact]
    public void AnEnteredCountNeverExceedsALoweredCapacity()
    {
        var zone = ObservedOccupancy.Resolve(capacity: 5, occupied: 0, available: 0, ZoneOccupancyStatus.Available, manualFree: 9);
        Assert.Equal(("available", 5, 0, 0), zone);
    }

    [Fact]
    public void ABlankNoteBecomesNullAndALongOneIsRejected()
    {
        Assert.Null(ZoneOverrideRules.Validate(new SetZoneOverrideRequest(1, "   "), 10).Note);
        var tooLong = new string('x', ZoneOverrideRules.MaxNoteLength + 1);
        Assert.Contains(nameof(SetZoneOverrideRequest.Note),
            ZoneOverrideRules.Validate(new SetZoneOverrideRequest(1, tooLong), 10).Errors.Keys);
    }
}
