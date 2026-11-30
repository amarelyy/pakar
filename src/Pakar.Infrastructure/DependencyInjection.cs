using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pakar.Application.Interfaces;
using Pakar.Infrastructure.Prediction;
using Pakar.Infrastructure.Services;

namespace Pakar.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers the EF Core implementations of the Application interfaces.</summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IZoneQueryService, ZoneQueryService>();
        services.AddScoped<IUserManagementService, UserManagementService>();
        services.AddScoped<IFacilityAdminService, FacilityAdminService>();
        services.AddScoped<IRoiService, RoiService>();
        services.AddScoped<IZoneOverrideService, ZoneOverrideService>();
        services.AddScoped<IDetectionHistoryService, DetectionHistoryService>();
        services.AddSingleton<OccupancyModel>();
        services.AddScoped<IOccupancyPredictionService, OccupancyPredictionService>();
        return services;
    }
}
