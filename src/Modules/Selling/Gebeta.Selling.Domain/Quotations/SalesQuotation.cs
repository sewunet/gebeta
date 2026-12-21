using Gebeta.SharedKernel;

namespace Gebeta.Selling.Domain.Quotations;

/// <summary>
/// A quoted line: the list rate and a discount in percent; the customer pays the net rate. <paramref name="UnitCost"/> is what a unit stands at in Stock
/// when the line was priced (never typed in; null when it is not known), and <paramref name="MinMarginPercent"/> the lowest margin the company's policy
/// allows for the item's group (null when no rule applies to the line).
/// </summary>
public sealed record QuotationLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, decimal DiscountPercent, Guid? WarehouseId,
    decimal? UnitCost = null, decimal? MinMarginPercent = null, string? ItemGroup = null, PackedQty? Pack = null)
{
    public decimal NetRate => Pack is { } p ? p.PerStockUnit(p.NetRate(DiscountPercent)) : Math.Round(Rate * (1m - DiscountPercent / 100m), 4, MidpointRounding.AwayFromZero);

    public decimal Amount => Pack?.Net(DiscountPercent) ?? Rounding.ToCurrency(Qty * NetRate);

    /// <summary>The amount before the discount.</summary>
    public decimal Gross => Pack?.Gross ?? Rounding.ToCurrency(Qty * Rate);

    public decimal? Cost => UnitCost is { } c ? Rounding.ToCurrency(Qty * c) : null;

    /// <summary>Margin on the selling price: (net rate − cost) ÷ net rate, in percent; null without a cost or a price.</summary>
    public decimal? MarginPercent => UnitCost is { } c && NetRate > 0m ? Math.Round((NetRate - c) / NetRate * 100m, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>Under its minimum, or its cost is not known so the margin cannot be checked.</summary>
    public bool BelowMinimum => MinMarginPercent is { } min && (MarginPercent is not { } m || m < min);
}

public enum QuotationApproval
{
    NotRequired,
    Pending,
    Approved,
    Rejected,
}

/// <summary>One step in a quotation's approval history: Requested, Approved, Rejected or Revised, by whom and when, for which revision and at what margin.</summary>
public sealed record QuotationApprovalEvent(string Action, string By, DateTimeOffset At, int Revision, decimal? MarginPercent, string? Comment);

/// <summary>The tender a quotation answers: the buyer's reference, when bids close, the product line and the bid bond it asks for (zero or null: none).</summary>
public sealed record TenderTerms(string? Reference, DateOnly? ClosingDate, string? ProductLine, decimal? BidBondRequired);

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
    private List<QuotationApprovalEvent> _approvals = [];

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

    /// <summary>The buyer's tender reference; a quotation with one is a tender bid.</summary>
    public string? TenderReference { get; private set; }

    /// <summary>When the tender closes: the bid cannot be sent after it.</summary>
    public DateOnly? TenderClosingDate { get; private set; }

    public string? ProductLine { get; private set; }
    public decimal? BidBondRequired { get; private set; }

    /// <summary>The salesperson the quotation belongs to: whoever made it.</summary>
    public string? SalesOwner { get; private set; }

    /// <summary>0 as first made; one more each time the draft is changed.</summary>
    public int Revision { get; private set; }

    public QuotationApproval Approval { get; private set; } = QuotationApproval.NotRequired;
    public string? ApprovalRequestedBy { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public IReadOnlyList<QuotationApprovalEvent> Approvals => _approvals;
    public bool IsTender => TenderReference is not null;

    /// <summary>Some line is under its minimum margin (or its cost is unknown): it is sent only once a manager has approved it.</summary>
    public bool NeedsApproval => _lines.Any(l => l.BelowMinimum);

    public decimal? CostTotal => _lines.Any(l => l.Cost is not null) ? _lines.Sum(l => l.Cost ?? 0m) : null;

    /// <summary>The margin of the lines whose cost is known, in percent of their net amount.</summary>
    public decimal? MarginPercent
    {
        get
        {
            var costed = _lines.Where(l => l.Cost is not null).ToList();
            var net = costed.Sum(l => l.Amount);
            return net > 0m ? Math.Round((net - costed.Sum(l => l.Cost!.Value)) / net * 100m, 2, MidpointRounding.AwayFromZero) : null;
        }
    }

    public decimal NetTotal => _lines.Sum(l => l.Amount);
    public decimal DiscountTotal => _lines.Sum(l => l.Gross) - NetTotal;
    public string To => CustomerName ?? ProspectName ?? string.Empty;

    public bool IsExpired(DateOnly today) => State == QuotationState.Sent && ValidUntil < today;

    public static SalesQuotation Create(Guid companyId, DateOnly date, Guid? customerId, string? customerName, string? prospectName, string? prospectTin, DateOnly validUntil,
        IReadOnlyList<QuotationLine> lines, string? deliveryTerms, string? paymentTerms, string? remark, TenderTerms? tender = null, string? salesOwner = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (customerId is null && string.IsNullOrWhiteSpace(prospectName))
        {
            throw new DomainException("selling.quotation_to", "Quote a customer, or name the prospect.");
        }

        CheckLines(lines);
        var t = CheckTender(tender, date, validUntil);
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
            PaymentTerms = Clean(paymentTerms, 300), Remark = Clean(remark, 500), TenderReference = t.Reference, TenderClosingDate = t.ClosingDate,
            ProductLine = t.ProductLine, BidBondRequired = t.BidBondRequired, SalesOwner = Clean(salesOwner, 140),
        };
    }

    /// <summary>
    /// The draft changed (new prices, lines, terms or tender details): the revision goes up and any approval falls away, since it was for the old prices.
    /// The customer stays; a draft waiting for approval is changed only after the decision.
    /// </summary>
    public void Revise(DateOnly validUntil, IReadOnlyList<QuotationLine> lines, string? deliveryTerms, string? paymentTerms, string? remark, TenderTerms? tender,
        string by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (State != QuotationState.Draft)
        {
            throw new DomainException("selling.quotation_state", $"{Name} is {State}; only a draft is changed.");
        }

        if (Approval == QuotationApproval.Pending)
        {
            throw new DomainException("selling.quotation_pending", $"{Name} is waiting for approval; change it after the decision.");
        }

        CheckLines(lines);
        var t = CheckTender(tender, PostingDate, validUntil);
        if (validUntil < PostingDate)
        {
            throw new DomainException("selling.quotation_validity", "A quotation is valid until a day on or after it is made.");
        }

        (_lines, ValidUntil, DeliveryTerms, PaymentTerms, Remark) = (lines.ToList(), validUntil, Clean(deliveryTerms, 300), Clean(paymentTerms, 300), Clean(remark, 500));
        (TenderReference, TenderClosingDate, ProductLine, BidBondRequired) = (t.Reference, t.ClosingDate, t.ProductLine, t.BidBondRequired);
        Revision++;
        (Approval, ApprovalRequestedBy, ApprovedBy, ApprovedAt) = (QuotationApproval.NotRequired, null, null, null);
        _approvals = [.. _approvals, new QuotationApprovalEvent("Revised", by, at, Revision, MarginPercent, null)];
    }

    /// <summary>Asks a manager to approve prices under the minimum margin.</summary>
    public void RequestApproval(string by, DateTimeOffset at)
    {
        if (State != QuotationState.Draft || Approval is QuotationApproval.Pending or QuotationApproval.Approved)
        {
            throw new DomainException("selling.quotation_state", State != QuotationState.Draft ? $"{Name} is {State}; only a draft is sent for approval." : $"{Name} is already {Approval}.");
        }

        if (!NeedsApproval)
        {
            throw new DomainException("selling.quotation_no_approval", $"{Name} is at or above the minimum margin on every line: send it to the customer.");
        }

        (Approval, ApprovalRequestedBy, ApprovedBy, ApprovedAt) = (QuotationApproval.Pending, by, null, null);
        _approvals = [.. _approvals, new QuotationApprovalEvent("Requested", by, at, Revision, MarginPercent, null)];
    }

    /// <summary>A manager approves the prices: someone other than who made the quotation or asked for the approval (the preparer never approves).</summary>
    public void Approve(string by, DateTimeOffset at, string? comment)
    {
        if (Approval != QuotationApproval.Pending)
        {
            throw new DomainException("selling.quotation_not_pending", $"{Name} is not waiting for approval.");
        }

        if (string.Equals(by, CreatedBy, StringComparison.OrdinalIgnoreCase) || string.Equals(by, ApprovalRequestedBy, StringComparison.OrdinalIgnoreCase)
            || string.Equals(by, SalesOwner, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("selling.quotation_own_approval", "Someone other than who prepared the quotation approves its margin.");
        }

        (Approval, ApprovedBy, ApprovedAt) = (QuotationApproval.Approved, by, at);
        _approvals = [.. _approvals, new QuotationApprovalEvent("Approved", by, at, Revision, MarginPercent, Clean(comment, 500))];
    }

    public void Reject(string by, DateTimeOffset at, string reason)
    {
        if (Approval != QuotationApproval.Pending)
        {
            throw new DomainException("selling.quotation_not_pending", $"{Name} is not waiting for approval.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("selling.quotation_reason", "Say why the prices are not approved.");
        }

        if (string.Equals(by, CreatedBy, StringComparison.OrdinalIgnoreCase) || string.Equals(by, ApprovalRequestedBy, StringComparison.OrdinalIgnoreCase)
            || string.Equals(by, SalesOwner, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("selling.quotation_own_approval", "Someone other than who prepared the quotation decides on its margin.");
        }

        Approval = QuotationApproval.Rejected;
        _approvals = [.. _approvals, new QuotationApprovalEvent("Rejected", by, at, Revision, MarginPercent, Clean(reason, 500))];
    }

    private static void CheckLines(IReadOnlyList<QuotationLine> lines)
    {
        if (lines.Count == 0 || lines.Any(l => l.Qty <= 0 || l.Rate < 0 || l.DiscountPercent is < 0 or > 100) || lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("selling.quotation_lines", "Each item appears once, with a positive quantity, a rate and a discount of 0 to 100%.");
        }
    }

    private static TenderTerms CheckTender(TenderTerms? tender, DateOnly date, DateOnly validUntil)
    {
        var reference = Clean(tender?.Reference, 100);
        if (reference is null)
        {
            return new TenderTerms(null, null, Clean(tender?.ProductLine, 60), null);
        }

        if (tender!.ClosingDate is not { } closing || closing < date)
        {
            throw new DomainException("selling.tender_closing", "A tender bid needs the tender's closing date, on or after the bid is made.");
        }

        if (validUntil < closing)
        {
            throw new DomainException("selling.tender_validity", "The bid must stay valid at least until the tender closes.");
        }

        if (tender.BidBondRequired is < 0m)
        {
            throw new DomainException("selling.tender_bond", "The bid bond asked for is zero or more.");
        }

        return new TenderTerms(reference, closing, Clean(tender.ProductLine, 60), tender.BidBondRequired is > 0m ? Rounding.ToCurrency(tender.BidBondRequired.Value) : null);
    }

    /// <summary>
    /// The quotation goes to the customer and can no longer change. Under the minimum margin it goes only once approved; a tender bid only until the tender
    /// closes, and with an active bid bond of at least what the tender asks for (<paramref name="bidBondHeld"/>, expiring no earlier than the closing date).
    /// </summary>
    public void Send(DateOnly today, decimal bidBondHeld = 0m)
    {
        if (State != QuotationState.Draft)
        {
            throw new DomainException("selling.quotation_state", $"{Name} is {State}; only a draft is sent.");
        }

        if (NeedsApproval && Approval != QuotationApproval.Approved)
        {
            var under = string.Join("; ", _lines.Where(l => l.BelowMinimum).Select(l => l.MarginPercent is { } m
                ? $"{l.ItemCode} {m:0.##}% (minimum {l.MinMarginPercent:0.##}%)"
                : $"{l.ItemCode} cost not known (minimum {l.MinMarginPercent:0.##}%)"));
            throw new DomainException("selling.quotation_margin", Approval == QuotationApproval.Pending
                ? $"{Name} is waiting for a manager to approve its margin: {under}."
                : $"Under the minimum margin: {under}. Send it for approval, or change the prices.");
        }

        if (TenderClosingDate is { } closing && today > closing)
        {
            throw new DomainException("selling.tender_closed", $"Tender {TenderReference} closed on {closing:yyyy-MM-dd}; the bid can no longer be submitted.");
        }

        if (BidBondRequired is { } bond && bidBondHeld < bond)
        {
            throw new DomainException("selling.tender_bond_missing",
                $"Tender {TenderReference} asks for a bid bond of {bond:N2}; record one (active, expiring no earlier than the closing date) before submitting the bid.");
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
