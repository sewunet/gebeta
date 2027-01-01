namespace Gebeta.Fleet.Contracts;

public static class FleetPermissions
{
    /// <summary>Vehicles and their papers (inspection, insurance, licences).</summary>
    public const string VehiclesRead = "fleet.vehicles.read";
    public const string VehiclesCreate = "fleet.vehicles.create";
    public const string VehiclesEdit = "fleet.vehicles.edit";

    public const string DriversRead = "fleet.drivers.read";
    public const string DriversCreate = "fleet.drivers.create";
    public const string DriversEdit = "fleet.drivers.edit";

    /// <summary>Fuel fills: creating also edits and deletes drafts and amends cancelled ones; submitting posts cash fills to the ledger.</summary>
    public const string FuelRead = "fleet.fuel.read";
    public const string FuelCreate = "fleet.fuel.create";
    public const string FuelSubmit = "fleet.fuel.submit";
    public const string FuelCancel = "fleet.fuel.cancel";

    /// <summary>Services and repairs, as fuel.</summary>
    public const string ServicesRead = "fleet.services.read";
    public const string ServicesCreate = "fleet.services.create";
    public const string ServicesSubmit = "fleet.services.submit";
    public const string ServicesCancel = "fleet.services.cancel";

    /// <summary>Trips: request, approve, record the return (edit) and cancel.</summary>
    public const string TripsRead = "fleet.trips.read";
    public const string TripsCreate = "fleet.trips.create";
    public const string TripsApprove = "fleet.trips.approve";
    public const string TripsEdit = "fleet.trips.edit";
    public const string TripsCancel = "fleet.trips.cancel";

    /// <summary>Where the vehicles are now and the routes they drove, from the GPS trackers (Traccar). Linking a tracker to a vehicle is <see cref="VehiclesEdit"/>.</summary>
    public const string TrackingRead = "fleet.tracking.read";

    /// <summary>Accidents, traffic fines, thefts and damage, with their police reports, insurance claims and what the driver pays back.</summary>
    public const string IncidentsRead = "fleet.incidents.read";
    public const string IncidentsCreate = "fleet.incidents.create";
    public const string IncidentsEdit = "fleet.incidents.edit";

    /// <summary>Renewals and services due, and the cost of each vehicle.</summary>
    public const string ReportsRead = "fleet.reports.read";
}

/// <param name="Kind">Car, Pickup, StationWagon, Minibus, Bus, Truck, Tanker, Motorcycle, Machinery or Other.</param>
/// <param name="FuelType">Benzine, Diesel, Electric or Other.</param>
/// <param name="Status">Active, OutOfService or Retired.</param>
/// <param name="OnTripId">The approved trip it is out on, if any.</param>
public sealed record VehicleDto(Guid Id, Guid CompanyId, string PlateNumber, string Make, string Model, int? Year, string Kind, string FuelType, decimal? TankCapacityLitres,
    string? ChassisNumber, string? EngineNumber, string? LibreNumber, string? AssetNumber, string? Department, Guid? DefaultDriverId, string? DefaultDriverName,
    string Status, int OdometerKm, DateOnly? OdometerReadOn, int? NextServiceKm, DateOnly? NextServiceDate, string? Remark,
    IReadOnlyList<VehicleDocumentDto> Documents, Guid? OnTripId = null, string? OnTripNumber = null, long? TrackerDeviceId = null, decimal? MonthlyFuelLitres = null);

/// <param name="Kind">AnnualInspection, ThirdPartyInsurance, ComprehensiveInsurance, OperatingLicence or Other.</param>
/// <param name="Current">The latest of its kind for the vehicle: the one that counts.</param>
public sealed record VehicleDocumentDto(Guid Id, Guid VehicleId, string Kind, string? Reference, string? Issuer, DateOnly? IssuedOn, DateOnly ExpiresOn, decimal? Cost,
    string? Remark, bool Current, int DaysLeft);

public sealed record DriverDto(Guid Id, Guid CompanyId, Guid? EmployeeId, string Name, string? Phone, string LicenceNumber, string? LicenceGrade, DateOnly LicenceExpiresOn,
    bool IsActive, int DaysLeft);

/// <param name="Status">Draft, Submitted or Cancelled.</param>
/// <param name="Payment">Cash (posted from <paramref name="PaidFromAccountCode"/>) or OnAccount (the supplier's invoice books it).</param>
/// <param name="KmSinceLast">Kilometres since the previous submitted fill of the vehicle, and the consumption they show.</param>
public sealed record FuelEntryDto(Guid Id, string? Number, Guid CompanyId, Guid VehicleId, string VehiclePlate, Guid? DriverId, string? DriverName, DateOnly Date,
    string FuelType, decimal Litres, decimal Amount, decimal PricePerLitre, int OdometerKm, bool FullTank, string? Station, string? ReceiptNumber, string Payment,
    string? PaidFromAccountCode, string ExpenseAccountCode, string? Remark, string Status, int? KmSinceLast = null, decimal? KmPerLitre = null,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null, TimeOnly? Time = null);

