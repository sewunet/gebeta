namespace Gebeta.Manufacturing.Contracts;

public static class ManufacturingPermissions
{
    public const string WorkstationsRead = "manufacturing.workstations.read";
    public const string WorkstationsCreate = "manufacturing.workstations.create";
    public const string WorkstationsEdit = "manufacturing.workstations.edit";
    public const string BomsRead = "manufacturing.boms.read";
    public const string BomsCreate = "manufacturing.boms.create";
    public const string BomsEdit = "manufacturing.boms.edit";
    public const string BomsDelete = "manufacturing.boms.delete";

    /// <summary>Submit a BOM (lock it for work orders), make it the item's default, or make it inactive.</summary>
    public const string BomsSubmit = "manufacturing.boms.submit";

    public const string WorkOrdersRead = "manufacturing.work-orders.read";
    public const string WorkOrdersCreate = "manufacturing.work-orders.create";
    public const string WorkOrdersEdit = "manufacturing.work-orders.edit";

    /// <summary>Submit a work order (creating its job cards), stop, resume, close or cancel it.</summary>
    public const string WorkOrdersSubmit = "manufacturing.work-orders.submit";
    public const string WorkOrdersCancel = "manufacturing.work-orders.cancel";

    public const string JobCardsRead = "manufacturing.job-cards.read";

    /// <summary>Log time on job cards and complete them (operators, shift supervisors).</summary>
    public const string JobCardsLog = "manufacturing.job-cards.log";

    public const string MaintenanceRead = "manufacturing.maintenance.read";

    /// <summary>Raise a maintenance request (operators, shift supervisors).</summary>
    public const string MaintenanceRequest = "manufacturing.maintenance.request";

    /// <summary>Work on requests: log technicians' hours, use spare parts, complete or cancel; keep the departments.</summary>
    public const string MaintenanceCreate = "manufacturing.maintenance.create";
    public const string MaintenanceEdit = "manufacturing.maintenance.edit";
    public const string MaintenanceCancel = "manufacturing.maintenance.cancel";
}

/// <param name="Kind">Electricity, Labour, Depreciation, Maintenance, Fuel or Other.</param>
/// <param name="AccountCode">Where its share of absorbed machine time is credited; null: <see cref="ProductionAccounts.OverheadAbsorbed"/>.</param>
public sealed record WorkstationCostComponentDto(string Name, string Kind, decimal QuantityPerHour, decimal Rate, string? Unit, decimal CostPerHour,
    string? AccountCode = null, Guid? CostCenterId = null);

/// <param name="HourRate">Per machine, in birr: the sum of the components.</param>
public sealed record WorkstationDto(Guid Id, Guid CompanyId, string Code, string Name, int Machines, bool IsActive, IReadOnlyList<WorkstationCostComponentDto> Components,
    decimal HourRate);

/// <param name="Source">Where the rate came from: SubAssembly (the material's own default BOM), Valuation (stock), Estimate (entered) or None.</param>
public sealed record BomMaterialDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal? EstimateRate, decimal Rate, decimal Amount, string Source,
    Guid? SubBomId);

public sealed record BomOperationDto(int Sequence, string Name, Guid WorkstationId, string WorkstationCode, decimal Minutes, decimal HourRate, decimal Amount);

/// <param name="Kind">ByProduct or Scrap.</param>
public sealed record BomOutputDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, string Kind, decimal Rate, decimal Amount);

/// <param name="Status">Draft, Submitted or Inactive.</param>
/// <param name="TotalCost">Materials plus operations, less by-products and scrap, for <paramref name="Quantity"/>.</param>
/// <param name="CostProblem">Why the cost could not be worked out (a BOM that contains itself), if so.</param>
public sealed record BomDto(Guid Id, Guid CompanyId, string Name, Guid ItemId, string ItemCode, string ItemName, string Uom, int Version, decimal Quantity, string Status,
    bool IsDefault, string? Remark, IReadOnlyList<BomMaterialDto> Materials, IReadOnlyList<BomOperationDto> Operations, IReadOnlyList<BomOutputDto> Outputs,
    decimal MaterialCost, decimal OperatingCost, decimal OutputCredit, decimal TotalCost, decimal UnitCost, string? CostProblem);

