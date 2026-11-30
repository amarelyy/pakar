using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Pakar.Application.DTOs;
using Pakar.Application.Validation;
using Pakar.Web.Services;

namespace Pakar.Web.Components;

public partial class CampusMap : IAsyncDisposable
{
    [Inject] private IHttpClientFactory HttpClients { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ILogger<CampusMap> Logger { get; set; } = default!;

    private readonly ParkingMapState state = new();
    private readonly CancellationTokenSource lifetime = new();
    private PeriodicTimer? timer;
    private Task? refreshLoop;
    private DotNetObjectReference<CampusMap>? reference;
    private ElementReference detailHeading;
    private DateTimeOffset now = DateTimeOffset.UtcNow;
    private Guid? selectedId;
    private AlternateZoneDto? alternate;
    private Guid? destinationZoneId;
    private bool planning;
    private string status = "";
    private int? minimum;
    private ParkingZoneSearch appliedSearch = new();
    private IReadOnlyList<ZoneDto> results = [];
    private int alternateVersion;
    private bool loading = true;
    private bool refreshing, alternateLoading, alternateError;
    private bool mapReady, focusDetail, disposed;
    private string? error, mapError;

    private ZoneDto? Selected => state.Zones.FirstOrDefault(zone => zone.Id == selectedId);

    private bool ShowDestinationRecommendation => !planning && Selected is { Status: "full" } selected &&
        selected.Id == appliedSearch.DestinationZoneId;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            reference = DotNetObjectReference.Create(this);
            try
            {
                await JS.InvokeVoidAsync("campusMap.init", "campus-map", reference, ZoneMapAreaRules.CampusBounds);
                mapReady = true;
            }
            catch (JSException)
            {
                mapError = "Could not load the map. You can still use the zone list.";
            }

            await RefreshAsync();
            if (!disposed)
            {
                timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
                refreshLoop = RefreshWhileOpenAsync(timer, lifetime.Token);
            }
        }
        else if (focusDetail && Selected is not null)
        {
            focusDetail = false;
            await detailHeading.FocusAsync();
        }
    }

    private async Task RefreshAsync()
    {
        if (disposed || refreshing)
            return;

        refreshing = true;
        try
        {
            using var client = HttpClients.CreateClient("api");
            var zones = await client.GetFromJsonAsync<List<ZoneDto>>("api/parking/zones", lifetime.Token) ?? [];
            state.Reset(zones, DateTimeOffset.UtcNow);
            error = null;
        }
        catch (Exception ex) when (IsConnectionFailure(ex))
        {
            if (disposed)
                return;

            Logger.LogDebug(ex, "Parking data could not be refreshed.");
            error = state.Zones.Count == 0
                ? "Could not load parking zone data."
                : "Could not refresh. Showing the last available data.";
        }
        finally
        {
            refreshing = false;
            loading = false;
        }

        await UpdateViewAsync(refreshAlternate: true);
    }

    private async Task RefreshWhileOpenAsync(PeriodicTimer refreshTimer, CancellationToken ct)
    {
        try
        {
            while (await refreshTimer.WaitForNextTickAsync(ct))
                await RefreshAsync();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private Task ApplySearchAsync()
    {
        appliedSearch = new(destinationZoneId, status, minimum);
        if (state.Zones.FirstOrDefault(zone => zone.Id == destinationZoneId) is { } destination)
            return SelectAsync(destination.Id, focusDetails: destination.Status != "full");

        if (selectedId is { } selected && appliedSearch.Apply(state).All(zone => zone.Id != selected))
        {
            selectedId = null;
            focusDetail = false;
        }
        return UpdateViewAsync(fitResults: true);
    }

    private Task ResetFiltersAsync()
    {
        destinationZoneId = null;
        status = "";
        minimum = null;
        return ApplySearchAsync();
    }

    [JSInvokable]
    public Task SelectFromMap(string id) => Guid.TryParse(id, out var value)
        ? InvokeAsync(() => SelectAsync(value))
        : Task.CompletedTask;

    private async Task SelectAsync(Guid id, bool focusDetails = true)
    {
        if (disposed || state.Zones.All(zone => zone.Id != id))
            return;

        selectedId = id;
        ClearAlternate();
        focusDetail = focusDetails;
        await UpdateViewAsync(refreshAlternate: true, focusZone: id);
    }

    private async Task SelectForecastZoneAsync(Guid id)
    {
        if (results.All(zone => zone.Id != id))
            await ResetFiltersAsync();

        await SelectAsync(id);
    }

    private async Task CloseDetailAsync()
    {
        selectedId = null;
        focusDetail = false;
        ClearAlternate();
        await UpdateViewAsync();
    }

    private async Task LoadAlternateAsync()
    {
        if (disposed || Selected is not { Status: "full" } selected)
            return;

        var version = ++alternateVersion;
        alternateLoading = true;
        alternateError = false;
        StateHasChanged();
        try
        {
            using var client = HttpClients.CreateClient("api");
            var suggestion = await client.GetFromJsonAsync<AlternateZoneDto>(
                $"api/parking/zones/{selected.Id}/alternate", lifetime.Token);
            if (version == alternateVersion && Selected?.Status == "full")
                alternate = suggestion;
        }
        catch (Exception ex) when (IsConnectionFailure(ex))
        {
            if (version == alternateVersion)
            {
                alternate = null;
                alternateError = true;
            }
        }
        finally
        {
            if (version == alternateVersion)
                alternateLoading = false;
            if (!disposed)
                StateHasChanged();
        }
    }

    private void ClearAlternate()
    {
        ++alternateVersion;
        alternate = null;
        alternateLoading = alternateError = false;
    }

    private async Task UpdateViewAsync(bool refreshAlternate = false, bool fitResults = false, Guid? focusZone = null)
    {
        if (disposed)
            return;

        now = DateTimeOffset.UtcNow;
        var availabilityChanged = state.Refresh(now);
        if (destinationZoneId is { } destination && state.Zones.All(zone => zone.Id != destination))
            destinationZoneId = null;
        if (appliedSearch.DestinationZoneId is { } applied && state.Zones.All(zone => zone.Id != applied))
            appliedSearch = appliedSearch with { DestinationZoneId = null };

        results = appliedSearch.Apply(state);
        var selected = Selected;
        if (selected is null)
        {
            selectedId = null;
            focusDetail = false;
        }
        if (selected?.Status != "full")
            ClearAlternate();

        StateHasChanged();
        if (mapReady)
        {
            // Keep the explicitly selected destination or alternative visible even if filters hide it from the list.
            var visible = selected is not null && results.All(zone => zone.Id != selected.Id)
                ? results.Append(selected)
                : results;
            var zones = visible.Select(zone => CampusMapZone.Create(zone, state, now)).ToArray();
            await JS.InvokeVoidAsync("campusMap.renderZones", zones, selectedId?.ToString());
            if (focusZone is { } id)
                await JS.InvokeVoidAsync("campusMap.focusZone", id.ToString());
            else if (fitResults)
                await JS.InvokeVoidAsync("campusMap.fit");
        }

        if (refreshAlternate || availabilityChanged)
            await LoadAlternateAsync();
    }

    private async Task FitMapAsync()
    {
        if (appliedSearch.IsFiltered)
            await ResetFiltersAsync();
        else if (mapReady)
            await JS.InvokeVoidAsync("campusMap.fit");
    }

    private static int Fill(ZoneDto zone) => zone.TotalCapacity <= 0
        ? 0
        : (int)Math.Clamp(zone.OccupiedSpots * 100d / zone.TotalCapacity, 0, 100);

    private static bool IsConnectionFailure(Exception ex) =>
        ex is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException or TimeoutException or IOException;

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        lifetime.Cancel();
        timer?.Dispose();
        if (refreshLoop is not null)
            await refreshLoop;
        if (mapReady)
            await JS.InvokeVoidAsync("campusMap.dispose");
        reference?.Dispose();
        lifetime.Dispose();
    }
}
