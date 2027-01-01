using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Domain;

public enum IncidentKind
{
    Accident,

    /// <summary>A traffic police penalty (ቅጣት): the fine, and whether the driver pays it back.</summary>
    TrafficFine,

    Theft,

    /// <summary>Damage found on the vehicle (parked, vandalism, a broken windscreen) with no collision.</summary>
    Damage,

    Other,
}

/// <summary>Where the insurance claim for an incident stands.</summary>
public enum ClaimStatus
{
    None,
    Lodged,
    Approved,
    Rejected,
    Settled,
}

/// <summary>
/// An accident, traffic fine, theft or damage of a vehicle: what happened, the traffic police report, the claim with the insurer, and what is recovered
/// from the driver. Kept open while something is pending (the claim, the repair, the recovery) and closed when nothing is; a closed incident can be
/// reopened. Payments go through the supplier's invoice or a cash payment, and a recovery from the driver through payroll or the cashier: the incident
/// records the amounts, it does not post them.
/// </summary>
public sealed class VehicleIncident : Entity, IAudited
{
    private VehicleIncident()
    {
        Number = string.Empty;
        VehiclePlate = string.Empty;
        Description = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Number { get; private set; }
    public IncidentKind Kind { get; private set; }
    public Guid VehicleId { get; private set; }
    public string VehiclePlate { get; private set; }
    public Guid? DriverId { get; private set; }
    public string? DriverName { get; private set; }
    public DateOnly OccurredOn { get; private set; }

    /// <summary>Addis Ababa time, when known.</summary>
    public TimeOnly? OccurredAt { get; private set; }

    public string? Place { get; private set; }
    public string Description { get; private set; }

    /// <summary>The traffic police accident report or penalty receipt number: an insurer asks for the police report before it pays an accident claim.</summary>
    public string? PoliceReference { get; private set; }

    /// <summary>The other vehicle or person involved, with their plate or insurer.</summary>
    public string? ThirdParty { get; private set; }

    public bool Injuries { get; private set; }
    public decimal? FineAmount { get; private set; }

    /// <summary>The repair, as estimated or as paid.</summary>
    public decimal? RepairCost { get; private set; }

    public string? Insurer { get; private set; }
    public string? ClaimNumber { get; private set; }
    public ClaimStatus ClaimStatus { get; private set; }
    public decimal? ClaimedAmount { get; private set; }

    /// <summary>What the insurer paid, once settled.</summary>
    public decimal? SettledAmount { get; private set; }

    /// <summary>What the driver pays back: the fine of an offence, or the excess of an accident they caused, as the company's policy says.</summary>
    public decimal? RecoverFromDriver { get; private set; }

    public bool IsClosed { get; private set; }
    public DateOnly? ClosedOn { get; private set; }
    public string? Remark { get; private set; }

    /// <summary>What the incident costs the company: the fine and the repair, less what the insurer and the driver pay.</summary>
    public decimal NetCost => Math.Max(0m, (FineAmount ?? 0m) + (RepairCost ?? 0m) - (SettledAmount ?? 0m) - (RecoverFromDriver ?? 0m));

    /// <summary>What is still pending: a claim neither settled nor rejected.</summary>
    public bool ClaimPending => ClaimStatus is ClaimStatus.Lodged or ClaimStatus.Approved;

    public static VehicleIncident Record(Vehicle vehicle, Driver? driver, IncidentDetails details, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(vehicle); // a retired vehicle too: a fine or a claim can arrive after it left the fleet
        var incident = new VehicleIncident { CompanyId = vehicle.CompanyId };
        incident.Apply(vehicle, driver, details, today);
        return incident;
    }

    public void Update(Vehicle vehicle, Driver? driver, IncidentDetails details, DateOnly today)
    {
        if (IsClosed)
        {
            throw new DomainException("fleet.incident_closed", $"{Number} is closed; reopen it to change it.");
        }

        Apply(vehicle, driver, details, today);
    }

    public void AssignNumber(string number) => Number = Number.Length == 0 ? number : throw new InvalidOperationException("The incident already has its number.");

    /// <summary>Closes it once nothing is pending: a claim lodged or approved is first settled or rejected.</summary>
    public void Close(DateOnly on)
    {
        if (IsClosed)
        {
            throw new DomainException("fleet.incident_closed", $"{Number} is already closed.");
        }

        if (ClaimPending)
        {
            throw new DomainException("fleet.claim_pending", $"The claim {ClaimNumber} with {Insurer} is {ClaimStatus.ToString().ToLowerInvariant()}: record it settled or rejected first.");
        }

        if (on < OccurredOn)
        {
            throw new DomainException("fleet.incident_dates", "An incident is closed on or after the day it happened.");
        }

        IsClosed = true;
        ClosedOn = on;
    }

    public void Reopen()
    {
        if (!IsClosed)
        {
            throw new DomainException("fleet.incident_open", $"{Number} is open.");
        }

        IsClosed = false;
        ClosedOn = null;
    }

    private void Apply(Vehicle vehicle, Driver? driver, IncidentDetails d, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        ArgumentNullException.ThrowIfNull(d);
        if (vehicle.CompanyId != CompanyId || (driver is not null && driver.CompanyId != CompanyId))
        {
            throw new DomainException("fleet.company", "Choose a vehicle and a driver of this company.");
        }

        if (d.OccurredOn > today)
        {
            throw new DomainException("fleet.incident_dates", "An incident is recorded after it happened, not before.");
        }

        foreach (var (amount, what) in new[] { (d.FineAmount, "fine"), (d.RepairCost, "repair cost"), (d.ClaimedAmount, "amount claimed"), (d.SettledAmount, "amount settled"), (d.RecoverFromDriver, "amount recovered from the driver") })
        {
            if (amount is < 0m)
            {
                throw new DomainException("fleet.incident_amount", $"The {what} cannot be negative.");
            }
        }

        if (d.Kind == IncidentKind.TrafficFine && d.FineAmount is not > 0m)
        {
            throw new DomainException("fleet.fine_amount", "Give the amount of the fine.");
        }

        if (d.Kind != IncidentKind.TrafficFine && d.FineAmount is > 0m)
        {
            throw new DomainException("fleet.fine_amount", "Only a traffic fine has a fine amount; record a fine that came with an accident as its own incident.");
        }

        var claimNumber = Vehicle.Optional(d.ClaimNumber, 60);
        var insurer = Vehicle.Optional(d.Insurer, 140);
        if (d.ClaimStatus != ClaimStatus.None && (claimNumber is null || insurer is null))
        {
            throw new DomainException("fleet.claim", "A claim lodged with an insurer has its claim number and the insurer's name.");
        }

        if (d.ClaimStatus != ClaimStatus.Settled && d.SettledAmount is > 0m)
        {
            throw new DomainException("fleet.claim", "An amount settled belongs to a settled claim.");
        }

        if (d.ClaimStatus == ClaimStatus.Settled && d.SettledAmount is null)
        {
            throw new DomainException("fleet.claim", "Give what the insurer paid on the settled claim (0 when it paid nothing).");
        }

        var exposure = (d.FineAmount ?? 0m) + (d.RepairCost ?? 0m);
        if (d.RecoverFromDriver is { } recover && recover > exposure)
        {
            throw new DomainException("fleet.recovery", $"The driver pays back at most the fine and repair, {exposure:N2} birr.");
        }

        if (d.RecoverFromDriver is > 0m && driver is null)
        {
            throw new DomainException("fleet.recovery", "Name the driver who pays the amount back.");
        }

        Kind = d.Kind;
        VehicleId = vehicle.Id;
        VehiclePlate = vehicle.PlateNumber;
        DriverId = driver?.Id;
        DriverName = driver?.Name;
        OccurredOn = d.OccurredOn;
        OccurredAt = d.OccurredAt is { } at ? new TimeOnly(at.Hour, at.Minute) : null;
        Place = Vehicle.Optional(d.Place, 200);
        Description = Vehicle.Required(d.Description, 1000, "what happened");
        PoliceReference = Vehicle.Optional(d.PoliceReference, 60);
        ThirdParty = Vehicle.Optional(d.ThirdParty, 300);
        Injuries = d.Injuries;
        FineAmount = Money(d.FineAmount);
        RepairCost = Money(d.RepairCost);
        Insurer = insurer;
        ClaimNumber = claimNumber;
        ClaimStatus = d.ClaimStatus;
        ClaimedAmount = Money(d.ClaimedAmount);
        SettledAmount = Money(d.SettledAmount);
        RecoverFromDriver = Money(d.RecoverFromDriver);
        Remark = Vehicle.Optional(d.Remark, 500);
    }

    private static decimal? Money(decimal? amount) => amount is null ? null : Rounding.ToCurrency(amount.Value);
}

public sealed record IncidentDetails(IncidentKind Kind, DateOnly OccurredOn, TimeOnly? OccurredAt, string? Place, string Description, string? PoliceReference,
    string? ThirdParty, bool Injuries, decimal? FineAmount, decimal? RepairCost, string? Insurer, string? ClaimNumber, ClaimStatus ClaimStatus, decimal? ClaimedAmount,
    decimal? SettledAmount, decimal? RecoverFromDriver, string? Remark);

/// <summary>
/// A company's fleet settings: the hours vehicles are expected on the road, outside which a drive with no approved trip is shown as use outside work.
/// Sundays and the company's holidays are days off; Saturday is a working day unless set otherwise.
/// </summary>
public sealed class FleetSettings : Entity, IAudited
{
    public static readonly TimeOnly DefaultStart = new(6, 0);
    public static readonly TimeOnly DefaultEnd = new(20, 0);
    public const decimal DefaultMinimumKm = 2m;