/// <summary>
/// The current valuation rate of items in stock (value over quantity across the company's warehouses), for BOM costing. Provided by Stock; without Stock no
/// rate is known and BOMs use their estimates.
/// </summary>
public interface IItemCostLookup
{
    Task<IReadOnlyDictionary<Guid, decimal>> ValuationRatesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

public sealed record JobCardTimeLogDto(Guid? EmployeeId, string Operator, DateTimeOffset From, DateTimeOffset To, decimal Minutes, decimal CompletedQty);

/// <param name="Machine">Which of the workstation's machines this card is for (1, 2, …).</param>
/// <param name="Status">Open, InProgress, Completed or Cancelled.</param>
public sealed record JobCardDto(Guid Id, string Name, Guid WorkOrderId, string WorkOrderName, int Sequence, string OperationName, Guid WorkstationId, string WorkstationCode,
    int Machine, decimal ForQty, decimal PlannedMinutes, decimal ActualMinutes, decimal CompletedQty, string Status, IReadOnlyList<JobCardTimeLogDto> TimeLogs);

/// <param name="Rate">The estimated rate when the order was made (from the BOM's costing).</param>
public sealed record WorkOrderMaterialDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal RequiredQty, decimal UsedQty, decimal Rate, decimal PlannedAmount,
    decimal UsedAmount);

/// <param name="PlannedMinutes">Machine minutes for the whole order (all machines together).</param>
public sealed record WorkOrderOperationDto(int Sequence, string Name, Guid WorkstationId, string WorkstationCode, int Machines, decimal PlannedMinutes, decimal ActualMinutes,
    decimal HourRate, decimal PlannedCost, decimal ActualCost);

/// <param name="Status">Draft, Submitted or Cancelled.</param>
/// <param name="State">Draft, NotStarted, InProcess, Completed, Stopped or Cancelled.</param>
/// <param name="PlannedCost">The BOM's unit cost when the order was made × the quantity.</param>
public sealed record WorkOrderDto(Guid Id, string? Number, Guid CompanyId, Guid ItemId, string ItemCode, string ItemName, string Uom, Guid BomId, string BomName, decimal Quantity,
    decimal ProducedQty, DateOnly PlannedStart, string Status, string State, string? Remark, IReadOnlyList<WorkOrderMaterialDto> Materials,
    IReadOnlyList<WorkOrderOperationDto> Operations, IReadOnlyList<JobCardDto> JobCards, decimal PlannedCost, decimal PlannedMaterialCost, decimal UsedMaterialCost,
    decimal PlannedOperatingCost, decimal ActualOperatingCost, bool StockTracked = false, decimal IssuedValue = 0m, decimal AbsorbedOperatingCost = 0m,
    decimal ReceivedValue = 0m, decimal VarianceValue = 0m, decimal WipBalance = 0m, IReadOnlyList<WorkOrderOutputDto>? Outputs = null,
    IReadOnlyList<WorkOrderMovementDto>? Movements = null, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <param name="Kind">ByProduct or Scrap.</param>
public sealed record WorkOrderOutputDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal ExpectedQty, string Kind, decimal Rate);

/// <param name="Kind">Issue (materials into work in progress), Receipt (made, out of it), Overhead (operating cost absorbed) or Variance.</param>
public sealed record WorkOrderMovementDto(string Kind, string Number, DateOnly Date, decimal Value, Guid? StockEntryId);

/// <summary>
/// The accounts production posts to (the Ethiopian chart Accounting sets up): materials issued and operating cost go into work in progress; what is made
/// comes out of it; what is left when a work order closes is the variance.
/// </summary>
public static class ProductionAccounts
{
    public const string WorkInProgress = "1350";
    public const string OverheadAbsorbed = "5200";
    public const string Variance = "5300";

    /// <summary>Spare parts used on maintenance.</summary>
    public const string RepairsAndMaintenance = "6500";
}

public sealed record ProductionStockLine(Guid ItemId, decimal Qty, decimal? Rate, Guid WarehouseId);

/// <param name="Value">The stock value moved: what the materials cost (valued by Stock, FIFO or moving average), or what was received.</param>
public sealed record ProductionStockMovement(Guid EntryId, string Number, decimal Value);

/// <summary>What a work order's stock entries are worth now (Stock reprices them when an earlier movement changes): issued to it, and received from it.</summary>
public sealed record ProductionStockValues(decimal Issued, decimal Received);

