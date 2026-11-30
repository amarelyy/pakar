using Pakar.Application.Common;
using Pakar.Application.DTOs;

namespace Pakar.Application.Interfaces;

public interface IOccupancyPredictionService
{
    /// <summary>Predicted occupancy per hour of one zone for a weekday, Saturday or Sunday.</summary>
    Task<OperationResult<OccupancyPredictionDto>> PredictDayAsync(Guid zoneId, string? dayType, CancellationToken ct = default);
}
