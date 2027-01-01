using Gebeta.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Application;

/// <summary>
/// The GPS server: Traccar (traccar.org), which talks to the trackers in the vehicles and keeps their positions. Gebeta reads from it and never writes
/// to it; the trackers, geofences and notifications are set up in Traccar's own pages. One server serves the whole installation; a vehicle names its
/// tracker by the device id there.
/// </summary>
public interface IVehicleTracking
{
    /// <summary>False when no GPS server is set up (<c>Fleet:Traccar:BaseUrl</c> empty): the GPS parts of Fleet are then hidden.</summary>
    bool Configured { get; }

    /// <summary>Where people open the GPS server's own pages, if it is reachable from their browsers.</summary>
    string? WebUrl { get; }

    Task<IReadOnlyList<TrackerDevice>> DevicesAsync(CancellationToken cancellationToken);

    /// <summary>Adds a tracker to the GPS server, by the identifier it reports (usually its IMEI). Throws <see cref="TrackingRefusedException"/> when the server refuses it.</summary>
    Task<TrackerDevice> CreateDeviceAsync(NewTrackerDevice device, CancellationToken cancellationToken);

    /// <summary>The latest position of every tracker on the server.</summary>
    Task<IReadOnlyList<TrackerPosition>> LatestPositionsAsync(CancellationToken cancellationToken);

    /// <summary>Distance, speeds and odometer readings of one tracker over a period; null when it recorded nothing.</summary>
    Task<TrackerSummary?> SummaryAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>The positions one tracker recorded over a period, oldest first.</summary>
    Task<IReadOnlyList<TrackerPosition>> RouteAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>The drives (ignition or motion on to off) these trackers recorded over a period, oldest first.</summary>
    Task<IReadOnlyList<TrackerDrive>> DrivesAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>What the server noticed about these trackers over a period (<see cref="TrackerEventTypes"/>), oldest first, with geofences named.</summary>
    Task<IReadOnlyList<TrackerEvent>> EventsAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

/// <summary>The kinds of event Gebeta reads from Traccar. Overspeed needs a speed limit on the tracker or its group in Traccar; geofences are drawn there.</summary>
public static class TrackerEventTypes
{
    public const string Overspeed = "deviceOverspeed";
    public const string Alarm = "alarm";
    public const string GeofenceEnter = "geofenceEnter";
    public const string GeofenceExit = "geofenceExit";

