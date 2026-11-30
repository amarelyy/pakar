using Pakar.Application.DTOs;
using Pakar.Web.Services;

namespace Pakar.Web.Tests;

public class ParkingZoneSearchTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PutsTheDestinationFirstWhenItMatchesTheFilters()
    {
        var destination = MakeZone("Destination", free: 1);
        var other = MakeZone("Other", free: 3);
        var state = new ParkingMapState();
        state.Reset([other, destination], Now);

        Assert.Equal([destination.Id, other.Id], new ParkingZoneSearch(destination.Id).Apply(state).Select(zone => zone.Id));
        Assert.Equal(other.Id, Assert.Single(new ParkingZoneSearch(destination.Id, MinimumFree: 2).Apply(state)).Id);
    }

    [Fact]
    public void CombinesMinimumFreeSpacesAndStatusWithLiveReadings()
    {
        var matching = MakeZone("Matching", free: 2);
        var belowMinimum = MakeZone("Below minimum", free: 1);
        var full = MakeZone("Full", free: 0);
        var state = new ParkingMapState();
        state.Reset([matching, belowMinimum, full], Now);
        var search = new ParkingZoneSearch(Status: "available", MinimumFree: 2);

        Assert.Equal(matching.Id, Assert.Single(search.Apply(state)).Id);
        Assert.Equal(full.Id, Assert.Single(new ParkingZoneSearch(Status: "full").Apply(state)).Id);

        state.Refresh(Now.AddMinutes(2));

        Assert.Empty(search.Apply(state));
    }

    private static ZoneDto MakeZone(string name, int free) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        TotalCapacity = 4,
        Spots = Enumerable.Range(0, 4).Select(index => new SpotDto
        {
            ObservedStatus = index < free ? "available" : "occupied",
            ObservedAt = Now
        }).ToList()
    };
}