/// <param name="Kind">Service, Repair, Tyres, Battery, BodyWork or Other.</param>
public sealed record ServiceRecordDto(Guid Id, string? Number, Guid CompanyId, Guid VehicleId, string VehiclePlate, DateOnly Date, string Kind, string? Garage,
    int? OdometerKm, string Description, decimal PartsCost, decimal LabourCost, decimal Total, string Payment, string? PaidFromAccountCode, string ExpenseAccountCode,
    string? ReceiptNumber, int? NextServiceKm, DateOnly? NextServiceDate, string? Remark, string Status,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <param name="Status">Draft, Submitted or Cancelled (the document).</param>
/// <param name="State">Requested, Approved (on the road), Completed or Cancelled.</param>
public sealed record TripDto(Guid Id, string? Number, Guid CompanyId, Guid VehicleId, string VehiclePlate, Guid DriverId, string DriverName, DateOnly Departure,
    DateOnly? ExpectedReturn, string? RequestedBy, string Purpose, string? Origin, string Destination, string? Passengers, DateOnly? ReturnedOn, int? OdometerOut,
    int? OdometerIn, int? DistanceKm, string? ReturnRemark, string Status, string State, bool Overdue, string? ApprovedBy,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <summary>Something to renew or do soon.</summary>
/// <param name="Kind">Document (a vehicle's paper), Licence (a driver's) or Service.</param>
/// <param name="What">The paper's kind (AnnualInspection…), the licence number, or the service due.</param>
/// <param name="DaysLeft">Negative once past; null for a service due by reading only.</param>
public sealed record DueItemDto(string Kind, Guid? VehicleId, string? VehiclePlate, Guid? DriverId, string? DriverName, string What, DateOnly? DueDate, int? DaysLeft,
    int? DueKm, int? KmLeft, bool Overdue);

/// <summary>A vehicle's running costs over a period.</summary>
/// <param name="DistanceKm">From the lowest to the highest reading of the period (fills, services, trips).</param>
/// <param name="KmPerLitre">Fill to fill, over the period's fills; null with fewer than two.</param>
public sealed record FleetCostRow(Guid VehicleId, string PlateNumber, string Description, int Fills, decimal Litres, decimal FuelCost, int Services, decimal ServiceCost,
    decimal TotalCost, int? DistanceKm, decimal? KmPerLitre, decimal? CostPerKm, int Trips);

public sealed record FleetCostReportDto(Guid CompanyId, DateOnly From, DateOnly To, IReadOnlyList<FleetCostRow> Rows, decimal Litres, decimal FuelCost, decimal ServiceCost,
    decimal TotalCost, int? DistanceKm);

public sealed record FleetJournalLine(string AccountCode, decimal Debit, decimal Credit);

/// <summary>A fuel fill or a service paid in cash, to post in the general ledger. Accounting posts it when installed (once per source).</summary>
public sealed record FleetJournalRequested(Guid SourceId, string SourceNumber, Guid CompanyId, DateOnly PostingDate, string Remark, IReadOnlyList<FleetJournalLine> Lines,
    DateTimeOffset OccurredAt);

/// <summary>A posted fuel fill or service was cancelled: Accounting reverses its journal.</summary>
public sealed record FleetJournalCancelled(Guid SourceId, DateTimeOffset OccurredAt);

/// <summary>Whether a GPS server (Traccar) is set up, and where people open its own pages (geofences, history replay, device set-up).</summary>
public sealed record TrackingStatusDto(bool Configured, string? WebUrl);

/// <summary>A tracker on the GPS server, and the vehicle of this company it is fitted to; <paramref name="Taken"/> when another company's vehicle has it.</summary>
public sealed record TrackerDeviceDto(long Id, string Name, string UniqueId, string Status, DateTimeOffset? LastUpdate, Guid? VehicleId, string? VehiclePlate, bool Taken);

/// <param name="Status">online, offline or unknown, as the GPS server reports the tracker.</param>
/// <param name="GpsKm">The kilometres the tracker counts: the vehicle's own odometer when the tracker reads it, else the distance the GPS server adds up.</param>
public sealed record VehiclePositionDto(Guid VehicleId, string PlateNumber, string Description, long DeviceId, string Status, DateTimeOffset? LastUpdate,
    DateTimeOffset? FixTime, double? Latitude, double? Longitude, decimal? SpeedKmh, double? Course, bool? Ignition, bool? Moving, string? Address, int? GpsKm,
    Guid? OnTripId, string? OnTripNumber, string? DriverName);

public sealed record RoutePointDto(DateTimeOffset Time, double Latitude, double Longitude, decimal SpeedKmh);

/// <summary>What the tracker recorded over a trip, from its departure to its return (or until now while it is out), in the company's time (Addis Ababa).</summary>
public sealed record TripGpsDto(Guid TripId, long DeviceId, DateTimeOffset From, DateTimeOffset To, decimal DistanceKm, decimal MaxSpeedKmh, decimal AverageSpeedKmh,
    int? StartKm, int? EndKm, decimal? EngineHours, IReadOnlyList<RoutePointDto> Route);

/// <summary>Something the GPS server noticed about a vehicle: overspeed (with the speed and the limit), an alarm the tracker raised, or a geofence entered or left.</summary>
/// <param name="Type">deviceOverspeed, alarm, geofenceEnter or geofenceExit, as Traccar names them.</param>
public sealed record VehicleEventDto(long Id, Guid VehicleId, string PlateNumber, string Type, DateTimeOffset Time, decimal? SpeedKmh, decimal? LimitKmh, string? Alarm,
    string? Geofence, string? DriverName, Guid? TripId, string? TripNumber, Guid? DriverId = null);

/// <summary>
/// One tracked vehicle's fuel against its GPS: the distance between its first and last fill by the readings written on the fills, and by the tracker over
/// the same days; the fuel put in after the first fill; and what each says the vehicle does per litre.
/// </summary>
/// <param name="Finding">Ok; ReadingsDiffer when the readings and the GPS disagree by more than the tolerance (a reading written wrong, an odometer
/// changed, or fuel put in another vehicle); NoGps when the tracker counted too little to judge; TooFewFills with fewer than two fills.</param>
public sealed record FuelGpsRowDto(Guid VehicleId, string PlateNumber, string Description, int Fills, decimal Litres, int? FirstReading, int? LastReading,
    int? ReadingsKm, decimal? GpsKm, decimal? DifferencePercent, decimal? KmPerLitreByReadings, decimal? KmPerLitreByGps, decimal? LitresPer100KmByGps, string Finding,
    bool ExactTimes = false);

/// <summary>
/// A drive the tracker recorded with no approved trip of the vehicle that day, outside the working hours or on a day off: the usual sign of a company
/// vehicle used privately.
/// </summary>
/// <param name="Reason">Night (before the day starts or after it ends), Sunday, Saturday (where it is a day off) or Holiday.</param>
/// <param name="DefaultDriverName">The vehicle's usual driver, who is asked first.</param>
public sealed record OutsideUseDto(Guid VehicleId, string PlateNumber, DateTimeOffset Start, DateTimeOffset End, decimal DistanceKm, decimal MaxSpeedKmh,
    string? StartAddress, string? EndAddress, double? StartLatitude, double? StartLongitude, double? EndLatitude, double? EndLongitude, string Reason,
    Guid? DefaultDriverId, string? DefaultDriverName);

/// <summary>The working hours of the fleet (Addis Ababa time), outside which a drive with no approved trip is shown.</summary>
public sealed record FleetSettingsDto(Guid CompanyId, TimeOnly WorkStart, TimeOnly WorkEnd, bool SaturdayWorking, decimal MinimumKm);

/// <summary>
/// A driver's record over a period: the kilometres of their completed trips, and what the trackers caught while they drove (on a trip, or in the vehicle
/// they usually drive): overspeed, harsh braking, acceleration and cornering, and other alarms.
/// </summary>
/// <param name="EventsPer1000Km">Overspeed and harsh driving per 1,000 km; null under 100 km.</param>
/// <param name="Score">100 less 10 for each such event per 1,000 km, at least 0; null under 100 km.</param>
public sealed record DriverScoreDto(Guid DriverId, string DriverName, int Trips, int TripKm, int Overspeed, decimal? TopSpeedKmh, int HarshDriving, int OtherAlarms,
    int OutsideUse, decimal? EventsPer1000Km, decimal? Score, int Incidents, int Fines);

/// <param name="Kind">Accident, TrafficFine, Theft, Damage or Other.</param>
/// <param name="ClaimStatus">None, Lodged, Approved, Rejected or Settled.</param>
/// <param name="NetCost">Fine and repair, less what the insurer and the driver pay.</param>
/// <param name="DaysOpen">Days since it happened, while it is open.</param>
public sealed record IncidentDto(Guid Id, string Number, Guid CompanyId, string Kind, Guid VehicleId, string VehiclePlate, Guid? DriverId, string? DriverName,
    DateOnly OccurredOn, TimeOnly? OccurredAt, string? Place, string Description, string? PoliceReference, string? ThirdParty, bool Injuries, decimal? FineAmount,
    decimal? RepairCost, string? Insurer, string? ClaimNumber, string ClaimStatus, decimal? ClaimedAmount, decimal? SettledAmount, decimal? RecoverFromDriver,
    decimal NetCost, bool IsClosed, DateOnly? ClosedOn, string? Remark, int? DaysOpen);

/// <summary>A vehicle's fuel over an Ethiopian month against its monthly quota.</summary>
/// <param name="PercentUsed">Null without a quota.</param>
public sealed record FuelQuotaRowDto(Guid VehicleId, string PlateNumber, string Description, string? Department, decimal? QuotaLitres, decimal Litres, decimal Amount,
    int Fills, decimal? LeftLitres, decimal? PercentUsed, bool Over);

/// <param name="Month">The Ethiopian month, e.g. "Tahsas 2019".</param>
public sealed record FuelQuotaReportDto(Guid CompanyId, string Month, DateOnly From, DateOnly To, IReadOnlyList<FuelQuotaRowDto> Rows);
