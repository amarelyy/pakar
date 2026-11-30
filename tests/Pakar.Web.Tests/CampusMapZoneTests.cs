using Pakar.Application.DTOs;
using Pakar.Web.Components;
using Pakar.Web.Services;

namespace Pakar.Web.Tests;

public class CampusMapZoneTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void UsesSavedPolygonAndKeepsOnlyLocatedSpotMarkers()
    {
        var zone = new ZoneDto
        {
            Name = "Teknik Mesin",
            Status = "available",
            AvailableSpots = 3,
            IsDemo = true,
            MapArea = new ZoneMapAreaDto(
                [new(-7.767, 110.373), new(-7.766, 110.373), new(-7.766, 110.374)], "Mesin"),
            Spots =
            [
                new SpotDto { Name = "TMI-1", Latitude = -7.7665, Longitude = 110.3735, ObservedStatus = "occupied" },
                new SpotDto { Name = "TMI-2", Latitude = -7.79, Longitude = 110.3735 },
                new SpotDto { Name = "TMI-3", Latitude = double.NaN, Longitude = 110.3735 }
            ]
        };

        var entry = CampusMapZone.Create(zone, new ParkingMapState(), Now);

        Assert.True(entry.IsPolygon);
        Assert.Equal(new[] { -7.767, 110.373 }, entry.Coordinates[0]);
        Assert.Equal(3, entry.Coordinates.Length);
        Assert.Equal("Mesin", entry.Label);
        Assert.Equal("Teknik Mesin · demo data", entry.Title);
        Assert.Equal(("3", " free", "#149e64"), (entry.Count, entry.Description, entry.Color));
        var spot = Assert.Single(entry.Spots);
        Assert.Equal(new[] { -7.7665, 110.3735 }, spot.Location);
        Assert.Equal(("TMI-1: Occupied", "#d8283c"), (spot.Label, spot.Color));
    }

    [Fact]
    public void FallsBackToCampusSpotCoordinatesAndShowsWaitingStatus()
    {
        var zone = new ZoneDto
        {
            ExternalId = 10,
            Name = "Teknik Kimia",
            Spots =
            [
                new SpotDto { Name = "TK-1", Latitude = -7.7705, Longitude = 110.3694, ObservedStatus = "available" },
                new SpotDto { Name = "TK-2", Latitude = -7.7705001, Longitude = 110.3694 }
            ]
        };

        var entry = CampusMapZone.Create(zone, new ParkingMapState(), Now);

        Assert.False(entry.IsPolygon);
        Assert.True(entry.Stale);
        Assert.Equal("DTK", entry.Label);
        Assert.Equal("Teknik Kimia · waiting for first update", entry.Title);
        Assert.Equal(("—", "", "#9aa5b1"), (entry.Count, entry.Description, entry.Color));
        Assert.Equal(new[] { -7.7705, 110.3694 }, Assert.Single(entry.Coordinates));
        var spot = Assert.Single(entry.Spots);
        Assert.Equal(("TK-1: Unknown", "#9aa5b1"), (spot.Label, spot.Color));
    }

    [Fact]
    public void ExistingSourceKeepsItsCountWhenStaleAndUnknownNoteWhenFresh()
    {
        var zone = new ZoneDto
        {
            Name = "Library",
            ExternalId = 10,
            TotalCapacity = 3,
            Sources = [new ZoneSourceDto(1, Now.UtcDateTime)],
            Spots =
            [
                new SpotDto
                {
                    Name = "Library-1", Latitude = -7.7665, Longitude = 110.3735,
                    ObservedStatus = "available", ObservedAt = Now
                }
            ]
        };
        var state = new ParkingMapState();
        state.Reset([zone], Now);

        var fresh = CampusMapZone.Create(zone, state, Now);
        Assert.Equal("Library · 2 with unknown status", fresh.Title);
        Assert.Equal("1", fresh.Count);
        Assert.Equal("#149e64", Assert.Single(fresh.Spots).Color);

        var stale = CampusMapZone.Create(zone, state, Now.AddMinutes(3));
        Assert.Equal("Library · stale data", stale.Title);
        Assert.Equal(("1", " free", "#9aa5b1"), (stale.Count, stale.Description, stale.Color));
        var spot = Assert.Single(stale.Spots);
        Assert.Equal(("Library-1: Free", "#9aa5b1"), (spot.Label, spot.Color));
    }
}
