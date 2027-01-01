using System.Globalization;
using Gebeta.Application;
using Gebeta.Fleet.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;

namespace Gebeta.Fleet.Infrastructure.Tracking;

/// <summary>
/// Overspeed and alarms (SOS, power cut, tampering, accident) the GPS server recorded over the last hours, for the morning alert run. Traccar's own
/// notifications (e-mail, SMS, Telegram) tell the fleet manager at once; this puts them in Gebeta's inbox with the trip and the driver.
/// </summary>
internal sealed class FleetGpsEventsCondition(IVehicleTracking tracking, FleetTrackingHandler handler, TimeProvider clock) : IAlertCondition
{
    public string Id => "fleet.gps-events";
    public string Name => "Overspeed and tracker alarms";
    public string Description => "Vehicles the GPS tracker caught over the speed limit, and alarms their trackers raised (SOS, power cut, tampering), over the last hours.";
    public string RequiredPermission => FleetPermissions.TrackingRead;
    public AlertThreshold? Threshold { get; } = new("hours", 24, 1, 168);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!tracking.Configured)
        {
            return [];
        }

        var tracked = await handler.TrackedAsync(context.CompanyId, cancellationToken).ConfigureAwait(false);
        if (tracked.Count == 0)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        IReadOnlyList<VehicleEventDto> events;
        try
        {
            events = await handler.EventsAsync(context.CompanyId, tracked, now.AddHours(-context.Threshold), now, [TrackerEventTypes.Overspeed, TrackerEventTypes.Alarm],
                cancellationToken).ConfigureAwait(false);
        }
        catch (TrackingUnavailableException ex)
        {
            return [GpsAlerts.Unreachable(context.Today, ex.Message)];
        }

        return events.Take(AlertLimits.MaxItems).Select(e =>
        {
            var at = GpsAlerts.Addis(e.Time);
            var who = e.DriverName is null ? string.Empty : $" ({e.DriverName}{(e.TripNumber is null ? string.Empty : $", {e.TripNumber}")})";
            var title = e.Type == TrackerEventTypes.Overspeed
                ? string.Create(CultureInfo.InvariantCulture, $"{e.PlateNumber}: {e.SpeedKmh:0} km/h{(e.LimitKmh is { } l ? $" where the limit is {l:0}" : string.Empty)}, {at:dd MMM HH:mm}{who}")
                : string.Create(CultureInfo.InvariantCulture, $"{e.PlateNumber}: tracker alarm {e.Alarm ?? "raised"}, {at:dd MMM HH:mm}{who}");
            var critical = e.Type == TrackerEventTypes.Alarm && e.Alarm is "sos" or "accident" or "tampering" or "powerCut" or "removing";
            return new AlertItem($"gps-event:{e.Id}", title, null, "Vehicle", e.VehicleId, critical ? NotificationSeverity.Critical : NotificationSeverity.Warning);
        }).ToList();
    }
}

