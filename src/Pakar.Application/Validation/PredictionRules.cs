namespace Pakar.Application.Validation;

/// <summary>Model inputs of the occupancy prediction. Must match dl/scripts/occupancy_data.py.</summary>
public static class PredictionRules
{
    public static readonly IReadOnlyList<string> DayTypes = ["weekday", "saturday", "sunday"];

    /// <summary>The day type as the model knows it, or null when the text is not one. Empty means weekday.</summary>
    public static string? ParseDayType(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return DayTypes[0];
        var value = text.Trim().ToLowerInvariant();
        return DayTypes.Contains(value) ? value : null;
    }

    /// <summary>One-hot zone, hour of day on a circle, one-hot day type.</summary>
    public static float[] Features(int zoneCount, int zoneIndex, int hour, string dayType)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(zoneIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(zoneIndex, zoneCount);

        var values = new float[zoneCount + 2 + DayTypes.Count];
        values[zoneIndex] = 1;
        var angle = 2 * Math.PI * hour / 24;
        values[zoneCount] = (float)Math.Sin(angle);
        values[zoneCount + 1] = (float)Math.Cos(angle);
        for (var i = 0; i < DayTypes.Count; i++)
            values[zoneCount + 2 + i] = DayTypes[i] == dayType ? 1 : 0;
        return values;
    }
}