    private FleetSettings()
    {
    }

    public Guid CompanyId { get; private set; }
    public TimeOnly WorkStart { get; private set; } = DefaultStart;
    public TimeOnly WorkEnd { get; private set; } = DefaultEnd;
    public bool SaturdayWorking { get; private set; } = true;

    /// <summary>Shorter drives are not shown: moving the vehicle in the compound or to the pump next door.</summary>
    public decimal MinimumKm { get; private set; } = DefaultMinimumKm;

    public static FleetSettings Defaults(Guid companyId) => new() { CompanyId = companyId };

    public void Change(TimeOnly workStart, TimeOnly workEnd, bool saturdayWorking, decimal minimumKm)
    {
        if (workEnd <= workStart)
        {
            throw new DomainException("fleet.work_hours", "The working day ends after it starts.");
        }

        if (minimumKm < 0m || minimumKm > 100m)
        {
            throw new DomainException("fleet.minimum_km", "The shortest drive shown is between 0 and 100 km.");
        }

        WorkStart = new TimeOnly(workStart.Hour, workStart.Minute);
        WorkEnd = new TimeOnly(workEnd.Hour, workEnd.Minute);
        SaturdayWorking = saturdayWorking;
        MinimumKm = Math.Round(minimumKm, 1, MidpointRounding.AwayFromZero);
    }
}
