using System.Text.RegularExpressions;
using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Domain;

public enum VehicleKind
{
    Car,
    Pickup,
    StationWagon,
    Minibus,
    Bus,
    Truck,
    Tanker,
    Motorcycle,
    Machinery,
    Other,
}

public enum FuelType
{
    /// <summary>Petrol, as it is called and sold in Ethiopia.</summary>
    Benzine,
    Diesel,
    Electric,
    Other,
}

public enum VehicleStatus
{
    Active,

    /// <summary>Off the road for a while (waiting for parts, an accident): it can still be fuelled and serviced, but not sent on a trip.</summary>
    OutOfService,

    /// <summary>Sold, scrapped or handed back: kept for its history, nothing new is recorded on it.</summary>
    Retired,
}

/// <summary>
/// A paper a vehicle must carry and renew. The annual technical inspection (ቦሎ, "bolo") and third-party insurance are compulsory on Ethiopian roads
/// (Vehicle Insurance Against Third Party Risks Proclamation 799/2013); a freight or passenger operating licence applies to vehicles that carry for hire.
/// </summary>
public enum VehicleDocumentKind
{
    AnnualInspection,
    ThirdPartyInsurance,
    ComprehensiveInsurance,
    OperatingLicence,
    Other,
}

/// <summary>A vehicle of the company's fleet: its identity, what it runs on, the last odometer reading and when it is next due for service.</summary>
public sealed partial class Vehicle : Entity, IAudited
{
    private Vehicle()
    {
        PlateNumber = string.Empty;
        Make = string.Empty;
        Model = string.Empty;
    }

    public Guid CompanyId { get; private set; }

    /// <summary>The registration plate as written on it, upper case with single spaces, e.g. "3-A12345 AA" (code, number, region).</summary>
    public string PlateNumber { get; private set; }

    public string Make { get; private set; }
    public string Model { get; private set; }
    public int? Year { get; private set; }
    public VehicleKind Kind { get; private set; }
    public FuelType FuelType { get; private set; }

    /// <summary>When known, a fill above it (with a small margin) is refused as a typing mistake or a fill that did not go into this vehicle.</summary>
    public decimal? TankCapacityLitres { get; private set; }

    public string? ChassisNumber { get; private set; }
    public string? EngineNumber { get; private set; }

    /// <summary>The ownership booklet (ሊብሬ, "libre") number.</summary>
    public string? LibreNumber { get; private set; }

    /// <summary>Its number in the fixed asset register, when the company keeps one.</summary>
    public string? AssetNumber { get; private set; }

    public string? Department { get; private set; }
    public Guid? DefaultDriverId { get; private set; }
    public VehicleStatus Status { get; private set; }

    /// <summary>The highest reading recorded so far (fuel, service, trip). A cancelled record does not take it back.</summary>
    public int OdometerKm { get; private set; }

    public DateOnly? OdometerReadOn { get; private set; }
    public int? NextServiceKm { get; private set; }
    public DateOnly? NextServiceDate { get; private set; }
    public string? Remark { get; private set; }

    /// <summary>The litres the vehicle may draw in an Ethiopian month (a manager's fuel allowance, a pool car's budget); null when it has no quota.</summary>
    public decimal? MonthlyFuelLitres { get; private set; }

    /// <summary>The GPS tracker on the vehicle: its device id on the Traccar server, or null when none is fitted (docs/modules/fleet.md, "GPS tracking").</summary>
    public long? TrackerDeviceId { get; private set; }

    public static Vehicle Create(Guid companyId, VehicleDetails details, int odometerKm)
    {
        if (companyId == Guid.Empty)
        {
            throw new DomainException("fleet.company", "A vehicle belongs to a company.");
        }

        if (odometerKm < 0)
        {
            throw new DomainException("fleet.odometer", "An odometer reading cannot be negative.");
        }

        var vehicle = new Vehicle { CompanyId = companyId, OdometerKm = odometerKm, Status = VehicleStatus.Active };
        vehicle.Update(details);
        return vehicle;
    }

    public void Update(VehicleDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        PlateNumber = NormalizePlate(details.PlateNumber);
        Make = Required(details.Make, 60, "make");
        Model = Required(details.Model, 60, "model");
        if (details.Year is { } year && (year < 1950 || year > 2100))
        {
            throw new DomainException("fleet.year", "Give the year of manufacture in the Gregorian calendar, e.g. 2019.");
        }

        if (details.TankCapacityLitres is { } tank && (tank <= 0m || tank > 5000m))
        {
            throw new DomainException("fleet.tank", "A tank holds between 1 and 5,000 litres.");
        }

        if (details.MonthlyFuelLitres is { } quota && (quota <= 0m || quota > 100_000m))
        {
            throw new DomainException("fleet.quota", "A monthly fuel quota is between 1 and 100,000 litres; leave it empty for none.");
        }

        Year = details.Year;
        Kind = details.Kind;
        FuelType = details.FuelType;
        TankCapacityLitres = details.TankCapacityLitres;
        MonthlyFuelLitres = details.MonthlyFuelLitres is { } q ? Math.Round(q, 1, MidpointRounding.AwayFromZero) : null;
        ChassisNumber = Optional(details.ChassisNumber, 40)?.ToUpperInvariant();
        EngineNumber = Optional(details.EngineNumber, 40)?.ToUpperInvariant();
        LibreNumber = Optional(details.LibreNumber, 40);
        AssetNumber = Optional(details.AssetNumber, 60);
        Department = Optional(details.Department, 140);
        DefaultDriverId = details.DefaultDriverId;
        Remark = Optional(details.Remark, 300);
    }

