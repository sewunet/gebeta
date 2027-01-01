namespace Gebeta.Accounting.Contracts;

public static class InvoicingPermissions
{
    public const string InvoicesRead = "accounting.invoices.read";
    public const string InvoicesCreate = "accounting.invoices.create";
    public const string InvoicesEdit = "accounting.invoices.edit";
    public const string InvoicesSubmit = "accounting.invoices.submit";
    public const string InvoicesCancel = "accounting.invoices.cancel";
    public const string PaymentsCreate = "accounting.payments.create";
    public const string PaymentsCancel = "accounting.payments.cancel";

    /// <summary>Submit a purchase invoice that bills more than was received or ordered, or above the order rate, accepting the differences (recorded on it).</summary>
    public const string AcceptMatchDifferences = "accounting.invoices.accept-differences";
}

/// <param name="Issues">NotOnOrder, MoreThanReceived, MoreThanOrdered, RateAboveOrder.</param>
/// <param name="AgainstReceipts">Goods with receipts tracked: limited to what was received; otherwise to what was ordered.</param>
public sealed record InvoiceMatchLineDto(Guid ItemId, string ItemCode, decimal OrderedQty, decimal OrderRate, decimal ReceivedQty, decimal BilledBefore, decimal InvoiceQty,
    decimal InvoiceRate, bool AgainstReceipts, decimal Limit, IReadOnlyList<string> Issues);

/// <summary>A purchase invoice checked against its order and the goods received (three-way match).</summary>
/// <param name="Result">NoOrder (the invoice names none), NotChecked (Buying is not installed), Matched or Differences.</param>
/// <param name="Problems">Plain-language differences, the order's own first (not found, not submitted, another supplier), then per item.</param>
public sealed record InvoiceMatchDto(Guid InvoiceId, string? OrderNumber, string Result, IReadOnlyList<string> Problems, IReadOnlyList<InvoiceMatchLineDto> Lines,
    bool CanAccept, string? AcceptedBy, DateTimeOffset? AcceptedAt);

/// <param name="Unit">The unit the line was written in when not the stock unit, with its size then, the quantity and the price of one.</param>
public sealed record InvoiceLineDto(string Description, decimal Quantity, decimal Rate, decimal Amount, string AccountCode, bool IsService, bool VatApplicable,
    Guid? ItemId = null, string? ItemCode = null, string? Unit = null, decimal? UnitSize = null, decimal? UnitQty = null, decimal? UnitRate = null);