    public static readonly IReadOnlyList<string> All = [Overspeed, Alarm, GeofenceEnter, GeofenceExit];
}

/// <summary>One drive, from moving off to stopping, as the GPS server's trips report gives it.</summary>
public sealed record TrackerDrive(long DeviceId, DateTimeOffset Start, DateTimeOffset End, decimal DistanceKm, decimal MaxSpeedKmh, string? StartAddress,
    string? EndAddress, double? StartLatitude, double? StartLongitude, double? EndLatitude, double? EndLongitude);

/// <param name="Alarm">For an alarm, what the tracker raised: sos, powerCut, tampering, lowBattery, accident…</param>
public sealed record TrackerEvent(long Id, long DeviceId, string Type, DateTimeOffset Time, decimal? SpeedKmh, decimal? LimitKmh, string? Alarm, string? Geofence);

/// <param name="Status">online, offline or unknown.</param>
public sealed record TrackerDevice(long Id, string Name, string UniqueId, string Status, DateTimeOffset? LastUpdate, bool Disabled);

/// <param name="OdometerKm">The vehicle's own odometer, when the tracker reads it (CAN bus or OBD); <paramref name="TotalDistanceKm"/> is the distance the server adds up.</param>
public sealed record TrackerPosition(long DeviceId, DateTimeOffset FixTime, double Latitude, double Longitude, decimal SpeedKmh, double Course, string? Address, bool? Ignition,
    bool? Moving, decimal? OdometerKm, decimal? TotalDistanceKm)
{
    /// <summary>The kilometres the tracker counts, whole: the vehicle's odometer when read, else the server's total distance.</summary>
    public int? GpsKm => (OdometerKm ?? TotalDistanceKm) is { } km ? (int)Math.Round(km, MidpointRounding.AwayFromZero) : null;
}

public sealed record TrackerSummary(decimal DistanceKm, decimal MaxSpeedKmh, decimal AverageSpeedKmh, decimal? StartOdometerKm, decimal? EndOdometerKm, decimal? EngineHours);

/// <summary>The GPS server could not be reached, refused the credentials, or answered with something else than expected.</summary>
public sealed class TrackingUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The GPS server answered but would not do what was asked, such as adding a tracker it already has or one over the user's device limit.</summary>
public sealed class TrackingRefusedException(string message) : Exception(message);

/// <param name="Category">Traccar's icon for the device: car, pickup, van, bus, truck, motorcycle, tractor or default.</param>
public sealed record NewTrackerDevice(string Name, string UniqueId, string? Phone, string? Model, string Category);

public sealed record TrackingStatusQuery : IQuery<TrackingStatusDto>;

public sealed record ListTrackerDevicesQuery(Guid CompanyId) : IQuery<IReadOnlyList<TrackerDeviceDto>>;

/// <summary>Fits a tracker to a vehicle, or takes it off (null).</summary>
public sealed record LinkTrackerCommand(Guid VehicleId, long? DeviceId) : ICommand<VehicleDto>;

/// <summary>Takes the tracker's kilometres as the vehicle's reading (the vehicle keeps the highest).</summary>
public sealed record TakeGpsReadingCommand(Guid VehicleId) : ICommand<VehicleDto>;

/// <summary>
/// Adds a new tracker to the GPS server and fits it to the vehicle, so nobody has to add it in Traccar first. <paramref name="UniqueId"/> is what the
/// tracker reports itself as, usually its 15-digit IMEI on the label or box. A tracker the server already has is fitted as it is.
/// </summary>
public sealed record AddTrackerCommand(Guid VehicleId, string UniqueId, string? Phone, string? Model) : ICommand<VehicleDto>;

public sealed record FleetPositionsQuery(Guid CompanyId) : IQuery<IReadOnlyList<VehiclePositionDto>>;

public sealed record TripGpsQuery(Guid TripId) : IQuery<TripGpsDto>;

public sealed record GpsEventsQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<VehicleEventDto>>;

public sealed record FuelGpsQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<FuelGpsRowDto>>;

/// <summary>Fuel fills against the distance the tracker counted between them.</summary>
public static class FuelGpsCheck
{
    /// <summary>How far the readings and the GPS may disagree before the vehicle is shown for a look: a tracker misses a little in tunnels and on start-up.</summary>
    public const decimal TolerancePercent = 10m;

    /// <summary>Below this the GPS distance is too short to judge.</summary>
    public const decimal MinimumGpsKm = 100m;

    public sealed record Result(int Fills, decimal Litres, int? FirstReading, int? LastReading, int? ReadingsKm, decimal? GpsKm, decimal? DifferencePercent,
        decimal? KmPerLitreByReadings, decimal? KmPerLitreByGps, decimal? LitresPer100KmByGps, string Finding);

