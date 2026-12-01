namespace Pakar.Application.Validation;

/// <summary>Model inputs of the occupancy prediction. Must match dl/scripts/occupancy_data.py.</summary>
public static class PredictionRules
{
    /// <summary>Answer for a zone the model was not trained on, for example one added later.</summary>
    public const string NoModelMessage = "No prediction model is available for this zone.";

    public static readonly IReadOnlyList<string> DayTypes = ["weekday", "saturday", "sunday"];

    /// <summary>The day type as the model knows it, or null when the text is not one. Empty means weekday.</summary>
    public static string? ParseDayType(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return DayTypes[0];
        var value = text.Trim().ToLowerInvariant();
        return DayTypes.Contains(value) ? value : null;
    }

    /// <summary>Days a user can plan for, Monday first. Monday to Friday use the "weekday" model input.</summary>
    public static readonly IReadOnlyList<string> Days =
        ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    /// <summary>The day of the week ("Wednesday", " sunday ") as a lower-case name, or null when it is not one.</summary>
    public static string? ParseDay(string? text)
    {
        var value = text?.Trim().ToLowerInvariant();
        return value is not null && Days.Contains(value) ? value : null;
    }

    /// <summary>The model's day type for a day of the week returned by <see cref="ParseDay"/>.</summary>
    public static string DayTypeOf(string day) => day switch
    {
        "saturday" => "saturday",
        "sunday" => "sunday",
        _ => "weekday"
    };

    /// <summary>A 24-hour clock time "HH:mm" (for example "10:00" or "16:30"), or null when it is not one.</summary>
    public static TimeOnly? ParseTime(string? text) =>
        TimeOnly.TryParseExact(text?.Trim(), ["H:mm", "HH:mm"], System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var time)
            ? time
            : null;

    /// <summary>
    /// The rate at a clock time, between the two surrounding hourly predictions. After 23:00 it moves toward
    /// midnight of the same day type.
    /// </summary>
    public static double RateAt(IReadOnlyList<double> hourlyRates, TimeOnly time)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(hourlyRates.Count, 24);
        var share = time.Minute / 60.0;
        var rate = hourlyRates[time.Hour] * (1 - share) + hourlyRates[(time.Hour + 1) % 24] * share;
        return Math.Round(Math.Clamp(rate, 0, 1), 4);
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
