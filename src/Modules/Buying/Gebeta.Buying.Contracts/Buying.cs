namespace Gebeta.Buying.Contracts;

public static class BuyingPermissions
{
    public const string OrdersRead = "buying.orders.read";
    public const string OrdersCreate = "buying.orders.create";
    public const string OrdersSubmit = "buying.orders.submit";

    public const string AgreementsRead = "buying.agreements.read";
    public const string AgreementsCreate = "buying.agreements.create";
    public const string AgreementsSubmit = "buying.agreements.submit";

    public static IReadOnlyList<string> All { get; } = [OrdersRead, OrdersCreate, OrdersSubmit, AgreementsRead, AgreementsCreate, AgreementsSubmit];
}

public sealed record PurchaseOrderLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal Amount, Guid? WarehouseId,
    decimal ReceivedQty, decimal BilledQty);

/// <param name="State">Draft, ToReceiveAndBill, ToReceive, ToBill, Completed, Closed or Cancelled.</param>
public sealed record PurchaseOrderDto(Guid Id, string? Number, Guid CompanyId, Guid SupplierId, string SupplierName, DateOnly OrderDate, DateOnly RequiredBy, string Status,
    string State, IReadOnlyList<PurchaseOrderLineDto> Lines, decimal NetTotal, decimal PercentReceived, decimal PercentBilled, string? Remark,
    Guid? AgreementId = null, string? AgreementNumber = null, bool BilledBeyondReceived = false, string? MaterialRequestNumber = null);

public sealed record AgreementLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Rate, decimal? PlannedQty, decimal CalledQty, decimal CalledAmount,
    decimal? RemainingQty);

/// <summary>A submitted order that has called off against an agreement.</summary>
public sealed record AgreementCallOffDto(Guid OrderId, string? Number, DateOnly OrderDate, decimal Amount, string State);

/// <param name="State">Draft, Active, Exhausted, Expired or Cancelled.</param>
/// <param name="AmountLimit">The agreed amount for the whole agreement; null when only quantities are planned.</param>
/// <param name="RemainingAmount">What is left of <paramref name="AmountLimit"/>; null without a limit.</param>
public sealed record BlanketAgreementDto(Guid Id, string? Number, Guid CompanyId, Guid SupplierId, string SupplierName, DateOnly AgreementDate, DateOnly ValidFrom, DateOnly ValidTo,
    string Status, string State, decimal? AmountLimit, decimal CalledAmount, decimal? RemainingAmount, IReadOnlyList<AgreementLineDto> Lines,
    IReadOnlyList<AgreementCallOffDto> CallOffs, string? Remark);

/// <summary>A quantity of an item fulfilled against an order (received, delivered or invoiced).</summary>
public sealed record OrderedItemQty(Guid ItemId, decimal Qty);

/// <summary>
/// Goods received against purchase orders, by order number (stock receipts whose reference is the order number).
/// Provided by Stock; without Stock, Buying knows of no receipts.
/// </summary>
public interface IPurchaseReceiptLookup
{
    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> ReceivedAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken);
}

/// <summary>
/// Quantities billed against purchase orders, by order number (submitted purchase invoices naming the order; debit notes
/// count negative). Provided by Accounting; without Accounting, Buying knows of no bills.
/// </summary>
public interface IPurchaseBillingLookup
{
    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken);
}

/// <summary>A line of a purchase order with what has been received against it.</summary>
public sealed record PurchaseOrderMatchLine(Guid ItemId, string ItemCode, decimal Qty, decimal Rate, decimal ReceivedQty);

/// <param name="Status">Draft, Submitted or Cancelled.</param>
/// <param name="ReceiptsTracked">False when Stock is not installed, so nothing can have been received: the invoice is then checked against the order only.</param>
public sealed record PurchaseOrderMatch(Guid OrderId, string Number, Guid SupplierId, string SupplierName, string Status, bool IsClosed, bool ReceiptsTracked,
    IReadOnlyList<PurchaseOrderMatchLine> Lines);

/// <summary>
/// A purchase order by its number, with what was received, for the check of a supplier invoice against the order and the goods received (three-way
/// match, docs/requirements/competitive-features.md #10). Provided by Buying; without Buying no order is known.
/// </summary>
public interface IPurchaseOrderLookup
{
    Task<PurchaseOrderMatch?> FindAsync(Guid companyId, string orderNumber, CancellationToken cancellationToken);
}

/// <summary>A line of an approved purchase request (material request of type Purchase).</summary>
public sealed record MaterialRequestLine(Guid ItemId, string ItemCode, decimal Qty);

/// <summary>A material request a purchase order may be raised against.</summary>
/// <param name="IsOpenForOrdering">A purchase request, approved, neither stopped nor cancelled.</param>
public sealed record MaterialRequestInfo(Guid Id, string Number, Guid CompanyId, string Type, bool IsOpenForOrdering, string Department, IReadOnlyList<MaterialRequestLine> Lines);

/// <summary>Material requests (store and purchase requisitions), by number. Provided by Stock; without Stock, orders cannot name one.</summary>
public interface IMaterialRequestLookup
{
    Task<MaterialRequestInfo?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken);
}

/// <summary>A submitted purchase order raised against a material request, with what it orders.</summary>
public sealed record RequestOrder(Guid OrderId, string? OrderNumber, DateOnly OrderDate, string RequestNumber, IReadOnlyList<OrderedItemQty> Lines);

/// <summary>
/// Purchase orders raised against material requests, by request number (submitted, not cancelled). Provided by Buying; without Buying, nothing is
/// ordered against a request.
/// </summary>
public interface IMaterialRequestOrders
{
    Task<IReadOnlyList<RequestOrder>> OrdersAsync(Guid companyId, IReadOnlyCollection<string> requestNumbers, CancellationToken cancellationToken);
}
