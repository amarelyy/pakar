using Pakar.Application.DTOs;
using Pakar.Domain.Services;

namespace Pakar.Application.Validation;

/// <summary>Turns hourly zone predictions into the forecast users see for one planned day and time.</summary>
public static class ForecastRules
{
    /// <summary>One zone with its hourly predicted rates for the planned day, or null when the model lacks it.</summary>
    public sealed record ZoneInput(Guid Id, string Name, int Capacity, IReadOnlyList<double>? HourlyRates);

    public static ParkingForecastDto Build(string day, TimeOnly time, IEnumerable<ZoneInput> zones)
    {
        var forecasts = zones.Select(zone => ForZone(zone, time))
            .OrderBy(zone => zone.Rate is null)
            .ThenBy(zone => zone.Rate)
            .ThenByDescending(zone => zone.ExpectedFree)
            .ThenBy(zone => zone.ZoneName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var known = forecasts.Where(zone => zone.Rate is not null && zone.Capacity > 0).ToList();
        var capacity = known.Sum(zone => zone.Capacity);
        double? overallRate = capacity == 0
            ? null
            : Math.Round(known.Sum(zone => zone.Rate!.Value * zone.Capacity) / capacity, 4);
        int? overallFree = capacity == 0 ? null : known.Sum(zone => zone.ExpectedFree!.Value);

        return new ParkingForecastDto(day, time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), forecasts, overallRate, overallFree, capacity);
    }

    private static ZoneForecastDto ForZone(ZoneInput zone, TimeOnly time)
    {
        var capacity = Math.Max(zone.Capacity, 0);
        if (zone.HourlyRates is not { Count: 24 } hourly)
            return new ZoneForecastDto(zone.Id, zone.Name, capacity, null, null, null);

        var rate = PredictionRules.RateAt(hourly, time);
        var free = (int)Math.Round(capacity * (1 - rate), MidpointRounding.AwayFromZero);
        var status = OccupancyCalculator.GetStatus(capacity, capacity - free).ToApiValue();
        return new ZoneForecastDto(zone.Id, zone.Name, capacity, rate, free, status);
    }
}
