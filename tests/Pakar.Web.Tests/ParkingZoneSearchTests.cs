using Pakar.Application.DTOs;
using Pakar.Web.Services;

namespace Pakar.Web.Tests;

public class ParkingZoneSearchTests
{
    private static readonly CampusBuilding Building = CampusBuilding.Destinations.Single(building => building.Code == "DTETI");
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SortsByDistanceUsingMapAreaBeforeFallingBackToSlots()
    {
        var far = MakeZone("Far", offset: .0015, free: 3);
        var near = MakeZone("Near", offset: .0003, free: 2);
        var drawnArea = MakeZone("Drawn area", offset: .0015, free: 1);
        drawnArea.MapArea = new([
            new(Building.Location.Latitude, Building.Location.Longitude),
            new(Building.Location.Latitude + .0001, Building.Location.Longitude),
            new(Building.Location.Latitude, Building.Location.Longitude + .0001)
        ]);
        var missing = MakeZone("Missing coordinates", offset: .0001, free: 4);
        missing.Spots.ForEach(spot => spot.Latitude = 0);
        var state = new ParkingMapState();
        state.Reset([far, near, missing, drawnArea], Now);

        var results = new ParkingZoneSearch(Building).Apply(state);

        Assert.Equal([drawnArea.Id, near.Id, far.Id, missing.Id], results.Select(result => result.Zone.Id));
        Assert.InRange(results[0].DistanceMeters!.Value, 0, 10);
        Assert.Null(results[^1].DistanceMeters);
    }

    [Fact]
    public void CombinesRadiusAvailabilityStatusAndExactZoneWithLiveReadings()
    {
        var nearby = MakeZone("Nearby", offset: .0003, free: 2);
        var far = MakeZone("Far", offset: .0015, free: 3);
        var full = MakeZone("Full", offset: .0001, free: 0);
        var missing = MakeZone("Unmapped", offset: .0001, free: 3);
        missing.Spots.ForEach(spot => spot.Latitude = 0);
        var state = new ParkingMapState();
        state.Reset([nearby, far, full, missing], Now);
        var search = new ParkingZoneSearch(Building, MaxDistanceMeters: 100, Status: "available", MinimumFree: 2);

        Assert.Equal(nearby.Id, Assert.Single(search.Apply(state)).Zone.Id);
        Assert.Empty((search with { ZoneId = far.Id }).Apply(state));

        state.Refresh(Now.AddMinutes(2));

        Assert.Empty(search.Apply(state));
    }

    private static ZoneDto MakeZone(string name, double offset, int free) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        TotalCapacity = 4,
        Spots = Enumerable.Range(0, 4).Select(index => new SpotDto
        {
            Latitude = Building.Location.Latitude + offset,
            Longitude = Building.Location.Longitude,
            ObservedStatus = index < free ? "available" : "occupied",
            ObservedAt = Now
        }).ToList()
    };
}