    /// <summary>A retired vehicle gives up its tracker, which can then be fitted to another.</summary>
    public void ChangeStatus(VehicleStatus status)
    {
        Status = status;
        if (status == VehicleStatus.Retired)
        {
            TrackerDeviceId = null;
        }
    }

    /// <summary>A reading taken on <paramref name="on"/>: the vehicle keeps the highest one.</summary>
    public void RecordReading(int km, DateOnly on)
    {
        if (km > OdometerKm)
        {
            OdometerKm = km;
            OdometerReadOn = on;
        }
        else if (km == OdometerKm && (OdometerReadOn is null || on > OdometerReadOn))
        {
            OdometerReadOn = on;
        }
    }

    /// <summary>The garage's advice from the latest service: the next one at this reading or on this date, whichever comes first.</summary>
    public void PlanNextService(int? km, DateOnly? date)
    {
        NextServiceKm = km;
        NextServiceDate = date;
    }

    /// <summary>Nothing new is recorded on a retired vehicle.</summary>
    /// <summary>Links the vehicle to its tracker, or unlinks it (null). A retired vehicle keeps no tracker.</summary>
    public void LinkTracker(long? deviceId)
    {
        if (deviceId is not null)
        {
            EnsureInFleet();
            if (deviceId <= 0)
            {
                throw new DomainException("fleet.tracker_invalid", "The tracker's device id must be a positive number.");
            }
        }

        TrackerDeviceId = deviceId;
    }

    public void EnsureInFleet()
    {
        if (Status == VehicleStatus.Retired)
        {
            throw new DomainException("fleet.retired", $"{PlateNumber} is retired from the fleet.");
        }
    }

    /// <summary>Upper case, single spaces, no spaces around the dash: "3 - a12345  aa" becomes "3-A12345 AA".</summary>
    public static string NormalizePlate(string? plate)
    {
        var text = Spaces().Replace(plate?.Trim() ?? string.Empty, " ");
        text = Dash().Replace(text, "-").ToUpperInvariant();
        if (text.Length < 3 || text.Length > 20)
        {
            throw new DomainException("fleet.plate", "Give the plate number as on the plate, e.g. 3-A12345 AA (3 to 20 characters).");
        }

        return text;
    }

    internal static string Required(string? value, int max, string what)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
        {
            throw new DomainException($"fleet.{what}", $"Give the {what} (at most {max} characters).");
        }

        return value.Trim();
    }

    internal static string? Optional(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        return text.Length <= max ? text : throw new DomainException("fleet.too_long", $"\"{text[..Math.Min(20, text.Length)]}…\" is longer than {max} characters.");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*-\s*")]
    private static partial Regex Dash();
}

/// <summary>What is typed about a vehicle, on creating and on editing it.</summary>
public sealed record VehicleDetails(string PlateNumber, string Make, string Model, int? Year, VehicleKind Kind, FuelType FuelType, decimal? TankCapacityLitres,
    string? ChassisNumber, string? EngineNumber, string? LibreNumber, string? AssetNumber, string? Department, Guid? DefaultDriverId, string? Remark,
    decimal? MonthlyFuelLitres = null);

/// <summary>
/// One issue of a vehicle's paper (an inspection, an insurance policy, a licence) with its expiry. A renewal is a new record; the latest one of each kind
/// is the one that counts for the renewals due.
/// </summary>
public sealed class VehicleDocument : Entity, IAudited
{
    private VehicleDocument()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid VehicleId { get; private set; }
    public VehicleDocumentKind Kind { get; private set; }

    /// <summary>The certificate, policy or licence number.</summary>
    public string? Reference { get; private set; }

    /// <summary>Who issued it: the inspection centre, the insurer, the transport authority.</summary>
    public string? Issuer { get; private set; }

    public DateOnly? IssuedOn { get; private set; }
    public DateOnly ExpiresOn { get; private set; }

    /// <summary>What it cost, for the record; the payment itself goes through the supplier's invoice or a cash payment.</summary>
    public decimal? Cost { get; private set; }

    public string? Remark { get; private set; }

    public static VehicleDocument Record(Vehicle vehicle, VehicleDocumentKind kind, string? reference, string? issuer, DateOnly? issuedOn, DateOnly expiresOn,
        decimal? cost, string? remark)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        vehicle.EnsureInFleet();
        if (issuedOn is { } issued && expiresOn <= issued)
        {
            throw new DomainException("fleet.document_dates", "A paper expires after the day it was issued.");
        }

        if (cost is < 0m)
        {
            throw new DomainException("fleet.document_cost", "A cost cannot be negative.");
        }

