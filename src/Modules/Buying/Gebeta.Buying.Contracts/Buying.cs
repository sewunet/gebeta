namespace Gebeta.Buying.Contracts;

public static class BuyingPermissions
{
    public const string OrdersRead = "buying.orders.read";
    public const string OrdersCreate = "buying.orders.create";
    public const string OrdersSubmit = "buying.orders.submit";
    public const string OrdersCancel = "buying.orders.cancel";

    /// <summary>Approve or reject purchase orders waiting for approval; set the approval threshold.</summary>
    public const string OrdersApprove = "buying.orders.approve";

    /// <summary>Requests for quotation: see them; prepare, send, record quotations, close and award them.</summary>
    public const string RfqRead = "buying.rfq.read";
    public const string RfqCreate = "buying.rfq.create";
    public const string RfqEdit = "buying.rfq.edit";
    public const string RfqCancel = "buying.rfq.cancel";

    public const string AgreementsRead = "buying.agreements.read";
    public const string AgreementsCreate = "buying.agreements.create";
    public const string AgreementsSubmit = "buying.agreements.submit";
    public const string AgreementsCancel = "buying.agreements.cancel";

    /// <summary>Import letters of credit: see them; open, record costs, close and cancel them.</summary>
    public const string LcRead = "buying.lc.read";
    public const string LcCreate = "buying.lc.create";
    public const string LcEdit = "buying.lc.edit";
    public const string LcCancel = "buying.lc.cancel";

    /// <summary>Tenders: see them; prepare, publish, record bids, close and award them; score bids (committee).</summary>
    public const string TendersRead = "buying.tenders.read";
    public const string TendersCreate = "buying.tenders.create";
    public const string TendersEdit = "buying.tenders.edit";
    public const string TendersCancel = "buying.tenders.cancel";
    public const string TendersEvaluate = "buying.tenders.evaluate";
    public const string TransportRead = "buying.transport.read";

    /// <summary>Order transport, change its destination, record delivery and link the transporter's bill; keep route distances.</summary>
    public const string TransportCreate = "buying.transport.create";
    public const string TransportEdit = "buying.transport.edit";
    public const string TransportCancel = "buying.transport.cancel";
}

/// <param name="Unit">The unit the line was written in when not the stock unit, with its size then, the quantity and the price of one.</param>
public sealed record PurchaseOrderLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal Amount, Guid? WarehouseId,
    decimal ReceivedQty, decimal BilledQty, string? Unit = null, decimal? UnitSize = null, decimal? UnitQty = null, decimal? UnitRate = null);

/// <param name="State">Draft, ToReceiveAndBill, ToReceive, ToBill, Completed, Closed or Cancelled.</param>
public sealed record PurchaseOrderDto(Guid Id, string? Number, Guid CompanyId, Guid SupplierId, string SupplierName, DateOnly OrderDate, DateOnly RequiredBy, string Status,
    string State, IReadOnlyList<PurchaseOrderLineDto> Lines, decimal NetTotal, decimal PercentReceived, decimal PercentBilled, string? Remark,
    Guid? AgreementId = null, string? AgreementNumber = null, bool BilledBeyondReceived = false, string? MaterialRequestNumber = null,
    string Approval = "NotRequired", string? ApprovalRequestedBy = null, string? ApprovedBy = null, DateTimeOffset? ApprovedAt = null, string? RejectReason = null,
    string? RfqNumber = null, string? CreatedBy = null, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null,
    string? AmendedByNumber = null);

/// <param name="Threshold">Orders of this net amount or more need approval; null for none.</param>
public sealed record ApprovalPolicyDto(decimal? Threshold);

public sealed record RfqLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, Guid? WarehouseId);

public sealed record QuotedPriceDto(Guid ItemId, decimal? Rate);

/// <param name="Total">The quotation's total for the lines it prices (excluding VAT); <paramref name="Complete"/> when it prices every line.</param>
public sealed record SupplierQuotationDto(Guid SupplierId, string SupplierName, string? Reference, DateOnly QuotedOn, DateOnly ValidUntil, int? DeliveryDays, string? PaymentTerms,
    IReadOnlyList<QuotedPriceDto> Prices, decimal Total, bool Complete, bool Expired);

public sealed record LineAwardDto(Guid ItemId, Guid SupplierId, string SupplierName, decimal Rate, decimal Amount, string? Reason);

public sealed record InvitedSupplierDto(Guid SupplierId, string SupplierName, bool Quoted);

