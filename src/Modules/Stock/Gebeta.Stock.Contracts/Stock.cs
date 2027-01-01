namespace Gebeta.Stock.Contracts;

public static class StockPermissions
{
    public const string WarehousesRead = "stock.warehouses.read";
    public const string WarehousesCreate = "stock.warehouses.create";
    public const string WarehousesEdit = "stock.warehouses.edit";
    public const string EntriesRead = "stock.entries.read";
    public const string EntriesCreate = "stock.entries.create";
    public const string EntriesSubmit = "stock.entries.submit";
    public const string EntriesCancel = "stock.entries.cancel";
    public const string ReportsRead = "stock.reports.read";
    public const string LandedCostsRead = "stock.landedcosts.read";
    public const string LandedCostsCreate = "stock.landedcosts.create";
    public const string LandedCostsSubmit = "stock.landedcosts.submit";
    public const string LandedCostsCancel = "stock.landedcosts.cancel";
    public const string RequestsRead = "stock.requests.read";

    /// <summary>Write, submit and cancel material requests.</summary>
    public const string RequestsCreate = "stock.requests.create";
    public const string RequestsCancel = "stock.requests.cancel";

    /// <summary>Approve, reject and stop material requests (the department head or store manager).</summary>
    public const string RequestsApprove = "stock.requests.approve";
}

public sealed record WarehouseDto(Guid Id, Guid CompanyId, string Code, string Name, string StockAccountCode, bool IsTransit = false);

/// <param name="Unit">The unit the line was written in when not the stock unit, with its size then, the quantity and the price of one.</param>
public sealed record StockEntryLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal? Rate, Guid? SourceWarehouseId, string? SourceWarehouse,
    Guid? TargetWarehouseId, string? TargetWarehouse, decimal Value, Guid? FinalWarehouseId = null, string? FinalWarehouse = null,
    string? Unit = null, decimal? UnitSize = null, decimal? UnitQty = null, decimal? UnitRate = null, IReadOnlyList<BatchQtyDto>? Batches = null,
    IReadOnlyList<string>? Serials = null);

/// <summary>So much of a line in one batch; the dates are those of the batch when the entry was submitted.</summary>
public sealed record BatchQtyDto(string Number, decimal Qty, DateOnly? Expiry = null, DateOnly? MadeOn = null);

public sealed record BatchWarehouseDto(Guid WarehouseId, string Warehouse, decimal Qty);

/// <param name="Qty">In all warehouses together.</param>
public sealed record BatchDto(Guid Id, string Number, DateOnly? Expiry, DateOnly? MadeOn, DateOnly ReceivedOn, string? PartyName, string? Source, bool IsExpired, decimal Qty,
    IReadOnlyList<BatchWarehouseDto> Warehouses);

/// <param name="NoBatch">Stock no batch holds, per warehouse: there before batches were turned on, until assigned. It can still be sold and used.</param>
public sealed record ItemBatchesDto(Guid ItemId, bool TracksBatches, IReadOnlyList<BatchDto> Batches, IReadOnlyList<BatchWarehouseDto> NoBatch);

