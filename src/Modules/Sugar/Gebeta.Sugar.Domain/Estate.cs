using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

// ============================================================ operation procedures and crop plans

/// <summary>Which crop a procedure plans: plant cane (with the land preparation before planting) or a ratoon.</summary>
public enum ProcedureCrop
{
    PlantCane,
    Ratoon,
}

/// <summary>
/// One operation of a procedure. <paramref name="StartDay"/> counts from the day the crop starts (planting, or the end of the last harvest for a ratoon): land
/// preparation before planting has a negative start. <paramref name="QtyPerHa"/> is the work in the operation's unit for each hectare: the passes of a hectare
/// operation (1 for the whole area once), hours per hectare, tonnes per hectare.
/// </summary>
public sealed record ProcedureLine(int Sequence, Guid OperationId, string OperationCode, string OperationName, OperationStage Stage, WorkUnit Unit, decimal QtyPerHa,
    decimal CostPerUnit, int StartDay, int Days)
{
    public decimal CostPerHa => Rounding.ToCurrency(QtyPerHa * CostPerUnit);
}

/// <summary>A line of a procedure as entered: the operation, its work per hectare, its cost (the operation's standard rate when left out) and its days.</summary>
public sealed record ProcedureLineInput(FieldOperation Operation, decimal QtyPerHa, decimal? CostPerUnit, int StartDay, int Days);

/// <summary>
/// An operation procedure (docs/modules/sugar.md, "Operation procedures"): the operations a crop needs, in order, with when each is done and what it costs a hectare.
/// Applied to a crop it becomes the crop's plan, and each planned operation is compared with the job cards done.
/// </summary>
public sealed class OperationProcedure : Entity, IAudited
{
    private List<ProcedureLine> _lines = [];

    private OperationProcedure()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public ProcedureCrop ForCrop { get; private set; }
    public string? Remark { get; private set; }
    public bool IsActive { get; private set; } = true;
    public IReadOnlyList<ProcedureLine> Lines => _lines;

    public decimal CostPerHa => _lines.Sum(l => l.CostPerHa);

    public static OperationProcedure Create(Guid companyId, string code, string name, ProcedureCrop forCrop, string? remark, IReadOnlyList<ProcedureLineInput> lines)
    {
        var procedure = new OperationProcedure { CompanyId = companyId };
        procedure.Update(code, name, forCrop, remark, lines, true);
        return procedure;
    }

    public void Update(string code, string name, ProcedureCrop forCrop, string? remark, IReadOnlyList<ProcedureLineInput> lines, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            throw new DomainException("sugar.procedure_lines", "A procedure has at least one operation.");
        }

        var result = new List<ProcedureLine>();
        foreach (var (l, i) in lines.Select((l, i) => (l, i)))
        {
            var op = l.Operation;
            if (op.CompanyId != CompanyId || !op.IsActive)
            {
                throw new DomainException("sugar.operation", "Choose operations of this company that are in use.");
            }

            if (l.QtyPerHa <= 0m || l.QtyPerHa > 1000m)
            {
                throw new DomainException("sugar.procedure_qty", $"Give the work for each hectare of {op.Code} (more than 0).");
            }

            if (l.CostPerUnit is < 0m)
            {
                throw new DomainException("sugar.rate", "A cost cannot be negative.");
            }

            if (l.Days is < 1 or > 365)
            {
                throw new DomainException("sugar.procedure_days", $"{op.Code} takes from 1 to 365 days.");
            }

            if (l.StartDay is < -365 or > 730 || (forCrop == ProcedureCrop.Ratoon && l.StartDay < 0))
            {
                throw new DomainException("sugar.procedure_days", forCrop == ProcedureCrop.Ratoon
                    ? $"A ratoon starts when the last harvest ends: {op.Code} starts on day 0 or later."
                    : $"{op.Code} starts at most a year before planting and two years after.");
            }

            result.Add(new ProcedureLine(i + 1, op.Id, op.Code, op.Name, op.Stage, op.Unit, Math.Round(l.QtyPerHa, 3, MidpointRounding.AwayFromZero),
                Math.Round(l.CostPerUnit ?? op.StandardRate, 2, MidpointRounding.AwayFromZero), l.StartDay, l.Days));
        }

        Code = Text.Code(code, "sugar.procedure_code", "Give the procedure a code.");
        Name = Text.Required(name, 140, "sugar.procedure_name", "Give the procedure a name.");
        ForCrop = forCrop;
        Remark = Text.Optional(remark, 300);
        IsActive = isActive;
        _lines = result;
    }
}

/// <summary>An operation planned for a crop: the work for the crop's whole area, what it should cost, and the days it should be done in.</summary>
public sealed record PlannedOperation(Guid Id, int Sequence, Guid OperationId, string OperationCode, string OperationName, OperationStage Stage, WorkUnit Unit,
    decimal Qty, decimal Cost, DateOnly From, DateOnly To);

public enum PlanStatus
{
    NotStarted,
    InProgress,
    Done,

    /// <summary>Not done, and the days planned for it are past.</summary>
    Late,
}

