using Gebeta.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Fleet.Application;

public sealed record GetFleetSettingsQuery(Guid CompanyId) : IQuery<FleetSettingsDto>;

public sealed record SaveFleetSettingsCommand(Guid CompanyId, TimeOnly WorkStart, TimeOnly WorkEnd, bool SaturdayWorking, decimal MinimumKm) : ICommand<FleetSettingsDto>;

public sealed record OutsideUseQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<OutsideUseDto>>;

public sealed record DriverScoresQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<DriverScoreDto>>;

/// <param name="On">A day in the Ethiopian month to show; today when not given.</param>
public sealed record FuelQuotaQuery(Guid CompanyId, DateOnly? On) : IQuery<FuelQuotaReportDto>;

public sealed record IncidentInput(IncidentKind Kind, Guid VehicleId, Guid? DriverId, DateOnly OccurredOn, TimeOnly? OccurredAt, string? Place, string Description,
    string? PoliceReference, string? ThirdParty, bool Injuries, decimal? FineAmount, decimal? RepairCost, string? Insurer, string? ClaimNumber,
    ClaimStatus ClaimStatus, decimal? ClaimedAmount, decimal? SettledAmount, decimal? RecoverFromDriver, string? Remark)
{
    internal IncidentDetails ToDetails() => new(Kind, OccurredOn, OccurredAt, Place, Description, PoliceReference, ThirdParty, Injuries, FineAmount, RepairCost, Insurer,
        ClaimNumber, ClaimStatus, ClaimedAmount, SettledAmount, RecoverFromDriver, Remark);
}

public sealed record CreateIncidentCommand(Guid CompanyId, IncidentInput Incident) : ICommand<IncidentDto>;

public sealed record UpdateIncidentCommand(Guid Id, IncidentInput Incident) : ICommand<IncidentDto>;

public sealed record CloseIncidentCommand(Guid Id, DateOnly? On) : ICommand<IncidentDto>;

public sealed record ReopenIncidentCommand(Guid Id) : ICommand<IncidentDto>;

public sealed record DeleteIncidentCommand(Guid Id) : ICommand<IncidentDto>;

public sealed record GetIncidentQuery(Guid Id) : IQuery<IncidentDto>;

/// <param name="Open">Only open (true) or closed (false) incidents; all when null.</param>
public sealed record ListIncidentsQuery(Guid CompanyId, DateOnly? From, DateOnly? To, Guid? VehicleId, bool? Open) : IQuery<IReadOnlyList<IncidentDto>>;

/// <summary>When a drive with no approved trip counts as use outside work.</summary>
public static class OutsideUseRule
{
    public const string Night = "Night";
    public const string Sunday = "Sunday";
    public const string Saturday = "Saturday";
    public const string Holiday = "Holiday";

    /// <summary>
    /// Why a drive between these moments (on the clock in Addis Ababa) is outside work, or null when it is within it: on a day off (Sunday, a holiday, a
    /// Saturday where it is not worked) at any hour; else when it starts before the working day, ends after it, or runs into the next day.
    /// </summary>
    public static string? Reason(DateTime start, DateTime end, FleetSettings settings, IReadOnlySet<DateOnly> holidays)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(holidays);
        var day = DateOnly.FromDateTime(start);
        if (holidays.Contains(day))
        {
            return Holiday;
        }

        if (start.DayOfWeek == DayOfWeek.Sunday)
        {
            return Sunday;
        }

        if (start.DayOfWeek == DayOfWeek.Saturday && !settings.SaturdayWorking)
        {
            return Saturday;
        }

        return TimeOnly.FromDateTime(start) < settings.WorkStart || TimeOnly.FromDateTime(end) > settings.WorkEnd || DateOnly.FromDateTime(end) > day ? Night : null;
    }

    /// <summary>Whether an approved trip of the vehicle takes in the day: from its departure to its return, or to today while it is out.</summary>
    public static bool Covered(IEnumerable<Trip> trips, Guid vehicleId, DateOnly day, DateOnly today) =>
        trips.Any(t => t.VehicleId == vehicleId && t.DocStatus == DocStatus.Submitted && t.PostingDate <= day && (t.ReturnedOn ?? today) >= day);
}

/// <summary>A driver's score from their events per 1,000 km.</summary>
public static class DriverScore
{
    /// <summary>Below this distance there is too little driving to score.</summary>
    public const int MinimumKm = 100;