public sealed record InvoiceDto(Guid Id, string? Number, string Kind, Guid CompanyId, Guid PartyId, string PartyName, string? PartyTin, string? SupplierInvoiceNumber,
    DateOnly PostingDate, DateOnly DueDate, string Status, IReadOnlyList<InvoiceLineDto> Lines, decimal NetTotal, decimal VatAmount, decimal GrandTotal,
    decimal WithholdingAmount, decimal PayableAmount, decimal Outstanding, bool IsReturn = false, string? ReturnAgainstNumber = null, bool IsOpening = false,
    string? WithholdingReceiptNumber = null, string? OrderReference = null, bool NeedsPurchaseVoucher = false, string? PurchaseVoucherNumber = null,
    string? SellerName = null, string? SellerIdNumber = null, string? SellerAddress = null, string? SellerPhone = null, decimal TotAmount = 0m, decimal PaidAtTill = 0m,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <summary>What an invoice comes to, worked out by the rules that apply when it is saved, without saving anything.</summary>
public sealed record InvoiceTotalsDto(decimal NetTotal, decimal VatAmount, decimal TotAmount, decimal GrandTotal, decimal WithholdingAmount, decimal WithholdingRatePercent,
    decimal PayableAmount);

public sealed record PaymentDto(Guid Id, string? Number, string Kind, Guid PartyId, string PartyName, Guid InvoiceId, string? InvoiceNumber, decimal Amount,
    string BankAccountCode, DateOnly PostingDate, string? Reference, string Status = "Submitted", IReadOnlyList<PaymentAllocationDto>? Allocations = null,
    Guid? EmployeeAdvanceId = null);

public sealed record PaymentAllocationDto(Guid InvoiceId, string? InvoiceNumber, decimal Amount);

/// <summary>An open purchase invoice due by the proposal's date; <see cref="Outstanding"/> is what is still to pay, after withholding.</summary>
/// <param name="DaysOverdue">Days past the due date on the proposal's date; zero or less when not yet due.</param>
public sealed record ProposedInvoiceDto(Guid InvoiceId, string? Number, string? SupplierInvoiceNumber, DateOnly PostingDate, DateOnly DueDate, int DaysOverdue,
    decimal PayableAmount, decimal Outstanding);

public sealed record ProposedSupplierDto(Guid PartyId, string PartyName, string? PartyTin, decimal Total, IReadOnlyList<ProposedInvoiceDto> Invoices);

/// <summary>Suggested supplier payments: every open purchase invoice due by <see cref="DueBy"/>, grouped by supplier, earliest due first.</summary>
public sealed record PaymentProposalDto(DateOnly DueBy, IReadOnlyList<ProposedSupplierDto> Suppliers, decimal Total);

/// <summary>The payments made by paying a proposal: one per supplier.</summary>
public sealed record PaymentRunDto(IReadOnlyList<PaymentDto> Payments, decimal Total);

/// <summary>
/// A month's VAT closing, or the preview of one (<see cref="Status"/> "Preview", no id). Output less input VAT less the credit brought forward is
/// <see cref="Payable"/> to the Ministry of Revenue by <see cref="DueDate"/>, or a <see cref="CreditCarriedForward"/> to the next month.
/// </summary>
/// <param name="Offset">Output VAT set off against input VAT by the closing journal.</param>
/// <param name="InvoiceOutputVat">Output VAT on the month's invoices (the VAT report); a difference from <see cref="OutputVat"/> was posted by journal.</param>
/// <param name="InvoiceInputVat">Input VAT on the month's invoices; a difference from <see cref="InputVat"/> is e.g. VAT paid at customs.</param>
/// <param name="Status">Preview, Closed, Paid or Cancelled.</param>
public sealed record VatClosingDto(Guid? Id, Guid CompanyId, string Label, DateOnly Start, DateOnly End, DateOnly DueDate, decimal OutputVat, decimal InputVat,
    decimal CreditBroughtForward, decimal Offset, decimal Payable, decimal CreditCarriedForward, decimal InvoiceOutputVat, decimal InvoiceInputVat, string Status,
    Guid? JournalId, string? JournalNumber, DateOnly? PaidOn, string? BankAccountCode, string? PaymentReference, Guid? PaymentJournalId, string? PaymentJournalNumber,
    string? CancelReason, DateTimeOffset? ClosedAt, string? ClosedBy);

public sealed record VatReportRow(string Kind, string? Number, DateOnly Date, string PartyName, string? PartyTin, decimal Net, decimal Vat);

/// <summary>VAT for a period: output VAT on sales minus input VAT on purchases (the monthly VAT return figures).</summary>
public sealed record VatReportDto(DateOnly From, DateOnly To, decimal OutputVat, decimal InputVat, decimal NetPayable, IReadOnlyList<VatReportRow> Rows);

public sealed record WithholdingRow(string? Number, DateOnly Date, string PartyName, string? PartyTin, decimal TaxableAmount, decimal Withheld,
    string? ReceiptNumber = null, string? SupplyType = null, decimal RatePercent = 0m);

/// <summary>Withholding tax deducted from suppliers in a period (to declare and pay) and withheld by customers (to claim).</summary>
/// <summary>One sale in the turnover tax declaration: the goods and services taxed and their rates, and the TOT (credit notes negative).</summary>
public sealed record TurnoverTaxRow(string? Number, DateOnly Date, string PartyName, string? PartyTin, decimal Goods, decimal GoodsRatePercent, decimal Services,
    decimal ServicesRatePercent, decimal Tot);

public sealed record TurnoverTaxReportDto(DateOnly From, DateOnly To, decimal Goods, decimal Services, decimal TotalTot, IReadOnlyList<TurnoverTaxRow> Rows);

public sealed record WithholdingReportDto(DateOnly From, DateOnly To, decimal TotalWithheldFromSuppliers, decimal TotalWithheldByCustomers,
    IReadOnlyList<WithholdingRow> FromSuppliers, IReadOnlyList<WithholdingRow> ByCustomers);

/// <summary>Open amounts of one customer or supplier by how far past the due date they are.</summary>
public sealed record AgeingRow(Guid PartyId, string PartyName, string? PartyTin, decimal NotDue, decimal Days1To30, decimal Days31To60, decimal Days61To90,
    decimal Over90, decimal Total);

/// <summary>Receivables (sales) or payables (purchases) ageing as of a date.</summary>
public sealed record AgeingReportDto(string Kind, DateOnly AsOf, IReadOnlyList<AgeingRow> Rows, AgeingRow Totals);

/// <summary>
/// The withholding receipt the withholding agent (this company) gives the supplier (Proclamation 979/2016, Art. 53;
/// docs/ethiopia.md). The supplier uses it to claim the tax against its own income tax.
/// </summary>
public sealed record WithholdingReceiptDto(Guid InvoiceId, string ReceiptNumber, DateOnly Date, string Status, string AgentName, string AgentTin,
    string SupplierName, string? SupplierTin, string? InvoiceNumber, string? SupplierInvoiceNumber, string SupplyType, decimal TaxableAmount, decimal RatePercent,
    decimal Withheld);

/// <summary>
/// One line of a customer's or supplier's statement. Debit and credit are as the party's account stands in our books: a sales invoice is a
/// debit to the customer, a purchase invoice a credit to the supplier. <see cref="Balance"/> is what is owed after the line (positive = the
/// customer owes us, or we owe the supplier).
/// </summary>
public sealed record PartyStatementLine(DateOnly Date, string Type, string? Number, Guid? DocumentId, string? Reference, DateOnly? DueDate, decimal Debit,
    decimal Credit, decimal Balance);

/// <summary>A statement of account for one party and a date range, with the ageing of what is open at the end (docs/requirements/competitive-features.md #4).</summary>
public sealed record PartyStatementDto(Guid CompanyId, Guid PartyId, string PartyName, string? PartyTin, string Kind, DateOnly From, DateOnly To, decimal Opening,
    IReadOnlyList<PartyStatementLine> Lines, decimal TotalDebit, decimal TotalCredit, decimal Closing, AgeingRow Ageing);

public sealed record AdvanceApplicationDto(Guid InvoiceId, string? InvoiceNumber, DateOnly Date, decimal Amount, decimal VatAmount);

/// <param name="VatAmount">The VAT in the advance (due when it was received); <paramref name="Remaining"/> what is still to set against invoices.</param>
public sealed record CustomerAdvanceDto(Guid Id, string? Number, Guid CompanyId, Guid CustomerId, string CustomerName, DateOnly PostingDate, decimal Amount, decimal VatPercent,
    decimal VatAmount, decimal Applied, decimal Remaining, string BankAccountCode, string? Reference, string? OrderReference, string Status,
    IReadOnlyList<AdvanceApplicationDto> Applications);

