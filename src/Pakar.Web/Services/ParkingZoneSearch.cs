using Pakar.Application.DTOs;
using Pakar.Application.Validation;
using Pakar.Domain.Services;

namespace Pakar.Web.Services;

public sealed record CampusBuilding(string Code, string Name, GeoPoint Location)
{
    // Approximate centers of the four department buildings on OpenStreetMap.
    // Ways: DTETI 120381154, DTK 121883242, DTMI 121883243, TNTF 120381150.
    public static IReadOnlyList<CampusBuilding> Destinations { get; } = Array.AsReadOnly<CampusBuilding>([
        new("DTETI", "Teknik Elektro dan Teknologi Informasi", new(-7.765889, 110.371737)),
        new("DTK", "Teknik Kimia", new(-7.765181, 110.371377)),
        new("DTMI", "Teknik Mesin dan Industri", new(-7.765655, 110.371059)),
        new("TNTF", "Teknik Nuklir dan Teknik Fisika", new(-7.766253, 110.372844))
    ]);
}

public sealed record ParkingZoneResult(ZoneDto Zone, double? DistanceMeters);

public sealed record ParkingZoneSearch(
    CampusBuilding? Building = null, int? MaxDistanceMeters = null,
    string Status = "", int? MinimumFree = null)
{
    private static readonly double[][] CampusBounds = ZoneMapAreaRules.CampusBounds;

    public bool IsFiltered => Building is not null || Status.Length > 0 || MinimumFree.HasValue;

    public IReadOnlyList<ParkingZoneResult> Apply(ParkingMapState state) => state.Zones
        .Where(zone => Status.Length == 0 || Status == state.DisplayStatus(zone))
        .Where(zone => MinimumFree is null or 0 ||
            (!state.IsWaitingForSource(zone) && zone.AvailableSpots >= MinimumFree.Value))
        .Select(zone => new ParkingZoneResult(zone, DistanceTo(zone)))
        .Where(result => Building is null || MaxDistanceMeters is null || result.DistanceMeters <= MaxDistanceMeters)
        .OrderBy(result => result.DistanceMeters ?? double.MaxValue)
        .ThenByDescending(result => result.Zone.AvailableSpots)
        .ThenBy(result => result.Zone.Name)
        .ToArray();

    private double? DistanceTo(ZoneDto zone)
    {
        if (Building is null)
            return null;

        // Use the drawn map area first, with the mapped slots as a fallback for older zones.
        var points = zone.MapArea?.Points is { Length: >= 3 } area
            ? area.Select(point => new GeoPoint(point.Latitude, point.Longitude))
            : zone.Spots.Select(spot => new GeoPoint(spot.Latitude, spot.Longitude));
        var locations = points.Where(point =>
            point.Latitude >= CampusBounds[0][0] && point.Latitude <= CampusBounds[1][0] &&
            point.Longitude >= CampusBounds[0][1] && point.Longitude <= CampusBounds[1][1]).ToArray();
        if (locations.Length == 0)
            return null;

        var center = new GeoPoint(locations.Average(point => point.Latitude), locations.Average(point => point.Longitude));
        return GeoDistance.HaversineMeters(Building.Location, center);
    }
}

/// <summary>
/// The distance limit typed in the parking search, in kilometres: digits with at most one dot,
/// from 0.01 to 50 km. An empty field means no limit.
/// </summary>
public static partial class DistanceLimit
{
    public const decimal MinKm = 0.01m;
    public const decimal MaxKm = 50m;
    public const string RangeText = "0.01 to 50 km";

    [System.Text.RegularExpressions.GeneratedRegex(@"^(\d+(\.\d*)?|\.\d+)$")]
    private static partial System.Text.RegularExpressions.Regex Format();

    /// <summary>Returns an error message for invalid text, or null when the text is valid or empty.</summary>
    public static string? Validate(string? text) => TryParseMeters(text, out _, out var error) ? null : error;

    /// <summary>Converts the text to whole metres (rounded up). Empty text gives null meaning no limit.</summary>
    public static bool TryParseMeters(string? text, out int? meters, out string? error)
    {
        meters = null;
        error = null;
        var value = text?.Trim() ?? "";
        if (value.Length == 0)
            return true;

        if (!Format().IsMatch(value) ||
            !decimal.TryParse(value, System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var km))
        {
            error = "Use numbers and one dot only, for example 0.5.";
            return false;
        }

        if (km < MinKm || km > MaxKm)
        {
            error = $"Enter a distance from {RangeText}.";
            return false;
        }

        meters = (int)Math.Ceiling(km * 1000);
        return true;
    }
}