public sealed record StockEntryDto(Guid Id, string? Number, Guid CompanyId, string Purpose, DateOnly PostingDate, string Status, string CounterAccountCode, string? Remark,
    IReadOnlyList<StockEntryLineDto> Lines, decimal TotalValue, Guid? PartyId = null, string? PartyName = null, string? Reference = null,
    Guid? MaterialRequestId = null, string? MaterialRequestNumber = null, bool ViaTransit = false, Guid? TransferReceiptId = null, bool IsReturn = false, bool IsWriteOff = false,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record TransferReceiptLineDto(int LineIndex, Guid ItemId, string ItemCode, string ItemName, string Uom, Guid TransitWarehouseId, string? TransitWarehouse,
    Guid WarehouseId, string? Warehouse, decimal SentQty, decimal ReceivedQty, decimal RejectedQty, string? Reason, string? Remark, bool Kept);

/// <param name="Status">Draft, Submitted or Cancelled.</param>
public sealed record TransferReceiptDto(Guid Id, string? Number, Guid CompanyId, DateOnly Date, Guid DispatchId, string DispatchNumber, string Status,
    Guid? RejectsWarehouseId, string? RejectsWarehouse, string WriteOffAccountCode, string? Remark, IReadOnlyList<TransferReceiptLineDto> Lines, decimal TotalRejected,
    Guid? TransferEntryId, string? TransferEntryNumber, Guid? WriteOffEntryId, string? WriteOffEntryNumber, string? CreatedBy, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <param name="FulfilledQty">Issued or moved by submitted stock entries, or ordered by submitted purchase orders (purchase requests).</param>
/// <param name="RequestedQty">Asked for on the department's approved material requests dated in the year.</param>
/// <param name="RemainingQty">Planned less requested (never below zero).</param>
public sealed record SupplyPlanLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal EstimatedRate, decimal EstimatedAmount,
    decimal RequestedQty, decimal RemainingQty, bool OverPlan);

/// <summary>An item the department requested in the year that its plan does not list.</summary>
public sealed record UnplannedRequestDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal RequestedQty, IReadOnlyList<string> Requests);

/// <param name="Status">Draft, Submitted or Cancelled.</param>
public sealed record SupplyPlanDto(Guid Id, string? Number, Guid CompanyId, DateOnly Date, string Department, string FiscalYear, DateOnly YearStart, DateOnly YearEnd,
    string Status, string? Remark, IReadOnlyList<SupplyPlanLineDto> Lines, decimal EstimatedTotal, IReadOnlyList<UnplannedRequestDto> Unplanned, string? CreatedBy,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record MaterialRequestLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal FulfilledQty, decimal RemainingQty);

/// <summary>A document that fulfils a material request: a stock entry or a purchase order.</summary>
public sealed record MaterialRequestFulfilmentDto(Guid? Id, string? Number, string Kind, DateOnly Date);

