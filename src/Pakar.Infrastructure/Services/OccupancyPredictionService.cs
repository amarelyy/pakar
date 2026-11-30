using Microsoft.EntityFrameworkCore;
using Pakar.Application.Common;
using Pakar.Application.DTOs;
using Pakar.Application.Interfaces;
using Pakar.Application.Validation;
using Pakar.Domain.Services;
using Pakar.Infrastructure.Persistence;
using Pakar.Infrastructure.Prediction;

namespace Pakar.Infrastructure.Services;

public sealed class OccupancyPredictionService(AppDbContext db, OccupancyModel model) : IOccupancyPredictionService
{
    public async Task<OperationResult<OccupancyPredictionDto>> PredictDayAsync(Guid zoneId, string? dayType, CancellationToken ct = default)
    {
        if (PredictionRules.ParseDayType(dayType) is not { } day)
            return OperationResult<OccupancyPredictionDto>.Invalid("Day", "Day must be weekday, saturday or sunday.");

        var zone = await db.Zones.AsNoTracking()
            .Where(z => z.Id == zoneId)
            .Select(z => new { z.Id, z.Name })
            .FirstOrDefaultAsync(ct);
        if (zone is null)
            return OperationResult<OccupancyPredictionDto>.NotFound("Zone not found.");

        if (model.PredictDay(zone.Id, day) is not { } rates)
            return OperationResult<OccupancyPredictionDto>.NotFound("No prediction model is available for this zone.");

        var peak = rates.Max();
        return OperationResult<OccupancyPredictionDto>.Ok(
            new OccupancyPredictionDto(zone.Id, zone.Name, day, rates, rates.ToList().IndexOf(peak), peak));
    }

    public async Task<OperationResult<ParkingForecastDto>> ForecastAsync(string? day, string? time, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string[]>();
        var parsedDay = PredictionRules.ParseDay(day);
        if (parsedDay is null)
            errors["Day"] = ["Day must be a day of the week, for example wednesday."];
        var parsedTime = PredictionRules.ParseTime(time);
        if (parsedTime is null)
            errors["Time"] = ["Time must be a 24-hour time such as 10:00 or 16:30."];
        if (errors.Count > 0)
            return OperationResult<ParkingForecastDto>.Invalid(errors);

        // Same capacity rule as the live map: never fewer slots than are mapped.
        var zones = await db.Zones.AsNoTracking()
            .Where(z => z.DeletedAt == null)
            .Select(z => new { z.Id, z.Name, z.TotalCapacity, Spots = z.Spots.Count })
            .ToListAsync(ct);

        var dayType = PredictionRules.DayTypeOf(parsedDay!);
        var inputs = zones.Select(zone => new ForecastRules.ZoneInput(
            zone.Id, zone.Name, OccupancyCalculator.EffectiveCapacity(zone.TotalCapacity, zone.Spots),
            model.PredictDay(zone.Id, dayType)));
        return OperationResult<ParkingForecastDto>.Ok(ForecastRules.Build(parsedDay!, parsedTime!.Value, inputs));
    }
}
