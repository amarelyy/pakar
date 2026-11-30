namespace Pakar.Application.DTOs;

/// <summary>Public zone listing with its spots (FR 1, FR 3).</summary>
public class ZoneDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int TotalCapacity { get; set; }
    public int AvailableSpots { get; set; }
    public int OccupiedSpots { get; set; }
    public int UnknownSpots { get; set; }

    /// <summary>available, almost_full, full or unknown.</summary>
    public string Status { get; set; } = "unknown";

    /// <summary>True when an admin forced this status (FR 17) instead of it being computed from the spots.</summary>
    public bool IsOverridden { get; set; }
    public bool IsDemo { get; set; }

    /// <summary>Free spaces entered by an admin; when set, the counts and status come from it.</summary>
    public int? ManualFreeSpots { get; set; }

    // The numeric ID identifies the same zone in ParkingHub messages.
    public int? ExternalId { get; set; }
    public ZoneMapAreaDto? MapArea { get; set; }
    public List<SpotDto> Spots { get; set; } = new();
    public List<ZoneSourceDto> Sources { get; set; } = new();
}

public class SpotDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool IsOccupied { get; set; }
    public int? ExternalId { get; set; }
    public DateTime LastUpdated { get; set; }
    public string ObservedStatus { get; set; } = "unknown";
    public DateTimeOffset? ObservedAt { get; set; }
}

public sealed record ZoneSourceDto(int ExternalId, DateTime? LastActiveTime);