/// <param name="Lowest">Per line, the supplier with the lowest valid price (for the comparison).</param>
public sealed record RfqDto(Guid Id, string? Number, Guid CompanyId, DateOnly Date, DateOnly ClosingDate, DateOnly RequiredBy, string? MaterialRequestNumber, string? Terms,
    string State, IReadOnlyList<RfqLineDto> Lines, IReadOnlyList<InvitedSupplierDto> Invited, IReadOnlyList<SupplierQuotationDto> Quotations,
    IReadOnlyDictionary<Guid, Guid> Lowest, IReadOnlyList<LineAwardDto> Awards, IReadOnlyList<string> Orders, string Status = "Draft", Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record AgreementLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Rate, decimal? PlannedQty, decimal CalledQty, decimal CalledAmount,
    decimal? RemainingQty);

/// <summary>A submitted order that has called off against an agreement.</summary>
public sealed record AgreementCallOffDto(Guid OrderId, string? Number, DateOnly OrderDate, decimal Amount, string State);

/// <param name="State">Draft, Active, Exhausted, Expired or Cancelled.</param>
/// <param name="AmountLimit">The agreed amount for the whole agreement; null when only quantities are planned.</param>
/// <param name="RemainingAmount">What is left of <paramref name="AmountLimit"/>; null without a limit.</param>
public sealed record BlanketAgreementDto(Guid Id, string? Number, Guid CompanyId, Guid SupplierId, string SupplierName, DateOnly AgreementDate, DateOnly ValidFrom, DateOnly ValidTo,
    string Status, string State, decimal? AmountLimit, decimal CalledAmount, decimal? RemainingAmount, IReadOnlyList<AgreementLineDto> Lines,
    IReadOnlyList<AgreementCallOffDto> CallOffs, string? Remark, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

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

/// <summary>A purchase invoice (a transporter's bill), as Buying needs to link it to a transport order.</summary>
/// <param name="Status">Draft, Submitted or Cancelled.</param>
public sealed record PurchaseBillInfo(Guid Id, string? Number, Guid CompanyId, Guid SupplierId, string Status, decimal NetTotal, bool IsReturn);

/// <summary>Purchase invoices by id. Provided by Accounting; without Accounting no bill is known.</summary>
public interface IPurchaseBillLookup
{
    Task<IReadOnlyDictionary<Guid, PurchaseBillInfo>> FindAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);
}

public sealed record RouteDistanceDto(Guid Id, Guid FromWarehouseId, Guid ToWarehouseId, decimal DistanceKm);

public sealed record TransportLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal? DeliveredQty);

public sealed record DestinationChangeDto(Guid? OldWarehouseId, Guid NewWarehouseId, decimal OldDistanceKm, decimal NewDistanceKm, decimal OldAmount, decimal NewAmount,
    string Reason, string ChangedBy, DateTimeOffset ChangedAt);

/// <param name="Stage">Draft, OnTheRoad, Delivered, Billed or Cancelled.</param>
/// <param name="BillAccountCode">Where the transporter's bill is debited: 2150 for goods bought (the freight joins their cost through a landed cost), else 6450 Freight and Transport.</param>
/// <param name="BillStatus">The linked bill's status in Accounting (Draft, Submitted, Cancelled), if any.</param>
public sealed record TransportOrderDto(Guid Id, string? Number, Guid CompanyId, DateOnly Date, Guid TransporterId, string TransporterName, string? PlateNumber,
    string? DriverName, string? DriverPhone, Guid? PurchaseOrderId, string? PurchaseOrderNumber, string? DispatchReference, Guid? FromWarehouseId, string? FromPlace,
    Guid ToWarehouseId, decimal DistanceKm, decimal RatePerQuintalKm, decimal? Quintals, decimal Amount, DateOnly? DeliveredOn, Guid? InvoiceId, string? InvoiceNumber,
    string? BillStatus, string BillAccountCode, string? Remark, string Stage, IReadOnlyList<TransportLineDto> Lines, IReadOnlyList<DestinationChangeDto> Changes,
    string Status = "Draft", Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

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

public sealed record LcCostDto(Guid Id, DateOnly Date, string Kind, string? Description, decimal Amount, string AccountCode, string PaidFromAccountCode, string? Reference,
    bool Landed);

/// <param name="Status">Open, Closed or Cancelled.</param>
/// <param name="CifValue">FOB plus freight and insurance: the base customs works duty out on.</param>
/// <param name="LandedValue">FOB plus every cost that is part of the goods (not import VAT, customs withholding or the margin).</param>
public sealed record LetterOfCreditDto(Guid Id, Guid CompanyId, string Number, Guid SupplierId, string SupplierName, string Bank, DateOnly OpeningDate, DateOnly? ExpiryDate,
    string Currency, decimal ForeignAmount, decimal ExchangeRate, Guid OrderId, string OrderNumber, string Status, decimal FobValue, decimal CifValue, decimal LandedCosts,
    decimal LandedValue, decimal RecoverableTaxes, decimal MarginDeposited, IReadOnlyList<LcCostDto> Costs, Guid? ReceiptId, DateOnly? ClosedOn, bool Expired);

public sealed record BuyingJournalLine(string AccountCode, decimal Debit, decimal Credit);

/// <summary>A cost paid on an import LC, to post in the general ledger (Accounting posts it when installed, once per source).</summary>
public sealed record BuyingJournalRequested(Guid SourceId, string SourceNumber, Guid CompanyId, DateOnly PostingDate, string Remark, IReadOnlyList<BuyingJournalLine> Lines,
    DateTimeOffset OccurredAt);

/// <summary>An LC cost removed: Accounting reverses its journal.</summary>
public sealed record BuyingJournalCancelled(Guid SourceId, DateTimeOffset OccurredAt);

/// <summary>One import cost to add to the goods received, credited to <paramref name="AccountCode"/> (Goods in Transit).</summary>
public sealed record ImportLandedCharge(string Description, decimal Amount, string AccountCode);

/// <summary>
/// An LC closed on the goods received: Stock adds the import costs to the receipt's stock value as a landed cost (shared by value), once per source. The
/// receipt must be a submitted receipt of the company whose reference is the LC's purchase order.
/// </summary>
public sealed record ImportLandedCostRequested(Guid SourceId, string LcNumber, Guid CompanyId, Guid ReceiptId, string OrderNumber, DateOnly PostingDate,
    IReadOnlyList<ImportLandedCharge> Charges, DateTimeOffset OccurredAt);

public sealed record TenderLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty);