/// <param name="Type">Purchase, Issue or Transfer.</param>
/// <param name="Approval">Pending, Approved or Rejected.</param>
/// <param name="State">Draft, AwaitingApproval, Rejected, ToFulfil, PartlyFulfilled, Fulfilled, Stopped or Cancelled.</param>
public sealed record MaterialRequestDto(Guid Id, string? Number, Guid CompanyId, string Type, DateOnly Date, DateOnly RequiredBy, string Department, Guid WarehouseId,
    string? WarehouseCode, Guid? SourceWarehouseId, string? SourceWarehouseCode, string? Remark, string Status, string Approval, string? ApprovedBy,
    DateTimeOffset? ApprovedAt, string? RejectReason, bool IsStopped, string? StopReason, string State, IReadOnlyList<MaterialRequestLineDto> Lines,
    decimal PercentFulfilled, string? CreatedBy, IReadOnlyList<MaterialRequestFulfilmentDto> Fulfilments, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <param name="Reserved">Held for open sales orders naming this warehouse; <see cref="Available"/> what is left to sell.</param>
public sealed record StockBalanceRow(Guid ItemId, string ItemCode, string ItemName, string Uom, Guid WarehouseId, string Warehouse, decimal Qty, decimal Rate, decimal Value,
    string Method, decimal Reserved = 0m)
{
    public decimal Available => Qty - Reserved;
}

/// <summary>Held for open sales orders that name no warehouse.</summary>
public sealed record ReservedWithoutWarehouse(Guid ItemId, string ItemCode, decimal Qty);

public sealed record StockBalanceDto(Guid CompanyId, DateOnly AsOf, IReadOnlyList<StockBalanceRow> Rows, decimal TotalValue, IReadOnlyList<ReservedWithoutWarehouse>? ReservedElsewhere = null);

public sealed record StockLedgerRow(DateOnly Date, string Voucher, string Warehouse, decimal Qty, decimal Rate, decimal ValueChange, decimal QtyAfter, decimal ValueAfter);

public sealed record StockLedgerDto(Guid ItemId, string ItemCode, string ItemName, IReadOnlyList<StockLedgerRow> Rows);

public sealed record ItemStockSettingDto(Guid ItemId, string Method, bool HasMovements);

/// <summary>An item's reorder level in one warehouse: order about <c>ReorderQty</c> once the stock there is at or below <c>Level</c>.</summary>
public sealed record ReorderLevelDto(Guid WarehouseId, string Warehouse, decimal Level, decimal ReorderQty);

/// <summary>An item and warehouse at or below its reorder level. <c>SuggestedQty</c> is the reorder quantity, or the shortfall below the level if that is more.</summary>
public sealed record ReorderRow(Guid ItemId, string ItemCode, string ItemName, string Uom, Guid WarehouseId, string Warehouse, decimal OnHand, decimal Level,
    decimal ReorderQty, decimal Shortfall, decimal SuggestedQty);

public sealed record ReorderReportDto(Guid CompanyId, DateOnly AsOf, IReadOnlyList<ReorderRow> Rows);

/// <summary>One line of the value journal Stock asks Accounting to post.</summary>
public sealed record StockJournalLine(string AccountCode, decimal Debit, decimal Credit);

/// <summary>A submitted stock entry's value journal (perpetual inventory). Accounting posts it when installed.</summary>
public sealed record StockJournalRequested(Guid SourceId, string SourceNumber, Guid CompanyId, DateOnly PostingDate, string Remark, IReadOnlyList<StockJournalLine> Lines,
    DateTimeOffset OccurredAt);

/// <summary>A stock entry was cancelled; Accounting reverses its value journal. No longer published (cancelling sends a <see cref="StockJournalAdjusted"/>); kept for events already queued.</summary>
public sealed record StockEntryCancelled(Guid SourceId, string SourceNumber, Guid CompanyId, DateTimeOffset OccurredAt);

/// <summary>
/// A change to stock value already posted: reposting after a backdated or cancelled entry repriced <see cref="VoucherNumber"/>,
/// or the entry itself was cancelled. Accounting posts it as its own journal (the general ledger stays append-only).
/// </summary>
public sealed record StockJournalAdjusted(Guid AdjustmentId, Guid VoucherId, string VoucherNumber, Guid CompanyId, DateOnly PostingDate, string Remark,
    IReadOnlyList<StockJournalLine> Lines, DateTimeOffset OccurredAt);

public sealed record LandedChargeDto(string Description, decimal Amount, string Basis, string AccountCode);

public sealed record LandedCostLineDto(int ReceiptLineIndex, Guid ItemId, string ItemCode, string ItemName, decimal Qty, decimal ReceivedValue, decimal? Weight, decimal? Volume,
    decimal Allocated);

/// <summary>Extra costs added to the stock value of a received goods entry. <c>Basis</c> is Value, Quantity, Weight or Volume.</summary>
public sealed record LandedCostDto(Guid Id, string? Number, Guid CompanyId, Guid ReceiptId, string ReceiptNumber, DateOnly PostingDate, string Status, string? Remark,
    IReadOnlyList<LandedChargeDto> Charges, IReadOnlyList<LandedCostLineDto> Lines, decimal TotalCharges, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <param name="State">InStock, Delivered, Consumed or Removed.</param>
/// <param name="PartyName">The customer it was delivered to, or the supplier it came from.</param>
public sealed record SerialDto(Guid Id, Guid ItemId, string ItemCode, string ItemName, string Number, string State, Guid? WarehouseId, string? Warehouse, string? PartyName,
    DateOnly ReceivedOn, DateOnly? DeliveredOn, DateOnly? WarrantyUntil, bool UnderWarranty, string? Source);

/// <summary>One movement of a serial number: the stock entry, where it went from and to, and what it was after.</summary>
public sealed record SerialMoveDto(DateOnly Date, Guid VoucherId, string? Voucher, string? From, string? To, string State, bool Cancelled);

public sealed record SerialDetailDto(SerialDto Serial, IReadOnlyList<SerialMoveDto> History);
