using Pakar.Api.Security;
using Pakar.Application.Interfaces;

namespace Pakar.Api.Endpoints;

/// <summary>Predicted busy hours per zone, for admins.</summary>
public static class PredictionEndpoints
{
    public static void MapPredictionEndpoints(this WebApplication app)
    {
        app.MapGet("/api/predictions/zones/{id:guid}", async (
                Guid id, string? day, IOccupancyPredictionService service, CancellationToken ct) =>
            (await service.PredictDayAsync(id, day, ct)).ToHttpResult())
            .RequireAuthorization(AuthPolicies.AdminOnly)
            .WithTags("Admin - Predictions");
    }
}