public sealed record TenderCriterionDto(string Name, string? RecommendedSpec, decimal MeritPoints);

public sealed record SpecificationComponentDto(string Component, string? RecommendedSpec, decimal MeritPoints);

/// <summary>An item's standard specification: the components a tender judges it on.</summary>
public sealed record SpecificationTemplateDto(Guid Id, Guid ItemId, string ItemCode, string ItemName, IReadOnlyList<SpecificationComponentDto> Components, decimal TotalPoints);

public sealed record BidCriterionDto(string Name, string? OfferedSpec, decimal? Points);

/// <param name="TechnicalPercent">Points awarded out of the points possible, once scored.</param>
/// <param name="Rank">Among the qualified bids, by combined score.</param>
public sealed record BidDto(Guid Id, Guid SupplierId, string SupplierName, DateOnly SubmittedOn, IReadOnlyList<decimal> UnitPrices, decimal Total,
    IReadOnlyList<BidCriterionDto> Criteria, string? ScoredBy, decimal? TechnicalPercent, bool Qualified, decimal? PricePercent, decimal? Combined, int? Rank);

public sealed record BidDocumentSaleDto(Guid Id, Guid SupplierId, string SupplierName, DateOnly Date, decimal Amount, string? ReceiptNumber, string? AccountCode);

/// <param name="Stage">Draft, Open, Evaluation, Awarded or Cancelled.</param>
/// <param name="BidType">Technical, TechnicalAndCommercial or Commercial.</param>
public sealed record TenderDto(Guid Id, string? Number, Guid CompanyId, string Title, DateOnly Date, DateOnly ClosingDate, decimal TechnicalWeight, decimal PriceWeight,
    decimal MinimumTechnicalScore, bool TwoEnvelope, IReadOnlyList<string> Committee, IReadOnlyList<TenderLineDto> Lines, IReadOnlyList<TenderCriterionDto> Criteria,
    IReadOnlyList<BidDto> Bids, string Stage, Guid? AwardedBidId, Guid? OrderId, string? OrderNumber, string BidType = "TechnicalAndCommercial",
    decimal BidDocumentPrice = 0m, IReadOnlyList<BidDocumentSaleDto>? DocumentSales = null, string Status = "Draft", Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <param name="LateOrders">Open orders past their required date with goods still to come.</param>
public sealed record SupplierRowDto(Guid SupplierId, string SupplierName, int Orders, decimal Amount, int LateOrders);

public sealed record PurchaseItemRowDto(Guid ItemId, string ItemCode, string ItemName, int Orders, decimal Qty, decimal Amount, decimal LowestRate, decimal HighestRate);

public sealed record PurchaseMonthDto(int EthiopianYear, int EthiopianMonth, int Orders, decimal Amount);

/// <param name="QuotationSavings">Awarded lines' saving against the average price quoted for them.</param>
/// <param name="AwardsWithFewerQuotes">Lines awarded with fewer than three quotations (each needed a reason).</param>
public sealed record PurchaseAnalysisDto(DateOnly From, DateOnly To, int Orders, decimal NetOrdered, decimal Received, int LateOrders, decimal LateValue, int AwaitingApproval,
    int Approved, int FromQuotations, int FromAgreements, int RfqsAwarded, decimal QuotationSavings, int AwardsWithFewerQuotes, IReadOnlyList<SupplierRowDto> BySupplier,
    IReadOnlyList<PurchaseItemRowDto> ByItem, IReadOnlyList<PurchaseMonthDto> ByMonth);