        return new VehicleDocument
        {
            CompanyId = vehicle.CompanyId, VehicleId = vehicle.Id, Kind = kind, Reference = Vehicle.Optional(reference, 60), Issuer = Vehicle.Optional(issuer, 140),
            IssuedOn = issuedOn, ExpiresOn = expiresOn, Cost = cost is null ? null : Rounding.ToCurrency(cost.Value), Remark = Vehicle.Optional(remark, 300),
        };
    }
}

/// <summary>
/// Someone who drives the company's vehicles, usually one of its employees, with the driving licence they hold. A trip is approved only for a driver
/// whose licence is valid on the day of departure.
/// </summary>
public sealed class Driver : Entity, IAudited
{
    private Driver()
    {
        Name = string.Empty;
        LicenceNumber = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid? EmployeeId { get; private set; }
    public string Name { get; private set; }
    public string? Phone { get; private set; }
    public string LicenceNumber { get; private set; }

    /// <summary>The licence grade as written on it (Automobile, Public 1, Dry cargo 2…), which says what the holder may drive.</summary>
    public string? LicenceGrade { get; private set; }

    public DateOnly LicenceExpiresOn { get; private set; }
    public bool IsActive { get; private set; }

    public static Driver Create(Guid companyId, Guid? employeeId, string name, string? phone, string licenceNumber, string? licenceGrade, DateOnly licenceExpiresOn)
    {
        var driver = new Driver { CompanyId = companyId, IsActive = true };
        driver.Update(employeeId, name, phone, licenceNumber, licenceGrade, licenceExpiresOn, true);
        return driver;
    }

    public void Update(Guid? employeeId, string name, string? phone, string licenceNumber, string? licenceGrade, DateOnly licenceExpiresOn, bool isActive)
    {
        EmployeeId = employeeId;
        Name = Vehicle.Required(name, 140, "driver's name");
        Phone = Vehicle.Optional(phone, 30);
        LicenceNumber = Vehicle.Required(licenceNumber, 40, "licence number").ToUpperInvariant();
        LicenceGrade = Vehicle.Optional(licenceGrade, 60);
        LicenceExpiresOn = licenceExpiresOn;
        IsActive = isActive;
    }

    /// <summary>Refuses a driver who has left or whose licence has expired by <paramref name="on"/>.</summary>
    public void EnsureMayDrive(DateOnly on)
    {
        if (!IsActive)
        {
            throw new DomainException("fleet.driver_inactive", $"{Name} no longer drives for the company.");
        }

        if (LicenceExpiresOn < on)
        {
            throw new DomainException("fleet.licence_expired", $"{Name}'s driving licence {LicenceNumber} expired on {LicenceExpiresOn:yyyy-MM-dd}; it must be renewed first.");
        }
    }
}

public interface IFleetRepository
{
    Task<Vehicle?> GetVehicleAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Vehicle>> ListVehiclesAsync(Guid companyId, CancellationToken cancellationToken);
    /// <summary>The vehicles, of any company, that have one of these trackers.</summary>
    Task<IReadOnlyList<Vehicle>> VehiclesWithTrackersAsync(IReadOnlyCollection<long> deviceIds, CancellationToken cancellationToken);

    Task<bool> PlateTakenAsync(Guid companyId, string plate, Guid? exceptId, CancellationToken cancellationToken);
    void Add(Vehicle vehicle);

    Task<IReadOnlyList<VehicleDocument>> DocumentsAsync(Guid companyId, Guid? vehicleId, CancellationToken cancellationToken);
    Task<VehicleDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken);
    void Add(VehicleDocument document);
    void Remove(VehicleDocument document);

    Task<Driver?> GetDriverAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Driver>> ListDriversAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(Driver driver);

    Task<FuelEntry?> GetFuelAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<FuelEntry>> ListFuelAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken);

    /// <summary>The submitted fills of a vehicle, oldest first (by date, then by reading).</summary>
    Task<IReadOnlyList<FuelEntry>> SubmittedFuelAsync(Guid vehicleId, CancellationToken cancellationToken);

    void Add(FuelEntry entry);

    Task<ServiceRecord?> GetServiceAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceRecord>> ListServicesAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken);

    /// <summary>The latest submitted service of a vehicle that planned the next one, if any.</summary>
    Task<ServiceRecord?> LatestPlannedServiceAsync(Guid vehicleId, CancellationToken cancellationToken);

    void Add(ServiceRecord record);

    Task<Trip?> GetTripAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Trip>> ListTripsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken);

    /// <summary>An approved trip of the vehicle that has not come back yet, other than <paramref name="exceptId"/>.</summary>
    Task<Trip?> OpenTripAsync(Guid vehicleId, Guid? exceptId, CancellationToken cancellationToken);

    void Add(Trip trip);

    Task<VehicleIncident?> GetIncidentAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<VehicleIncident>> ListIncidentsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken);
    void Add(VehicleIncident incident);
    void Remove(VehicleIncident incident);

    /// <summary>The company's fleet settings, or null while it keeps the defaults.</summary>
    Task<FleetSettings?> GetSettingsAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(FleetSettings settings);
}