/// <summary>A planned operation with what the job cards did of it.</summary>
public sealed record PlanProgress(PlannedOperation Planned, decimal DoneQty, decimal ActualCost, DateOnly? FirstDone, DateOnly? LastDone, PlanStatus Status)
{
    public decimal RemainingQty => Math.Max(0m, Planned.Qty - DoneQty);
}

/// <summary>Work done on a crop that its plan has no line for.</summary>
public sealed record UnplannedWork(Guid OperationId, string OperationCode, string OperationName, OperationStage Stage, WorkUnit Unit, decimal Qty, decimal Cost);

/// <summary>A crop's plan against the job cards done (docs/modules/sugar.md, "Plan against actual").</summary>
public static class CropPlanning
{
    /// <summary>
    /// The job cards that count for a crop: its own, and for plant cane the land preparation of the bare field before planting, since the last crop ended (or
    /// within the year before planting).
    /// </summary>
    public static IReadOnlyList<FieldJobCard> CardsOf(CaneField field, Crop crop, IEnumerable<FieldJobCard> cardsOfField)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(crop);
        ArgumentNullException.ThrowIfNull(cardsOfField);
        var before = field.Crops.Where(c => c.Id != crop.Id && c.StartedOn < crop.StartedOn).Select(c => c.EndedOn).Where(e => e is not null).Max();
        var since = before ?? crop.StartedOn.AddDays(-365);
        return cardsOfField.Where(c => c.DocStatus == DocStatus.Submitted && c.FieldId == field.Id
                && (c.CropId == crop.Id || (crop.Cycle == 0 && c.CropId is null && c.PostingDate >= since && c.PostingDate <= crop.StartedOn)))
            .OrderBy(c => c.PostingDate).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Each planned operation with the work done on it. The cards of an operation fill its planned lines in the order planned: the first pass up to its quantity,
    /// then the next. Work beyond the plan stays on the last line of the operation; work on an operation the plan does not have is unplanned.
    /// </summary>
    public static (IReadOnlyList<PlanProgress> Rows, IReadOnlyList<UnplannedWork> Unplanned) Progress(IReadOnlyList<PlannedOperation> plan,
        IReadOnlyList<FieldJobCard> cards, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(cards);
        var done = plan.ToDictionary(p => p.Id, _ => (Qty: 0m, Cost: 0m, First: (DateOnly?)null, Last: (DateOnly?)null));
        var unplanned = new List<UnplannedWork>();
        foreach (var group in cards.GroupBy(c => c.OperationId))
        {
            var lines = plan.Where(p => p.OperationId == group.Key).OrderBy(p => p.Sequence).ToList();
            if (lines.Count == 0)
            {
                var first = group.First();
                unplanned.Add(new UnplannedWork(group.Key, first.OperationCode, first.OperationName, first.Stage, first.Unit, group.Sum(c => c.Quantity),
                    group.Sum(c => c.TotalCost)));
                continue;
            }

            var at = 0;
            foreach (var card in group)
            {
                // A card of one pass may finish one line and start the next: its work and cost are split in proportion.
                var qty = card.Quantity;
                var cost = card.TotalCost;
                while (true)
                {
                    var line = lines[at];
                    var d = done[line.Id];
                    var room = at == lines.Count - 1 ? qty : Math.Max(0m, line.Qty - d.Qty);
                    var take = Math.Min(room, qty);
                    var share = qty == 0m ? cost : Rounding.ToCurrency(cost * take / qty);
                    if (take > 0m || qty == 0m)
                    {
                        done[line.Id] = (d.Qty + take, d.Cost + share, d.First ?? card.PostingDate, card.PostingDate);
                    }

                    qty -= take;
                    cost -= share;
                    if (qty <= 0m || at == lines.Count - 1)
                    {
                        break;
                    }

                    at++;
                }

                if (at < lines.Count - 1 && done[lines[at].Id].Qty >= lines[at].Qty)
                {
                    at++;
                }
            }
        }

        var rows = plan.OrderBy(p => p.Sequence).Select(p =>
        {
            var d = done[p.Id];
            var status = d.Qty >= p.Qty ? PlanStatus.Done : p.To < today ? PlanStatus.Late : d.Qty > 0m ? PlanStatus.InProgress : PlanStatus.NotStarted;
            return new PlanProgress(p, d.Qty, d.Cost, d.First, d.Last, status);
        }).ToList();
        return (rows, unplanned);
    }

    /// <summary>The day a crop is due to be cut: the first harvesting operation of its plan, or its start plus the usual age at harvest.</summary>
    public static DateOnly PlannedHarvest(Crop crop, int plantCaneMonths, int ratoonMonths)
    {
        ArgumentNullException.ThrowIfNull(crop);
        var planned = crop.Plan.Where(p => p.Stage == OperationStage.Harvesting).Select(p => (DateOnly?)p.From).Min();
        return planned ?? crop.StartedOn.AddMonths(crop.Cycle == 0 ? plantCaneMonths : ratoonMonths);
    }
}

// ============================================================ machines

