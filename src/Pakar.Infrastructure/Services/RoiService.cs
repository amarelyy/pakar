using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pakar.Application.Common;
using Pakar.Application.Interfaces;
using Pakar.Application.Validation;
using Pakar.Domain.Entities;
using Pakar.Infrastructure.Persistence;
using Pakar.Shared.Dtos;

namespace Pakar.Infrastructure.Services;

public sealed class RoiService(AppDbContext db, TimeProvider clock) : IRoiService
{
    public async Task<OperationResult<CameraRoisDto>> GetAsync(Guid cameraId, CancellationToken ct)
    {
        var camera = await db.Cameras.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cameraId, ct);
        if (camera is null) return OperationResult<CameraRoisDto>.NotFound("Video source not found.");
        var spots = await db.Spots.AsNoTracking().Where(s => s.ZoneId == camera.ZoneId).OrderBy(s => s.ExternalId)
            .Select(s => new RoiSpotDto(s.Id, s.Name, s.ExternalId)).ToListAsync(ct);
        var rois = await db.SpotRois.AsNoTracking().Include(r => r.Spot)
            .Where(r => r.CameraId == cameraId && r.Spot.ZoneId == camera.ZoneId).OrderBy(r => r.Spot.ExternalId).ToListAsync(ct);
        return OperationResult<CameraRoisDto>.Ok(new(cameraId, camera.ExternalId, camera.ZoneId,
            rois.Select(r => new RoiSlotDto(r.SpotId, r.Spot.Name, r.Spot.ExternalId, Read(r.PointsJson), r.UpdatedAt)).ToList(), spots));
    }

    public async Task<OperationResult<CameraRoisDto>> ReplaceAsync(Guid cameraId, RoiRequest request, CancellationToken ct)
    {
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            try
            {
                var camera = await db.Cameras.FirstOrDefaultAsync(c => c.Id == cameraId, ct);
                if (camera is null) return OperationResult<CameraRoisDto>.NotFound("Video source not found.");
                var ids = await db.Spots.Where(s => s.ZoneId == camera.ZoneId).Select(s => s.Id).ToHashSetAsync(ct);
                if (request.ExpectedSpotIds is not null && !ids.SetEquals(request.ExpectedSpotIds))
                    return OperationResult<CameraRoisDto>.Conflict("The zone's parking spots changed. Reload and retry.");
                var errors = RoiRules.Validate(request, ids);
                if (errors.Count > 0) return OperationResult<CameraRoisDto>.Invalid(errors);
                var existing = await db.SpotRois.Where(r => r.CameraId == cameraId).ToListAsync(ct);
                var keep = request.Slots!.Select(s => s.SpotId).ToHashSet();
                db.SpotRois.RemoveRange(existing.Where(r => !keep.Contains(r.SpotId)));
                foreach (var slot in request.Slots!)
                {
                    var roi = existing.FirstOrDefault(r => r.SpotId == slot.SpotId);
                    if (roi is null) { roi = new SpotRoi { CameraId = cameraId, SpotId = slot.SpotId }; db.SpotRois.Add(roi); }
                    roi.PointsJson = SerializePoints(slot.Points!);
                    roi.UpdatedAt = clock.GetUtcNow().UtcDateTime;
                }
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return await GetAsync(cameraId, ct);
            }
            catch (Exception ex) when (ex is DbUpdateException || ex is Npgsql.PostgresException { SqlState: "40001" })
            {
                await transaction.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                return OperationResult<CameraRoisDto>.Conflict("Source or polygons changed concurrently. Reload and retry.");
            }
        });
    }

    public async Task<OperationResult<RoiSlotDto>> CreateSpotAsync(Guid cameraId, CreateRoiSpotRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 50)
            return OperationResult<RoiSlotDto>.Invalid("Name", "Enter a parking spot name of 1 to 50 characters.");
        if (request.SpotId == Guid.Empty)
            return OperationResult<RoiSlotDto>.Invalid("SpotId", "A parking spot ID is required.");

        var errors = RoiRules.Validate(new RoiRequest([new(request.SpotId, request.Points)]), new HashSet<Guid> { request.SpotId });
        if (errors.Count > 0)
            return OperationResult<RoiSlotDto>.Invalid(errors);

        var pointsJson = SerializePoints(request.Points!);
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            try
            {
                var camera = await db.Cameras.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cameraId, ct);
                if (camera is null)
                    return OperationResult<RoiSlotDto>.NotFound("Video source not found.");

                // Reuse the draft ID so a retry after a lost response cannot create a second spot.
                var existing = await db.Spots.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == request.SpotId, ct);
                if (existing is not null)
                {
                    var roi = await db.SpotRois.AsNoTracking()
                        .FirstOrDefaultAsync(r => r.CameraId == cameraId && r.SpotId == existing.Id, ct);
                    if (existing.ZoneId == camera.ZoneId && existing.Name == name && roi is not null &&
                        SerializePoints(Read(roi.PointsJson)) == pointsJson)
                        return OperationResult<RoiSlotDto>.Ok(new(existing.Id, existing.Name, existing.ExternalId, Read(pointsJson), roi.UpdatedAt));

                    return OperationResult<RoiSlotDto>.Conflict("This parking spot was already saved or changed. Reload the source.");
                }

                var zoneNames = await db.Spots.Where(s => s.ZoneId == camera.ZoneId).Select(s => s.Name).ToListAsync(ct);
                if (zoneNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                    return OperationResult<RoiSlotDto>.Invalid("Name", "A parking spot with this name already exists in the zone.");

                if (await db.SpotRois.CountAsync(r => r.CameraId == cameraId, ct) >= 500)
                    return OperationResult<RoiSlotDto>.Invalid("Points", "This source already has 500 polygons.");

                var now = clock.GetUtcNow().UtcDateTime;
                // Match PostgreSQL's microsecond precision in the first response and on retries.
                now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
                var spot = new ParkingSpot
                {
                    Id = request.SpotId,
                    ZoneId = camera.ZoneId,
                    Name = name,
                    ExternalId = (await db.Spots.IgnoreQueryFilters().MaxAsync(s => (int?)s.ExternalId, ct) ?? 0) + 1,
                    LastUpdated = now
                };
                db.SpotRois.Add(new SpotRoi { Spot = spot, CameraId = cameraId, PointsJson = pointsJson, UpdatedAt = now });
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return OperationResult<RoiSlotDto>.Ok(new(spot.Id, name, spot.ExternalId, Read(pointsJson), now));
            }
            catch (Exception ex) when (ex is DbUpdateException || ex is Npgsql.PostgresException { SqlState: "40001" })
            {
                return OperationResult<RoiSlotDto>.Conflict("The source changed while adding the parking spot. Retry or reload.");
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        });
    }

    public async Task<IReadOnlyList<WorkerSourceDto>> GetSourcesAsync(CancellationToken ct)
    {
        // IsActive is observed health, not an enable switch: inactive sources must be able to start.
        var cameras = await db.Cameras.AsNoTracking().Include(c => c.Zone).Include(c => c.Rois).ThenInclude(r => r.Spot)
            .Where(c => c.ConnectionType == "Video" && c.StreamUrl != "" && c.Rois.Any()).OrderBy(c => c.ExternalId).ToListAsync(ct);
        return cameras.Where(c => !c.StreamUrl.Contains('/') && !c.StreamUrl.Contains('\\') && !c.StreamUrl.Contains(':') && !c.StreamUrl.Contains(".."))
            .Select(c => new WorkerSourceDto(c.ExternalId, c.Zone.ExternalId, c.Name, c.StreamUrl,
                c.Rois.Where(r => r.Spot.ZoneId == c.ZoneId).OrderBy(r => r.Spot.ExternalId)
                    .Select(r => new WorkerSlotDto(r.Spot.ExternalId, r.Spot.Name, Read(r.PointsJson))).ToList(), c.Zone.TotalCapacity))
            .Where(c => c.Slots.Count > 0).ToList();
    }

    // Normalize negative zero so jsonb and the original request serialize identically.
    private static string SerializePoints(double[][] points) =>
        JsonSerializer.Serialize(points.Select(p => p.Select(v => Math.Round(v, 6) + 0d).ToArray()));

    private static double[][] Read(string json) => JsonSerializer.Deserialize<double[][]>(json)!;
}
