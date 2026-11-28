namespace Pakar.Domain.Services;

/// <summary>FR 12: a video source counts as inactive when nothing has arrived from it within the timeout.</summary>
public static class CameraActivity
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    /// <summary>The oldest last-active time that still counts as active at <paramref name="nowUtc"/>.</summary>
    public static DateTime Cutoff(DateTime nowUtc) => nowUtc - Timeout;
}
