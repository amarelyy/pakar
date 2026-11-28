using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pakar.Domain.Entities;
using Pakar.Domain.Services;
using Pakar.Infrastructure.Persistence;

namespace Pakar.Api.Realtime;

public static class IngestEndpoints
{
    public static void MapParkingRealtime(this WebApplication app)
    {
        app.MapHub<ParkingHub>("/hubs/parking");
        app.MapHub<FrameHub>(FrameHub.Route);

        app.MapGet("/api/parking/snapshot", (ParkingStateStore store) => store.GetSnapshot());

        // Edge devices and the video worker: authenticated by CameraAuthMiddleware, which guards every /api/ingest route.
        app.MapPost("/api/ingest/detections", IngestAsync);
    }

    /// <summary>
    /// Applies one detection batch: updates the realtime state, pushes SignalR events and saves history.
    /// Shared by the edge-device route and the admin browser route.
    /// </summary>
    internal static async Task<IResult> IngestAsync(
        IngestRequest req,
        AppDbContext db,
        ParkingStateStore store,
        IHubContext<ParkingHub> hub,
        IServiceScopeFactory scopeFactory,
        ILogger<ParkingStateStore> log)
    {
        var now = DateTimeOffset.UtcNow;
        if (req.Spots is null || req.Spots.Count > 500 ||
            req.Spots.Any(spot => spot is null || spot.AreaId != req.AreaId || spot.CameraId != req.CameraId ||
                spot.Status is not ("occupied" or "available" or ObservedOccupancy.Unknown) ||
                !double.IsFinite(spot.Confidence) || spot.Confidence is < 0 or > 1 ||
                spot.Timestamp > now.AddSeconds(5) || now - spot.Timestamp >= ObservedOccupancy.Freshness) ||
            req.Spots.Select(spot => spot.SpotId).Distinct().Count() != req.Spots.Count)
        {
            return Results.BadRequest("Invalid spot readings.");
        }

        var camera = await db.Cameras.AsNoTracking()
            .Where(c => c.ExternalId == req.CameraId)
            .Select(c => new { c.ZoneId, AreaId = c.Zone.ExternalId })
            .SingleOrDefaultAsync();
        if (camera is null)
            return Results.NotFound($"Camera {req.CameraId} is not registered.");
        if (camera.AreaId != req.AreaId)
            return Results.BadRequest("The camera does not belong to this area.");

        var spotIds = req.Spots.Select(spot => spot.SpotId).ToArray();
        var registeredCount = await db.Spots.CountAsync(spot => spot.ZoneId == camera.ZoneId && spotIds.Contains(spot.ExternalId));
        if (registeredCount != spotIds.Length)
            return Results.BadRequest("A slot does not belong to this area.");

        var (readings, changed, zone, cam, reactivated, dbDetections) = store.Apply(req);

        var persistTask = PersistToDatabaseAsync(scopeFactory, req, dbDetections, log);

        if (readings.Count > 0)
            await hub.Clients.Group(ParkingHub.AllGroup).SendAsync("SpotObservationsUpdated", readings);

        foreach (var s in changed.Where(spot => spot.Status != ObservedOccupancy.Unknown))
            await hub.Clients.Group(ParkingHub.AreaGroup(s.AreaId)).SendAsync("SpotStatusChanged", s);

        // Zone subscribers can now request an alternate against the updated database.
        await persistTask;

        if (changed.Count > 0)
            await hub.Clients.Group(ParkingHub.AllGroup).SendAsync("ZoneUpdated", zone);

        if (reactivated || req.Type == "heartbeat")
            await hub.Clients.Group(ParkingHub.AllGroup).SendAsync("CameraStatusChanged", cam);

        log.LogInformation("ingest cam={Cam} type={Type} changed={N} zone {Occ}/{Cap}",
            req.CameraId, req.Type, changed.Count, zone.Occupied, zone.Capacity);

        return Results.Ok(new { changed = changed.Count });
    }

    private static async Task PersistToDatabaseAsync(
        IServiceScopeFactory scopeFactory,
        IngestRequest req,
        List<(int SpotExtId, string Status, double Confidence, DateTimeOffset Ts)> detections,
        ILogger log)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTimeOffset.UtcNow;

            // The camera may have been deleted after the request was validated.
            var camera = await db.Cameras.FirstOrDefaultAsync(c => c.ExternalId == req.CameraId);
            if (camera is null)
            {
                log.LogWarning("Camera {Cam} was removed before its detections were saved.", req.CameraId);
                return;
            }

            camera.LastActiveTime = now.UtcDateTime;
            camera.IsActive = true;

            if (detections.Count > 0)
            {
                var spotExtIds = detections.Select(d => d.SpotExtId).Distinct().ToList();
                var spotMap = await db.Spots
                    .Where(s => spotExtIds.Contains(s.ExternalId))
                    .ToDictionaryAsync(s => s.ExternalId);

                foreach (var d in detections)
                {
                    var detection = new Detection
                    {
                        Timestamp = d.Ts.UtcDateTime,
                        ConfidenceScore = (float)d.Confidence,
                        Status = d.Status,
                        SpotExternalId = d.SpotExtId,
                        BoundingBoxJson = string.Empty,
                        SnapshotUrl = string.Empty,
                        CameraId = camera.Id,
                        SpotId = spotMap.TryGetValue(d.SpotExtId, out var sp) ? sp.Id : null,
                    };
                    db.Detections.Add(detection);

                    if (spotMap.TryGetValue(d.SpotExtId, out var spot))
                    {
                        spot.IsOccupied = d.Status == "occupied";
                        spot.LastUpdated = d.Ts.UtcDateTime;
                    }
                }
            }

            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Failed to save ingest from camera {Cam} (type {Type}).", req.CameraId, req.Type);
        }
    }
}

/// <summary>
/// FR 12: marks a video source inactive after 2 minutes without data, in the live state and in the database.
/// The database check also covers sources that stopped while the API was not running.
/// </summary>
public sealed class CameraWatchdog(
    ParkingStateStore store,
    IHubContext<ParkingHub> hub,
    IServiceScopeFactory scopeFactory,
    ILogger<CameraWatchdog> log) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                foreach (var cam in store.MarkStaleCameras(CameraActivity.Timeout))
                    await hub.Clients.Group(ParkingHub.AllGroup).SendAsync("CameraStatusChanged", cam, ct);
                await SaveInactiveAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A short database outage must not stop the watchdog, or the whole host with it.
                log.LogWarning(ex, "Could not update the inactive video sources; retrying in {Seconds} s.", Interval.TotalSeconds);
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task SaveInactiveAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cutoff = CameraActivity.Cutoff(DateTime.UtcNow);
        var changed = await db.Cameras
            .Where(c => c.IsActive && (c.LastActiveTime == null || c.LastActiveTime < cutoff))
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.IsActive, false), ct);
        if (changed > 0)
            log.LogInformation("Marked {Count} video source(s) inactive.", changed);
    }
}
