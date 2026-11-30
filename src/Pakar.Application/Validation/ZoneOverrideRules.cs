using Pakar.Application.DTOs;
using Pakar.Domain.Services;

namespace Pakar.Application.Validation;

/// <summary>Validation of the manual zone status request (FR 17).</summary>
public static class ZoneOverrideRules
{
    public const int MaxNoteLength = 200;

    /// <summary>Returns the free spaces, the status that follows from them and the trimmed note, or the field errors.</summary>
    public static (int? FreeSpots, ZoneOccupancyStatus? Status, string? Note, Dictionary<string, string[]> Errors) Validate(
        SetZoneOverrideRequest? request, int capacity)
    {
        var errors = new Dictionary<string, string[]>();
        int? free = null;
        ZoneOccupancyStatus? status = null;

        if (request?.AvailableSpots is not { } entered)
            errors[nameof(SetZoneOverrideRequest.AvailableSpots)] = ["Enter the number of free spaces."];
        else if (entered < 0 || entered > capacity)
            errors[nameof(SetZoneOverrideRequest.AvailableSpots)] = [$"Free spaces must be between 0 and {capacity}."];
        else
        {
            free = entered;
            status = OccupancyCalculator.GetStatus(capacity, capacity - entered);
        }

        var note = request?.Note?.Trim();
        if (string.IsNullOrEmpty(note))
            note = null;
        else if (note.Length > MaxNoteLength)
            errors[nameof(SetZoneOverrideRequest.Note)] = [$"Note must be at most {MaxNoteLength} characters."];

        return (free, status, note, errors);
    }
}
