namespace Gebeta.Selling.Contracts;

public static class SellingPermissions
{
    public const string OrdersRead = "selling.orders.read";
    public const string OrdersCreate = "selling.orders.create";
    public const string OrdersSubmit = "selling.orders.submit";

    /// <summary>Quotations (pro-forma invoices): see them; make, send, accept and mark lost.</summary>
    public const string QuotationsRead = "selling.quotations.read";
    public const string QuotationsManage = "selling.quotations.manage";

    /// <summary>Price lists: see prices; keep the lists, their prices and which customers are on them.</summary>
    public const string PricesRead = "selling.prices.read";
    public const string PricesManage = "selling.prices.manage";

    /// <summary>Submit an order for more than is available (on hand less what other open orders hold): a back order.</summary>
    public const string OrdersOvercommit = "selling.orders.overcommit";

    public static IReadOnlyList<string> All { get; } = [OrdersRead, OrdersCreate, OrdersSubmit, QuotationsRead, QuotationsManage, PricesRead, PricesManage, OrdersOvercommit];
}

/// <param name="Rate">The net rate the customer pays; <paramref name="ListRate"/> less <paramref name="DiscountPercent"/>.</param>
public sealed record SalesOrderLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal Amount, Guid? WarehouseId,
    decimal DeliveredQty, decimal BilledQty, decimal ListRate = 0m, decimal DiscountPercent = 0m);

/// <param name="State">Draft, ToDeliverAndBill, ToDeliver, ToBill, Completed, Closed or Cancelled.</param>
public sealed record SalesOrderDto(Guid Id, string? Number, Guid CompanyId, Guid CustomerId, string CustomerName, DateOnly OrderDate, DateOnly DeliveryDate, string Status,
    string State, IReadOnlyList<SalesOrderLineDto> Lines, decimal NetTotal, decimal PercentDelivered, decimal PercentBilled, string? Remark);

/// <summary>A quantity of an item fulfilled against an order (delivered, delivered or invoiced).</summary>
public sealed record OrderedItemQty(Guid ItemId, decimal Qty);

/// <summary>
/// Goods delivered against sales orders, by order number (stock issues to the customer whose reference is the order number).
/// Provided by Stock; without Stock, Selling knows of no deliveries.
/// </summary>
public interface ISalesDeliveryLookup
{
    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> DeliveredAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken);
}

/// <summary>
/// Quantities invoiced against sales orders, by order number (submitted sales invoices naming the order; credit notes
/// count negative). Provided by Accounting; without Accounting, Selling knows of no bills.
/// </summary>
public interface ISalesBillingLookup
{
    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken);
}

/// <summary>
/// The VAT a company charges on its sales, in percent: Accounting's configured rate (15% in Ethiopia) when the company is VAT-registered, otherwise 0
/// (a turnover-tax company). Orders carry net prices; the customer pays them with VAT, so the credit limit counts them that way. Provided by Accounting;
/// without it, 0 (the net amount).
/// </summary>
public interface ISalesVatRate
{
    Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken);
}

public sealed record QuotationLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal DiscountPercent, decimal NetRate, decimal Amount,
    Guid? WarehouseId);

/// <param name="State">Draft, Sent, Expired (sent and past its validity), Accepted, Lost or Cancelled.</param>
public sealed record SalesQuotationDto(Guid Id, string? Number, Guid CompanyId, DateOnly Date, Guid? CustomerId, string? CustomerName, string? ProspectName, string? Tin,
    DateOnly ValidUntil, string State, IReadOnlyList<QuotationLineDto> Lines, decimal DiscountTotal, decimal NetTotal, decimal VatPercent, decimal VatAmount, decimal GrandTotal,
    string? DeliveryTerms, string? PaymentTerms, string? Remark, string? LostReason, Guid? OrderId, string? OrderNumber, string? CreatedBy);

public sealed record PriceRuleDto(Guid ItemId, string? ItemCode, decimal MinQty, decimal Rate, DateOnly? From, DateOnly? To);

public sealed record PriceListDto(Guid Id, Guid CompanyId, string Name, bool IsDefault, bool IsActive, IReadOnlyList<PriceRuleDto> Rules, IReadOnlyList<Guid> Customers);

/// <param name="Rate">The price for the quantity on the date, or null when no list prices the item.</param>
public sealed record ItemPriceDto(Guid ItemId, decimal? Rate, string? PriceList);

/// <summary>A row of an analysis: a customer, supplier or item, how many orders, the quantity (items) and the net amount.</summary>
public sealed record AnalysisRowDto(Guid Id, string Name, string? Code, int Orders, decimal Qty, decimal Amount);

public sealed record MonthRowDto(int EthiopianYear, int EthiopianMonth, int Orders, decimal Amount);

public sealed record ReasonCountDto(string Reason, int Count);

/// <param name="ToDeliver">Open (not closed) orders' value not yet delivered.</param>
/// <param name="Discounts">Given on order lines (list price less net price).</param>
public sealed record SalesAnalysisDto(DateOnly From, DateOnly To, int Orders, decimal NetOrdered, decimal AverageOrder, decimal Delivered, decimal Invoiced, decimal ToDeliver,
    decimal Discounts, int QuotationsSent, int QuotationsWon, int QuotationsLost, decimal WonValue, IReadOnlyList<ReasonCountDto> LostReasons,
    IReadOnlyList<AnalysisRowDto> ByCustomer, IReadOnlyList<AnalysisRowDto> ByItem, IReadOnlyList<MonthRowDto> ByMonth);

public sealed record StockOnHand(Guid ItemId, Guid WarehouseId, decimal Qty);

/// <summary>What is on hand, per item and warehouse, for checking an order against stock. Provided by Stock; without it, stock is not checked.</summary>
public interface ISalesStockLookup
{
    bool Tracked { get; }

    Task<IReadOnlyList<StockOnHand>> OnHandAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

/// <summary>Stock held for open sales orders: ordered and not yet delivered, per item and warehouse (null: no warehouse named). Provided by Selling.</summary>
public sealed record ReservedStock(Guid ItemId, Guid? WarehouseId, decimal Qty);

public interface ISalesReservations
{
    Task<IReadOnlyList<ReservedStock>> ReservedAsync(Guid companyId, Guid? exceptOrderId, CancellationToken cancellationToken);
}

