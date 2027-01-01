using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

public enum LabourBasis
{
    Day,
    Hour,
}

/// <summary>A gang or group of workers on a job card: workers × days (or hours) × the rate for one worker for one day (or hour).</summary>
public sealed record LabourLine(string Description, int Workers, decimal Quantity, LabourBasis Basis, decimal Rate)
{
    public decimal Amount => Rounding.ToCurrency(Workers * Quantity * Rate);
}

/// <summary>An input used on the field. With Stock, <see cref="WarehouseId"/> is issued from and the rate becomes the stock valuation.</summary>
public sealed record MaterialLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, Guid? WarehouseId)
{
    public decimal Amount => Rounding.ToCurrency(Qty * Rate);
}

/// <summary>What a job card is built from, already checked against the company's records.</summary>
public sealed record JobCardDetails(CaneField Field, FieldOperation Operation, DateOnly Date, decimal Quantity, Machine? Machine, decimal? MeterStart, decimal? MeterEnd,
    decimal FuelLitres, decimal FuelPricePerLitre, IReadOnlyList<LabourLine> Labour, IReadOnlyList<MaterialLine> Materials, string? Supervisor, string? Remark,
    bool ChargeToGrower = true, MachineRate? Rate = null, Machine? Implement = null);

/// <summary>
/// A field job card (docs/modules/sugar.md): one operation on one field on a date, with the machine's hour meter and fuel, labour and materials, costed. Submitting adds
/// the cost to the field's crop; cancelling takes it off.
/// </summary>
public sealed class FieldJobCard : DocumentBase
{
    public const decimal MaxHoursInDay = 24m;

    private List<LabourLine> _labour = [];
    private List<MaterialLine> _materials = [];

    private FieldJobCard()
    {
        FieldNumber = string.Empty;
        OperationCode = string.Empty;
        OperationName = string.Empty;
    }

    private FieldJobCard(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        FieldNumber = string.Empty;
        OperationCode = string.Empty;
        OperationName = string.Empty;
    }

    public override string DocumentType => "Field Job Card";

    public Guid FieldId { get; private set; }
    public string FieldNumber { get; private set; }

    /// <summary>The crop the work was for; none for land preparation on a bare field.</summary>
    public Guid? CropId { get; private set; }

    /// <summary>The outgrower whose plot it was; null on the estate's own field.</summary>
    public Guid? GrowerId { get; private set; }

    /// <summary>A service to the grower, taken off their next cane payment.</summary>
    public bool ChargeToGrower { get; private set; }

    /// <summary>The cane payment run that charged it to the grower.</summary>
    public Guid? PaymentRunId { get; private set; }

    public bool IsChargeable => GrowerId is not null && ChargeToGrower && DocStatus == DocStatus.Submitted;

    public Guid OperationId { get; private set; }
    public string OperationCode { get; private set; }
    public string OperationName { get; private set; }
    public OperationStage Stage { get; private set; }
    public WorkUnit Unit { get; private set; }

    /// <summary>The work done, in the operation's unit: hectares ploughed, hours irrigated, tonnes loaded.</summary>
    public decimal Quantity { get; private set; }

    public Guid? MachineId { get; private set; }
    public string? MachineCode { get; private set; }
    public decimal? MeterStart { get; private set; }
    public decimal? MeterEnd { get; private set; }

    /// <summary>The machine's rate for an hour when the card was written.</summary>
    public decimal MachineRate { get; private set; }

    /// <summary>The implement drawn, if any.</summary>
    public Guid? ImplementId { get; private set; }

    public string? ImplementCode { get; private set; }

    /// <summary>The machine rate of the operation the hour's cost came from; none for the machine's own rate.</summary>
    public Guid? MachineRateId { get; private set; }

    /// <summary>The hours the work should have taken at the rate's hectares an hour.</summary>
    public decimal? ExpectedHours { get; private set; }

    public decimal FuelLitres { get; private set; }
    public decimal FuelPricePerLitre { get; private set; }
    public string? Supervisor { get; private set; }
    public string? Remark { get; private set; }

    /// <summary>The stock entry that issued the materials, when Stock is installed.</summary>
    public Guid? StockEntryId { get; private set; }

    public string? StockEntryNumber { get; private set; }

    public IReadOnlyList<LabourLine> Labour => _labour;
    public IReadOnlyList<MaterialLine> Materials => _materials;

