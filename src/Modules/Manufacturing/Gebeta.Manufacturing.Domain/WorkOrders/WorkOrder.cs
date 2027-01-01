using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Domain.WorkOrders;

/// <summary>A material the work order needs (the BOM's quantity scaled to the order), its estimated rate when the order was made, and what was used.</summary>
public sealed record WorkOrderMaterial(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal RequiredQty, decimal Rate, decimal UsedQty);

/// <summary>A by-product or scrap of the order, per unit made, valued at <see cref="Rate"/> (from the BOM).</summary>
public sealed record WorkOrderOutput(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal QtyPerUnit, string Kind, decimal Rate);

/// <summary>
/// Something posted for the order: materials issued, what was made received, operating cost absorbed, or the variance on closing. Operating cost absorbed is
/// recorded per account it was credited to (<paramref name="AccountCode"/> null: Manufacturing Overhead Absorbed) and cost centre.
/// </summary>
public sealed record WorkOrderMovement(string Kind, string Number, DateOnly Date, decimal Value, Guid? EntryId, string? AccountCode = null, Guid? CostCenterId = null);

/// <summary>An operation of the order: <see cref="MinutesPerUnit"/> per unit made, on a workstation with <see cref="Machines"/> machines side by side.</summary>
public sealed record WorkOrderOperation(int Sequence, string Name, Guid WorkstationId, string WorkstationCode, int Machines, decimal MinutesPerUnit)
{
    public decimal PlannedMinutes(decimal quantity) => Math.Round(MinutesPerUnit * quantity, 2);
}

public enum WorkOrderState
{
    Draft,
    NotStarted,
    InProcess,
    Completed,
    Stopped,
    Cancelled,
}

/// <summary>
/// An order to make <see cref="Quantity"/> of an item by a BOM, keeping the BOM version it was made from (docs/modules/manufacturing.md). Submitting it
/// creates the job cards. Until Stock is plugged in, what was made and the materials used are recorded on the order itself.
/// </summary>
public sealed class WorkOrder : DocumentBase
{
    private List<WorkOrderMaterial> _materials = [];
    private List<WorkOrderOperation> _operations = [];
    private List<WorkOrderOutput> _outputs = [];
    private List<WorkOrderMovement> _movements = [];

    private WorkOrder()
    {
        ItemCode = string.Empty;
        ItemName = string.Empty;
        Uom = string.Empty;
        BomName = string.Empty;
    }

    private WorkOrder(Guid companyId, DateOnly plannedStart) : base(companyId, plannedStart)
    {
        ItemCode = string.Empty;
        ItemName = string.Empty;
        Uom = string.Empty;
        BomName = string.Empty;
    }

    public override string DocumentType => "Work Order";

    public Guid ItemId { get; private set; }
    public string ItemCode { get; private set; }
    public string ItemName { get; private set; }
    public string Uom { get; private set; }
    public Guid BomId { get; private set; }
    public string BomName { get; private set; }
    public decimal Quantity { get; private set; }

    /// <summary>The BOM's cost per unit when the order was made: the plan to compare with.</summary>
    public decimal PlannedUnitCost { get; private set; }

    public decimal ProducedQty { get; private set; }
    public bool IsStopped { get; private set; }
    public bool IsClosed { get; private set; }
    public string? Remark { get; private set; }
    public IReadOnlyList<WorkOrderMaterial> Materials => _materials;
    public IReadOnlyList<WorkOrderOperation> Operations => _operations;
    public IReadOnlyList<WorkOrderOutput> Outputs => _outputs;
    public IReadOnlyList<WorkOrderMovement> Movements => _movements;

    /// <summary>With Stock: what the materials issued cost, operating cost absorbed, what was made, and the variance written off on closing.</summary>
    public decimal IssuedValue { get; private set; }

    public decimal AbsorbedOperatingCost { get; private set; }
    public decimal ReceivedValue { get; private set; }
    public decimal VarianceValue { get; private set; }

    /// <summary>What is in work in progress for this order now.</summary>
    public decimal WipBalance => IssuedValue + AbsorbedOperatingCost - ReceivedValue - VarianceValue;