/// <summary>
/// What an hour of a machine costs on one operation, with or without an implement (docs/modules/sugar.md, "Machine rates"): the machine's own part (operator,
/// depreciation), consumables (oil, filters, tyres) and maintenance, and how many hectares it does in an hour. A job card on that machine and operation uses it
/// instead of the machine's single rate.
/// </summary>
public sealed class MachineRate : Entity, IAudited
{
    private MachineRate()
    {
        MachineCode = string.Empty;
        OperationCode = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public Guid MachineId { get; private set; }
    public string MachineCode { get; private set; }
    public Guid OperationId { get; private set; }
    public string OperationCode { get; private set; }

    /// <summary>The implement drawn (a plough, a ridger); none for the machine on its own.</summary>
    public Guid? ImplementId { get; private set; }

    public string? ImplementCode { get; private set; }
    public decimal MachinePart { get; private set; }
    public decimal ConsumablePart { get; private set; }
    public decimal MaintenancePart { get; private set; }

    /// <summary>Hectares done in an engine hour; gives the hours a job card should have taken.</summary>
    public decimal? HaPerHour { get; private set; }

    public decimal? FuelLitresPerHour { get; private set; }
    public bool IsActive { get; private set; } = true;

    public decimal RatePerHour => MachinePart + ConsumablePart + MaintenancePart;

    public decimal? RatePerHa => HaPerHour is > 0m and var ha ? Rounding.ToCurrency(RatePerHour / ha) : null;

    public static MachineRate Create(Machine machine, FieldOperation operation, Machine? implement, decimal machinePart, decimal consumablePart, decimal maintenancePart,
        decimal? haPerHour, decimal? fuelLitresPerHour)
    {
        ArgumentNullException.ThrowIfNull(machine);
        var rate = new MachineRate { CompanyId = machine.CompanyId };
        rate.Update(machine, operation, implement, machinePart, consumablePart, maintenancePart, haPerHour, fuelLitresPerHour, true);
        return rate;
    }

    public void Update(Machine machine, FieldOperation operation, Machine? implement, decimal machinePart, decimal consumablePart, decimal maintenancePart,
        decimal? haPerHour, decimal? fuelLitresPerHour, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(operation);
        if (machine.CompanyId != CompanyId || operation.CompanyId != CompanyId || (implement is not null && implement.CompanyId != CompanyId))
        {
            throw new DomainException("sugar.machine", "Choose a machine, operation and implement of this company.");
        }

        if (machine.Kind == MachineKind.Implement)
        {
            throw new DomainException("sugar.machine", $"{machine.Code} is an implement: the rate is for the machine that draws it.");
        }

        if (implement is not null && implement.Kind != MachineKind.Implement)
        {
            throw new DomainException("sugar.implement", $"{implement.Code} is not an implement.");
        }

        if (machinePart < 0m || consumablePart < 0m || maintenancePart < 0m || fuelLitresPerHour < 0m)
        {
            throw new DomainException("sugar.rate", "A rate cannot be negative.");
        }

        if (machinePart + consumablePart + maintenancePart == 0m)
        {
            throw new DomainException("sugar.rate", "Give what an hour costs: the machine, consumables or maintenance.");
        }

        if (haPerHour is <= 0m or > 100m)
        {
            throw new DomainException("sugar.ha_per_hour", "Give the hectares done in an hour (more than 0), or leave it empty.");
        }

        MachineId = machine.Id;
        MachineCode = machine.Code;
        OperationId = operation.Id;
        OperationCode = operation.Code;
        ImplementId = implement?.Id;
        ImplementCode = implement?.Code;
        MachinePart = Rounding.ToCurrency(machinePart);
        ConsumablePart = Rounding.ToCurrency(consumablePart);
        MaintenancePart = Rounding.ToCurrency(maintenancePart);
        HaPerHour = haPerHour is { } h ? Math.Round(h, 3, MidpointRounding.AwayFromZero) : null;
        FuelLitresPerHour = fuelLitresPerHour is { } f ? Math.Round(f, 2, MidpointRounding.AwayFromZero) : null;
        IsActive = isActive;
    }

    /// <summary>The rate for a job card: the one with its implement, else the machine's own on the operation.</summary>
    public static MachineRate? For(IEnumerable<MachineRate> rates, Guid machineId, Guid operationId, Guid? implementId)
    {
        ArgumentNullException.ThrowIfNull(rates);
        var usable = rates.Where(r => r.IsActive && r.MachineId == machineId && r.OperationId == operationId).ToList();
        return usable.FirstOrDefault(r => r.ImplementId == implementId) ?? usable.FirstOrDefault(r => r.ImplementId is null);
    }
}

/// <summary>Why a machine stood: broken down (mechanical), kept by the work itself (operational), or for want of work, an operator, fuel or weather (non-operational).</summary>
public enum DowntimeReason
{
    Breakdown,
    ScheduledMaintenance,
    WaitingForParts,
    PreventiveUpkeep,
    Refuelling,
    Service,
    Transport,
    NoWork,
    NoOperator,
    Weather,
    NoFuel,
    NoTransport,
    FieldCondition,
    Other,
}

public enum DowntimeKind
{
    Mechanical,
    Operational,
    NonOperational,
}

/// <summary>A spell the machine stood, from one time to another on the day.</summary>
public sealed record DowntimeLine(DowntimeReason Reason, TimeOnly From, TimeOnly To, string? Note)
{
    public decimal Hours => Math.Round((decimal)(To - From).TotalHours, 2, MidpointRounding.AwayFromZero);