/// <summary>
/// Trackers that have gone quiet: a vehicle in service whose tracker has not reported for the threshold's hours. A tracker unplugged or covered is also
/// how fuel and trips go unseen, so the fleet manager hears of it.
/// </summary>
internal sealed class FleetTrackerSilentCondition(IVehicleTracking tracking, FleetTrackingHandler handler, TimeProvider clock) : IAlertCondition
{
    public string Id => "fleet.tracker-silent";
    public string Name => "Trackers not reporting";
    public string Description => "Vehicles in service whose GPS tracker has not reported for the given hours: switched off, unplugged, out of coverage or broken.";
    public string RequiredPermission => FleetPermissions.TrackingRead;
    public AlertThreshold? Threshold { get; } = new("hours", 24, 1, 720);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!tracking.Configured)
        {
            return [];
        }

        var tracked = (await handler.TrackedAsync(context.CompanyId, cancellationToken).ConfigureAwait(false)).Where(v => v.Status == VehicleStatus.Active).ToList();
        if (tracked.Count == 0)
        {
            return [];
        }

        IReadOnlyList<TrackerDevice> devices;
        try
        {
            devices = await tracking.DevicesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TrackingUnavailableException ex)
        {
            return [GpsAlerts.Unreachable(context.Today, ex.Message)];
        }

        var byId = devices.ToDictionary(d => d.Id);
        var since = clock.GetUtcNow().AddHours(-context.Threshold);
        return tracked.Select(v => (Vehicle: v, Device: byId.GetValueOrDefault(v.TrackerDeviceId!.Value)))
            .Where(x => x.Device?.LastUpdate is not { } last || last < since)
            .OrderBy(x => x.Vehicle.PlateNumber, StringComparer.Ordinal)
            .Take(AlertLimits.MaxItems)
            .Select(x =>
            {
                var last = x.Device?.LastUpdate;
                var title = x.Device is null ? $"{x.Vehicle.PlateNumber}: its tracker is no longer on the GPS server"
                    : last is null ? $"{x.Vehicle.PlateNumber}: its tracker has never reported"
                    : string.Create(CultureInfo.InvariantCulture, $"{x.Vehicle.PlateNumber}: no report from its tracker since {GpsAlerts.Addis(last.Value):dd MMM HH:mm}");
                // The same silence is one item: it is told again only once the tracker has reported and then gone quiet again.
                var key = $"tracker-silent:{x.Vehicle.Id}:{last?.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) ?? "never"}";
                return new AlertItem(key, title, null, "Vehicle", x.Vehicle.Id);
            }).ToList();
    }
}

/// <summary>
/// Drives the trackers recorded over the last hours with no approved trip, at night, on a Sunday or on a holiday: a company vehicle used privately, or
/// taken without leave.
/// </summary>
internal sealed class FleetOutsideUseCondition(IVehicleTracking tracking, FleetInsightsHandler insights, TimeProvider clock) : IAlertCondition
{
    public string Id => "fleet.outside-use";
    public string Name => "Vehicles used outside work";
    public string Description => "Drives with no approved trip outside the fleet's working hours, on Sundays or on holidays, over the last hours.";
    public string RequiredPermission => FleetPermissions.TrackingRead;
    public AlertThreshold? Threshold { get; } = new("hours", 24, 1, 168);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!tracking.Configured)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        IReadOnlyList<OutsideUseDto> drives;
        try
        {
            drives = await insights.OutsideUseAsync(context.CompanyId, now.AddHours(-context.Threshold), now, cancellationToken).ConfigureAwait(false);
        }
        catch (TrackingUnavailableException ex)
        {
            return [GpsAlerts.Unreachable(context.Today, ex.Message)];
        }

        return drives.Take(AlertLimits.MaxItems).Select(d =>
        {
            var who = d.DefaultDriverName is null ? string.Empty : $" (usually {d.DefaultDriverName})";
            var when = d.Reason switch { "Sunday" => "on a Sunday", "Saturday" => "on a Saturday off", "Holiday" => "on a holiday", _ => "outside working hours" };
            var title = string.Create(CultureInfo.InvariantCulture,
                $"{d.PlateNumber}: {d.DistanceKm:0.#} km {when} with no approved trip, {GpsAlerts.Addis(d.Start):dd MMM HH:mm}–{GpsAlerts.Addis(d.End):HH:mm}{who}");
            return new AlertItem($"outside-use:{d.VehicleId}:{d.Start.UtcDateTime:yyyyMMddHHmm}", title, null, "Vehicle", d.VehicleId);
        }).ToList();
    }
}

internal static class GpsAlerts
{
    private static readonly TimeZoneInfo AddisAbaba = TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa");

    public static DateTimeOffset Addis(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, AddisAbaba);

    /// <summary>The GPS server could not be asked: said once a day, so a broken link to Traccar does not go unnoticed.</summary>
    public static AlertItem Unreachable(DateOnly today, string why) =>
        new($"gps-unreachable:{today:yyyy-MM-dd}", $"The GPS server could not be reached: {why}", null, null, null, NotificationSeverity.Critical);
}
