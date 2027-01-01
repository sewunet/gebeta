using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Domain;

/// <summary>
/// How a fuel fill or a service was paid. <see cref="Cash"/> was paid on the spot from a cash or bank account, so the module books it. <see cref="OnAccount"/>
/// was taken on credit or with coupons from a station or garage that invoices later: the supplier's invoice (with its VAT and withholding) books it in
/// Accounting, so the fleet record posts nothing and the cost is not counted twice.
/// </summary>
public enum PaymentMethod
{
    Cash,
    OnAccount,
}

public enum ServiceKind
{
    Service,
    Repair,
    Tyres,
    Battery,
    BodyWork,
    Other,
}

/// <summary>Accounts the fleet posts to by default (Ethiopian chart of accounts).</summary>
public static class FleetAccounts
{
    public const string CashOnHand = "1110";
    public const string Fuel = "6460";
    public const string Repairs = "6500";
}

/// <summary>A line of a journal the fleet asks Accounting to post.</summary>
public sealed record FleetJournalLine(string AccountCode, decimal Debit, decimal Credit);

/// <summary>What fuel and service records have in common: the vehicle, the reading, how it was paid and the accounts it posts to.</summary>
public abstract class FleetCost : DocumentBase
{
    protected FleetCost()
    {
        VehiclePlate = string.Empty;
        ExpenseAccountCode = string.Empty;
    }

    protected FleetCost(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        VehiclePlate = string.Empty;
        ExpenseAccountCode = string.Empty;
    }

    public Guid VehicleId { get; protected set; }
    public string VehiclePlate { get; protected set; }
    public PaymentMethod Payment { get; protected set; }

    /// <summary>Cash payments only: the cash or bank account the money came from.</summary>
    public string? PaidFromAccountCode { get; protected set; }

    public string ExpenseAccountCode { get; protected set; }

    /// <summary>The receipt, or the supplier's invoice number when taken on account.</summary>
    public string? ReceiptNumber { get; protected set; }

    public string? Remark { get; protected set; }

    public abstract decimal Total { get; }

    /// <summary>Whether submitting it books a journal: only what was paid in cash.</summary>
    public bool Posts => Payment == PaymentMethod.Cash;

    /// <summary>The expense against the account it was paid from; none when it was taken on account.</summary>
    public IReadOnlyList<FleetJournalLine> JournalLines() =>
        Posts ? [new FleetJournalLine(ExpenseAccountCode, Total, 0m), new FleetJournalLine(PaidFromAccountCode!, 0m, Total)] : [];

    protected void SetPayment(PaymentMethod payment, string? paidFromAccountCode, string? expenseAccountCode, string defaultExpense)
    {
        Payment = payment;
        PaidFromAccountCode = payment == PaymentMethod.Cash ? Vehicle.Optional(paidFromAccountCode, 20) ?? FleetAccounts.CashOnHand : null;
        ExpenseAccountCode = Vehicle.Optional(expenseAccountCode, 20) ?? defaultExpense;
        if (PaidFromAccountCode == ExpenseAccountCode)
        {
            throw new DomainException("fleet.accounts", "The expense and the account it was paid from must differ.");
        }
    }
}

/// <summary>
/// A fill of fuel: litres, what was paid, and the odometer at the pump. Fills in date order must show rising readings; fill-to-fill readings give the
/// kilometres per litre (<see cref="FuelEconomy"/>), the usual check on fuel use and misuse.
/// </summary>
public sealed class FuelEntry : FleetCost
{
    /// <summary>A fill may run this much above the stated tank capacity (a jerrycan for the road is a separate fill).</summary>
    public const decimal TankMargin = 1.05m;

    private FuelEntry()
    {
    }

    private FuelEntry(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
    }

    public override string DocumentType => "Fuel Entry";

    public Guid? DriverId { get; private set; }
    public string? DriverName { get; private set; }
    public FuelType FuelType { get; private set; }
    public decimal Litres { get; private set; }
    public decimal Amount { get; private set; }
    public int OdometerKm { get; private set; }