    public DowntimeKind Kind => KindOf(Reason);

    public static DowntimeKind KindOf(DowntimeReason reason) => reason switch
    {
        DowntimeReason.Breakdown or DowntimeReason.ScheduledMaintenance or DowntimeReason.WaitingForParts => DowntimeKind.Mechanical,
        DowntimeReason.PreventiveUpkeep or DowntimeReason.Refuelling or DowntimeReason.Service or DowntimeReason.Transport => DowntimeKind.Operational,
        _ => DowntimeKind.NonOperational,
    };
}

/// <summary>A day's downtime of one machine (docs/modules/sugar.md, "Down time"): each spell with its reason; the machinery report counts it against the hours worked.</summary>
public sealed class MachineDowntime : DocumentBase
{
    private List<DowntimeLine> _lines = [];

    private MachineDowntime()
    {
        MachineCode = string.Empty;
    }

    private MachineDowntime(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        MachineCode = string.Empty;
    }

    public override string DocumentType => "Machine Downtime";

    public Guid MachineId { get; private set; }
    public string MachineCode { get; private set; }
    public string? Remark { get; private set; }
    public IReadOnlyList<DowntimeLine> Lines => _lines;

    public decimal Hours => _lines.Sum(l => l.Hours);

    public decimal HoursOf(DowntimeKind kind) => _lines.Where(l => l.Kind == kind).Sum(l => l.Hours);

    public static MachineDowntime Create(Machine machine, DateOnly date, IReadOnlyList<DowntimeLine> lines, string? remark)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(lines);
        if (!machine.IsActive)
        {
            throw new DomainException("sugar.machine", $"{machine.Code} is not in use.");
        }

        if (lines.Count == 0)
        {
            throw new DomainException("sugar.downtime_lines", "Give at least one spell the machine stood, with its reason.");
        }

        var ordered = lines.Select(l => l with { Note = Text.Optional(l.Note, 140) }).OrderBy(l => l.From).ToList();
        if (ordered.Any(l => l.To <= l.From))
        {
            throw new DomainException("sugar.downtime_times", "Each spell ends after it starts, on the same day.");
        }

        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].From < ordered[i - 1].To)
            {
                throw new DomainException("sugar.downtime_times", $"The spells from {ordered[i - 1].From:HH\\:mm} and {ordered[i].From:HH\\:mm} overlap.");
            }
        }

        return new MachineDowntime(machine.CompanyId, date) { MachineId = machine.Id, MachineCode = machine.Code, _lines = ordered, Remark = Text.Optional(remark, 300) };
    }

    /// <summary>A machine cannot stand twice in the same hour: the spells of submitted records of the day may not overlap.</summary>
    public void CheckAgainst(IEnumerable<MachineDowntime> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        foreach (var o in others.Where(o => o.Id != Id && o.MachineId == MachineId && o.PostingDate == PostingDate && o.DocStatus == DocStatus.Submitted))
        {
            foreach (var mine in _lines)
            {
                if (o._lines.FirstOrDefault(l => mine.From < l.To && l.From < mine.To) is { } clash)
                {
                    throw new DomainException("sugar.downtime_overlap",
                        $"{MachineCode} already stood {clash.From:HH\\:mm}–{clash.To:HH\\:mm} on {o.Name}: {mine.From:HH\\:mm}–{mine.To:HH\\:mm} overlaps it.");
                }
            }
        }
    }
}

// ============================================================ irrigation

public enum CanalLevel
{
    Main,
    Secondary,
    Tertiary,
    Quaternary,
    FieldDitch,
}

public enum CanalBank
{
    None,
    Left,
    Right,
}

