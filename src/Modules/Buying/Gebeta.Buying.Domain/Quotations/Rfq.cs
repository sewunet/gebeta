using Gebeta.SharedKernel;

namespace Gebeta.Buying.Domain.Quotations;

public enum RfqState
{
    Draft,
    Open,
    Closed,
    Awarded,
    Cancelled,
}

/// <summary>An item asked for on a request for quotation.</summary>
public sealed record RfqLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, Guid? WarehouseId);

/// <summary>A supplier's price for one line (excluding VAT); null when the supplier did not quote it.</summary>
public sealed record QuotedPrice(Guid ItemId, decimal? Rate);

/// <summary>A supplier's quotation (pro-forma): its reference and date, how long it is valid, delivery and payment terms, and a price per line excluding VAT.</summary>
public sealed record SupplierQuotation(Guid SupplierId, string SupplierName, string? Reference, DateOnly QuotedOn, DateOnly ValidUntil, int? DeliveryDays, string? PaymentTerms,
    List<QuotedPrice> Prices)
{
    public decimal? RateFor(Guid itemId) => Prices.FirstOrDefault(p => p.ItemId == itemId)?.Rate;
}

/// <summary>Which supplier a line is awarded to, and why when it is not the lowest price or fewer than three quoted it.</summary>
public sealed record LineAward(Guid ItemId, Guid SupplierId, decimal Rate, string? Reason);

/// <summary>
/// A request for quotation (replaces the pro-forma collection done on paper): the items and quantities wanted, sent to suppliers, their quotations recorded
/// and compared line by line, and each line awarded, normally to the lowest valid price. Below the tender threshold, procurement practice asks for at least
/// three quotations; awarding a line quoted by fewer, or not to its lowest price, needs a reason (Federal procurement directive, VERIFY for private
/// companies). The award makes a draft purchase order per supplier at the quoted prices.
/// </summary>
public sealed class RequestForQuotation : DocumentBase
{
    public const int QuotationsExpected = 3;

    private List<RfqLine> _lines = [];
    private List<Guid> _invited = [];
    private List<SupplierQuotation> _quotations = [];
    private List<LineAward> _awards = [];
    private List<string> _orders = [];

    private RequestForQuotation()
    {
    }

    private RequestForQuotation(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
    }

    public override string DocumentType => "Request for Quotation";

    public DateOnly ClosingDate { get; private set; }
    public DateOnly RequiredBy { get; private set; }
    public string? MaterialRequestNumber { get; private set; }
    public string? Terms { get; private set; }
    public RfqState State { get; private set; } = RfqState.Draft;
    public IReadOnlyList<RfqLine> Lines => _lines;
    public IReadOnlyList<Guid> Invited => _invited;
    public IReadOnlyList<SupplierQuotation> Quotations => _quotations;
    public IReadOnlyList<LineAward> Awards => _awards;

    /// <summary>Purchase orders made by the award, by number.</summary>
    public IReadOnlyList<string> Orders => _orders;

    public static RequestForQuotation Create(Guid companyId, DateOnly date, DateOnly closingDate, DateOnly requiredBy, IReadOnlyList<RfqLine> lines, IReadOnlyList<Guid> invited,
        string? materialRequestNumber, string? terms)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(invited);
        if (lines.Count == 0 || lines.Any(l => l.Qty <= 0) || lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("buying.rfq_lines", "Ask for at least one item, each once, with a positive quantity.");
        }

        if (closingDate < date || requiredBy < date)
        {
            throw new DomainException("buying.rfq_dates", "Quotations close, and the goods are wanted, on or after the request date.");
        }