    public const decimal PointsPerEvent = 10m;

    /// <summary>The harsh driving alarms some trackers raise from their accelerometer.</summary>
    public static readonly IReadOnlySet<string> Harsh = new HashSet<string>(StringComparer.Ordinal) { "hardBraking", "hardAcceleration", "hardCornering" };

    public static (decimal? PerThousandKm, decimal? Score) Of(int events, int km)
    {
        if (km < MinimumKm)
        {
            return (null, null);
        }

        var rate = Math.Round(events * 1000m / km, 2, MidpointRounding.AwayFromZero);
        return (rate, Math.Max(0m, Math.Round(100m - PointsPerEvent * rate, 0, MidpointRounding.AwayFromZero)));
    }
}

/// <summary>
/// Use outside approved trips, driver scores, the monthly fuel quota and the fleet's working hours (docs/modules/fleet.md). The GPS parts read the tracker
/// server through <see cref="FleetTrackingHandler"/>; the scores and the quota also work without one.
/// </summary>
public sealed class FleetInsightsHandler(
    IFleetRepository fleet,
    ICompanyAccess access,
    IFleetUnitOfWork unitOfWork,
    IVehicleTracking tracking,
    FleetTrackingHandler gps,
    IHolidayCalendar holidays,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IQueryHandler<GetFleetSettingsQuery, FleetSettingsDto>,
      ICommandHandler<SaveFleetSettingsCommand, FleetSettingsDto>,
      IQueryHandler<OutsideUseQuery, IReadOnlyList<OutsideUseDto>>,
      IQueryHandler<DriverScoresQuery, IReadOnlyList<DriverScoreDto>>,
      IQueryHandler<FuelQuotaQuery, FuelQuotaReportDto>
{
    public async Task<Result<FleetSettingsDto>> Handle(GetFleetSettingsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return ToDto(await SettingsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<FleetSettingsDto>> Handle(SaveFleetSettingsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var settings = await fleet.GetSettingsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        var isNew = settings is null;
        settings ??= FleetSettings.Defaults(command.CompanyId);
        try
        {
            settings.Change(command.WorkStart, command.WorkEnd, command.SaturdayWorking, command.MinimumKm);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (isNew)
        {
            settings.CreatedAt = clock.GetUtcNow();
            settings.CreatedBy = currentUser.Username;
            fleet.Add(settings);
        }
        else
        {
            settings.ModifiedAt = clock.GetUtcNow();
            settings.ModifiedBy = currentUser.Username;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(settings);
    }

    public async Task<Result<IReadOnlyList<OutsideUseDto>>> Handle(OutsideUseQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await RefusedAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        if (!tracking.Configured)
        {
            return Error.Validation("No GPS server is set up (Fleet:Traccar:BaseUrl).");
        }

        var (from, to) = FleetTrackingHandler.TripWindow(query.From, query.To, clock.GetUtcNow());
        try
        {
            return Result.Success<IReadOnlyList<OutsideUseDto>>(await OutsideUseAsync(query.CompanyId, from, to, cancellationToken).ConfigureAwait(false));
        }
        catch (TrackingUnavailableException ex)
        {
            return Error.Unavailable(ex.Message);
        }
    }

    /// <summary>The company's drives outside work with no approved trip between two moments, newest first.</summary>
    public async Task<IReadOnlyList<OutsideUseDto>> OutsideUseAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var tracked = await gps.TrackedAsync(companyId, cancellationToken).ConfigureAwait(false);
        if (tracked.Count == 0)
        {
            return [];
        }

        var byDevice = tracked.ToDictionary(v => v.TrackerDeviceId!.Value);
        var drives = await tracking.DrivesAsync(byDevice.Keys.ToList(), from, to, cancellationToken).ConfigureAwait(false);
        var settings = await SettingsAsync(companyId, cancellationToken).ConfigureAwait(false);
        var firstDay = DateOnly.FromDateTime(FleetTrackingHandler.InAddis(from));
        var lastDay = DateOnly.FromDateTime(FleetTrackingHandler.InAddis(to));
        var daysOff = await holidays.HolidaysAsync(companyId, firstDay, lastDay.AddDays(1), cancellationToken).ConfigureAwait(false);
        var trips = await fleet.ListTripsAsync(companyId, firstDay.AddDays(-62), null, null, cancellationToken).ConfigureAwait(false);
        var drivers = (await fleet.ListDriversAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        var today = FleetDue.Today(clock);
        var found = new List<OutsideUseDto>();
        foreach (var d in drives.Where(d => byDevice.ContainsKey(d.DeviceId) && d.DistanceKm >= settings.MinimumKm))
        {
            var v = byDevice[d.DeviceId];
            var start = FleetTrackingHandler.InAddis(d.Start);
            var end = FleetTrackingHandler.InAddis(d.End);
            if (OutsideUseRule.Covered(trips, v.Id, DateOnly.FromDateTime(start), today)
                || OutsideUseRule.Reason(start, end, settings, daysOff) is not { } reason)
            {
                continue;
            }

            found.Add(new OutsideUseDto(v.Id, v.PlateNumber, d.Start, d.End, d.DistanceKm, d.MaxSpeedKmh, d.StartAddress, d.EndAddress, d.StartLatitude,
                d.StartLongitude, d.EndLatitude, d.EndLongitude, reason, v.DefaultDriverId, v.DefaultDriverId is { } id ? drivers.GetValueOrDefault(id) : null));
        }

        return found.OrderByDescending(f => f.Start).ToList();
    }

    public async Task<Result<IReadOnlyList<DriverScoreDto>>> Handle(DriverScoresQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await RefusedAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var drivers = await fleet.ListDriversAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var trips = (await fleet.ListTripsAsync(query.CompanyId, query.From, query.To, null, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted).ToList();
        var incidents = await fleet.ListIncidentsAsync(query.CompanyId, query.From, query.To, null, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<VehicleEventDto> events = [];
        IReadOnlyList<OutsideUseDto> outside = [];
        List<Vehicle> tracked = tracking.Configured ? await gps.TrackedAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) : [];
        if (tracked.Count > 0)
        {
            var (from, to) = FleetTrackingHandler.TripWindow(query.From, query.To, clock.GetUtcNow());
            try
            {
                events = await gps.EventsAsync(query.CompanyId, tracked, from, to, [TrackerEventTypes.Overspeed, TrackerEventTypes.Alarm], cancellationToken)
                    .ConfigureAwait(false);
                outside = await OutsideUseAsync(query.CompanyId, from, to, cancellationToken).ConfigureAwait(false);
            }
            catch (TrackingUnavailableException ex)
            {
                return Error.Unavailable(ex.Message);
            }
        }

        // An event on a trip is its driver's; one off any trip is the vehicle's usual driver's.
        var usual = tracked.Where(v => v.DefaultDriverId is not null).ToDictionary(v => v.Id, v => v.DefaultDriverId!.Value);
        var byDriver = events.Select(e => (Driver: e.DriverId ?? usual.GetValueOrDefault(e.VehicleId), Event: e)).Where(x => x.Driver != Guid.Empty)
            .ToLookup(x => x.Driver, x => x.Event);
        var scored = tracked.Count > 0;
        return drivers.Where(d => d.IsActive || trips.Any(t => t.DriverId == d.Id)).Select(d =>
        {
            var own = trips.Where(t => t.DriverId == d.Id).ToList();
            var km = own.Sum(t => t.DistanceKm ?? 0);
            var mine = byDriver[d.Id].ToList();
            var overspeed = mine.Where(e => e.Type == TrackerEventTypes.Overspeed).ToList();
            var harsh = mine.Count(e => e.Type == TrackerEventTypes.Alarm && e.Alarm is { } a && DriverScore.Harsh.Contains(a));
            var other = mine.Count(e => e.Type == TrackerEventTypes.Alarm && (e.Alarm is null || !DriverScore.Harsh.Contains(e.Alarm)));
            var (rate, score) = scored ? DriverScore.Of(overspeed.Count + harsh, km) : (null, null);
            var theirs = incidents.Where(i => i.DriverId == d.Id).ToList();
            return new DriverScoreDto(d.Id, d.Name, own.Count, km, overspeed.Count, overspeed.Count > 0 ? overspeed.Max(e => e.SpeedKmh) : null, harsh, other,
                outside.Count(o => o.DefaultDriverId == d.Id), rate, score, theirs.Count(i => i.Kind != IncidentKind.TrafficFine),
                theirs.Count(i => i.Kind == IncidentKind.TrafficFine));
        })
        .OrderBy(r => r.Score ?? decimal.MaxValue).ThenByDescending(r => r.TripKm).ThenBy(r => r.DriverName, StringComparer.Ordinal)
        .ToList();
    }

    public async Task<Result<FuelQuotaReportDto>> Handle(FuelQuotaQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var (label, from, to) = EthiopianMonth(query.On ?? FleetDue.Today(clock));
        var fills = (await fleet.ListFuelAsync(query.CompanyId, from, to, null, cancellationToken).ConfigureAwait(false))
            .Where(f => f.DocStatus == DocStatus.Submitted).ToLookup(f => f.VehicleId);
        var rows = (await fleet.ListVehiclesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Where(v => v.MonthlyFuelLitres is not null || fills[v.Id].Any())
            .Select(v =>
            {
                var own = fills[v.Id].ToList();
                var litres = own.Sum(f => f.Litres);
                var quota = v.MonthlyFuelLitres;
                return new FuelQuotaRowDto(v.Id, v.PlateNumber, $"{v.Make} {v.Model}", v.Department, quota, litres, own.Sum(f => f.Amount), own.Count,
                    quota - litres, quota is { } q ? Math.Round(litres / q * 100m, 1, MidpointRounding.AwayFromZero) : null, quota is { } limit && litres > limit);
            })
            .OrderByDescending(r => r.Over).ThenByDescending(r => r.PercentUsed ?? -1m).ThenBy(r => r.PlateNumber, StringComparer.Ordinal)
            .ToList();
        return new FuelQuotaReportDto(query.CompanyId, label, from, to, rows);
    }

    /// <summary>The Ethiopian month a day falls in: its name and year, and its first and last day.</summary>
    public static (string Label, DateOnly From, DateOnly To) EthiopianMonth(DateOnly on)
    {
        var e = EthiopianDate.FromGregorian(on);
        var first = new EthiopianDate(e.Year, e.Month, 1).ToGregorian();
        return ($"{EthiopianMonthNames.English(e.MonthName)} {e.Year}", first, first.AddDays(EthiopianDate.DaysInMonth(e.Year, e.Month) - 1));
    }

    private async Task<FleetSettings> SettingsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await fleet.GetSettingsAsync(companyId, cancellationToken).ConfigureAwait(false) ?? FleetSettings.Defaults(companyId);

    private async Task<Error?> RefusedAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", companyId);
        }

        return to < from || to.DayNumber - from.DayNumber > FleetTrackingHandler.MaxReportDays
            ? Error.Validation($"Choose a period of at most {FleetTrackingHandler.MaxReportDays} days, ending on or after its start.")
            : null;
    }

    private static FleetSettingsDto ToDto(FleetSettings s) => new(s.CompanyId, s.WorkStart, s.WorkEnd, s.SaturdayWorking, s.MinimumKm);
}

/// <summary>Accidents, traffic fines, thefts and damage: recorded, changed while open, closed once nothing is pending, reopened, and deleted while open.</summary>
public sealed class FleetIncidentsHandler(
    IFleetRepository fleet,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IFleetNumbers numbers,
    IFleetUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateIncidentCommand, IncidentDto>,
      ICommandHandler<UpdateIncidentCommand, IncidentDto>,
      ICommandHandler<CloseIncidentCommand, IncidentDto>,
      ICommandHandler<ReopenIncidentCommand, IncidentDto>,
      ICommandHandler<DeleteIncidentCommand, IncidentDto>,
      IQueryHandler<GetIncidentQuery, IncidentDto>,
      IQueryHandler<ListIncidentsQuery, IReadOnlyList<IncidentDto>>
{
    public const string DocumentType = "Vehicle Incident";
    public const string Pattern = "INC-.FY.-.#####";

    public async Task<Result<IncidentDto>> Handle(CreateIncidentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var parties = await PartiesAsync(command.CompanyId, command.Incident, cancellationToken).ConfigureAwait(false);
        if (parties.IsFailure)
        {
            return parties.Error!;
        }

        VehicleIncident incident;
        try
        {
            incident = VehicleIncident.Record(parties.Value.Vehicle, parties.Value.Driver, command.Incident.ToDetails(), FleetDue.Today(clock));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        incident.AssignNumber(await numbers.NextAsync(incident.CompanyId, DocumentType, Pattern, incident.OccurredOn, cancellationToken).ConfigureAwait(false));
        incident.CreatedAt = clock.GetUtcNow();
        incident.CreatedBy = currentUser.Username;
        fleet.Add(incident);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(incident, FleetDue.Today(clock));
    }

    public async Task<Result<IncidentDto>> Handle(UpdateIncidentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (incident is null)
        {
            return Error.NotFound("Vehicle incident", command.Id);
        }

        var parties = await PartiesAsync(incident.CompanyId, command.Incident, cancellationToken).ConfigureAwait(false);
        if (parties.IsFailure)
        {
            return parties.Error!;
        }

        return await ChangeAsync(incident, i => i.Update(parties.Value.Vehicle, parties.Value.Driver, command.Incident.ToDetails(), FleetDue.Today(clock)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Result<IncidentDto>> Handle(CloseIncidentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        return incident is null
            ? Error.NotFound("Vehicle incident", command.Id)
            : await ChangeAsync(incident, i => i.Close(command.On ?? FleetDue.Today(clock)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IncidentDto>> Handle(ReopenIncidentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        return incident is null
            ? Error.NotFound("Vehicle incident", command.Id)
            : await ChangeAsync(incident, i => i.Reopen(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IncidentDto>> Handle(DeleteIncidentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var incident = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (incident is null)
        {
            return Error.NotFound("Vehicle incident", command.Id);
        }

        if (incident.IsClosed)
        {
            return Error.Validation($"{incident.Number} is closed; reopen it before deleting it.");
        }

        var shown = ToDto(incident, FleetDue.Today(clock));
        fleet.Remove(incident);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return shown;
    }

    public async Task<Result<IncidentDto>> Handle(GetIncidentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var incident = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return incident is null ? Error.NotFound("Vehicle incident", query.Id) : ToDto(incident, FleetDue.Today(clock));
    }

    public async Task<Result<IReadOnlyList<IncidentDto>>> Handle(ListIncidentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = FleetDue.Today(clock);
        return (await fleet.ListIncidentsAsync(query.CompanyId, query.From, query.To, query.VehicleId, cancellationToken).ConfigureAwait(false))
            .Where(i => query.Open is not { } open || i.IsClosed != open)
            .Select(i => ToDto(i, today)).ToList();
    }

    private async Task<Result<(Vehicle Vehicle, Driver? Driver)>> PartiesAsync(Guid companyId, IncidentInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var vehicle = await fleet.GetVehicleAsync(input.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle is null || vehicle.CompanyId != companyId)
        {
            return Error.Validation("Choose a vehicle of this company.");
        }

        Driver? driver = null;
        if (input.DriverId is { } driverId)
        {
            driver = await fleet.GetDriverAsync(driverId, cancellationToken).ConfigureAwait(false);
            if (driver is null || driver.CompanyId != companyId)
            {
                return Error.Validation("Choose a driver of this company.");
            }
        }

        return (vehicle, driver);
    }

    private async Task<Result<IncidentDto>> ChangeAsync(VehicleIncident incident, Action<VehicleIncident> change, CancellationToken cancellationToken)
    {
        try
        {
            change(incident);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        incident.ModifiedAt = clock.GetUtcNow();
        incident.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(incident, FleetDue.Today(clock));
    }

    private async Task<VehicleIncident?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var incident = await fleet.GetIncidentAsync(id, cancellationToken).ConfigureAwait(false);
        return incident is not null && await access.CanAccessAsync(incident.CompanyId, cancellationToken).ConfigureAwait(false) ? incident : null;
    }

    private static IncidentDto ToDto(VehicleIncident i, DateOnly today) => new(i.Id, i.Number, i.CompanyId, i.Kind.ToString(), i.VehicleId, i.VehiclePlate, i.DriverId,
        i.DriverName, i.OccurredOn, i.OccurredAt, i.Place, i.Description, i.PoliceReference, i.ThirdParty, i.Injuries, i.FineAmount, i.RepairCost, i.Insurer,
        i.ClaimNumber, i.ClaimStatus.ToString(), i.ClaimedAmount, i.SettledAmount, i.RecoverFromDriver, i.NetCost, i.IsClosed, i.ClosedOn, i.Remark,
        i.IsClosed ? null : today.DayNumber - i.OccurredOn.DayNumber);
}