/// <summary>A canal of the estate's irrigation network: main, secondary, tertiary… each fed by the canal above it, with the fields it waters.</summary>
public sealed class Canal : Entity, IAudited
{
    private Canal()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public CanalLevel Level { get; private set; }
    public Guid? ParentId { get; private set; }
    public CanalBank Bank { get; private set; }
    public decimal? LengthKm { get; private set; }
    public decimal? CommandAreaHa { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Canal Create(Guid companyId, string code, string name, CanalLevel level, Canal? parent, CanalBank bank, decimal? lengthKm, decimal? commandAreaHa)
    {
        var canal = new Canal { CompanyId = companyId };
        canal.Update(code, name, level, parent, bank, lengthKm, commandAreaHa, true);
        return canal;
    }

    public void Update(string code, string name, CanalLevel level, Canal? parent, CanalBank bank, decimal? lengthKm, decimal? commandAreaHa, bool isActive)
    {
        if (parent is not null)
        {
            if (parent.CompanyId != CompanyId || parent.Id == Id)
            {
                throw new DomainException("sugar.canal_parent", "Choose another canal of this company that feeds it.");
            }

            if (parent.Level >= level)
            {
                throw new DomainException("sugar.canal_parent", $"{parent.Code} is a {parent.Level} canal: it can only feed a canal below it.");
            }
        }

        if (lengthKm is < 0m or > 1000m || commandAreaHa is < 0m or > 100000m)
        {
            throw new DomainException("sugar.canal_size", "Give the length in km and the area it commands in hectares (0 or more).");
        }

        Code = Text.Code(code, "sugar.canal_code", "Give the canal a code.");
        Name = Text.Required(name, 140, "sugar.canal_name", "Give the canal a name.");
        Level = level;
        ParentId = parent?.Id;
        Bank = bank;
        LengthKm = lengthKm is { } l ? Math.Round(l, 3, MidpointRounding.AwayFromZero) : null;
        CommandAreaHa = commandAreaHa is { } a ? Math.Round(a, 2, MidpointRounding.AwayFromZero) : null;
        IsActive = isActive;
    }
}

/// <summary>One spell of water on the field: the day, from and to, and the hectares it watered.</summary>
public sealed record IrrigationLine(DateOnly Date, TimeOnly Start, TimeOnly End, decimal AreaHa)
{
    public decimal Hours => Math.Round((decimal)(End - Start).TotalHours, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// An irrigation of a field (docs/modules/sugar.md, "Irrigation"): the round of water across the field, over one day or a few, each spell with its hours and the
/// area it watered. The last one before harvest is what the dry list counts from.
/// </summary>
public sealed class IrrigationRecord : DocumentBase
{
    /// <summary>A round of water across a field is done in at most two weeks.</summary>
    public const int MaxDays = 14;

    private List<IrrigationLine> _lines = [];

    private IrrigationRecord()
    {
        FieldNumber = string.Empty;
    }

    private IrrigationRecord(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        FieldNumber = string.Empty;
    }

    public override string DocumentType => "Irrigation Record";

    public Guid FieldId { get; private set; }
    public string FieldNumber { get; private set; }
    public Guid SectionId { get; private set; }
    public Guid? CanalId { get; private set; }

    /// <summary>The crop watered; none when a bare field is watered before planting.</summary>
    public Guid? CropId { get; private set; }

    public IrrigationMethod Method { get; private set; }
    public string? Irrigator { get; private set; }
    public string? Remark { get; private set; }
    public IReadOnlyList<IrrigationLine> Lines => _lines;

    public DateOnly LastDate => _lines.Count == 0 ? PostingDate : _lines.Max(l => l.Date);
    public decimal AreaHa => _lines.Sum(l => l.AreaHa);
    public decimal Hours => _lines.Sum(l => l.Hours);

    public static IrrigationRecord Create(CaneField field, IReadOnlyList<IrrigationLine> lines, string? irrigator, string? remark)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(lines);
        if (!field.IsActive)
        {
            throw new DomainException("sugar.field_inactive", $"Field {field.Number} is not in use.");
        }

        if (field.Irrigation == IrrigationMethod.Rainfed)
        {
            throw new DomainException("sugar.rainfed", $"Field {field.Number} is rain-fed: it is not irrigated.");
        }

        if (lines.Count == 0)
        {
            throw new DomainException("sugar.irrigation_lines", "Give the day, the hours and the area watered.");
        }

        var ordered = lines.Select(l => l with { AreaHa = Math.Round(l.AreaHa, 2, MidpointRounding.AwayFromZero) }).OrderBy(l => l.Date).ThenBy(l => l.Start).ToList();
        if (ordered.Any(l => l.End <= l.Start))
        {
            throw new DomainException("sugar.irrigation_times", "Each spell of water ends after it starts, on the same day.");
        }

        if (ordered.Any(l => l.AreaHa <= 0m))
        {
            throw new DomainException("sugar.irrigation_area", "Give the hectares each spell watered.");
        }

        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].Date == ordered[i - 1].Date && ordered[i].Start < ordered[i - 1].End)
            {
                throw new DomainException("sugar.irrigation_times", $"Two spells on {ordered[i].Date:yyyy-MM-dd} overlap.");
            }
        }

        var first = ordered[0].Date;
        if (ordered[^1].Date.DayNumber - first.DayNumber >= MaxDays)
        {
            throw new DomainException("sugar.irrigation_days", $"A round of water is done in at most {MaxDays} days: record the next round on its own.");
        }

        var area = ordered.Sum(l => l.AreaHa);
        if (area > field.NetHa)
        {
            throw new DomainException("sugar.irrigation_area", $"{area:0.##} ha is more than the {field.NetHa:0.##} ha of field {field.Number}: record the next round on its own.");
        }

        var crop = field.CropOn(first);
        return new IrrigationRecord(field.CompanyId, first)
        {
            FieldId = field.Id, FieldNumber = field.Number, SectionId = field.SectionId, CanalId = field.CanalId, CropId = crop?.Id, Method = field.Irrigation,
            Irrigator = Text.Optional(irrigator, 140), Remark = Text.Optional(remark, 300), _lines = ordered,
        };
    }
}

/// <summary>Where a crop stands against drying off before its harvest.</summary>
public enum DryOffStatus
{
    /// <summary>Drying off starts within the days looked ahead.</summary>
    Due,

    /// <summary>Drying off has started and no water has been given since.</summary>
    DryingOff,

    /// <summary>Water was given after drying off should have started.</summary>
    IrrigatedAfterDryOff,

    /// <summary>The harvest is due and the crop is not cut.</summary>
    HarvestDue,
}

