namespace Pakar.Domain.Services;

/// <summary>Public availability is based on readings, never on unobserved capacity.</summary>
public static class ObservedOccupancy
{
    public const string Unknown = "unknown";
    public static readonly TimeSpan Freshness = TimeSpan.FromMinutes(2);

    public static string StatusAt(string? status, DateTimeOffset? observedAt, DateTimeOffset now) =>
        (status is "available" or "occupied") && observedAt is { } at && now - at < Freshness
            ? status
            : Unknown;

    /// <summary>
    /// Zone numbers. A free-space count entered by an admin (FR 17) replaces the readings and decides the status;
    /// otherwise a manual status without a count, then the readings.
    /// </summary>
    public static (string Status, int Available, int Unknown, int Occupied) Resolve(
        int capacity, int occupied, int available, ZoneOccupancyStatus? manual, int? manualFree = null)
    {
        if (manualFree is { } entered)
        {
            var free = Math.Clamp(entered, 0, Math.Max(capacity, 0));
            var taken = Math.Max(capacity, 0) - free;
            return (OccupancyCalculator.GetStatus(capacity, taken).ToApiValue(), free, 0, taken);
        }

        var unknown = Math.Max(0, capacity - occupied - available);
        var status = manual?.ToApiValue() ?? (unknown > 0
            ? Unknown
            : OccupancyCalculator.GetStatus(capacity, occupied).ToApiValue());

        return (status, manual == ZoneOccupancyStatus.Full ? 0 : available, unknown, occupied);
    }
}
