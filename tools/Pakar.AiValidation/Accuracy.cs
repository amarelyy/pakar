using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OpenCvSharp;
using Pakar.AiInference.Detection;
using Pakar.AiInference.Services;
using Pakar.Shared.Dtos;
using Pakar.Vision;

/// <summary>
/// Slot accuracy of the worker's own pipeline (model, slot mapping, debounce) against labels made by eye.
/// Slots without a label for a second (a car on its way out) are left out.
/// </summary>
public static class Accuracy
{
    public static async Task<int> Run(string model, string folder, string labelsPath, string manifestPath)
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        var frames = JsonSerializer.Deserialize<List<Sample>>(File.ReadAllText(Path.Combine(folder, "frames.json")), json)!;
        var zones = JsonSerializer.Deserialize<List<Zone>>(File.ReadAllText(manifestPath), json)!;
        var labels = File.ReadLines(labelsPath).Skip(1).Where(line => line.Length > 0).Select(line => line.Split(','))
            .Select(cells => (Zone: cells[0], Spot: cells[1],
                From: double.Parse(cells[2], CultureInfo.InvariantCulture),
                To: double.Parse(cells[3], CultureInfo.InvariantCulture),
                Status: cells[4] == "empty" ? "available" : "occupied"))
            .ToList();

        using var engine = new OnnxInferenceEngine(Options.Create(new ModelOptions { Path = model }));
        var single = new Score();
        var stable = new Score();
        var byZone = new Dictionary<string, Score>();
        var mistakes = new List<object>();
        var skipped = 0;
        foreach (var zone in zones)
        {
            var slots = zone.Slots.Select((slot, index) => new WorkerSlotDto(index + 1, slot.SpotNumber, slot.Points))
                .ToList();
            using var mapper = new RoiMapper(slots);
            var tracker = new OccupancyTracker(slots);
            foreach (var frame in frames.Where(f => f.Zone == zone.Name).OrderBy(f => f.Seconds))
            {
                var path = Path.Combine(folder, frame.File);
                using var image = Cv2.ImRead(path);
                var boxes = await engine.DetectAsync(File.ReadAllBytes(path), default);
                var observed = mapper.Map(boxes.ToList(), image.Width, image.Height);
                var confirmed = tracker.Update(observed, frame.Seconds, slots.Count).Visible.ToDictionary(s => s.SpotId, s => s.Status);
                foreach (var slot in slots)
                {
                    var label = labels.Where(l => l.Zone == zone.Name && l.Spot == slot.SpotNumber
                        && frame.Seconds >= l.From && frame.Seconds < l.To).Select(l => l.Status).FirstOrDefault();
                    if (label is null) { skipped++; continue; }
                    var raw = observed[slot.SpotId].Status;
                    single.Add(label, raw);
                    if (!byZone.TryGetValue(zone.Name, out var score)) byZone[zone.Name] = score = new Score();
                    score.Add(label, raw);
                    stable.Add(label, confirmed.GetValueOrDefault(slot.SpotId));
                    if (raw != label)
                        mistakes.Add(new { frame.Zone, frame.Seconds, slot.SpotNumber, expected = label, actual = raw ?? "undecided", observed[slot.SpotId].Reason });
                }
            }
        }

        var report = new
        {
            frames = frames.Count,
            skippedInTransition = skipped,
            singleFrame = single.Report(),
            afterDebounce = stable.Report(),
            singleFrameByZone = byZone.ToDictionary(pair => pair.Key, pair => pair.Value.Report()),
            mistakes
        };
        File.WriteAllText(Path.Combine(folder, "accuracy.json"), JsonSerializer.Serialize(report, json));
        Console.WriteLine(JsonSerializer.Serialize(new { report.frames, report.skippedInTransition, report.singleFrame, report.afterDebounce, report.singleFrameByZone, mistakes = mistakes.Count }, json));
        return 0;
    }

    private sealed class Score
    {
        private static readonly string[] Classes = ["occupied", "available"];
        private readonly Dictionary<(string Expected, string Actual), int> counts = [];

        public void Add(string expected, string? actual)
        {
            var key = (expected, actual ?? "undecided");
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        public object Report()
        {
            var total = counts.Values.Sum();
            var correct = counts.Where(pair => pair.Key.Expected == pair.Key.Actual).Sum(pair => pair.Value);
            var undecided = counts.Where(pair => pair.Key.Actual == "undecided").Sum(pair => pair.Value);
            return new
            {
                decisions = total,
                correct,
                wrong = total - correct - undecided,
                undecided,
                accuracy = Ratio(correct, total),
                accuracyWhenDecided = Ratio(correct, total - undecided),
                classes = Classes.ToDictionary(name => name, name =>
                {
                    var hit = counts.GetValueOrDefault((name, name));
                    return new
                    {
                        labelled = counts.Where(pair => pair.Key.Expected == name).Sum(pair => pair.Value),
                        precision = Ratio(hit, counts.Where(pair => pair.Key.Actual == name).Sum(pair => pair.Value)),
                        recall = Ratio(hit, counts.Where(pair => pair.Key.Expected == name).Sum(pair => pair.Value))
                    };
                }),
                confusion = counts.OrderBy(pair => pair.Key.ToString())
                    .ToDictionary(pair => $"{pair.Key.Expected} as {pair.Key.Actual}", pair => pair.Value)
            };
        }

        private static double? Ratio(int part, int whole) => whole == 0 ? null : Math.Round(part / (double)whole, 4);
    }

    private sealed record Sample(string File, string Zone, double Seconds);
    private sealed record Zone([property: System.Text.Json.Serialization.JsonPropertyName("zone")] string Name, List<Slot> Slots);
    private sealed record Slot(string SpotNumber, double[][] Points);
}