// ============================================================ field observations

public enum ObservationKind
{
    YieldEstimate,
    Growth,
    Weather,
    SoilMoisture,
    Smut,
}

public enum MoistureCondition
{
    Dry,
    Moist,
    Wet,
}

/// <summary>A rain gauge or weather station of the estate.</summary>
public sealed class WeatherStation : Entity, IAudited
{
    private WeatherStation()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public Guid? FieldId { get; private set; }
    public decimal? Latitude { get; private set; }
    public decimal? Longitude { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static WeatherStation Create(Guid companyId, string code, string name, Guid? fieldId, decimal? latitude, decimal? longitude)
    {
        var station = new WeatherStation { CompanyId = companyId };
        station.Update(code, name, fieldId, latitude, longitude, true);
        return station;
    }

    public void Update(string code, string name, Guid? fieldId, decimal? latitude, decimal? longitude, bool isActive)
    {
        if (latitude is < -90m or > 90m || longitude is < -180m or > 180m)
        {
            throw new DomainException("sugar.station_location", "Give the latitude and longitude in degrees.");
        }

        Code = Text.Code(code, "sugar.station_code", "Give the station a code.");
        Name = Text.Required(name, 140, "sugar.station_name", "Give the station a name.");
        FieldId = fieldId;
        Latitude = latitude is { } lat ? Math.Round(lat, 6, MidpointRounding.AwayFromZero) : null;
        Longitude = longitude is { } lon ? Math.Round(lon, 6, MidpointRounding.AwayFromZero) : null;
        IsActive = isActive;
    }
}

/// <summary>Stalks counted and weighed along rows of a sample: the yield it gives is stalks × weight over the area sampled.</summary>
public sealed record YieldSample(decimal RowSpacingM, decimal SampleLengthM, int Rows, int StalkCount, decimal StalkWeightKg);

/// <summary>A picket measured in the field: the height of the cane and the stalks at it.</summary>
public sealed record GrowthPicket(int Number, decimal HeightCm, int? Stalks);

public sealed record GrowthReading(IReadOnlyList<GrowthPicket> Pickets, decimal? StandardHeightCm);

public sealed record WeatherReading(decimal? RainfallMm, decimal? TempMaxC, decimal? TempMinC, decimal? HumidityPercent, decimal? EvaporationMm, decimal? WindKmh);

public sealed record MoistureReading(decimal DepthCm, MoistureCondition Condition, decimal? MoisturePercent);

public sealed record SmutReading(decimal AreaInspectedHa, int StoolsUprooted, int WhipsUprooted, int? Labourers);

/// <summary>What an observation is made of: its kind, and the reading of that kind.</summary>
public sealed record ObservationDetails(ObservationKind Kind, DateOnly Date, string? ObservedBy, string? Remark, YieldSample? Yield = null, GrowthReading? Growth = null,
    WeatherReading? Weather = null, MoistureReading? Moisture = null, SmutReading? Smut = null);

/// <summary>
/// A field observation (docs/modules/sugar.md, "Field observations"): a yield estimate from a sample, the growth at the pickets, the day's weather at a station,
/// soil moisture from the drill, or a smut inspection. Not a document: corrected or deleted, with its history.
/// </summary>
public sealed class FieldObservation : Entity, IAudited
{
    private List<GrowthPicket> _pickets = [];

    private FieldObservation()
    {
    }

    public Guid CompanyId { get; private init; }
    public ObservationKind Kind { get; private set; }
    public DateOnly Date { get; private set; }
    public Guid? FieldId { get; private set; }
    public string? FieldNumber { get; private set; }
    public Guid? CropId { get; private set; }
    public Guid? StationId { get; private set; }
    public string? StationCode { get; private set; }
    public string? ObservedBy { get; private set; }
    public string? Remark { get; private set; }

    public decimal? RowSpacingM { get; private set; }
    public decimal? SampleLengthM { get; private set; }
    public int? SampleRows { get; private set; }
    public int? StalkCount { get; private set; }
    public decimal? StalkWeightKg { get; private set; }

    public IReadOnlyList<GrowthPicket> Pickets => _pickets;
    public decimal? StandardHeightCm { get; private set; }

    public decimal? RainfallMm { get; private set; }
    public decimal? TempMaxC { get; private set; }
    public decimal? TempMinC { get; private set; }
    public decimal? HumidityPercent { get; private set; }
    public decimal? EvaporationMm { get; private set; }
    public decimal? WindKmh { get; private set; }

    public decimal? DepthCm { get; private set; }
    public MoistureCondition? Moisture { get; private set; }
    public decimal? MoisturePercent { get; private set; }

    public decimal? AreaInspectedHa { get; private set; }
    public int? StoolsUprooted { get; private set; }
    public int? WhipsUprooted { get; private set; }
    public int? Labourers { get; private set; }

    /// <summary>Tonnes of cane a hectare from the sample: kg of cane over the m² sampled, × 10.</summary>
    public decimal? Tch => Kind == ObservationKind.YieldEstimate && RowSpacingM * SampleLengthM * SampleRows is > 0m and var m2
        ? Math.Round(StalkCount!.Value * StalkWeightKg!.Value / m2 * 10m, 2, MidpointRounding.AwayFromZero)
        : null;

