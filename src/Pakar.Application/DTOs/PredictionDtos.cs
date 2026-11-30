namespace Pakar.Application.DTOs;

/// <summary>
/// Predicted share of occupied slots (0 to 1) of one zone for every hour of a day type, in Yogyakarta time.
/// Index 0 of HourlyRates is 00:00.
/// </summary>
public sealed record OccupancyPredictionDto(
    Guid ZoneId,
    string ZoneName,
    string DayType,
    IReadOnlyList<double> HourlyRates,
    int PeakHour,
    double PeakRate);

/// <summary>
/// Predicted occupancy of one zone at the planned time. Rate is the share of occupied slots (0 to 1); Rate,
/// ExpectedFree and Status are null when the model does not know the zone.
/// </summary>
public sealed record ZoneForecastDto(
    Guid ZoneId,
    string ZoneName,
    int Capacity,
    double? Rate,
    int? ExpectedFree,
    string? Status);

/// <summary>
/// Predicted occupancy of every zone for a day of the week and a time (Yogyakarta time), with the campus total
/// weighted by capacity. Zones are ordered from the most likely to have free space.
/// </summary>
public sealed record ParkingForecastDto(
    string Day,
    string Time,
    IReadOnlyList<ZoneForecastDto> Zones,
    double? OverallRate,
    int? OverallExpectedFree,
    int OverallCapacity);
