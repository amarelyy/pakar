using Pakar.Application.DTOs;

namespace Pakar.Web.Services;

public enum HourKind
{
    Past,
    Now,
    Future
}

/// <summary>One hour of a day on the busy-hours chart. Rates are shares of occupied slots, 0 to 1.</summary>
public sealed record HourCell(int Hour, HourKind Kind, double? Recorded, double? Predicted, double? Live)
{
    /// <summary>
    /// What the bar shows: past hours only recorded data, future hours only the prediction, and the running hour
    /// the live reading, else what was recorded so far, else the prediction.
    /// </summary>
    public double? Shown => Kind switch
    {
        HourKind.Past => Recorded,
        HourKind.Future => Predicted,
        _ => Live ?? Recorded ?? Predicted
    };

    /// <summary>True when the bar is an estimate and not a reading.</summary>
    public bool IsEstimate => Kind == HourKind.Future || (Kind == HourKind.Now && Live is null && Recorded is null);
}

/// <summary>Joins recorded history, predictions and the live reading into the 24 hours of one day (WIB).</summary>
public static class HourlyOccupancy
{
    public const int Hours = 24;

    /// <summary>Yogyakarta time is seven hours ahead of UTC all year.</summary>
    public static readonly TimeSpan LocalOffset = TimeSpan.FromHours(7);

    public static HourKind KindOf(DateOnly date, int hour, DateTime localNow)
    {
        var start = date.ToDateTime(new TimeOnly(hour, 0));
        if (start.AddHours(1) <= localNow)
            return HourKind.Past;
        return start <= localNow ? HourKind.Now : HourKind.Future;
    }

    /// <summary>The UTC window of one local day.</summary>
    public static (DateTime From, DateTime To) UtcWindow(DateOnly date)
    {
        var from = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue) - LocalOffset, DateTimeKind.Utc);
        return (from, from.AddDays(1));
    }

    /// <summary>Recorded rate per local hour of the given day; null where nothing was recorded.</summary>
    public static double?[] Recorded(DateOnly date, IEnumerable<ZoneHistoryPointDto> points)
    {
        var rates = new double?[Hours];
        foreach (var point in points)
        {
            var local = point.Time + LocalOffset;
            if (DateOnly.FromDateTime(local) == date)
                rates[local.Hour] = point.OccupancyRate;
        }

        return rates;
    }

    /// <summary>
    /// Average over zones, weighted by their number of slots. A zone without a value for an hour is left out of it.
    /// </summary>
    public static double?[] Combine(IReadOnlyList<(int Slots, IReadOnlyList<double?> Rates)> zones)
    {
        var result = new double?[Hours];
        for (var hour = 0; hour < Hours; hour++)
        {
            double total = 0;
            var slots = 0;
            foreach (var zone in zones)
            {
                if (hour >= zone.Rates.Count || zone.Rates[hour] is not { } rate)
                    continue;
                total += rate * zone.Slots;
                slots += zone.Slots;
            }

            result[hour] = slots == 0 ? null : total / slots;
        }

        return result;
    }

    public static IReadOnlyList<HourCell> Build(DateOnly date, DateTime localNow,
        IReadOnlyList<double?> recorded, IReadOnlyList<double?> predicted, double? live) =>
        Enumerable.Range(0, Hours).Select(hour =>
        {
            var kind = KindOf(date, hour, localNow);
            return new HourCell(hour, kind,
                kind == HourKind.Future ? null : recorded[hour],
                predicted[hour],
                kind == HourKind.Now ? live : null);
        }).ToList();
}
