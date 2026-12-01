using Microsoft.AspNetCore.Http.Features;
using Pakar.Api.Security;
using Pakar.Application.DTOs;
using Pakar.Application.Interfaces;
using Pakar.Domain.Services;
using Pakar.Shared.Dtos;

namespace Pakar.Api.Endpoints;

public static class CameraVideoUploadEndpoints
{
    public static void MapCameraVideoUploadEndpoints(this WebApplication app)
    {
        var cameras = app.MapGroup("/api/cameras").RequireAuthorization(AuthPolicies.AdminOnly)
            .WithTags("Admin - Cameras");

        cameras.MapPost("/recording", (string name, Guid zoneId, string fileName, HttpContext context,
            IFacilityAdminService service, IConfiguration config, ILoggerFactory logs, CancellationToken ct) =>
            SaveAsync(null, name, zoneId, fileName, context, service, config, logs, ct));

        cameras.MapPut("/{id:guid}/recording", SaveAsync);
    }

    private static async Task<IResult> SaveAsync(Guid? id, string name, Guid zoneId, string fileName,
        HttpContext context, IFacilityAdminService service, IConfiguration config, ILoggerFactory logs, CancellationToken ct)
    {
        var errors = FacilityRules.ValidateCamera(name, fileName);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!CameraVideoUpload.SupportsExtension(extension))
            errors["VideoFile"] = ["Choose an MP4 or WebM video."];
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var request = context.Request;
        if (!string.Equals(request.ContentType, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        if (request.ContentLength > CameraVideoUpload.MaxBytes)
            return TooLarge();

        // Only the admin upload routes accept large request bodies.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = CameraVideoUpload.MaxBytes;

        var storedName = CameraVideoUpload.CreateFileName(fileName);
        var path = CameraVideoUpload.ResolvePath(config["Video:Root"] ?? "videos", config["Video:UploadRoot"], storedName);
        var temporaryPath = path + ".uploading";
        var log = logs.CreateLogger(nameof(CameraVideoUploadEndpoints));

        try
        {
            var buffer = new byte[65536];
            var read = await request.Body.ReadAtLeastAsync(buffer, 4096, false, ct);
            if (!MatchesVideoHeader(buffer.AsSpan(0, Math.Min(read, 4096)), extension))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["VideoFile"] = ["The file does not match its video format."] });

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var destination = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, bufferSize: 65536, useAsync: true))
            {
                long bytesWritten = 0;
                do
                {
                    bytesWritten += read;
                    if (bytesWritten > CameraVideoUpload.MaxBytes)
                        return TooLarge();
                    await destination.WriteAsync(buffer.AsMemory(0, read), ct);
                    read = await request.Body.ReadAsync(buffer, ct);
                } while (read > 0);
            }

            // The worker and playback endpoint can see only the complete recording.
            ct.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TooLarge();
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status400BadRequest)
        {
            return Results.BadRequest("The video upload was interrupted. Try again.");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is (IOException or UnauthorizedAccessException))
        {
            log.LogError(ex, "Could not store camera recording {File}.", storedName);
            return Results.Problem("Could not store the video on the server.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        finally
        {
            DeleteFile(temporaryPath, log);
        }

        var body = new CameraRequest(name, zoneId, storedName);
        // Once the file is complete, finish attaching it even if the browser disconnects.
        // Keep the file when the DB outcome is unknown, since the camera may already reference it.
        var commitToken = context.RequestServices.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        var result = id is { } cameraId
            ? await service.UpdateCameraAsync(cameraId, body, commitToken)
            : await service.CreateCameraAsync(body, commitToken);
        if (!result.Succeeded)
            DeleteFile(path, log);
        return result.ToHttpResult(camera => id.HasValue
            ? Results.Ok(camera)
            : Results.Created($"/api/cameras/{camera.Id}", camera));
    }

    private static bool MatchesVideoHeader(ReadOnlySpan<byte> header, string extension)
    {
        if (extension == ".mp4")
            return header.Length >= 16 && header.Slice(4, 4).SequenceEqual("ftyp"u8);

        ReadOnlySpan<byte> ebml = [0x1A, 0x45, 0xDF, 0xA3];
        return header.StartsWith(ebml) && header.IndexOf("webm"u8) >= 0;
    }

    private static IResult TooLarge() => Results.Problem($"Video must be at most {CameraVideoUpload.MaxMegabytes} MB.",
        statusCode: StatusCodes.Status413PayloadTooLarge);

    private static void DeleteFile(string path, ILogger log)
    {
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogWarning(ex, "Could not remove camera upload file {File}.", Path.GetFileName(path));
        }
    }
}
