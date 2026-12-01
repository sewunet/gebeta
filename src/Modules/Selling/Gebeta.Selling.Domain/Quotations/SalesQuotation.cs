using Gebeta.SharedKernel;

namespace Gebeta.Selling.Domain.Quotations;

/// <summary>A quoted line: the list rate and a discount in percent; the customer pays the net rate.</summary>
public sealed record QuotationLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal DiscountPercent, Guid? WarehouseId)
{
    public decimal NetRate => Math.Round(Rate * (1m - DiscountPercent / 100m), 4, MidpointRounding.AwayFromZero);

    public decimal Amount => Rounding.ToCurrency(Qty * NetRate);
}

public enum QuotationState
{
    Draft,
    Sent,
    Accepted,
    Lost,
    Cancelled,
}

/// <summary>
/// A quotation to a customer, printed as the pro-forma invoice Ethiopian buyers ask for before they can buy (their own purchasing needs it to compare and
/// approve): the items at our prices with any discount, VAT, how long the prices hold, delivery and payment terms. It may go to a prospect who is not yet a
/// customer; accepting it then needs the customer set up. Accepting makes the sales order at the quoted net prices; a lost quotation keeps why.
/// </summary>
public sealed class SalesQuotation : DocumentBase
{
    private List<QuotationLine> _lines = [];

    private SalesQuotation()
    {
    }

    private SalesQuotation(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
    }

    public override string DocumentType => "Sales Quotation";

    public Guid? CustomerId { get; private set; }
    public string? CustomerName { get; private set; }

    /// <summary>For a prospect not yet a customer: the name and TIN printed on the pro-forma.</summary>
    public string? ProspectName { get; private set; }

    public string? ProspectTin { get; private set; }
    public DateOnly ValidUntil { get; private set; }
    public string? DeliveryTerms { get; private set; }
    public string? PaymentTerms { get; private set; }
    public string? Remark { get; private set; }
    public QuotationState State { get; private set; } = QuotationState.Draft;
    public string? LostReason { get; private set; }
    public string? OrderNumber { get; private set; }
    public Guid? OrderId { get; private set; }
    public IReadOnlyList<QuotationLine> Lines => _lines;
    public decimal NetTotal => _lines.Sum(l => l.Amount);
    public decimal DiscountTotal => _lines.Sum(l => Rounding.ToCurrency(l.Qty * l.Rate)) - NetTotal;
    public string To => CustomerName ?? ProspectName ?? string.Empty;

    public bool IsExpired(DateOnly today) => State == QuotationState.Sent && ValidUntil < today;

    public static SalesQuotation Create(Guid companyId, DateOnly date, Guid? customerId, string? customerName, string? prospectName, string? prospectTin, DateOnly validUntil,
        IReadOnlyList<QuotationLine> lines, string? deliveryTerms, string? paymentTerms, string? remark)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (customerId is null && string.IsNullOrWhiteSpace(prospectName))
        {
            throw new DomainException("selling.quotation_to", "Quote a customer, or name the prospect.");
        }

        if (lines.Count == 0 || lines.Any(l => l.Qty <= 0 || l.Rate < 0 || l.DiscountPercent is < 0 or > 100) || lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("selling.quotation_lines", "Each item appears once, with a positive quantity, a rate and a discount of 0 to 100%.");
        }

        if (validUntil < date)
        {
            throw new DomainException("selling.quotation_validity", "A quotation is valid until a day on or after it is made.");
        }

        var tin = string.IsNullOrWhiteSpace(prospectTin) ? null : new string(prospectTin.Where(char.IsAsciiDigit).ToArray());
        if (tin is not null && tin.Length != 10)
        {
            throw new DomainException("selling.quotation_tin", "A TIN has 10 digits.");
        }

        return new SalesQuotation(companyId, date)
        {
            CustomerId = customerId, CustomerName = customerName, ProspectName = customerId is null ? prospectName!.Trim()[..Math.Min(prospectName.Trim().Length, 140)] : null,
            ProspectTin = customerId is null ? tin : null, ValidUntil = validUntil, _lines = lines.ToList(), DeliveryTerms = Clean(deliveryTerms, 300),
            PaymentTerms = Clean(paymentTerms, 300), Remark = Clean(remark, 500),
        };
    }

    /// <summary>The quotation goes to the customer: it is numbered as sent and can no longer change.</summary>
    public void Send()
    {
        if (State != QuotationState.Draft)
        {
            throw new DomainException("selling.quotation_state", $"{Name} is {State}; only a draft is sent.");
        }

        Submit();
        State = QuotationState.Sent;
    }

    /// <summary>The customer accepted: the order made from it is recorded. A prospect becomes the customer chosen for the order.</summary>
    public void Accept(Guid customerId, string customerName, Guid orderId, string orderNumber, DateOnly today)
    {
        if (State != QuotationState.Sent)
        {
            throw new DomainException("selling.quotation_state", $"{Name} is {State}; a sent quotation is accepted.");
        }

        if (ValidUntil < today)
        {
            throw new DomainException("selling.quotation_expired", $"{Name} expired on {ValidUntil:yyyy-MM-dd}; quote again with today's prices.");
        }

        if (CustomerId is { } c && c != customerId)
        {
            throw new DomainException("selling.quotation_customer", "The order is for the customer the quotation was made to.");
        }

        (CustomerId, CustomerName, OrderId, OrderNumber, State) = (customerId, customerName, orderId, orderNumber, QuotationState.Accepted);
    }

    public void MarkLost(string reason)
    {
        if (State != QuotationState.Sent)
        {
            throw new DomainException("selling.quotation_state", $"{Name} is {State}; a sent quotation is marked lost.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("selling.quotation_reason", "Say why it was lost (price, delivery time, a competitor…).");
        }

        (State, LostReason) = (QuotationState.Lost, reason.Trim()[..Math.Min(reason.Trim().Length, 300)]);
    }

    public void Withdraw()
    {
        if (State is not (QuotationState.Draft or QuotationState.Sent))
        {
            throw new DomainException("selling.quotation_state", $"{Name} is {State}.");
        }

        if (DocStatus == DocStatus.Submitted)
        {
            Cancel();
        }

        State = QuotationState.Cancelled;
    }

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}

public interface ISalesQuotationRepository
{
    Task<SalesQuotation?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SalesQuotation>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    void Add(SalesQuotation quotation);
}
