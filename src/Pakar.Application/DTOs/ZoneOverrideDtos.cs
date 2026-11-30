namespace Pakar.Application.DTOs;

/// <summary>Admin request to set a zone's free spaces by hand (FR 17). The status is calculated from the number.</summary>
public sealed record SetZoneOverrideRequest(int? AvailableSpots, string? Note);

/// <summary>An active manual status. ZoneExternalId is the area id used by the realtime hub.</summary>
public sealed record ZoneOverrideDto(
    Guid ZoneId,
    string ZoneName,
    int ZoneExternalId,
    string Status,
    string? Note,
    DateTime SetAt,
    string? SetBy,
    int? AvailableSpots = null);

/// <summary>The zone an override was cleared from, so the caller can refresh its realtime state.</summary>
public sealed record ZoneRefDto(Guid ZoneId, string ZoneName, int ZoneExternalId);
