using Gebeta.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Application;

public interface IFleetUnitOfWork : IUnitOfWork;

public interface IFleetNumbers : IDocumentNumbers;

public sealed record VehicleInput(string PlateNumber, string Make, string Model, int? Year, VehicleKind Kind, FuelType FuelType, decimal? TankCapacityLitres,
    string? ChassisNumber, string? EngineNumber, string? LibreNumber, string? AssetNumber, string? Department, Guid? DefaultDriverId, string? Remark,
    decimal? MonthlyFuelLitres = null)
{
    internal VehicleDetails ToDetails() => new(PlateNumber, Make, Model, Year, Kind, FuelType, TankCapacityLitres, ChassisNumber, EngineNumber, LibreNumber, AssetNumber,
        Department, DefaultDriverId, Remark, MonthlyFuelLitres);
}

/// <param name="OdometerKm">The reading when the vehicle is first registered in Gebeta.</param>
public sealed record CreateVehicleCommand(Guid CompanyId, VehicleInput Vehicle, int OdometerKm) : ICommand<VehicleDto>;

public sealed record UpdateVehicleCommand(Guid Id, VehicleInput Vehicle) : ICommand<VehicleDto>;

public sealed record SetVehicleStatusCommand(Guid Id, VehicleStatus Status) : ICommand<VehicleDto>;

public sealed record GetVehicleQuery(Guid Id) : IQuery<VehicleDto>;

public sealed record ListVehiclesQuery(Guid CompanyId) : IQuery<IReadOnlyList<VehicleDto>>;

public sealed record AddVehicleDocumentCommand(Guid VehicleId, VehicleDocumentKind Kind, string? Reference, string? Issuer, DateOnly? IssuedOn, DateOnly ExpiresOn,
    decimal? Cost, string? Remark) : ICommand<VehicleDto>;

/// <summary>Takes away a paper entered by mistake.</summary>
public sealed record RemoveVehicleDocumentCommand(Guid Id) : ICommand<VehicleDto>;

public sealed record DriverInput(Guid? EmployeeId, string Name, string? Phone, string LicenceNumber, string? LicenceGrade, DateOnly LicenceExpiresOn, bool IsActive = true);

public sealed record CreateDriverCommand(Guid CompanyId, DriverInput Driver) : ICommand<DriverDto>;

public sealed record UpdateDriverCommand(Guid Id, DriverInput Driver) : ICommand<DriverDto>;

public sealed record ListDriversQuery(Guid CompanyId) : IQuery<IReadOnlyList<DriverDto>>;

/// <summary>Papers and licences expiring within <paramref name="Days"/> days (or past), and services due.</summary>
public sealed record FleetDueQuery(Guid CompanyId, int Days = FleetDue.DefaultDays) : IQuery<IReadOnlyList<DueItemDto>>;

public sealed record FleetCostQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<FleetCostReportDto>;

