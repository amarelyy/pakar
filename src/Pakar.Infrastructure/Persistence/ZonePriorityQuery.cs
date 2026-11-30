using Pakar.Domain.Entities;

namespace Pakar.Infrastructure.Persistence;

internal static class ZonePriorityQuery
{
    public static IOrderedQueryable<ParkingZone> OrderByRecommendationPriority(this IQueryable<ParkingZone> zones) =>
        zones.OrderBy(zone => zone.RecommendationPriority ?? int.MaxValue).ThenBy(zone => zone.ExternalId);
}