/// <summary>
/// Stock movements for a work order (docs/modules/manufacturing.md): materials issued into work in progress and what was made received out of it, as stock
/// entries naming the work order, against account <see cref="ProductionAccounts.WorkInProgress"/>. Provided by Stock; without Stock a work order records
/// quantities only.
/// </summary>
public interface IProductionStock
{
    /// <summary>Issues materials; null and a reason when Stock refuses (not enough in the warehouse).</summary>
    Task<(ProductionStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken);

    /// <summary>Receives what was made (each line with its rate).</summary>
    Task<(ProductionStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken);

    Task<ProductionStockValues> ValuesAsync(Guid companyId, string workOrderNumber, CancellationToken cancellationToken);

    /// <summary>Issues items to an expense account (spare parts used on maintenance), with <paramref name="reference"/> on the stock entry.</summary>
    Task<(ProductionStockMovement? Movement, string? Problem)> IssueToExpenseAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<ProductionStockLine> lines, CancellationToken cancellationToken);
}

public sealed record ManufacturingJournalLine(string AccountCode, decimal Debit, decimal Credit, Guid? CostCenterId = null);

/// <summary>A production journal: operating cost absorbed into work in progress, or a closed work order's variance. Accounting posts it when installed.</summary>
public sealed record ManufacturingJournalRequested(Guid SourceId, string SourceNumber, Guid CompanyId, DateOnly PostingDate, string Remark,
    IReadOnlyList<ManufacturingJournalLine> Lines, DateTimeOffset OccurredAt);

public sealed record MaintenanceDepartmentDto(Guid Id, Guid CompanyId, string Code, string Name, bool IsActive);

public sealed record MaintenanceLabourDto(Guid EmployeeId, string EmployeeName, DateOnly Date, decimal Hours, string? Note);

public sealed record MaintenancePartDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Value, string? StockEntryNumber, Guid? StockEntryId);

/// <param name="Type">Breakdown, Preventive, Overhaul (off-crop) or Improvement.</param>
/// <param name="Priority">Low, Normal, High or Urgent.</param>
/// <param name="Status">Open, InProgress, Completed or Cancelled.</param>
public sealed record MaintenanceRequestDto(Guid Id, string Number, Guid CompanyId, DateOnly RequestDate, string Type, string Priority, Guid? WorkstationId,
    string? WorkstationCode, string Equipment, Guid? DepartmentId, string? DepartmentName, string Description, string? RequestedBy, string Status, DateTimeOffset? DownFrom,
    DateTimeOffset? DownTo, decimal? DowntimeHours, string? CompletionNote, IReadOnlyList<MaintenanceLabourDto> Labour, IReadOnlyList<MaintenancePartDto> Parts,
    decimal LabourHours, decimal PartsValue, bool StockTracked, Guid? PlanId = null);

/// <param name="Progress">How far along the interval it is: 1 or more is due (the further of days and running hours).</param>
/// <param name="RunningHoursSince">Hours logged on the workstation's job cards since the count started.</param>
public sealed record MaintenancePlanDto(Guid Id, Guid CompanyId, string Name, Guid? WorkstationId, string? WorkstationCode, string Equipment, Guid? DepartmentId,
    string? DepartmentName, string Type, string Priority, string Work, int? EveryDays, decimal? EveryRunningHours, DateOnly StartDate, bool IsActive,
    DateTimeOffset? LastDoneAt, Guid? OpenRequestId, string? OpenRequestNumber, decimal RunningHoursSince, decimal Progress, bool Due, DateOnly? NextDate);

/// <param name="Mttr">Mean time to repair, hours per breakdown.</param>
/// <param name="Mtbf">Mean time between failures, running hours (job cards) per breakdown.</param>
/// <param name="Availability">Running ÷ (running + breakdown hours), 0–1; planned stops do not count against it.</param>
public sealed record MachineDowntimeDto(Guid? WorkstationId, string Equipment, int Breakdowns, decimal BreakdownHours, decimal PlannedHours, decimal DowntimeHours,
    decimal RunningHours, decimal? Mttr, decimal? Mtbf, decimal? Availability, int Requests, decimal LabourHours, decimal PartsValue, int StillDown);

public sealed record DowntimeReportDto(DateOnly From, DateOnly To, IReadOnlyList<MachineDowntimeDto> Machines, int Breakdowns, decimal BreakdownHours, decimal PlannedHours,
    decimal LabourHours, decimal PartsValue);
