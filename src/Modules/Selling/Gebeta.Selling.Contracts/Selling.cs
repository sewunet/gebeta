namespace Gebeta.Selling.Contracts;

public static class SellingPermissions
{
    public const string OrdersRead = "selling.orders.read";
    public const string OrdersCreate = "selling.orders.create";
    public const string OrdersSubmit = "selling.orders.submit";
    public const string OrdersCancel = "selling.orders.cancel";

    /// <summary>Quotations (pro-forma invoices): see them; make, send, accept and mark lost.</summary>
    public const string QuotationsRead = "selling.quotations.read";
    public const string QuotationsCreate = "selling.quotations.create";
    public const string QuotationsEdit = "selling.quotations.edit";
    public const string QuotationsCancel = "selling.quotations.cancel";

    /// <summary>Price lists: see prices; keep the lists, their prices and which customers are on them.</summary>
    public const string PricesRead = "selling.prices.read";
    public const string PricesCreate = "selling.prices.create";
    public const string PricesEdit = "selling.prices.edit";

    /// <summary>Submit an order for more than is available (on hand less what other open orders hold): a back order.</summary>
    public const string OrdersOvercommit = "selling.orders.overcommit";

    /// <summary>Keep the company's minimum margins per item group.</summary>
    public const string MarginsEdit = "selling.margins.edit";

    /// <summary>Approve (or reject) a quotation or tender bid priced under the minimum margin. Never one's own.</summary>
    public const string MarginsApprove = "selling.margins.approve";

    /// <summary>Bid bonds and performance guarantees given to buyers: see them; record, extend, return and forfeit them.</summary>
    public const string GuaranteesRead = "selling.guarantees.read";
    public const string GuaranteesCreate = "selling.guarantees.create";
    public const string GuaranteesEdit = "selling.guarantees.edit";
}

/// <param name="Rate">The net rate the customer pays; <paramref name="ListRate"/> less <paramref name="DiscountPercent"/>.</param>
/// <param name="Unit">The unit the line was written in when not the stock unit, with its size then, the quantity and the price of one (before discount).</param>
public sealed record SalesOrderLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal Amount, Guid? WarehouseId,
    decimal DeliveredQty, decimal BilledQty, decimal ListRate = 0m, decimal DiscountPercent = 0m,
    string? Unit = null, decimal? UnitSize = null, decimal? UnitQty = null, decimal? UnitRate = null);

/// <param name="State">Draft, ToDeliverAndBill, ToDeliver, ToBill, Completed, Closed or Cancelled.</param>
public sealed record SalesOrderDto(Guid Id, string? Number, Guid CompanyId, Guid CustomerId, string CustomerName, DateOnly OrderDate, DateOnly DeliveryDate, string Status,
    string State, IReadOnlyList<SalesOrderLineDto> Lines, decimal NetTotal, decimal PercentDelivered, decimal PercentBilled, string? Remark, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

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

/// <param name="UnitCost">What a unit stands at in Stock when the line was priced (read-only; null when not known).</param>
/// <param name="MinMarginPercent">The minimum margin for the item's group, when the company's policy sets one.</param>
/// <param name="BelowMinimum">Under the minimum, or the cost is not known: the quotation needs a manager's approval.</param>
public sealed record QuotationLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal DiscountPercent, decimal NetRate, decimal Amount,
    Guid? WarehouseId, decimal? UnitCost = null, decimal? MarginPercent = null, decimal? MinMarginPercent = null, bool BelowMinimum = false, string? ItemGroup = null,
    string? Unit = null, decimal? UnitSize = null, decimal? UnitQty = null, decimal? UnitRate = null);

public sealed record QuotationApprovalEventDto(string Action, string By, DateTimeOffset At, int Revision, decimal? MarginPercent, string? Comment);

/// <param name="State">Draft, Sent, Expired (sent and past its validity), Accepted, Lost or Cancelled.</param>
/// <param name="Approval">NotRequired, Pending, Approved or Rejected: approval of a margin under the minimum.</param>
/// <param name="BidBondHeld">Active bid bonds recorded for this bid that run at least until the tender closes.</param>
public sealed record SalesQuotationDto(Guid Id, string? Number, Guid CompanyId, DateOnly Date, Guid? CustomerId, string? CustomerName, string? ProspectName, string? Tin,
    DateOnly ValidUntil, string State, IReadOnlyList<QuotationLineDto> Lines, decimal DiscountTotal, decimal NetTotal, decimal VatPercent, decimal VatAmount, decimal GrandTotal,
    string? DeliveryTerms, string? PaymentTerms, string? Remark, string? LostReason, Guid? OrderId, string? OrderNumber, string? CreatedBy,
    string? TenderReference = null, DateOnly? TenderClosingDate = null, string? ProductLine = null, decimal? BidBondRequired = null, string? SalesOwner = null,
    int Revision = 0, decimal? CostTotal = null, decimal? MarginPercent = null, bool NeedsApproval = false, string Approval = "NotRequired", string? ApprovedBy = null,
    IReadOnlyList<QuotationApprovalEventDto>? Approvals = null, decimal BidBondHeld = 0m, IReadOnlyList<SalesGuaranteeDto>? Guarantees = null, string Status = "Draft",
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record MarginRuleDto(string ItemGroup, decimal MinMarginPercent);

/// <param name="DefaultMinPercent">The minimum for items in no group with a rule; null: not checked.</param>
/// <param name="ItemGroups">The item groups the company's items use, to choose from.</param>
public sealed record MarginPolicyDto(Guid CompanyId, decimal? DefaultMinPercent, IReadOnlyList<MarginRuleDto> Rules, IReadOnlyList<string> ItemGroups);

/// <param name="Kind">BidBond, Performance or AdvancePayment.</param>
/// <param name="Form">Cpo, BankGuarantee, InsuranceBond or Cash.</param>
/// <param name="State">Active, Expired (active and past its expiry date), Returned or Forfeited.</param>
public sealed record SalesGuaranteeDto(Guid Id, string? Number, Guid CompanyId, string Kind, string Form, Guid? QuotationId, string? QuotationNumber, string Beneficiary,
    decimal Amount, string Issuer, string? Reference, DateOnly IssueDate, DateOnly ExpiryDate, int DaysToExpiry, string State, DateOnly? SettledOn, string? Remark,
    string Status = "Submitted", Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <summary>
/// An item in a store as a salesperson sees it while pricing: on hand, held for open orders, and what is left to promise. The item's own row (no
/// warehouse) also carries its unit cost and the minimum margin for its group, so the margin can be shown as prices are typed.
/// </summary>
public sealed record AvailabilityDto(Guid ItemId, Guid? WarehouseId, decimal OnHand, decimal Held, decimal Available, decimal? UnitCost = null, decimal? MinMarginPercent = null);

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

/// <summary>
/// What a unit of each item stands at today (value over quantity across the company's stores), for the cost and margin of quotations. Provided by Stock;
/// without it, or for an item with nothing in stock, the cost is not known.
/// </summary>
public interface ISalesItemCosts
{
    Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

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