    /// <summary>Stalks in a hectare from the sample.</summary>
    public decimal? StalksPerHa => Kind == ObservationKind.YieldEstimate && RowSpacingM * SampleLengthM * SampleRows is > 0m and var m2
        ? Math.Round(StalkCount!.Value / m2 * 10000m, 0, MidpointRounding.AwayFromZero)
        : null;

    public decimal? AverageHeightCm => _pickets.Count == 0 ? null : Math.Round(_pickets.Average(p => p.HeightCm), 1, MidpointRounding.AwayFromZero);

    public decimal? AverageStalks => _pickets.Any(p => p.Stalks is not null)
        ? Math.Round((decimal)_pickets.Where(p => p.Stalks is not null).Average(p => p.Stalks!.Value), 1, MidpointRounding.AwayFromZero)
        : null;

    public decimal? WhipsPerHa => AreaInspectedHa is > 0m and var a ? Math.Round(WhipsUprooted!.Value / a, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>A new observation. A field's observation is made on its crop of that day; the weather is at a station.</summary>
    public static FieldObservation Create(Guid companyId, ObservationDetails details, CaneField? field, WeatherStation? station)
    {
        var observation = new FieldObservation { CompanyId = companyId };
        observation.Update(details, field, station);
        return observation;
    }

    public void Update(ObservationDetails d, CaneField? field, WeatherStation? station)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (Date != default && d.Kind != Kind)
        {
            throw new DomainException("sugar.observation_kind", "An observation keeps its kind: delete it and record another.");
        }

        if ((field is not null && field.CompanyId != CompanyId) || (station is not null && station.CompanyId != CompanyId))
        {
            throw new DomainException("sugar.observation_place", "Choose a field and station of this company.");
        }

        Crop? crop = null;
        if (d.Kind == ObservationKind.Weather)
        {
            if (station is null && field is null)
            {
                throw new DomainException("sugar.observation_place", "Say where the weather was read: the station, or the field.");
            }
        }
        else
        {
            if (field is null)
            {
                throw new DomainException("sugar.observation_place", "Choose the field observed.");
            }

            crop = field.CropOn(d.Date);
            if (crop is null && d.Kind is ObservationKind.YieldEstimate or ObservationKind.Growth or ObservationKind.Smut)
            {
                throw new DomainException("sugar.no_crop", $"Field {field.Number} had no crop on {d.Date:yyyy-MM-dd}.");
            }
        }

        Clear();
        Kind = d.Kind;
        Date = d.Date;
        FieldId = field?.Id;
        FieldNumber = field?.Number;
        CropId = crop?.Id;
        StationId = d.Kind == ObservationKind.Weather ? station?.Id : null;
        StationCode = d.Kind == ObservationKind.Weather ? station?.Code : null;
        ObservedBy = Text.Optional(d.ObservedBy, 140);
        Remark = Text.Optional(d.Remark, 300);
        switch (d.Kind)
        {
            case ObservationKind.YieldEstimate:
                SetYield(d.Yield ?? throw new DomainException("sugar.observation", "Give the sample: row spacing, length, rows, stalks and their weight."));
                break;
            case ObservationKind.Growth:
                SetGrowth(d.Growth ?? throw new DomainException("sugar.observation", "Give the height at each picket."));
                break;
            case ObservationKind.Weather:
                SetWeather(d.Weather ?? throw new DomainException("sugar.observation", "Give the rainfall, the temperatures or the other readings."));
                break;
            case ObservationKind.SoilMoisture:
                SetMoisture(d.Moisture ?? throw new DomainException("sugar.observation", "Give the depth drilled and the moisture found."));
                break;
            case ObservationKind.Smut:
                SetSmut(d.Smut ?? throw new DomainException("sugar.observation", "Give the area inspected and the whips and stools uprooted."));
                break;
        }
    }

    private void Clear()
    {
        RowSpacingM = SampleLengthM = StalkWeightKg = StandardHeightCm = RainfallMm = TempMaxC = TempMinC = HumidityPercent = EvaporationMm = WindKmh = null;
        DepthCm = MoisturePercent = AreaInspectedHa = null;
        SampleRows = StalkCount = StoolsUprooted = WhipsUprooted = Labourers = null;
        Moisture = null;
        _pickets = [];
    }

    private void SetYield(YieldSample y)
    {
        if (y.RowSpacingM is <= 0m or > 5m || y.SampleLengthM is <= 0m or > 1000m || y.Rows is < 1 or > 100)
        {
            throw new DomainException("sugar.yield_sample", "Give the row spacing (up to 5 m), the length sampled and the rows (1 or more).");
        }

        if (y.StalkCount is < 1 or > 100000 || y.StalkWeightKg is <= 0m or > 20m)
        {
            throw new DomainException("sugar.yield_sample", "Give the stalks counted and the average weight of a stalk in kg (up to 20).");
        }

        RowSpacingM = Math.Round(y.RowSpacingM, 3, MidpointRounding.AwayFromZero);
        SampleLengthM = Math.Round(y.SampleLengthM, 2, MidpointRounding.AwayFromZero);
        SampleRows = y.Rows;
        StalkCount = y.StalkCount;
        StalkWeightKg = Math.Round(y.StalkWeightKg, 3, MidpointRounding.AwayFromZero);
    }