    public decimal Hours => MeterStart is { } start && MeterEnd is { } end ? end - start : 0m;
    public decimal MachineCost => Rounding.ToCurrency(Hours * MachineRate);
    public decimal FuelCost => Rounding.ToCurrency(FuelLitres * FuelPricePerLitre);
    public decimal LabourCost => _labour.Sum(l => l.Amount);
    public decimal MaterialCost => _materials.Sum(m => m.Amount);
    public decimal TotalCost => MachineCost + FuelCost + LabourCost + MaterialCost;

    public static FieldJobCard Create(JobCardDetails d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var field = d.Field;
        var operation = d.Operation;
        if (operation.CompanyId != field.CompanyId || !operation.IsActive)
        {
            throw new DomainException("sugar.operation", "Choose an operation of this company that is in use.");
        }

        if (!field.IsActive)
        {
            throw new DomainException("sugar.field_inactive", $"Field {field.Number} is not in use.");
        }

        var crop = field.CropOn(d.Date);
        if (crop is null && operation.Stage != OperationStage.LandPreparation)
        {
            throw new DomainException("sugar.no_crop", $"Field {field.Number} had no crop on {d.Date:yyyy-MM-dd}: only land preparation is done on a bare field.");
        }

        if (d.Quantity < 0m || (d.Quantity == 0m && d.Machine is null))
        {
            throw new DomainException("sugar.quantity", $"Give the work done, in {operation.Unit.ToString().ToLowerInvariant()}s.");
        }

        if (operation.Unit == WorkUnit.Hectare && d.Quantity > field.NetHa)
        {
            throw new DomainException("sugar.quantity", $"{d.Quantity:0.##} ha is more than the {field.NetHa:0.##} ha of field {field.Number}.");
        }

        var card = new FieldJobCard(field.CompanyId, d.Date)
        {
            FieldId = field.Id, FieldNumber = field.Number, CropId = crop?.Id, GrowerId = crop is null ? field.GrowerId : crop.GrowerId,
            ChargeToGrower = (crop is null ? field.GrowerId : crop.GrowerId) is not null && d.ChargeToGrower, OperationId = operation.Id, OperationCode = operation.Code, OperationName = operation.Name,
            Stage = operation.Stage, Unit = operation.Unit, Quantity = Math.Round(d.Quantity, 3, MidpointRounding.AwayFromZero),
            Supervisor = Text.Optional(d.Supervisor, 140), Remark = Text.Optional(d.Remark, 300),
        };
        card.SetMachine(d, operation);
        card.SetLabour(d.Labour);
        card.SetMaterials(d.Materials);
        if (card.Hours == 0m && card._labour.Count == 0 && card._materials.Count == 0)
        {
            throw new DomainException("sugar.empty_card", "Give the machine hours, the labour or the materials of the work.");
        }

        return card;
    }

    private void SetMachine(JobCardDetails d, FieldOperation operation)
    {
        if (d.FuelLitres < 0m || d.FuelLitres > 2000m)
        {
            throw new DomainException("sugar.fuel", "Give the fuel used in litres (0 or more).");
        }

        if (d.Machine is not { } machine)
        {
            if (d.Implement is not null)
            {
                throw new DomainException("sugar.implement", "An implement is drawn by a machine: choose the machine too.");
            }

            if (operation.IsMachineWork)
            {
                throw new DomainException("sugar.machine_required", $"{operation.Name} is machine work: choose the machine and its hour meter.");
            }

            if (d.FuelLitres > 0m)
            {
                throw new DomainException("sugar.fuel", "Fuel is recorded with the machine that used it.");
            }

            return;
        }

        if (machine.CompanyId != CompanyId || !machine.IsActive)
        {
            throw new DomainException("sugar.machine", "Choose a machine of this company that is in use.");
        }

        if (d.MeterStart is not { } start || d.MeterEnd is not { } end || start < 0m)
        {
            throw new DomainException("sugar.meter", $"Give the hour meter of {machine.Code} at the start and at the end of the work.");
        }

        var hours = end - start;
        if (hours <= 0m || hours > MaxHoursInDay)
        {
            throw new DomainException("sugar.meter", $"The hour meter of {machine.Code} went from {start:0.#} to {end:0.#}: a day's work is more than 0 and at most 24 hours.");
        }

        MachineId = machine.Id;
        MachineCode = machine.Code;
        MeterStart = Math.Round(start, 1, MidpointRounding.AwayFromZero);
        MeterEnd = Math.Round(end, 1, MidpointRounding.AwayFromZero);
        MachineRate = machine.RatePerHour;
        if (d.Implement is { } implement)
        {
            if (implement.CompanyId != CompanyId || !implement.IsActive || implement.Kind != MachineKind.Implement)
            {
                throw new DomainException("sugar.implement", "Choose an implement of this company that is in use.");
            }

            ImplementId = implement.Id;
            ImplementCode = implement.Code;
        }

        if (d.Rate is { } rate)
        {
            if (rate.MachineId != machine.Id || rate.OperationId != operation.Id || !rate.IsActive)
            {
                throw new DomainException("sugar.rate", $"That rate is not for {machine.Code} on {operation.Code}.");
            }

            MachineRate = rate.RatePerHour;
            MachineRateId = rate.Id;
            ExpectedHours = operation.Unit == WorkUnit.Hectare && rate.HaPerHour is > 0m and var ha
                ? Math.Round(d.Quantity / ha, 2, MidpointRounding.AwayFromZero)
                : null;
        }

        FuelLitres = Math.Round(d.FuelLitres, 2, MidpointRounding.AwayFromZero);
        FuelPricePerLitre = d.FuelPricePerLitre;
    }

