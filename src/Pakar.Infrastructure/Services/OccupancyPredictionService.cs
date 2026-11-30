using Microsoft.EntityFrameworkCore;
using Pakar.Application.Common;
using Pakar.Application.DTOs;
using Pakar.Application.Interfaces;
using Pakar.Application.Validation;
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
}