    public static WorkOrder Create(Guid companyId, DateOnly plannedStart, Guid itemId, string itemCode, string itemName, string uom, Guid bomId, string bomName,
        decimal bomQuantity, decimal quantity, decimal plannedUnitCost, IReadOnlyList<(Guid ItemId, string Code, string Name, string Uom, decimal Qty, decimal Rate)> bomMaterials,
        IReadOnlyList<(int Sequence, string Name, Guid WorkstationId, string WorkstationCode, int Machines, decimal Minutes)> bomOperations, string? remark,
        IReadOnlyList<(Guid ItemId, string Code, string Name, string Uom, decimal Qty, string Kind, decimal Rate)>? bomOutputs = null)
    {
        ArgumentNullException.ThrowIfNull(bomMaterials);
        ArgumentNullException.ThrowIfNull(bomOperations);
        if (bomQuantity <= 0m)
        {
            throw new DomainException("manufacturing.wo_bom", "The BOM has no quantity.");
        }

        var order = new WorkOrder(companyId, plannedStart)
        {
            ItemId = itemId, ItemCode = itemCode, ItemName = itemName, Uom = uom, BomId = bomId, BomName = bomName, PlannedUnitCost = plannedUnitCost,
        };
        order._operations = bomOperations.Select(o => new WorkOrderOperation(o.Sequence, o.Name, o.WorkstationId, o.WorkstationCode, Math.Max(1, o.Machines),
            o.Minutes / bomQuantity)).ToList();
        order._materials = bomMaterials.Select(m => new WorkOrderMaterial(m.ItemId, m.Code, m.Name, m.Uom, m.Qty / bomQuantity, m.Rate, 0m)).ToList(); // per unit until scaled
        order._outputs = (bomOutputs ?? []).Select(o => new WorkOrderOutput(o.ItemId, o.Code, o.Name, o.Uom, o.Qty / bomQuantity, o.Kind, o.Rate)).ToList();
        order.SetQuantity(quantity, plannedStart, remark);
        return order;
    }

    /// <summary>Changes a draft's quantity, planned start and remark; the materials follow the quantity.</summary>
    public void SetQuantity(decimal quantity, DateOnly plannedStart, string? remark)
    {
        EnsureDraft();
        if (quantity <= 0m || decimal.Round(quantity, 3) != quantity)
        {
            throw new DomainException("manufacturing.wo_quantity", "The quantity to make must be above zero, with at most three decimals.");
        }

        var perUnit = Quantity == 0m ? 1m : Quantity; // materials are kept per unit until the first quantity is set
        _materials = _materials.Select(m => m with { RequiredQty = Math.Round(m.RequiredQty / perUnit * quantity, 6) }).ToList();
        Quantity = quantity;
        ChangePostingDate(plannedStart);
        Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
    }

    public WorkOrderState State => DocStatus switch
    {
        DocStatus.Draft => WorkOrderState.Draft,
        DocStatus.Cancelled => WorkOrderState.Cancelled,
        _ when IsClosed || ProducedQty >= Quantity => WorkOrderState.Completed,
        _ when IsStopped => WorkOrderState.Stopped,
        _ when ProducedQty > 0m || _materials.Any(m => m.UsedQty > 0m) || Started => WorkOrderState.InProcess,
        _ => WorkOrderState.NotStarted,
    };

    /// <summary>Set when time is first logged on one of its job cards.</summary>
    public bool Started { get; private set; }

    public void MarkStarted()
    {
        EnsureRunning();
        Started = true;
    }

    /// <summary>Records <paramref name="qty"/> more made (until Stock records it with the manufacture entry); never beyond the order.</summary>
    public void RecordProduction(decimal qty)
    {
        EnsureRunning();
        if (qty <= 0m || ProducedQty + qty > Quantity)
        {
            throw new DomainException("manufacturing.wo_produced", $"{Name}: the quantity made must be above zero and, in all, at most {Quantity} {Uom} ({ProducedQty} made so far).");
        }

        ProducedQty += qty;
    }