    /// <summary>Filled to the brim: only full fills measure consumption exactly; a part fill still counts its litres.</summary>
    public bool FullTank { get; private set; }

    public string? Station { get; private set; }

    /// <summary>The time on the pump receipt, in Addis Ababa time, when known: the fuel check then counts the tracker's kilometres from fill to fill exactly.</summary>
    public TimeOnly? FilledAt { get; private set; }

    public decimal PricePerLitre => Litres == 0m ? 0m : Math.Round(Amount / Litres, 2, MidpointRounding.AwayFromZero);

    public override decimal Total => Amount;

    public static FuelEntry Create(Vehicle vehicle, Driver? driver, DateOnly date, decimal litres, decimal amount, int odometerKm, bool fullTank, string? station,
        string? receiptNumber, PaymentMethod payment, string? paidFromAccountCode, string? expenseAccountCode, string? remark, TimeOnly? filledAt = null)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        vehicle.EnsureInFleet();
        if (driver is not null && driver.CompanyId != vehicle.CompanyId)
        {
            throw new DomainException("fleet.driver", "Choose a driver of this company.");
        }

        if (litres <= 0m || litres > 5000m)
        {
            throw new DomainException("fleet.litres", "Give the litres filled (more than 0).");
        }

        if (vehicle.TankCapacityLitres is { } tank && litres > tank * TankMargin)
        {
            throw new DomainException("fleet.over_tank", $"{litres:0.###} litres is more than the {tank:0.##} litre tank of {vehicle.PlateNumber} holds.");
        }

        if (amount <= 0m)
        {
            throw new DomainException("fleet.amount", "Give the amount paid for the fuel.");
        }

        if (odometerKm < 0)
        {
            throw new DomainException("fleet.odometer", "An odometer reading cannot be negative.");
        }

        var entry = new FuelEntry(vehicle.CompanyId, date)
        {
            VehicleId = vehicle.Id, VehiclePlate = vehicle.PlateNumber, DriverId = driver?.Id, DriverName = driver?.Name, FuelType = vehicle.FuelType,
            Litres = Math.Round(litres, 3, MidpointRounding.AwayFromZero), Amount = Rounding.ToCurrency(amount), OdometerKm = odometerKm, FullTank = fullTank,
            Station = Vehicle.Optional(station, 140), ReceiptNumber = Vehicle.Optional(receiptNumber, 60), Remark = Vehicle.Optional(remark, 300),
            FilledAt = filledAt is { } at ? new TimeOnly(at.Hour, at.Minute) : null,
        };
        entry.SetPayment(payment, paidFromAccountCode, expenseAccountCode, FleetAccounts.Fuel);
        return entry;
    }

    /// <summary>
    /// Readings must rise with the dates: this fill's reading may not be below one of an earlier fill, nor above one of a later fill.
    /// <paramref name="others"/> are the vehicle's other submitted fills.
    /// </summary>
    public void CheckReadingAgainst(IEnumerable<FuelEntry> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        foreach (var other in others.Where(o => o.Id != Id))
        {
            if (other.PostingDate < PostingDate && other.OdometerKm > OdometerKm)
            {
                throw new DomainException("fleet.reading_back",
                    $"The reading {OdometerKm:N0} km is below {other.OdometerKm:N0} km of {other.Name} on {other.PostingDate:yyyy-MM-dd}, an earlier fill.");
            }

            if (other.PostingDate > PostingDate && other.OdometerKm < OdometerKm)
            {
                throw new DomainException("fleet.reading_ahead",
                    $"The reading {OdometerKm:N0} km is above {other.OdometerKm:N0} km of {other.Name} on {other.PostingDate:yyyy-MM-dd}, a later fill.");
            }
        }
    }
}