/// <summary>
/// The fleet register (docs/modules/fleet.md): vehicles and their papers, drivers and their licences, what is due for renewal or service, and what each
/// vehicle cost to run.
/// </summary>
public sealed class FleetSetupHandler(
    IFleetRepository fleet,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IFleetUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateVehicleCommand, VehicleDto>,
      ICommandHandler<UpdateVehicleCommand, VehicleDto>,
      ICommandHandler<SetVehicleStatusCommand, VehicleDto>,
      IQueryHandler<GetVehicleQuery, VehicleDto>,
      IQueryHandler<ListVehiclesQuery, IReadOnlyList<VehicleDto>>,
      ICommandHandler<AddVehicleDocumentCommand, VehicleDto>,
      ICommandHandler<RemoveVehicleDocumentCommand, VehicleDto>,
      ICommandHandler<CreateDriverCommand, DriverDto>,
      ICommandHandler<UpdateDriverCommand, DriverDto>,
      IQueryHandler<ListDriversQuery, IReadOnlyList<DriverDto>>,
      IQueryHandler<FleetDueQuery, IReadOnlyList<DueItemDto>>,
      IQueryHandler<FleetCostQuery, FleetCostReportDto>
{
    public async Task<Result<VehicleDto>> Handle(CreateVehicleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        Vehicle vehicle;
        try
        {
            vehicle = Vehicle.Create(command.CompanyId, command.Vehicle.ToDetails(), command.OdometerKm);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await CheckVehicleAsync(vehicle, null, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        vehicle.CreatedAt = clock.GetUtcNow();
        vehicle.CreatedBy = currentUser.Username;
        fleet.Add(vehicle);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await VehicleDtoAsync(vehicle, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VehicleDto>> Handle(UpdateVehicleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeVehicleAsync(command.Id, v => v.Update(command.Vehicle.ToDetails()), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VehicleDto>> Handle(SetVehicleStatusCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Status != VehicleStatus.Active && await fleet.OpenTripAsync(command.Id, null, cancellationToken).ConfigureAwait(false) is { } trip)
        {
            return Error.Validation($"The vehicle is out on {trip.Name}; record its return first.");
        }

        return await ChangeVehicleAsync(command.Id, v => v.ChangeStatus(command.Status), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VehicleDto>> Handle(GetVehicleQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var vehicle = await AccessibleVehicleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return vehicle is null ? Error.NotFound("Vehicle", query.Id) : await VehicleDtoAsync(vehicle, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<VehicleDto>>> Handle(ListVehiclesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var vehicles = await fleet.ListVehiclesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var documents = (await fleet.DocumentsAsync(query.CompanyId, null, cancellationToken).ConfigureAwait(false)).ToLookup(d => d.VehicleId);
        var drivers = (await fleet.ListDriversAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);
        var trips = (await fleet.ListTripsAsync(query.CompanyId, null, null, null, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted && !t.IsCompleted).GroupBy(t => t.VehicleId).ToDictionary(g => g.Key, g => g.First());
        var today = FleetDue.Today(clock);
        return vehicles.Select(v => ToDto(v, documents[v.Id], drivers, trips.GetValueOrDefault(v.Id), today)).ToList();
    }

    public async Task<Result<VehicleDto>> Handle(AddVehicleDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var vehicle = await AccessibleVehicleAsync(command.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle", command.VehicleId);
        }

        VehicleDocument document;
        try
        {
            document = VehicleDocument.Record(vehicle, command.Kind, command.Reference, command.Issuer, command.IssuedOn, command.ExpiresOn, command.Cost, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        document.CreatedAt = clock.GetUtcNow();
        document.CreatedBy = currentUser.Username;
        fleet.Add(document);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await VehicleDtoAsync(vehicle, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VehicleDto>> Handle(RemoveVehicleDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var document = await fleet.GetDocumentAsync(command.Id, cancellationToken).ConfigureAwait(false);
        var vehicle = document is null ? null : await AccessibleVehicleAsync(document.VehicleId, cancellationToken).ConfigureAwait(false);
        if (document is null || vehicle is null)
        {
            return Error.NotFound("Vehicle document", command.Id);
        }

        fleet.Remove(document);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await VehicleDtoAsync(vehicle, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DriverDto>> Handle(CreateDriverCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var d = command.Driver;
        if (await CheckEmployeeAsync(command.CompanyId, d.EmployeeId, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        Driver driver;
        try
        {
            driver = Driver.Create(command.CompanyId, d.EmployeeId, d.Name, d.Phone, d.LicenceNumber, d.LicenceGrade, d.LicenceExpiresOn);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DuplicateDriverAsync(driver, cancellationToken).ConfigureAwait(false) is { } duplicate)
        {
            return duplicate;
        }

        driver.CreatedAt = clock.GetUtcNow();
        driver.CreatedBy = currentUser.Username;
        fleet.Add(driver);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(driver, FleetDue.Today(clock));
    }

    public async Task<Result<DriverDto>> Handle(UpdateDriverCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var driver = await fleet.GetDriverAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (driver is null || !await access.CanAccessAsync(driver.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Driver", command.Id);
        }

        var d = command.Driver;
        if (await CheckEmployeeAsync(driver.CompanyId, d.EmployeeId, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        try
        {
            driver.Update(d.EmployeeId, d.Name, d.Phone, d.LicenceNumber, d.LicenceGrade, d.LicenceExpiresOn, d.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DuplicateDriverAsync(driver, cancellationToken).ConfigureAwait(false) is { } duplicate)
        {
            return duplicate;
        }

        driver.ModifiedAt = clock.GetUtcNow();
        driver.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(driver, FleetDue.Today(clock));
    }

    public async Task<Result<IReadOnlyList<DriverDto>>> Handle(ListDriversQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = FleetDue.Today(clock);
        return (await fleet.ListDriversAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(d => ToDto(d, today)).ToList();
    }

    public async Task<Result<IReadOnlyList<DueItemDto>>> Handle(FleetDueQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await FleetDue.ForCompanyAsync(fleet, query.CompanyId, FleetDue.Today(clock), Math.Clamp(query.Days, 0, 366), cancellationToken).ConfigureAwait(false)).ToList();
    }

    /// <summary>Each vehicle's fuel, servicing and distance over the period, from submitted records.</summary>
    public async Task<Result<FleetCostReportDto>> Handle(FleetCostQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From)
        {
            return Error.Validation("The period ends before it starts.");
        }

        var fills = (await fleet.ListFuelAsync(query.CompanyId, query.From, query.To, null, cancellationToken).ConfigureAwait(false))
            .Where(f => f.DocStatus == DocStatus.Submitted).ToLookup(f => f.VehicleId);
        var services = (await fleet.ListServicesAsync(query.CompanyId, query.From, query.To, null, cancellationToken).ConfigureAwait(false))
            .Where(s => s.DocStatus == DocStatus.Submitted).ToLookup(s => s.VehicleId);
        var trips = (await fleet.ListTripsAsync(query.CompanyId, null, null, null, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted && t.ReturnedOn is { } back && back >= query.From && back <= query.To).ToLookup(t => t.VehicleId);

        var rows = new List<FleetCostRow>();
        foreach (var v in await fleet.ListVehiclesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            var f = fills[v.Id].ToList();
            var s = services[v.Id].ToList();
            var t = trips[v.Id].ToList();
            if (f.Count == 0 && s.Count == 0 && t.Count == 0)
            {
                continue;
            }

            var readings = f.Select(x => x.OdometerKm).Concat(s.Where(x => x.OdometerKm is not null).Select(x => x.OdometerKm!.Value))
                .Concat(t.SelectMany(x => new[] { x.OdometerOut!.Value, x.OdometerIn!.Value })).ToList();
            int? distance = readings.Count >= 2 ? readings.Max() - readings.Min() : null;
            var fuelCost = f.Sum(x => x.Amount);
            var serviceCost = s.Sum(x => x.Total);
            var total = fuelCost + serviceCost;
            rows.Add(new FleetCostRow(v.Id, v.PlateNumber, $"{v.Make} {v.Model}", f.Count, f.Sum(x => x.Litres), fuelCost, s.Count, serviceCost, total, distance,
                FuelEconomy.KmPerLitre(f), distance is > 0 ? Math.Round(total / distance.Value, 2, MidpointRounding.AwayFromZero) : null, t.Count));
        }

        rows = rows.OrderByDescending(r => r.TotalCost).ThenBy(r => r.PlateNumber, StringComparer.Ordinal).ToList();
        int? allDistance = rows.Any(r => r.DistanceKm is not null) ? rows.Sum(r => r.DistanceKm ?? 0) : null;
        return new FleetCostReportDto(query.CompanyId, query.From, query.To, rows, rows.Sum(r => r.Litres), rows.Sum(r => r.FuelCost), rows.Sum(r => r.ServiceCost),
            rows.Sum(r => r.TotalCost), allDistance);
    }

    private async Task<Result<VehicleDto>> ChangeVehicleAsync(Guid id, Action<Vehicle> change, CancellationToken cancellationToken)
    {
        var vehicle = await AccessibleVehicleAsync(id, cancellationToken).ConfigureAwait(false);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle", id);
        }

        try
        {
            change(vehicle);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await CheckVehicleAsync(vehicle, vehicle.Id, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        vehicle.ModifiedAt = clock.GetUtcNow();
        vehicle.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await VehicleDtoAsync(vehicle, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>One plate per company, and a default driver of the same company.</summary>
    private async Task<Error?> CheckVehicleAsync(Vehicle vehicle, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (await fleet.PlateTakenAsync(vehicle.CompanyId, vehicle.PlateNumber, exceptId, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"A vehicle with plate {vehicle.PlateNumber} is already registered.");
        }

        if (vehicle.DefaultDriverId is { } driverId)
        {
            var driver = await fleet.GetDriverAsync(driverId, cancellationToken).ConfigureAwait(false);
            if (driver is null || driver.CompanyId != vehicle.CompanyId)
            {
                return Error.Validation("Choose a driver of this company.");
            }
        }

        return null;
    }

    private async Task<Error?> CheckEmployeeAsync(Guid companyId, Guid? employeeId, CancellationToken cancellationToken)
    {
        if (employeeId is not { } id)
        {
            return null;
        }

        var employee = await employees.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return employee is null || employee.CompanyId != companyId ? Error.Validation("Choose an employee of this company.") : null;
    }

    /// <summary>A licence, and an employee, belong to one driver of the company.</summary>
    private async Task<Error?> DuplicateDriverAsync(Driver driver, CancellationToken cancellationToken)
    {
        var others = (await fleet.ListDriversAsync(driver.CompanyId, cancellationToken).ConfigureAwait(false)).Where(d => d.Id != driver.Id).ToList();
        if (others.FirstOrDefault(d => d.LicenceNumber == driver.LicenceNumber) is { } sameLicence)
        {
            return Error.Conflict($"Licence {driver.LicenceNumber} is already {sameLicence.Name}'s.");
        }

        return driver.EmployeeId is { } employee && others.FirstOrDefault(d => d.EmployeeId == employee) is { } sameEmployee
            ? Error.Conflict($"This employee is already the driver {sameEmployee.Name}.")
            : null;
    }

    private async Task<Vehicle?> AccessibleVehicleAsync(Guid id, CancellationToken cancellationToken)
    {
        var vehicle = await fleet.GetVehicleAsync(id, cancellationToken).ConfigureAwait(false);
        return vehicle is not null && await access.CanAccessAsync(vehicle.CompanyId, cancellationToken).ConfigureAwait(false) ? vehicle : null;
    }

    private async Task<VehicleDto> VehicleDtoAsync(Vehicle vehicle, CancellationToken cancellationToken)
    {
        var documents = await fleet.DocumentsAsync(vehicle.CompanyId, vehicle.Id, cancellationToken).ConfigureAwait(false);
        var drivers = new Dictionary<Guid, string>();
        if (vehicle.DefaultDriverId is { } driverId && await fleet.GetDriverAsync(driverId, cancellationToken).ConfigureAwait(false) is { } driver)
        {
            drivers[driverId] = driver.Name;
        }

        var trip = await fleet.OpenTripAsync(vehicle.Id, null, cancellationToken).ConfigureAwait(false);
        return ToDto(vehicle, documents, drivers, trip, FleetDue.Today(clock));
    }

    private static VehicleDto ToDto(Vehicle v, IEnumerable<VehicleDocument> documents, IReadOnlyDictionary<Guid, string> drivers, Trip? trip, DateOnly today)
    {
        var all = documents.ToList();
        var current = FleetDue.CurrentDocuments(all).Select(d => d.Id).ToHashSet();
        var shown = all.OrderBy(d => d.Kind).ThenByDescending(d => d.ExpiresOn).ThenByDescending(d => d.CreatedAt)
            .Select(d => new VehicleDocumentDto(d.Id, d.VehicleId, d.Kind.ToString(), d.Reference, d.Issuer, d.IssuedOn, d.ExpiresOn, d.Cost, d.Remark, current.Contains(d.Id),
                d.ExpiresOn.DayNumber - today.DayNumber))
            .ToList();
        return new VehicleDto(v.Id, v.CompanyId, v.PlateNumber, v.Make, v.Model, v.Year, v.Kind.ToString(), v.FuelType.ToString(), v.TankCapacityLitres, v.ChassisNumber,
            v.EngineNumber, v.LibreNumber, v.AssetNumber, v.Department, v.DefaultDriverId, v.DefaultDriverId is { } id ? drivers.GetValueOrDefault(id) : null,
            v.Status.ToString(), v.OdometerKm, v.OdometerReadOn, v.NextServiceKm, v.NextServiceDate, v.Remark, shown, trip?.Id, trip?.Name, v.TrackerDeviceId,
            v.MonthlyFuelLitres);
    }

    private static DriverDto ToDto(Driver d, DateOnly today) => new(d.Id, d.CompanyId, d.EmployeeId, d.Name, d.Phone, d.LicenceNumber, d.LicenceGrade, d.LicenceExpiresOn,
        d.IsActive, d.LicenceExpiresOn.DayNumber - today.DayNumber);
}

/// <summary>What is due: vehicles' papers and drivers' licences expiring, and services coming up by date or by reading. Shared by the page and the alert.</summary>
public static class FleetDue
{
    public const int DefaultDays = 30;

    /// <summary>A service is shown as due this many kilometres before its reading.</summary>
    public const int ServiceKmWarning = 1000;

    public static DateOnly Today(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
    }

    /// <summary>The latest paper of each kind for each vehicle: a renewal replaces the one before.</summary>
    public static IEnumerable<VehicleDocument> CurrentDocuments(IEnumerable<VehicleDocument> documents) =>
        documents.GroupBy(d => (d.VehicleId, d.Kind)).Select(g => g.OrderByDescending(d => d.ExpiresOn).ThenByDescending(d => d.CreatedAt).First());

    public static async Task<IReadOnlyList<DueItemDto>> ForCompanyAsync(IFleetRepository fleet, Guid companyId, DateOnly today, int days, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fleet);
        var vehicles = (await fleet.ListVehiclesAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(v => v.Status != VehicleStatus.Retired).ToList();
        var documents = await fleet.DocumentsAsync(companyId, null, cancellationToken).ConfigureAwait(false);
        var drivers = await fleet.ListDriversAsync(companyId, cancellationToken).ConfigureAwait(false);
        return Compute(vehicles, documents, drivers, today, days);
    }

    public static IReadOnlyList<DueItemDto> Compute(IReadOnlyList<Vehicle> vehicles, IEnumerable<VehicleDocument> documents, IEnumerable<Driver> drivers, DateOnly today, int days)
    {
        ArgumentNullException.ThrowIfNull(vehicles);
        var limit = today.AddDays(days);
        var byId = vehicles.ToDictionary(v => v.Id);
        var items = new List<DueItemDto>();
        foreach (var d in CurrentDocuments(documents).Where(d => byId.ContainsKey(d.VehicleId) && d.ExpiresOn <= limit))
        {
            var left = d.ExpiresOn.DayNumber - today.DayNumber;
            items.Add(new DueItemDto("Document", d.VehicleId, byId[d.VehicleId].PlateNumber, null, null, d.Kind.ToString(), d.ExpiresOn, left, null, null, left < 0));
        }

        foreach (var d in drivers.Where(d => d.IsActive && d.LicenceExpiresOn <= limit))
        {
            var left = d.LicenceExpiresOn.DayNumber - today.DayNumber;
            items.Add(new DueItemDto("Licence", null, null, d.Id, d.Name, d.LicenceNumber, d.LicenceExpiresOn, left, null, null, left < 0));
        }

        foreach (var v in vehicles)
        {
            var byDate = v.NextServiceDate is { } date && date <= limit;
            var byKm = v.NextServiceKm is { } km && km - v.OdometerKm <= ServiceKmWarning;
            if (byDate || byKm)
            {
                int? left = v.NextServiceDate is { } d ? d.DayNumber - today.DayNumber : null;
                int? kmLeft = v.NextServiceKm is { } k ? k - v.OdometerKm : null;
                items.Add(new DueItemDto("Service", v.Id, v.PlateNumber, null, null, "Service", v.NextServiceDate, left, v.NextServiceKm, kmLeft, left < 0 || kmLeft < 0));
            }
        }

        // Past first, then the soonest date; a service due only by its reading comes after the dated items, the nearest first.
        return items.OrderByDescending(i => i.Overdue).ThenBy(i => i.DaysLeft is null).ThenBy(i => i.DaysLeft).ThenBy(i => i.KmLeft)
            .ThenBy(i => i.VehiclePlate ?? i.DriverName, StringComparer.Ordinal).ToList();
    }
}
