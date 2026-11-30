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