/// <summary>Kilometres per litre from fills in reading order: the distance from the first to the last reading over the litres of every fill after the first.</summary>
public static class FuelEconomy
{
    public static decimal? KmPerLitre(IEnumerable<FuelEntry> fills)
    {
        ArgumentNullException.ThrowIfNull(fills);
        var ordered = fills.OrderBy(f => f.OdometerKm).ThenBy(f => f.PostingDate).ToList();
        if (ordered.Count < 2)
        {
            return null;
        }

        var distance = ordered[^1].OdometerKm - ordered[0].OdometerKm;
        var litres = ordered.Skip(1).Sum(f => f.Litres); // the first fill's fuel was burnt before the first reading
        return distance <= 0 || litres <= 0m ? null : Math.Round(distance / litres, 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>
/// A service or repair of a vehicle at a garage or by the company's own mechanic: parts and labour, the reading, and the garage's advice on the next
/// service, which the vehicle then shows as due.
/// </summary>
public sealed class ServiceRecord : FleetCost
{
    private ServiceRecord()
    {
        Description = string.Empty;
    }

    private ServiceRecord(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        Description = string.Empty;
    }

    public override string DocumentType => "Vehicle Service";

    public ServiceKind Kind { get; private set; }
    public string? Garage { get; private set; }
    public int? OdometerKm { get; private set; }
    public string Description { get; private set; }
    public decimal PartsCost { get; private set; }
    public decimal LabourCost { get; private set; }
    public int? NextServiceKm { get; private set; }
    public DateOnly? NextServiceDate { get; private set; }

    public override decimal Total => PartsCost + LabourCost;

    public static ServiceRecord Create(Vehicle vehicle, DateOnly date, ServiceKind kind, string? garage, int? odometerKm, string description, decimal partsCost,
        decimal labourCost, PaymentMethod payment, string? paidFromAccountCode, string? expenseAccountCode, string? receiptNumber, int? nextServiceKm,
        DateOnly? nextServiceDate, string? remark)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        vehicle.EnsureInFleet();
        if (partsCost < 0m || labourCost < 0m || partsCost + labourCost <= 0m)
        {
            throw new DomainException("fleet.service_cost", "Give the cost of parts, of labour, or both.");
        }

        if (odometerKm is < 0)
        {
            throw new DomainException("fleet.odometer", "An odometer reading cannot be negative.");
        }

        if (nextServiceKm is { } nextKm && odometerKm is { } km && nextKm <= km)
        {
            throw new DomainException("fleet.next_service", "The next service is at a higher reading than this one.");
        }

        if (nextServiceDate is { } nextDate && nextDate <= date)
        {
            throw new DomainException("fleet.next_service", "The next service is after this one.");
        }

        var record = new ServiceRecord(vehicle.CompanyId, date)
        {
            VehicleId = vehicle.Id, VehiclePlate = vehicle.PlateNumber, Kind = kind, Garage = Vehicle.Optional(garage, 140), OdometerKm = odometerKm,
            Description = Vehicle.Required(description, 500, "work done"), PartsCost = Rounding.ToCurrency(partsCost), LabourCost = Rounding.ToCurrency(labourCost),
            ReceiptNumber = Vehicle.Optional(receiptNumber, 60), NextServiceKm = nextServiceKm, NextServiceDate = nextServiceDate, Remark = Vehicle.Optional(remark, 300),
        };
        record.SetPayment(payment, paidFromAccountCode, expenseAccountCode, FleetAccounts.Repairs);
        return record;
    }
}

/// <summary>
/// A trip (movement order, የጉዞ ፈቃድ): who takes which vehicle where and why. Requested as a draft, approved by submitting it, and completed when the
/// vehicle is back, with the readings out and in. A vehicle is out on one approved trip at a time.
/// </summary>
public sealed class Trip : DocumentBase
{
    private Trip()
    {
        VehiclePlate = string.Empty;
        DriverName = string.Empty;
        Purpose = string.Empty;
        Destination = string.Empty;
    }

    private Trip(Guid companyId, DateOnly departure)
        : base(companyId, departure)
    {
        VehiclePlate = string.Empty;
        DriverName = string.Empty;
        Purpose = string.Empty;
        Destination = string.Empty;
    }

    public override string DocumentType => "Vehicle Trip";

    public Guid VehicleId { get; private set; }
    public string VehiclePlate { get; private set; }
    public Guid DriverId { get; private set; }
    public string DriverName { get; private set; }
    public string? RequestedBy { get; private set; }
    public string Purpose { get; private set; }
    public string? Origin { get; private set; }
    public string Destination { get; private set; }
    public DateOnly? ExpectedReturn { get; private set; }
    public string? Passengers { get; private set; }
    public DateOnly? ReturnedOn { get; private set; }
    public int? OdometerOut { get; private set; }
    public int? OdometerIn { get; private set; }
    public string? ReturnRemark { get; private set; }
    public string? ApprovedBy { get; private set; }

    public bool IsCompleted => ReturnedOn is not null;
    public int? DistanceKm => OdometerIn - OdometerOut;

    /// <summary>Requested, Approved, Completed or Cancelled.</summary>
    public string State => DocStatus switch
    {
        DocStatus.Draft => "Requested",
        DocStatus.Cancelled => "Cancelled",
        _ => IsCompleted ? "Completed" : "Approved",
    };

    public static Trip Request(Vehicle vehicle, Driver driver, DateOnly departure, DateOnly? expectedReturn, string purpose, string? origin, string destination,
        string? requestedBy, string? passengers)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        ArgumentNullException.ThrowIfNull(driver);
        vehicle.EnsureInFleet();
        if (driver.CompanyId != vehicle.CompanyId)
        {
            throw new DomainException("fleet.driver", "Choose a driver of this company.");
        }

        if (expectedReturn is { } back && back < departure)
        {
            throw new DomainException("fleet.trip_dates", "The expected return cannot be before the departure.");
        }

        return new Trip(vehicle.CompanyId, departure)
        {
            VehicleId = vehicle.Id, VehiclePlate = vehicle.PlateNumber, DriverId = driver.Id, DriverName = driver.Name, ExpectedReturn = expectedReturn,
            Purpose = Vehicle.Required(purpose, 300, "purpose"), Origin = Vehicle.Optional(origin, 140), Destination = Vehicle.Required(destination, 140, "destination"),
            RequestedBy = Vehicle.Optional(requestedBy, 140), Passengers = Vehicle.Optional(passengers, 300),
        };
    }

    /// <summary>Approving checks the vehicle can go and the driver may drive on the day of departure.</summary>
    public void Approve(Vehicle vehicle, Driver driver, string? approvedBy)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        ArgumentNullException.ThrowIfNull(driver);
        vehicle.EnsureInFleet();
        if (vehicle.Status == VehicleStatus.OutOfService)
        {
            throw new DomainException("fleet.out_of_service", $"{vehicle.PlateNumber} is out of service.");
        }

        driver.EnsureMayDrive(PostingDate);
        Submit();
        ApprovedBy = approvedBy;
    }

    /// <summary>The vehicle is back: the readings out and in give the distance.</summary>
    public void Complete(DateOnly returnedOn, int odometerOut, int odometerIn, string? remark)
    {
        if (DocStatus != DocStatus.Submitted || IsCompleted)
        {
            throw new DomainException("fleet.trip_not_out", $"{Name} is not an approved trip on the road.");
        }

        if (returnedOn < PostingDate)
        {
            throw new DomainException("fleet.trip_dates", "The return cannot be before the departure.");
        }

        if (odometerOut < 0 || odometerIn < odometerOut)
        {
            throw new DomainException("fleet.trip_reading", "The reading on return cannot be below the reading on departure.");
        }

        ReturnedOn = returnedOn;
        OdometerOut = odometerOut;
        OdometerIn = odometerIn;
        ReturnRemark = Vehicle.Optional(remark, 300);
    }

    protected override void OnCancel()
    {
        if (IsCompleted)
        {
            throw new DomainException("fleet.trip_completed", $"{Name} is completed; a trip that took place is not cancelled.");
        }
    }
}
