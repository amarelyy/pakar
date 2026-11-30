using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;
using Pakar.Shared.Dtos;

namespace Pakar.Web.Services;

/// <summary>One analysed frame: boxes normalized to the frame, its size and timing.</summary>
public sealed record FrameDetection(IReadOnlyList<BoundingBoxDto> Boxes, int Width, int Height, double VideoTime, double Milliseconds);

/// <summary>
/// Runs the slot model in the browser through <c>wwwroot/js/ai-feeder.js</c> (ONNX Runtime Web).
/// JavaScript only executes the model; mapping to slots and all rules are C#. The video monitor tiles share
/// one model, and the module queues their frames.
/// </summary>
public sealed class BrowserDetector(IJSRuntime js, IOptions<AiOptions> options) : IAsyncDisposable
{
    private Task<IJSObjectReference>? module;

    /// <summary>Execution provider in use ("webgpu" or "wasm"); set after <see cref="LoadAsync"/>.</summary>
    public string? Provider { get; private set; }

    private Task<IJSObjectReference> ModuleAsync() =>
        module ??= js.InvokeAsync<IJSObjectReference>("import", "./js/ai-feeder.js?v=2").AsTask();

    public async Task LoadAsync()
    {
        if (Provider is not null) return;
        var loaded = await ModuleAsync();
        Provider = await loaded.InvokeAsync<string>("load", options.Value.OrtBaseUrl, options.Value.ModelUrl);
    }

    /// <summary>Analyses the current frame of the video element; null while the video has no frame yet.</summary>
    public async Task<FrameDetection?> DetectAsync(ElementReference video, CancellationToken ct = default)
    {
        if (Provider is null) throw new InvalidOperationException("Load the model first.");
        var result = await (await ModuleAsync()).InvokeAsync<JsDetection?>("detect", ct, video);
        if (result is null) return null;
        var boxes = result.Boxes.Select(b => new BoundingBoxDto(b.X, b.Y, b.Width, b.Height, b.Confidence, b.Label)).ToList();
        return new FrameDetection(boxes, result.Width, result.Height, result.VideoTime, result.Milliseconds);
    }

    public async ValueTask DisposeAsync()
    {
        if (module is { IsCompletedSuccessfully: true }) await module.Result.DisposeAsync();
    }

    private sealed record JsBox(float X, float Y, float Width, float Height, float Confidence, string Label);
    private sealed record JsDetection(List<JsBox> Boxes, int Width, int Height, double VideoTime, double Milliseconds);
}
