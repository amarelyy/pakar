using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Pakar.Application.Validation;

namespace Pakar.Infrastructure.Prediction;

/// <summary>
/// The exported SVR (ONNX) and, next to it, a JSON file with the zone order used in training.
/// Loaded on first use. A missing or broken model only disables predictions, never the rest of the API.
/// </summary>
public sealed class OccupancyModel(IConfiguration configuration, ILogger<OccupancyModel> logger) : IDisposable
{
    private const int HoursPerDay = 24;
    private readonly object gate = new();
    private InferenceSession? session;
    private IReadOnlyList<Guid> zones = [];

    /// <summary>Predicted rates (0 to 1) for hours 00 to 23, or null when there is no model for the zone.</summary>
    public IReadOnlyList<double>? PredictDay(Guid zoneId, string dayType)
    {
        if (!TryLoad())
            return null;
        var index = zones.ToList().IndexOf(zoneId);
        if (index < 0)
            return null;

        var width = zones.Count + 2 + PredictionRules.DayTypes.Count;
        var input = new DenseTensor<float>(new[] { HoursPerDay, width });
        for (var hour = 0; hour < HoursPerDay; hour++)
        {
            var row = PredictionRules.Features(zones.Count, index, hour, dayType);
            for (var column = 0; column < width; column++)
                input[hour, column] = row[column];
        }

        using var results = session!.Run([NamedOnnxValue.CreateFromTensor("features", input)]);
        return results[0].AsEnumerable<float>()
            .Select(value => Math.Round(Math.Clamp((double)value, 0, 1), 4))
            .ToList();
    }

    private bool TryLoad()
    {
        lock (gate)
        {
            if (session is not null)
                return true;

            var path = configuration["Prediction:ModelPath"];
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            try
            {
                using var metadata = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(path, ".json")));
                zones = metadata.RootElement.GetProperty("zones").EnumerateArray().Select(zone => zone.GetGuid()).ToList();
                using var options = new SessionOptions { IntraOpNumThreads = 1 };
                session = new InferenceSession(path, options);
                return true;
            }
            catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or FormatException
                                           or InvalidOperationException or OnnxRuntimeException)
            {
                logger.LogError(ex, "The occupancy prediction model could not be loaded from {Path}.", path);
                return false;
            }
        }
    }

    public void Dispose() => session?.Dispose();
}
