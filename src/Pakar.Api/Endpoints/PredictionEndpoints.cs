using Pakar.Api.Security;
using Pakar.Application.Interfaces;

namespace Pakar.Api.Endpoints;

/// <summary>Predicted busy hours per zone for admins, and the public forecast for planning a visit.</summary>
public static class PredictionEndpoints
{
    public static void MapPredictionEndpoints(this WebApplication app)
    {
        app.MapGet("/api/predictions/zones/{id:guid}", async (
                Guid id, string? day, IOccupancyPredictionService service, CancellationToken ct) =>
            (await service.PredictDayAsync(id, day, ct)).ToHttpResult())
            .RequireAuthorization(AuthPolicies.AdminOnly)
            .WithTags("Admin - Predictions");

        // Public: anyone planning a trip can ask how full the zones are likely to be, for example
        // GET /api/parking/forecast?day=wednesday&time=10:00 (Yogyakarta time).
        app.MapGet("/api/parking/forecast", async (
                string? day, string? time, IOccupancyPredictionService service, CancellationToken ct) =>
            (await service.ForecastAsync(day, time, ct)).ToHttpResult())
            .AllowAnonymous()
            .WithTags("Parking");
    }
}