    private void SetLabour(IReadOnlyList<LabourLine> labour)
    {
        ArgumentNullException.ThrowIfNull(labour);
        var lines = new List<LabourLine>();
        foreach (var l in labour)
        {
            if (l.Workers <= 0 || l.Quantity <= 0m || l.Rate < 0m)
            {
                throw new DomainException("sugar.labour", "Each labour line has workers, days or hours (more than 0) and a rate.");
            }

            if (l.Basis == LabourBasis.Hour && l.Quantity > MaxHoursInDay)
            {
                throw new DomainException("sugar.labour", "A worker works at most 24 hours in a day.");
            }

            lines.Add(l with
            {
                Description = Text.Required(l.Description, 140, "sugar.labour", "Say who did the work (a gang, a group or a name)."),
                Quantity = Math.Round(l.Quantity, 2, MidpointRounding.AwayFromZero),
                Rate = Rounding.ToCurrency(l.Rate),
            });
        }

        _labour = lines;
    }

    private void SetMaterials(IReadOnlyList<MaterialLine> materials)
    {
        ArgumentNullException.ThrowIfNull(materials);
        if (materials.Any(m => m.Qty <= 0m || m.Rate < 0m))
        {
            throw new DomainException("sugar.material", "Each material has a quantity (more than 0) and a rate (0 or more).");
        }

        _materials = materials.Select(m => m with { Qty = Math.Round(m.Qty, 3, MidpointRounding.AwayFromZero), Rate = Math.Round(m.Rate, 4, MidpointRounding.AwayFromZero) })
            .ToList();
    }

    /// <summary>Charged to the grower by a cane payment run; a charged card cannot be cancelled until the run is.</summary>
    public void ChargeIn(Guid runId)
    {
        if (!IsChargeable || PaymentRunId is not null)
        {
            throw new DomainException("sugar.card_charged", $"{Name} is not a service still to charge to a grower.");
        }

        PaymentRunId = runId;
    }

    public void Uncharge(Guid runId)
    {
        if (PaymentRunId == runId)
        {
            PaymentRunId = null;
        }
    }

    public bool IssuesStock => _materials.Any(m => m.WarehouseId is not null);

    /// <summary>The materials as Stock issued them: their rates are the stock valuation.</summary>
    public void RecordIssue(Guid entryId, string entryNumber, IReadOnlyDictionary<Guid, decimal> ratesByItem)
    {
        ArgumentNullException.ThrowIfNull(ratesByItem);
        StockEntryId = entryId;
        StockEntryNumber = entryNumber;
        _materials = _materials.Select(m => m.WarehouseId is not null && ratesByItem.TryGetValue(m.ItemId, out var rate) ? m with { Rate = rate } : m).ToList();
    }

    /// <summary>One machine cannot do two jobs in the same hours: the meter readings of submitted cards may not overlap.</summary>
    public void CheckMeterAgainst(IEnumerable<FieldJobCard> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        if (MeterStart is not { } start || MeterEnd is not { } end)
        {
            return;
        }

        foreach (var o in others.Where(o => o.Id != Id && o.MachineId == MachineId && o.DocStatus == DocStatus.Submitted))
        {
            if (o.MeterStart is { } os && o.MeterEnd is { } oe && start < oe && os < end)
            {
                throw new DomainException("sugar.meter_overlap",
                    $"{MachineCode} worked {os:0.#}–{oe:0.#} hours on {o.Name} ({o.FieldNumber}, {o.PostingDate:yyyy-MM-dd}): these hours ({start:0.#}–{end:0.#}) overlap them.");
            }
        }
    }
}
