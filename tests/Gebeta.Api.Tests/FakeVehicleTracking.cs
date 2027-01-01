using System.Collections.Concurrent;
using Gebeta.Fleet.Application;

namespace Gebeta.Api.Tests;

/// <summary>A GPS server the tests steer, in place of Traccar: its trackers, their latest positions, trip summaries and routes, and whether it answers.</summary>
internal sealed class FakeVehicleTracking : IVehicleTracking
{
    public static readonly FakeVehicleTracking Instance = new();

    public ConcurrentDictionary<long, TrackerDevice> Devices { get; } = new();
    public ConcurrentDictionary<long, TrackerPosition> Positions { get; } = new();
    public ConcurrentDictionary<long, TrackerSummary> Summaries { get; } = new();
    public ConcurrentDictionary<long, IReadOnlyList<TrackerPosition>> Routes { get; } = new();
    public ConcurrentDictionary<long, IReadOnlyList<TrackerEvent>> Events { get; } = new();
    public ConcurrentDictionary<long, IReadOnlyList<TrackerDrive>> Drives { get; } = new();

    /// <summary>Trackers whose calls fail as if the server were down (by device, so tests running side by side do not disturb each other).</summary>
    public ConcurrentDictionary<long, bool> Down { get; } = new();

    public bool Configured => true;
    public string? WebUrl => "https://gps.example.et";

    public Task<IReadOnlyList<TrackerDevice>> DevicesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TrackerDevice>>(Devices.Values.ToList());

    private long _nextDevice = 980_000;

    /// <summary>Adds the tracker as Traccar does; an identifier it already has is refused, as Traccar's unique index does.</summary>
    public Task<TrackerDevice> CreateDeviceAsync(NewTrackerDevice device, CancellationToken cancellationToken)
    {
        if (Devices.Values.Any(d => d.UniqueId == device.UniqueId))
        {
            throw new TrackingRefusedException($"Duplicate tracker {device.UniqueId}.");
        }

        var added = new TrackerDevice(Interlocked.Increment(ref _nextDevice), device.Name, device.UniqueId, "unknown", null, false);
        Devices[added.Id] = added;
        Created[added.Id] = device;
        return Task.FromResult(added);
    }

    /// <summary>What was sent to the server for each tracker added through Gebeta.</summary>
    public ConcurrentDictionary<long, NewTrackerDevice> Created { get; } = new();

    public Task<IReadOnlyList<TrackerPosition>> LatestPositionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TrackerPosition>>(Positions.Values.ToList());

    public Task<TrackerSummary?> SummaryAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Down.ContainsKey(deviceId) ? throw new TrackingUnavailableException("The GPS server cannot be reached.") : Task.FromResult(Summaries.GetValueOrDefault(deviceId));

    public Task<IReadOnlyList<TrackerPosition>> RouteAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Down.ContainsKey(deviceId)
            ? throw new TrackingUnavailableException("The GPS server cannot be reached.")
            : Task.FromResult(Routes.GetValueOrDefault(deviceId) ?? []);

    public Task<IReadOnlyList<TrackerEvent>> EventsAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        deviceIds.Any(Down.ContainsKey)
            ? throw new TrackingUnavailableException("The GPS server cannot be reached.")
            : Task.FromResult<IReadOnlyList<TrackerEvent>>(deviceIds.SelectMany(id => Events.GetValueOrDefault(id) ?? [])
                .Where(e => e.Time >= from && e.Time <= to).OrderBy(e => e.Time).ToList());

    public Task<IReadOnlyList<TrackerDrive>> DrivesAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        deviceIds.Any(Down.ContainsKey)
            ? throw new TrackingUnavailableException("The GPS server cannot be reached.")
            : Task.FromResult<IReadOnlyList<TrackerDrive>>(deviceIds.SelectMany(id => Drives.GetValueOrDefault(id) ?? [])
                .Where(d => d.Start >= from && d.Start <= to).OrderBy(d => d.Start).ToList());
}