    /// <param name="fills">The vehicle's submitted fills over the period.</param>
    /// <param name="gpsKm">The distance the tracker counted from the first fill's day to the last's, or null without a tracker answer.</param>
    public static Result Compare(IReadOnlyList<FuelEntry> fills, decimal? gpsKm)
    {
        ArgumentNullException.ThrowIfNull(fills);
        var ordered = fills.OrderBy(f => f.PostingDate).ThenBy(f => f.OdometerKm).ToList();
        var litres = ordered.Sum(f => f.Litres);
        if (ordered.Count < 2)
        {
            return new Result(ordered.Count, litres, ordered.FirstOrDefault()?.OdometerKm, ordered.FirstOrDefault()?.OdometerKm, null, gpsKm, null, null, null, null,
                "TooFewFills");
        }

        var first = ordered[0].OdometerKm;
        var last = ordered[^1].OdometerKm;
        var readingsKm = last - first;
        var burnt = ordered.Skip(1).Sum(f => f.Litres); // the first fill's fuel was burnt before the first reading
        var byReadings = FuelEconomy.KmPerLitre(ordered);
        if (gpsKm is not { } gps || gps < MinimumGpsKm)
        {
            return new Result(ordered.Count, litres, first, last, readingsKm, gpsKm, null, byReadings, null, null, "NoGps");
        }

        var difference = Math.Round((readingsKm - gps) / gps * 100m, 1, MidpointRounding.AwayFromZero);
        var byGps = burnt > 0m ? Math.Round(gps / burnt, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
        var per100 = burnt > 0m ? Math.Round(burnt / gps * 100m, 1, MidpointRounding.AwayFromZero) : (decimal?)null;
        return new Result(ordered.Count, litres, first, last, readingsKm, gps, difference, byReadings, byGps, per100,
            Math.Abs(difference) > TolerancePercent ? "ReadingsDiffer" : "Ok");
    }
}

public sealed class FleetTrackingHandler(
    IVehicleTracking tracking,
    IFleetRepository fleet,
    ICompanyAccess access,
    IFleetUnitOfWork unitOfWork,
    IQueryHandler<GetVehicleQuery, VehicleDto> vehicles,
    TimeProvider clock)
    : IQueryHandler<TrackingStatusQuery, TrackingStatusDto>,
      IQueryHandler<ListTrackerDevicesQuery, IReadOnlyList<TrackerDeviceDto>>,
      ICommandHandler<LinkTrackerCommand, VehicleDto>,
      ICommandHandler<AddTrackerCommand, VehicleDto>,
      ICommandHandler<TakeGpsReadingCommand, VehicleDto>,
      IQueryHandler<FleetPositionsQuery, IReadOnlyList<VehiclePositionDto>>,
      IQueryHandler<TripGpsQuery, TripGpsDto>,
      IQueryHandler<GpsEventsQuery, IReadOnlyList<VehicleEventDto>>,
      IQueryHandler<FuelGpsQuery, IReadOnlyList<FuelGpsRowDto>>
{
    /// <summary>The longest period the events and fuel reports read at once.</summary>
    public const int MaxReportDays = 92;

    /// <summary>Enough points to draw a day's driving; a longer route is thinned out evenly, keeping its first and last point.</summary>
    public const int MaxRoutePoints = 2000;

    private static readonly TimeZoneInfo Addis = TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa");

    public Task<Result<TrackingStatusDto>> Handle(TrackingStatusQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<Result<TrackingStatusDto>>(new TrackingStatusDto(tracking.Configured, tracking.WebUrl));

    public async Task<Result<IReadOnlyList<TrackerDeviceDto>>> Handle(ListTrackerDevicesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (NotConfigured() is { } off)
        {
            return off;
        }

        return await Guarded<IReadOnlyList<TrackerDeviceDto>>(async () =>
        {
            var devices = await tracking.DevicesAsync(cancellationToken).ConfigureAwait(false);
            var fitted = (await fleet.VehiclesWithTrackersAsync(devices.Select(d => d.Id).ToList(), cancellationToken).ConfigureAwait(false))
                .ToDictionary(v => v.TrackerDeviceId!.Value);
            return devices.Where(d => !d.Disabled).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Select(d =>
            {
                var vehicle = fitted.GetValueOrDefault(d.Id);
                var ours = vehicle?.CompanyId == query.CompanyId;
                return new TrackerDeviceDto(d.Id, d.Name, d.UniqueId, d.Status, d.LastUpdate, ours ? vehicle!.Id : null, ours ? vehicle!.PlateNumber : null,
                    vehicle is not null && !ours);
            }).ToList();
        }).ConfigureAwait(false);
    }

    public async Task<Result<VehicleDto>> Handle(LinkTrackerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var vehicle = await fleet.GetVehicleAsync(command.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle is null || !await access.CanAccessAsync(vehicle.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Vehicle", command.VehicleId);
        }

        if (command.DeviceId is { } deviceId)
        {
            if (NotConfigured() is { } off)
            {
                return off;
            }

            var holder = (await fleet.VehiclesWithTrackersAsync([deviceId], cancellationToken).ConfigureAwait(false)).FirstOrDefault(v => v.Id != vehicle.Id);
            if (holder is not null)
            {
                return Error.Conflict(holder.CompanyId == vehicle.CompanyId
                    ? $"The tracker is fitted to {holder.PlateNumber}; take it off that vehicle first."
                    : "The tracker is fitted to a vehicle of another company.");
            }

            var known = await Guarded(() => tracking.DevicesAsync(cancellationToken)).ConfigureAwait(false);
            if (known.IsFailure)
            {
                return known.Error!;
            }

            if (known.Value!.All(d => d.Id != deviceId))
            {
                return Error.Validation($"The GPS server has no tracker {deviceId}.");
            }
        }

        try
        {
            vehicle.LinkTracker(command.DeviceId);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await vehicles.Handle(new GetVehicleQuery(vehicle.Id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VehicleDto>> Handle(AddTrackerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var vehicle = await fleet.GetVehicleAsync(command.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle is null || !await access.CanAccessAsync(vehicle.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Vehicle", command.VehicleId);
        }

        if (NotConfigured() is { } off)
        {
            return off;
        }

        if (vehicle.Status == VehicleStatus.Retired)
        {
            return Error.Validation("A retired vehicle takes no tracker.");
        }

        var uniqueId = TrackerIdentifier(command.UniqueId);
        if (uniqueId is null)
        {
            return Error.Validation("Enter the tracker's identifier, usually the 15-digit IMEI on its label: letters, digits and dashes, up to 64.");
        }

        var phone = string.IsNullOrWhiteSpace(command.Phone) ? null : command.Phone.Trim();
        if (phone is { Length: > 32 })
        {
            return Error.Validation("The SIM card's number is at most 32 characters.");
        }

        var model = string.IsNullOrWhiteSpace(command.Model) ? null : command.Model.Trim();
        if (model is { Length: > 64 })
        {
            return Error.Validation("The tracker's model is at most 64 characters.");
        }

        var known = await Guarded(() => tracking.DevicesAsync(cancellationToken)).ConfigureAwait(false);
        if (known.IsFailure)
        {
            return known.Error!;
        }

        // Already on the server (added in Traccar, or by an earlier try whose fitting did not go through): fit it, unless a vehicle has it.
        var device = known.Value!.FirstOrDefault(d => string.Equals(d.UniqueId, uniqueId, StringComparison.OrdinalIgnoreCase));
        if (device is not null)
        {
            var holder = (await fleet.VehiclesWithTrackersAsync([device.Id], cancellationToken).ConfigureAwait(false)).FirstOrDefault(v => v.Id != vehicle.Id);
            if (holder is not null)
            {
                return Error.Conflict(holder.CompanyId == vehicle.CompanyId
                    ? $"Tracker {uniqueId} is fitted to {holder.PlateNumber}; take it off that vehicle first."
                    : $"Tracker {uniqueId} is fitted to a vehicle of another company.");
            }
        }
        else
        {
            var name = $"{vehicle.PlateNumber} {vehicle.Make} {vehicle.Model}".Trim();
            try
            {
                device = await tracking.CreateDeviceAsync(new NewTrackerDevice(name.Length > 128 ? name[..128] : name, uniqueId, phone, model, Category(vehicle.Kind)),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (TrackingUnavailableException ex)
            {
                return Error.Unavailable(ex.Message);
            }
            catch (TrackingRefusedException ex)
            {
                return Error.Validation(ex.Message);
            }
        }

        try
        {
            vehicle.LinkTracker(device.Id);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await vehicles.Handle(new GetVehicleQuery(vehicle.Id), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The identifier as the tracker sends it, with the spaces people copy from labels taken out; null when it cannot be one.</summary>
    public static string? TrackerIdentifier(string? value)
    {
        var id = string.Concat((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));
        return id.Length is >= 1 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? id : null;
    }

    /// <summary>Traccar's map icon for the kind of vehicle.</summary>
    public static string Category(VehicleKind kind) => kind switch
    {
        VehicleKind.Car or VehicleKind.StationWagon => "car",
        VehicleKind.Pickup => "pickup",
        VehicleKind.Minibus => "van",
        VehicleKind.Bus => "bus",
        VehicleKind.Truck or VehicleKind.Tanker => "truck",
        VehicleKind.Motorcycle => "motorcycle",
        VehicleKind.Machinery => "tractor",
        _ => "default",
    };

    public async Task<Result<VehicleDto>> Handle(TakeGpsReadingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var vehicle = await fleet.GetVehicleAsync(command.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle is null || !await access.CanAccessAsync(vehicle.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Vehicle", command.VehicleId);
        }

        if (vehicle.TrackerDeviceId is not { } deviceId)
        {
            return Error.Validation("The vehicle has no tracker.");
        }

        if (NotConfigured() is { } off)
        {
            return off;
        }

        var positions = await Guarded(() => tracking.LatestPositionsAsync(cancellationToken)).ConfigureAwait(false);
        if (positions.IsFailure)
        {
            return positions.Error!;
        }

        var position = positions.Value!.FirstOrDefault(p => p.DeviceId == deviceId);
        if (position?.GpsKm is not { } km)
        {
            return Error.Validation("The tracker has not reported its kilometres yet.");
        }

        if (km < vehicle.OdometerKm)
        {
            return Error.Validation($"The tracker counts {km:N0} km, below the {vehicle.OdometerKm:N0} km already recorded. Set the tracker's total distance to the "
                + "odometer in the GPS server (device, accumulators), or read the odometer itself.");
        }

        try
        {
            vehicle.EnsureInFleet();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        vehicle.RecordReading(km, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(position.FixTime, Addis).DateTime));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await vehicles.Handle(new GetVehicleQuery(vehicle.Id), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<VehiclePositionDto>>> Handle(FleetPositionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (NotConfigured() is { } off)
        {
            return off;
        }

        // Only this company's vehicles: the GPS server holds every company's trackers.
        var tracked = (await fleet.ListVehiclesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Where(v => v.TrackerDeviceId is not null && v.Status != VehicleStatus.Retired).ToList();
        if (tracked.Count == 0)
        {
            return Array.Empty<VehiclePositionDto>();
        }

        return await Guarded<IReadOnlyList<VehiclePositionDto>>(async () =>
        {
            var devicesTask = tracking.DevicesAsync(cancellationToken);
            var positionsTask = tracking.LatestPositionsAsync(cancellationToken);
            await Task.WhenAll(devicesTask, positionsTask).ConfigureAwait(false);
            var devices = (await devicesTask.ConfigureAwait(false)).ToDictionary(d => d.Id);
            var positions = (await positionsTask.ConfigureAwait(false)).GroupBy(p => p.DeviceId).ToDictionary(g => g.Key, g => g.MaxBy(p => p.FixTime)!);
            var rows = new List<VehiclePositionDto>(tracked.Count);
            foreach (var v in tracked)
            {
                var deviceId = v.TrackerDeviceId!.Value;
                var device = devices.GetValueOrDefault(deviceId);
                var p = positions.GetValueOrDefault(deviceId);
                var trip = await fleet.OpenTripAsync(v.Id, null, cancellationToken).ConfigureAwait(false);
                rows.Add(new VehiclePositionDto(v.Id, v.PlateNumber, $"{v.Make} {v.Model}", deviceId, device?.Status ?? "unknown", device?.LastUpdate, p?.FixTime,
                    p?.Latitude, p?.Longitude, p?.SpeedKmh, p?.Course, p?.Ignition, p?.Moving, p?.Address, p?.GpsKm, trip?.Id, trip?.Name, trip?.DriverName));
            }

            return rows;
        }).ConfigureAwait(false);
    }

    public async Task<Result<TripGpsDto>> Handle(TripGpsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var trip = await fleet.GetTripAsync(query.TripId, cancellationToken).ConfigureAwait(false);
        if (trip is null || !await access.CanAccessAsync(trip.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Trip", query.TripId);
        }

        if (NotConfigured() is { } off)
        {
            return off;
        }

        var vehicle = await fleet.GetVehicleAsync(trip.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle?.TrackerDeviceId is not { } deviceId)
        {
            return Error.Validation("The trip's vehicle has no tracker.");
        }

        if (trip.DocStatus != DocStatus.Submitted)
        {
            return Error.Validation("Only an approved trip has a route.");
        }

        var (from, to) = TripWindow(trip.PostingDate, trip.ReturnedOn, clock.GetUtcNow());
        return await Guarded(async () =>
        {
            var summaryTask = tracking.SummaryAsync(deviceId, from, to, cancellationToken);
            var routeTask = tracking.RouteAsync(deviceId, from, to, cancellationToken);
            await Task.WhenAll(summaryTask, routeTask).ConfigureAwait(false);
            var summary = await summaryTask.ConfigureAwait(false);
            var route = Thin(await routeTask.ConfigureAwait(false), MaxRoutePoints)
                .Select(p => new RoutePointDto(p.FixTime, p.Latitude, p.Longitude, p.SpeedKmh)).ToList();
            static int? Whole(decimal? km) => km is { } k ? (int)Math.Round(k, MidpointRounding.AwayFromZero) : null;
            return new TripGpsDto(trip.Id, deviceId, from, to, summary?.DistanceKm ?? 0m, summary?.MaxSpeedKmh ?? 0m, summary?.AverageSpeedKmh ?? 0m,
                Whole(summary?.StartOdometerKm), Whole(summary?.EndOdometerKm), summary?.EngineHours, route);
        }).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<VehicleEventDto>>> Handle(GpsEventsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await ReportRefusedAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var tracked = await TrackedAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        if (tracked.Count == 0)
        {
            return Array.Empty<VehicleEventDto>();
        }

        var (from, to) = TripWindow(query.From, query.To, clock.GetUtcNow());
        return await Guarded(() => EventsAsync(query.CompanyId, tracked, from, to, TrackerEventTypes.All, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>The company's tracked vehicles' events over a period, newest first, with the trip each vehicle was on.</summary>
    public async Task<IReadOnlyList<VehicleEventDto>> EventsAsync(Guid companyId, IReadOnlyList<Vehicle> tracked, DateTimeOffset from, DateTimeOffset to,
        IReadOnlyCollection<string> types, CancellationToken cancellationToken)
    {
        var byDevice = tracked.ToDictionary(v => v.TrackerDeviceId!.Value);
        var events = await tracking.EventsAsync(byDevice.Keys.ToList(), from, to, cancellationToken).ConfigureAwait(false);
        var trips = (await fleet.ListTripsAsync(companyId, DateOnly.FromDateTime(from.UtcDateTime.AddDays(-31)), null, null, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted).ToList();
        return events.Where(e => byDevice.ContainsKey(e.DeviceId) && types.Contains(e.Type)).OrderByDescending(e => e.Time).Select(e =>
        {
            var v = byDevice[e.DeviceId];
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.Time, Addis).DateTime);
            var trip = trips.FirstOrDefault(t => t.VehicleId == v.Id && t.PostingDate <= day && (t.ReturnedOn ?? DateOnly.MaxValue) >= day);
            return new VehicleEventDto(e.Id, v.Id, v.PlateNumber, e.Type, e.Time, e.SpeedKmh, e.LimitKmh, e.Alarm, e.Geofence, trip?.DriverName, trip?.Id, trip?.Name,
                trip?.DriverId);
        }).ToList();
    }

    public async Task<Result<IReadOnlyList<FuelGpsRowDto>>> Handle(FuelGpsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await ReportRefusedAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var tracked = await TrackedAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var fills = (await fleet.ListFuelAsync(query.CompanyId, query.From, query.To, null, cancellationToken).ConfigureAwait(false))
            .Where(f => f.DocStatus == DocStatus.Submitted).ToLookup(f => f.VehicleId);
        return await Guarded<IReadOnlyList<FuelGpsRowDto>>(async () =>
        {
            var rows = new List<FuelGpsRowDto>(tracked.Count);
            foreach (var v in tracked)
            {
                var own = fills[v.Id].ToList();
                decimal? gpsKm = null;
                var exact = false;
                if (own.Count >= 2)
                {
                    var (from, to, isExact) = FillWindow(own, clock.GetUtcNow());
                    exact = isExact;
                    gpsKm = (await tracking.SummaryAsync(v.TrackerDeviceId!.Value, from, to, cancellationToken).ConfigureAwait(false))?.DistanceKm;
                }

                var r = FuelGpsCheck.Compare(own, gpsKm);
                rows.Add(new FuelGpsRowDto(v.Id, v.PlateNumber, $"{v.Make} {v.Model}", r.Fills, r.Litres, r.FirstReading, r.LastReading, r.ReadingsKm, r.GpsKm,
                    r.DifferencePercent, r.KmPerLitreByReadings, r.KmPerLitreByGps, r.LitresPer100KmByGps, r.Finding, exact));
            }

            // What needs a look first, then the rest by plate.
            return rows.OrderBy(r => r.Finding == "ReadingsDiffer" ? 0 : 1).ThenBy(r => r.PlateNumber, StringComparer.Ordinal).ToList();
        }).ConfigureAwait(false);
    }

    private async Task<Error?> ReportRefusedAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", companyId);
        }

        if (to < from || to.DayNumber - from.DayNumber > MaxReportDays)
        {
            return Error.Validation($"Choose a period of at most {MaxReportDays} days, ending on or after its start.");
        }

        return NotConfigured();
    }

    public async Task<List<Vehicle>> TrackedAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await fleet.ListVehiclesAsync(companyId, cancellationToken).ConfigureAwait(false))
            .Where(v => v.TrackerDeviceId is not null && v.Status != VehicleStatus.Retired).ToList();

    /// <summary>A trip's days in Addis Ababa time: from the start of its departure day to the end of its return day, or until now while it is out.</summary>
    /// <summary>
    /// The span the tracker is asked about for fills: from the first fill to the last, at the times on their receipts when both are known (exact), else from
    /// the start of the first fill's day to the end of the last's, which also counts what was driven that morning before filling and that evening after.
    /// </summary>
    public static (DateTimeOffset From, DateTimeOffset To, bool Exact) FillWindow(IReadOnlyList<FuelEntry> fills, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(fills);
        var ordered = fills.OrderBy(f => f.PostingDate).ThenBy(f => f.FilledAt ?? TimeOnly.MinValue).ThenBy(f => f.OdometerKm).ToList();
        var (first, last) = (ordered[0], ordered[^1]);
        if (first.FilledAt is { } start && last.FilledAt is { } end)
        {
            var from = AddisMoment(first.PostingDate, start);
            var to = AddisMoment(last.PostingDate, end);
            return (from, to < now ? to : now, true);
        }

        var (dayFrom, dayTo) = TripWindow(first.PostingDate, last.PostingDate, now);
        return (dayFrom, dayTo, false);
    }

    /// <summary>A date and time on the clock in Addis Ababa as a moment.</summary>
    public static DateTimeOffset AddisMoment(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Addis.GetUtcOffset(local));
    }

    /// <summary>A moment as the date and time on the clock in Addis Ababa.</summary>
    public static DateTime InAddis(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Addis).DateTime;

    public static (DateTimeOffset From, DateTimeOffset To) TripWindow(DateOnly departure, DateOnly? returnedOn, DateTimeOffset now)
    {
        var offset = Addis.GetUtcOffset(now);
        var from = new DateTimeOffset(departure.ToDateTime(TimeOnly.MinValue), offset);
        var to = returnedOn is { } back ? new DateTimeOffset(back.ToDateTime(TimeOnly.MaxValue), offset) : now;
        if (to > now)
        {
            to = now;
        }

        return (from, to < from ? from : to);
    }

    /// <summary>Every n-th point so that at most <paramref name="max"/> remain, always with the last one.</summary>
    public static IReadOnlyList<T> Thin<T>(IReadOnlyList<T> points, int max)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count <= max)
        {
            return points;
        }

        var step = (double)(points.Count - 1) / (max - 1);
        return Enumerable.Range(0, max).Select(i => points[(int)Math.Round(i * step)]).ToList();
    }

    private Error? NotConfigured() => tracking.Configured ? null : Error.Validation("No GPS server is set up (Fleet:Traccar:BaseUrl).");

    private static async Task<Result<T>> Guarded<T>(Func<Task<T>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (TrackingUnavailableException ex)
        {
            return Error.Unavailable(ex.Message);
        }
    }
}
