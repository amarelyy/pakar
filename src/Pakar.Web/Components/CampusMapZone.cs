using System.Globalization;
using Pakar.Application.DTOs;
using Pakar.Application.Validation;
using Pakar.Web.Services;

namespace Pakar.Web.Components;

/// <summary>Text, colors and coordinates that Leaflet renders for a parking zone.</summary>
public sealed record CampusMapZone(
    Guid Id, string Label, string Title, string Count, string Description, string Color, bool Stale,
    bool IsPolygon, double[][] Coordinates, CampusMapSpot[] Spots)
{
    private const string FreeColor = "#149e64";
    private const string FullColor = "#d8283c";
    private const string UnknownColor = "#9aa5b1";

    public static CampusMapZone Create(ZoneDto zone, ParkingMapState state, DateTimeOffset now)
    {
        var waiting = state.IsWaitingForSource(zone);
        var stale = state.IsStale(zone, now);
        var spots = zone.Spots
            .Where(spot => ZoneMapAreaRules.Contains(spot.Latitude, spot.Longitude))
            .Select(spot => new CampusMapSpot(
                [spot.Latitude, spot.Longitude],
                $"{spot.Name}: {ParkingMapState.SpotLabel(waiting ? "unknown" : spot.ObservedStatus)}",
                SpotColor(stale ? "unknown" : spot.ObservedStatus)))
            .ToArray();

        var isPolygon = zone.MapArea is { Points.Length: >= 3 };
        var coordinates = isPolygon
            ? zone.MapArea!.Points.Select(point => new[] { point.Latitude, point.Longitude }).ToArray()
            : spots.Select(spot => spot.Location).ToArray();

        var note = zone switch
        {
            { IsDemo: true } => " · demo data",
            _ when waiting => " · waiting for first update",
            _ when stale => " · stale data",
            { UnknownSpots: > 0 } => FormattableString.Invariant($" · {zone.UnknownSpots} with unknown status"),
            _ => ""
        };

        return new CampusMapZone(
            zone.Id, zone.MapArea?.Label ?? DefaultLabel(zone), zone.Name + note,
            waiting ? "—" : zone.AvailableSpots.ToString(CultureInfo.InvariantCulture), waiting ? "" : " free",
            ColorFor(stale ? "unknown" : zone.Status), stale, isPolygon, coordinates, spots);
    }

    private static string DefaultLabel(ZoneDto zone)
    {
        if (!zone.Name.StartsWith("Teknik ", StringComparison.Ordinal))
            return zone.Name;

        return zone.Spots.FirstOrDefault()?.Name.Split('-', 2)[0] switch
        {
            "TK" => "DTK",
            "TMI" => "DTMI",
            "TETI" => "DTETI",
            "TNTF" => "DTNTF",
            _ => zone.Name
        };
    }

    private static string SpotColor(string status) => status switch
    {
        "available" => FreeColor,
        "occupied" => FullColor,
        _ => UnknownColor
    };

    private static string ColorFor(string status) => status switch
    {
        "available" => FreeColor,
        "almost_full" => "#f0a20f",
        "full" => FullColor,
        _ => UnknownColor
    };
}

public sealed record CampusMapSpot(double[] Location, string Label, string Color);
