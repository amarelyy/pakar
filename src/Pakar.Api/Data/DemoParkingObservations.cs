using Microsoft.EntityFrameworkCore;
using Pakar.Api.Realtime;
using Pakar.Application.DTOs;
using Pakar.Application.Interfaces;
using Pakar.Infrastructure.Persistence;

namespace Pakar.Api.Data;

/// <summary>Read-only sample occupancy for the local demo. Real readings take precedence an entire zone at a time.</summary>
internal sealed class DemoParkingObservations(ParkingStateStore live, TimeProvider clock) : IParkingObservations
{
    private sealed record DemoZone(int AreaId, DemoSpot[] Spots);
    private sealed record DemoSpot(int Id, string Name);

    private static readonly int[] FreeCounts = [4, 2, 0, 1, 3];
    private static readonly TimeSpan StepDuration = TimeSpan.FromSeconds(12);
    private DemoZone[] zones = [];
    private DateTimeOffset startedAt;

    public async Task LoadAsync(AppDbContext db)
    {
        var rows = await db.Zones.AsNoTracking().Where(zone => zone.TotalCapacity == ParkingSeed.SlotsPerZone)
            .Select(zone => new
            {
                zone.Name,
                zone.ExternalId,
                Spots = zone.Spots.OrderBy(spot => spot.Name).Select(spot => new DemoSpot(spot.ExternalId, spot.Name)).ToArray()
            }).OrderBy(zone => zone.Name).ToListAsync();

        zones = rows.Where(zone => IsDemoLayout(zone.Name, zone.Spots))
            .Select(zone => new DemoZone(zone.ExternalId, zone.Spots)).ToArray();
        startedAt = clock.GetUtcNow();
    }

    public IReadOnlyDictionary<int, SpotView> Read()
    {
        var readings = live.Read();
        if (zones.Length == 0)
            return readings;

        var withDemo = new Dictionary<int, SpotView>(readings);
        var liveAreas = readings.Values.Select(spot => spot.AreaId).ToHashSet();
        var now = clock.GetUtcNow();
        var step = Math.Max(0, (now - startedAt).Ticks / StepDuration.Ticks);
        for (var zoneIndex = 0; zoneIndex < zones.Length; zoneIndex++)
        {
            var zone = zones[zoneIndex];
            if (liveAreas.Contains(zone.AreaId))
                continue;

            var free = FreeCounts[(int)((step + zoneIndex) % FreeCounts.Length)];
            for (var slotIndex = 0; slotIndex < zone.Spots.Length; slotIndex++)
            {
                var spot = zone.Spots[slotIndex];
                var status = slotIndex < free ? "available" : "occupied";
                withDemo[spot.Id] = new SpotView(spot.Id, spot.Name, zone.AreaId, status, 1, now, IsDemo: true);
            }
        }

        return withDemo;
    }

    private static bool IsDemoLayout(string zoneName, DemoSpot[] spots)
    {
        var prefix = ParkingSeed.DemoSpotPrefix(zoneName);
        return prefix is not null && spots.Select(spot => spot.Name).SequenceEqual(
            Enumerable.Range(1, ParkingSeed.SlotsPerZone).Select(index => $"{prefix}-{index:D2}"));
    }
}