    /// <summary>Sets what was used of each material (the whole amount so far, not an addition).</summary>
    public void RecordMaterialsUsed(IReadOnlyDictionary<Guid, decimal> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        EnsureRunning();
        if (used.Keys.Any(i => _materials.All(m => m.ItemId != i)) || used.Values.Any(q => q < 0m))
        {
            throw new DomainException("manufacturing.wo_used", "Materials used must be the order's own, and not below zero.");
        }

        _materials = _materials.Select(m => used.TryGetValue(m.ItemId, out var q) ? m with { UsedQty = q } : m).ToList();
    }

    /// <summary>Materials issued from stock into work in progress (with Stock): the quantities count as used, at the value Stock gave them.</summary>
    public void RecordIssue(IReadOnlyDictionary<Guid, decimal> quantities, WorkOrderMovement movement)
    {
        ArgumentNullException.ThrowIfNull(quantities);
        ArgumentNullException.ThrowIfNull(movement);
        EnsureRunning();
        if (quantities.Count == 0 || quantities.Keys.Any(i => _materials.All(m => m.ItemId != i)) || quantities.Values.Any(q => q <= 0m))
        {
            throw new DomainException("manufacturing.wo_issue", "Issue the order's own materials, each with a quantity above zero.");
        }

        _materials = _materials.Select(m => quantities.TryGetValue(m.ItemId, out var q) ? m with { UsedQty = m.UsedQty + q } : m).ToList();
        IssuedValue += movement.Value;
        _movements = [.. _movements, movement];
    }

    /// <summary>Operating cost from the job cards taken into work in progress.</summary>
    public void AbsorbOperatingCost(WorkOrderMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        AbsorbedOperatingCost += movement.Value;
        _movements = [.. _movements, movement];
    }

    /// <summary>
    /// What <paramref name="qty"/> made takes out of work in progress: its share of the balance by quantity still to make, or all of it for the last of the
    /// order. The by-products made with it come out at their rates first; the main product takes the rest.
    /// </summary>
    public (decimal MainValue, IReadOnlyList<(WorkOrderOutput Output, decimal Qty, decimal Value)> Outputs) ProductionValue(decimal qty)
    {
        EnsureRunning();
        if (qty <= 0m || decimal.Round(qty, 3) != qty || ProducedQty + qty > Quantity)
        {
            throw new DomainException("manufacturing.wo_produced", $"{Name}: the quantity made must be above zero and, in all, at most {Quantity} {Uom} ({ProducedQty} made so far).");
        }

        var last = ProducedQty + qty == Quantity;
        var share = last ? WipBalance : Rounding.ToCurrency(WipBalance * qty / (Quantity - ProducedQty));
        var outputs = _outputs.Select(o => (o, Math.Round(o.QtyPerUnit * qty, 3), Rounding.ToCurrency(Math.Round(o.QtyPerUnit * qty, 3) * o.Rate)))
            .Where(x => x.Item2 > 0m).ToList();
        return (Math.Max(0m, share - outputs.Sum(x => x.Item3)), outputs);
    }

    /// <summary>What was made received into stock out of work in progress.</summary>
    public void RecordReceipt(decimal qty, WorkOrderMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        EnsureRunning();
        if (qty <= 0m || ProducedQty + qty > Quantity)
        {
            throw new DomainException("manufacturing.wo_produced", $"{Name}: at most {Quantity - ProducedQty} {Uom} more can be made.");
        }

        ProducedQty += qty;
        ReceivedValue += movement.Value;
        _movements = [.. _movements, movement];
    }

    /// <summary>
    /// Brings the order's figures to what Stock says its entries are worth now (an earlier movement may have repriced the materials), and writes off what is
    /// left in work in progress as the variance. Called when the order closes or is completed.
    /// </summary>
    public decimal SettleVariance(decimal issuedNow, decimal receivedNow, string number, DateOnly date)
    {
        (IssuedValue, ReceivedValue) = (issuedNow, receivedNow);
        var variance = WipBalance;
        if (variance != 0m)
        {
            VarianceValue += variance;
            _movements = [.. _movements, new WorkOrderMovement("Variance", number, date, variance, null)];
        }

        return variance;
    }

