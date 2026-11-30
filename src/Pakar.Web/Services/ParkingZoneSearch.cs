using Pakar.Application.DTOs;

namespace Pakar.Web.Services;

public sealed record ParkingZoneSearch(Guid? DestinationZoneId = null, string Status = "", int? MinimumFree = null)
{
    public bool IsFiltered => DestinationZoneId.HasValue || Status.Length > 0 || MinimumFree.HasValue;

    public IReadOnlyList<ZoneDto> Apply(ParkingMapState state) => state.Zones
        .Where(zone => Status.Length == 0 || Status == state.DisplayStatus(zone))
        .Where(zone => MinimumFree is null or 0 ||
            (!state.IsWaitingForSource(zone) && zone.AvailableSpots >= MinimumFree.Value))
        .OrderByDescending(zone => zone.Id == DestinationZoneId)
        .ThenByDescending(zone => zone.AvailableSpots)
        .ThenBy(zone => zone.Name)
        .ToArray();
}