    private void SetGrowth(GrowthReading g)
    {
        ArgumentNullException.ThrowIfNull(g.Pickets);
        if (g.Pickets.Count == 0)
        {
            throw new DomainException("sugar.growth", "Give the height at one picket at least.");
        }

        if (g.Pickets.Any(p => p.HeightCm is < 0m or > 800m || p.Stalks is < 0 or > 1000) || g.StandardHeightCm is < 0m or > 800m)
        {
            throw new DomainException("sugar.growth", "Give heights in cm, up to 800, and the stalks counted (0 or more).");
        }

        if (g.Pickets.GroupBy(p => p.Number).Any(x => x.Count() > 1))
        {
            throw new DomainException("sugar.growth", "Each picket is measured once.");
        }

        _pickets = g.Pickets.OrderBy(p => p.Number).Select(p => p with { HeightCm = Math.Round(p.HeightCm, 1, MidpointRounding.AwayFromZero) }).ToList();
        StandardHeightCm = g.StandardHeightCm;
    }

    private void SetWeather(WeatherReading w)
    {
        if (w.RainfallMm is null && w.TempMaxC is null && w.TempMinC is null && w.HumidityPercent is null && w.EvaporationMm is null && w.WindKmh is null)
        {
            throw new DomainException("sugar.weather", "Give at least one reading.");
        }

        if (w.RainfallMm is < 0m or > 500m || w.EvaporationMm is < 0m or > 50m || w.WindKmh is < 0m or > 200m || w.HumidityPercent is < 0m or > 100m
            || w.TempMaxC is < -10m or > 60m || w.TempMinC is < -10m or > 60m || w.TempMinC > w.TempMaxC)
        {
            throw new DomainException("sugar.weather", "The readings are out of range: rainfall and evaporation in mm, humidity in %, the lowest temperature not above the highest.");
        }

        RainfallMm = w.RainfallMm;
        TempMaxC = w.TempMaxC;
        TempMinC = w.TempMinC;
        HumidityPercent = w.HumidityPercent;
        EvaporationMm = w.EvaporationMm;
        WindKmh = w.WindKmh;
    }

    private void SetMoisture(MoistureReading m)
    {
        if (m.DepthCm is <= 0m or > 500m || m.MoisturePercent is < 0m or > 100m)
        {
            throw new DomainException("sugar.moisture", "Give the depth drilled in cm and the moisture in % (0 to 100).");
        }

        DepthCm = m.DepthCm;
        Moisture = m.Condition;
        MoisturePercent = m.MoisturePercent;
    }

    private void SetSmut(SmutReading s)
    {
        if (s.AreaInspectedHa is <= 0m or > 2000m || s.StoolsUprooted < 0 || s.WhipsUprooted < 0 || s.Labourers is < 0)
        {
            throw new DomainException("sugar.smut", "Give the hectares inspected and the stools and whips uprooted (0 or more).");
        }

        AreaInspectedHa = Math.Round(s.AreaInspectedHa, 2, MidpointRounding.AwayFromZero);
        StoolsUprooted = s.StoolsUprooted;
        WhipsUprooted = s.WhipsUprooted;
        Labourers = s.Labourers;
    }
}

// ============================================================ the estate step's records

public interface ISugarEstateRepository
{
    Task<IReadOnlyList<OperationProcedure>> ProceduresAsync(Guid companyId, CancellationToken cancellationToken);
    Task<OperationProcedure?> GetProcedureAsync(Guid id, CancellationToken cancellationToken);
    void Add(OperationProcedure procedure);

    Task<IReadOnlyList<MachineRate>> MachineRatesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<MachineRate?> GetMachineRateAsync(Guid id, CancellationToken cancellationToken);
    void Add(MachineRate rate);

    Task<MachineDowntime?> GetDowntimeAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<MachineDowntime>> DowntimeAsync(Guid companyId, Guid? machineId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    void Add(MachineDowntime downtime);

    Task<IReadOnlyList<Canal>> CanalsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<Canal?> GetCanalAsync(Guid id, CancellationToken cancellationToken);
    void Add(Canal canal);

    Task<IrrigationRecord?> GetIrrigationAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<IrrigationRecord>> IrrigationsAsync(Guid companyId, Guid? fieldId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    void Add(IrrigationRecord record);

    Task<IReadOnlyList<WeatherStation>> StationsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<WeatherStation?> GetStationAsync(Guid id, CancellationToken cancellationToken);
    void Add(WeatherStation station);

    Task<FieldObservation?> GetObservationAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<FieldObservation>> ObservationsAsync(Guid companyId, ObservationKind? kind, Guid? fieldId, DateOnly? from, DateOnly? to,
        CancellationToken cancellationToken);
    void Add(FieldObservation observation);
    void Remove(FieldObservation observation);

    /// <summary>Whether a code is taken by another procedure, canal or station of the company.</summary>
    Task<bool> CodeTakenAsync<T>(Guid companyId, string code, Guid? exceptId, CancellationToken cancellationToken)
        where T : Entity;
}