    public void Stop()
    {
        EnsureRunning();
        IsStopped = true;
    }

    public void Resume()
    {
        if (DocStatus != DocStatus.Submitted || !IsStopped)
        {
            throw new DomainException("manufacturing.wo_resume", "Only a stopped work order can be resumed.");
        }

        IsStopped = false;
    }

    /// <summary>Finishes the order with less made than planned (the rest will not be made).</summary>
    public void Close()
    {
        if (DocStatus != DocStatus.Submitted || IsClosed)
        {
            throw new DomainException("manufacturing.wo_close", "Only a submitted, open work order can be closed.");
        }

        IsClosed = true;
    }

    protected override void OnCancel()
    {
        if (ProducedQty > 0m || Started || _materials.Any(m => m.UsedQty > 0m))
        {
            throw new DomainException("manufacturing.wo_cancel", $"{Name} has work recorded on it; close it instead of cancelling.");
        }
    }

    private void EnsureRunning()
    {
        if (DocStatus != DocStatus.Submitted || IsClosed || ProducedQty >= Quantity)
        {
            throw new DomainException("manufacturing.wo_not_running", $"{Name ?? "The work order"} is not open for work.");
        }

        if (IsStopped)
        {
            throw new DomainException("manufacturing.wo_stopped", $"{Name} is stopped; resume it first.");
        }
    }

    /// <summary>The job cards to create on submit: one plan per machine for each operation (see <see cref="JobCardPlan"/>).</summary>
    public IReadOnlyList<(WorkOrderOperation Operation, decimal ForQty, decimal PlannedMinutes)> PlanJobCards() =>
        _operations.SelectMany(o => JobCardPlan.Split(Quantity, o.Machines).Select(q => (o, q, Math.Round(o.MinutesPerUnit * q, 2)))).ToList();
}

/// <summary>
/// How an operation's quantity is shared among the parallel machines of its workstation. Each job card's time is the time per unit × the quantity that card
/// makes: the work is split among the machines, the time per unit never is. (In the system this replaces, the time was divided by the number of machines a
/// second time when the cards were made; docs/modules/manufacturing.md keeps that as a test.)
/// </summary>
public static class JobCardPlan
{
    public static IReadOnlyList<decimal> Split(decimal quantity, int machines)
    {
        var cards = quantity < 1m ? 1 : (int)Math.Min(Math.Max(1, machines), Math.Ceiling(quantity));
        var each = Math.Floor(quantity / cards * 1000m) / 1000m;
        var split = Enumerable.Repeat(each, cards).ToList();
        split[^1] = quantity - each * (cards - 1);
        return split;
    }
}

public enum JobCardStatus
{
    Open,
    InProgress,
    Completed,
    Cancelled,
}

/// <summary>Time on a job card: who (an employee, or a name), from when to when, and how much they finished.</summary>
public sealed record JobCardTimeLog(Guid? EmployeeId, string Operator, DateTimeOffset From, DateTimeOffset To, decimal CompletedQty)
{
    public decimal Minutes => Math.Round((decimal)(To - From).TotalMinutes, 2);
}

/// <summary>The work of one operation of a work order on one machine of its workstation, and the time logged against it.</summary>
public sealed class JobCard : Entity, IAudited
{
    private List<JobCardTimeLog> _timeLogs = [];