        return new RequestForQuotation(companyId, date)
        {
            ClosingDate = closingDate, RequiredBy = requiredBy, _lines = lines.ToList(), _invited = invited.Distinct().ToList(),
            MaterialRequestNumber = string.IsNullOrWhiteSpace(materialRequestNumber) ? null : materialRequestNumber.Trim(),
            Terms = string.IsNullOrWhiteSpace(terms) ? null : terms.Trim()[..Math.Min(terms.Trim().Length, 2000)],
        };
    }

    /// <summary>Sends the request: the suppliers invited can now quote.</summary>
    public void Open()
    {
        if (State != RfqState.Draft)
        {
            throw new DomainException("buying.rfq_state", $"{Name} is {State}; only a draft is sent.");
        }

        if (_invited.Count == 0)
        {
            throw new DomainException("buying.rfq_suppliers", "Invite at least one supplier.");
        }

        Submit();
        State = RfqState.Open;
    }

    public void Invite(Guid supplierId)
    {
        if (State is not (RfqState.Draft or RfqState.Open))
        {
            throw new DomainException("buying.rfq_state", $"{Name} is {State}.");
        }

        if (!_invited.Contains(supplierId))
        {
            _invited = [.. _invited, supplierId];
        }
    }

    /// <summary>Records (or replaces) a supplier's quotation; the supplier is invited if they were not.</summary>
    public void RecordQuotation(SupplierQuotation quotation)
    {
        ArgumentNullException.ThrowIfNull(quotation);
        if (State != RfqState.Open)
        {
            throw new DomainException("buying.rfq_state", $"Quotations are recorded while {Name} is open.");
        }

        if (quotation.ValidUntil < quotation.QuotedOn)
        {
            throw new DomainException("buying.rfq_validity", "A quotation is valid until a day on or after it was given.");
        }

        if (quotation.Prices.Any(p => _lines.All(l => l.ItemId != p.ItemId) || p.Rate < 0))
        {
            throw new DomainException("buying.rfq_prices", "Quote only the items asked for, at prices of zero or more.");
        }

        if (quotation.Prices.All(p => p.Rate is null))
        {
            throw new DomainException("buying.rfq_prices", "A quotation prices at least one item.");
        }

        _quotations = [.. _quotations.Where(q => q.SupplierId != quotation.SupplierId), quotation];
        Invite(quotation.SupplierId);
    }

    /// <summary>No more quotations: the comparison is made and the lines awarded.</summary>
    public void Close()
    {
        if (State != RfqState.Open)
        {
            throw new DomainException("buying.rfq_state", $"{Name} is {State}; only an open request is closed.");
        }

        if (_quotations.Count == 0)
        {
            throw new DomainException("buying.rfq_none", "No quotation has been recorded; record them, or cancel the request.");
        }

        State = RfqState.Closed;
    }

    /// <summary>For a line, the valid quotations that price it, cheapest first.</summary>
    public IReadOnlyList<(SupplierQuotation Quotation, decimal Rate)> Offers(Guid itemId, DateOnly on) => _quotations
        .Where(q => q.ValidUntil >= on && q.RateFor(itemId) is not null)
        .Select(q => (q, q.RateFor(itemId)!.Value)).OrderBy(x => x.Item2).ThenBy(x => x.q.DeliveryDays ?? int.MaxValue).ThenBy(x => x.q.SupplierName, StringComparer.Ordinal).ToList();

    /// <summary>Awards the lines: each to the chosen supplier (the lowest valid price when not chosen); a line awarded otherwise than to the lowest of three or more needs a reason.</summary>
    public IReadOnlyList<LineAward> Award(IReadOnlyDictionary<Guid, (Guid? SupplierId, string? Reason)> choices, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(choices);
        if (State != RfqState.Closed)
        {
            throw new DomainException("buying.rfq_state", $"Close {Name} before awarding.");
        }

        var awards = new List<LineAward>();
        foreach (var line in _lines)
        {
            var offers = Offers(line.ItemId, on);
            var (chosen, reason) = choices.TryGetValue(line.ItemId, out var c) ? c : (null, null);
            if (offers.Count == 0)
            {
                if (chosen is not null)
                {
                    throw new DomainException("buying.rfq_award", $"No valid quotation prices {line.ItemCode}.");
                }

                continue; // nobody quoted it: not bought here
            }

            var pick = chosen is { } s ? offers.FirstOrDefault(o => o.Quotation.SupplierId == s) : offers[0];
            if (pick.Quotation is null)
            {
                throw new DomainException("buying.rfq_award", $"The supplier chosen for {line.ItemCode} has no valid price for it.");
            }

            var lowest = pick.Rate == offers[0].Rate;
            var needsReason = !lowest || offers.Count < QuotationsExpected;
            if (needsReason && string.IsNullOrWhiteSpace(reason))
            {
                throw new DomainException("buying.rfq_reason", !lowest
                    ? $"{line.ItemCode} goes to {pick.Quotation.SupplierName}, not the lowest price ({offers[0].Quotation.SupplierName}); give the reason."
                    : $"{line.ItemCode} has {offers.Count} valid quotation(s), fewer than {QuotationsExpected}; give the reason.");
            }

            awards.Add(new LineAward(line.ItemId, pick.Quotation.SupplierId, pick.Rate, needsReason ? reason!.Trim()[..Math.Min(reason.Trim().Length, 500)] : null));
        }

        if (awards.Count == 0)
        {
            throw new DomainException("buying.rfq_award", "No line can be awarded: no valid quotation prices any of them.");
        }

        _awards = awards;
        State = RfqState.Awarded;
        return awards;
    }

    public void LinkOrders(IEnumerable<string> numbers) => _orders = [.. _orders, .. numbers];

    public void Withdraw()
    {
        if (State is RfqState.Awarded or RfqState.Cancelled)
        {
            throw new DomainException("buying.rfq_state", $"{Name} is {State}.");
        }

        if (DocStatus == DocStatus.Submitted)
        {
            Cancel();
        }

        State = RfqState.Cancelled;
    }
}

public interface IRfqRepository
{
    Task<RequestForQuotation?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<RequestForQuotation>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(RequestForQuotation rfq);
}