    private JobCard()
    {
        Name = string.Empty;
        WorkOrderName = string.Empty;
        OperationName = string.Empty;
        WorkstationCode = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public Guid WorkOrderId { get; private set; }
    public string WorkOrderName { get; private set; }
    public int Sequence { get; private set; }
    public string OperationName { get; private set; }
    public Guid WorkstationId { get; private set; }
    public string WorkstationCode { get; private set; }

    /// <summary>Which of the workstation's machines (1, 2, …) this card is for.</summary>
    public int Machine { get; private set; }

    public decimal ForQty { get; private set; }
    public decimal PlannedMinutes { get; private set; }
    public JobCardStatus Status { get; private set; }
    public IReadOnlyList<JobCardTimeLog> TimeLogs => _timeLogs;

    public decimal ActualMinutes => _timeLogs.Sum(l => l.Minutes);
    public decimal CompletedQty => _timeLogs.Sum(l => l.CompletedQty);

    public static JobCard Create(Guid companyId, string name, Guid workOrderId, string workOrderName, WorkOrderOperation operation, int machine, decimal forQty, decimal plannedMinutes)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return new JobCard
        {
            CompanyId = companyId, Name = name, WorkOrderId = workOrderId, WorkOrderName = workOrderName, Sequence = operation.Sequence, OperationName = operation.Name,
            WorkstationId = operation.WorkstationId, WorkstationCode = operation.WorkstationCode, Machine = machine, ForQty = forQty, PlannedMinutes = plannedMinutes,
            Status = JobCardStatus.Open,
        };
    }

    /// <summary>Adds time. The same operator cannot be on this card twice at once, and the card cannot finish more than it is for.</summary>
    public void Log(JobCardTimeLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (Status is JobCardStatus.Completed or JobCardStatus.Cancelled)
        {
            throw new DomainException("manufacturing.jc_closed", $"{Name} is {Status.ToString().ToLowerInvariant()}.");
        }

        if (log.To <= log.From || log.To - log.From > TimeSpan.FromHours(24))
        {
            throw new DomainException("manufacturing.jc_time", "A time log ends after it starts, and lasts at most 24 hours (one entry per shift).");
        }

        if (string.IsNullOrWhiteSpace(log.Operator) || log.CompletedQty < 0m)
        {
            throw new DomainException("manufacturing.jc_log", "A time log needs the operator, and a completed quantity not below zero.");
        }

        if (_timeLogs.Any(l => SameOperator(l, log) && l.From < log.To && log.From < l.To))
        {
            throw new DomainException("manufacturing.jc_overlap", $"{log.Operator} already has time on {Name} in that period.");
        }

        if (CompletedQty + log.CompletedQty > ForQty)
        {
            throw new DomainException("manufacturing.jc_qty", $"{Name} is for {ForQty}; {CompletedQty} is already completed.");
        }

        _timeLogs = [.. _timeLogs, log with { Operator = log.Operator.Trim() }];
        Status = CompletedQty >= ForQty ? JobCardStatus.Completed : JobCardStatus.InProgress;
    }

    /// <summary>Finishes the card with what was logged (less than planned, when the order is closed short).</summary>
    public void Complete()
    {
        if (Status != JobCardStatus.InProgress)
        {
            throw new DomainException("manufacturing.jc_complete", $"{Name}: only a card with time logged and not yet completed can be completed.");
        }

        Status = JobCardStatus.Completed;
    }

    public void Cancel() => Status = JobCardStatus.Cancelled;

    private static bool SameOperator(JobCardTimeLog a, JobCardTimeLog b) =>
        a.EmployeeId is { } x && b.EmployeeId is { } y ? x == y : string.Equals(a.Operator.Trim(), b.Operator.Trim(), StringComparison.OrdinalIgnoreCase);
}

public interface IWorkOrderRepository
{
    Task<WorkOrder?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The order, locked until the transaction ends (call inside one, before it is read any other way): two issues, receipts or time logs at the same
    /// moment wait for each other, so none is lost and no more is made than ordered.
    /// </summary>
    Task<WorkOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkOrder>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<IReadOnlyList<JobCard>> JobCardsAsync(Guid workOrderId, CancellationToken cancellationToken);
    Task<JobCard?> GetJobCardAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The company's job cards not completed or cancelled, oldest work order first.</summary>
    Task<IReadOnlyList<JobCard>> OpenJobCardsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>Minutes logged on a workstation's job cards after <paramref name="sinceUtc"/> (logs that started before count from it).</summary>
    Task<decimal> MinutesOnWorkstationAsync(Guid companyId, Guid workstationId, DateTimeOffset sinceUtc, CancellationToken cancellationToken);

    /// <summary>Hours logged on job cards per workstation between two moments (logs clipped to them), for downtime analysis.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> HoursByWorkstationAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    void Add(WorkOrder order);
    void Add(JobCard card);
}
