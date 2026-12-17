using Gebeta.SharedKernel;

namespace Gebeta.Buying.Domain.Tenders;

/// <summary>An item asked for in a tender, and how many.</summary>
public sealed record TenderLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty);

/// <summary>A technical requirement bids are scored on: what is asked for and the most points it can earn.</summary>
public sealed record TenderCriterion(string Name, string? RecommendedSpec, decimal MeritPoints);

/// <summary>What a supplier offers against one criterion, and the points the committee gave it.</summary>
public sealed record BidCriterion(string Name, string? OfferedSpec, decimal? Points);

/// <summary>
/// A supplier's bid: a unit price for every line, what it offers against each criterion, and the committee's scoring.
/// </summary>
public sealed record Bid(Guid Id, Guid SupplierId, string SupplierName, DateOnly SubmittedOn, IReadOnlyList<decimal> UnitPrices, IReadOnlyList<BidCriterion> Criteria,
    string? ScoredBy, DateTimeOffset? ScoredAt)
{
    public bool IsScored => ScoredAt is not null;
}

/// <summary>A bid's place in the evaluation: technical score, whether it qualified, price score, the combined score and the rank among qualified bids.</summary>
public sealed record BidResult(Guid BidId, string SupplierName, decimal Total, decimal? TechnicalPercent, bool Qualified, decimal? PricePercent, decimal? Combined, int? Rank);

/// <summary>What bidders submit and how bids are judged.</summary>
public enum TenderBidType
{
    /// <summary>Technical proposals only, scored on the criteria; no prices (they are agreed with the winner afterwards).</summary>
    Technical,

    /// <summary>Technical proposals and prices, weighed together (one or two envelopes).</summary>
    TechnicalAndCommercial,

    /// <summary>Prices only: the lowest total ranks first.</summary>
    Commercial,
}

/// <summary>A bid document sold to (collected by) a supplier; only a supplier who has it may bid.</summary>
public sealed record BidDocumentSale(Guid Id, Guid SupplierId, string SupplierName, DateOnly Date, decimal Amount, string? ReceiptNumber, string? AccountCode);

public enum TenderStage
{
    Draft,

    /// <summary>Published: bids are received until the closing date.</summary>
    Open,

    /// <summary>Bidding closed: the committee scores the bids.</summary>
    Evaluation,

    /// <summary>A bid won and its purchase order was made.</summary>
    Awarded,

    Cancelled,
}

/// <summary>
/// A tender (replaces <c>tender_bidding_settings</c>, <c>tender_specification</c> and <c>supplier_specification_score</c>): items asked for, technical criteria
/// with merit points, the committee that scores, and how bids are weighed: a technical and a price weight adding up to 100%, a minimum technical score to
/// qualify, and one or two envelopes. With two envelopes the prices of bids that did not qualify technically are never weighed. The price score of a qualified
/// bid is the lowest qualified total over its total; the combined score ranks the qualified bids, and the award makes the winner's purchase order.
/// </summary>
public sealed class Tender : DocumentBase
{
    private List<TenderLine> _lines = [];
    private List<TenderCriterion> _criteria = [];
    private List<string> _committee = [];
    private List<Bid> _bids = [];
    private List<BidDocumentSale> _documentSales = [];

    private Tender()
    {
        Title = string.Empty;
    }

    private Tender(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        Title = string.Empty;
    }

    public override string DocumentType => "Tender";

    public string Title { get; private set; }
    public TenderBidType BidType { get; private set; } = TenderBidType.TechnicalAndCommercial;

    /// <summary>What a supplier pays for the bid document (0: free, but it must still be collected).</summary>
    public decimal BidDocumentPrice { get; private set; }

    public IReadOnlyList<BidDocumentSale> DocumentSales => _documentSales;
    public DateOnly ClosingDate { get; private set; }
    public decimal TechnicalWeight { get; private set; }
    public decimal PriceWeight { get; private set; }

    /// <summary>The technical score (percent) a bid needs to qualify.</summary>
    public decimal MinimumTechnicalScore { get; private set; }

    /// <summary>Two envelopes: prices are weighed only for bids that qualified technically.</summary>
    public bool TwoEnvelope { get; private set; }

    public IReadOnlyList<TenderLine> Lines => _lines;
    public IReadOnlyList<TenderCriterion> Criteria => _criteria;

    /// <summary>Usernames of the committee members; when there are none, anyone allowed to evaluate scores.</summary>
    public IReadOnlyList<string> Committee => _committee;

    public IReadOnlyList<Bid> Bids => _bids;
    public bool BiddingClosed { get; private set; }
    public Guid? AwardedBidId { get; private set; }
    public Guid? OrderId { get; private set; }
    public string? OrderNumber { get; private set; }

    public TenderStage Stage => DocStatus switch
    {
        DocStatus.Draft => TenderStage.Draft,
        DocStatus.Cancelled => TenderStage.Cancelled,
        _ when AwardedBidId is not null => TenderStage.Awarded,
        _ when BiddingClosed => TenderStage.Evaluation,
        _ => TenderStage.Open,
    };

    public decimal PossiblePoints => _criteria.Sum(c => c.MeritPoints);

    public static Tender Create(Guid companyId, DateOnly date, string title, DateOnly closingDate, decimal technicalWeight, decimal priceWeight, decimal minimumTechnicalScore,
        bool twoEnvelope, IReadOnlyList<string> committee, IReadOnlyList<TenderLine> lines, IReadOnlyList<TenderCriterion> criteria,
        TenderBidType bidType = TenderBidType.TechnicalAndCommercial, decimal bidDocumentPrice = 0m)
    {
        ArgumentNullException.ThrowIfNull(committee);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(criteria);
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200)
        {
            throw new DomainException("buying.tender_title", "Give the tender a title (at most 200 characters).");
        }

        if (closingDate < date)
        {
            throw new DomainException("buying.tender_closing", "Bidding cannot close before the tender is made.");
        }

        // The bid type fixes the weights: technical only, prices only, or both weighed as given.
        (technicalWeight, priceWeight, minimumTechnicalScore, twoEnvelope) = bidType switch
        {
            TenderBidType.Technical => (100m, 0m, minimumTechnicalScore, false),
            TenderBidType.Commercial => (0m, 100m, 0m, false),
            _ => (technicalWeight, priceWeight, minimumTechnicalScore, twoEnvelope),
        };
        if (technicalWeight < 0m || priceWeight < 0m || technicalWeight + priceWeight != 100m)
        {
            throw new DomainException("buying.tender_weights", "The technical and price weights add up to 100%.");
        }

        if (bidType == TenderBidType.TechnicalAndCommercial && (technicalWeight == 0m || priceWeight == 0m))
        {
            throw new DomainException("buying.tender_weights", "A technical and commercial tender weighs both; for one of them only, choose a technical or a commercial tender.");
        }

        if (bidDocumentPrice < 0m || Rounding.ToCurrency(bidDocumentPrice) != bidDocumentPrice)
        {
            throw new DomainException("buying.tender_document", "The bid document price is zero or a positive amount in birr and cents.");
        }

        if (bidType == TenderBidType.Commercial && criteria.Count > 0)
        {
            throw new DomainException("buying.tender_criteria", "A commercial tender is judged on price only and has no technical criteria.");
        }

        if (minimumTechnicalScore is < 0m or > 100m)
        {
            throw new DomainException("buying.tender_minimum", "The minimum technical score is between 0% and 100%.");
        }

        if (lines.Count == 0 || lines.Any(l => l.Qty <= 0m) || lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("buying.tender_lines", "List the items asked for, each once with a positive quantity.");
        }

        var list = criteria.Select(c => c with { Name = c.Name?.Trim() ?? string.Empty, RecommendedSpec = string.IsNullOrWhiteSpace(c.RecommendedSpec) ? null : c.RecommendedSpec.Trim() })
            .ToList();
        if (list.Any(c => c.Name.Length is 0 or > 200 || c.MeritPoints <= 0m || c.RecommendedSpec?.Length > 500)
            || list.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
        {
            throw new DomainException("buying.tender_criteria", "Each criterion has a unique name (at most 200 characters) and positive merit points.");
        }

        if (technicalWeight > 0m && list.Count == 0)
        {
            throw new DomainException("buying.tender_criteria", "A tender with a technical weight needs technical criteria to score.");
        }

        return new Tender(companyId, date)
        {
            Title = title.Trim(), BidType = bidType, BidDocumentPrice = bidDocumentPrice, ClosingDate = closingDate, TechnicalWeight = technicalWeight, PriceWeight = priceWeight, MinimumTechnicalScore = minimumTechnicalScore,
            TwoEnvelope = twoEnvelope, _lines = lines.ToList(), _criteria = list,
            _committee = committee.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim().ToLowerInvariant()).Distinct().ToList(),
        };
    }

    /// <summary>
    /// A supplier buys (collects) the bid document while the tender is open, once; the caller posts the money received. Only a supplier with the
    /// document may bid.
    /// </summary>
    public BidDocumentSale SellDocument(Guid supplierId, string supplierName, DateOnly date, string? receiptNumber, string? accountCode)
    {
        if (Stage != TenderStage.Open)
        {
            throw new DomainException("buying.tender_not_open", $"{Name} is not open: bid documents are sold while it is published and bidding has not closed.");
        }

        if (date > ClosingDate || date < PostingDate)
        {
            throw new DomainException("buying.tender_document_date", $"Bid documents of {Name} are sold from {PostingDate:yyyy-MM-dd} to the closing date {ClosingDate:yyyy-MM-dd}.");
        }

        if (_documentSales.Any(d => d.SupplierId == supplierId))
        {
            throw new DomainException("buying.tender_document_twice", $"{supplierName} already has the bid document of {Name}.");
        }

        if (BidDocumentPrice > 0m && string.IsNullOrWhiteSpace(accountCode))
        {
            throw new DomainException("buying.tender_document_account", "Choose the cash or bank account the bid document was paid into.");
        }

        var sale = new BidDocumentSale(Guid.CreateVersion7(), supplierId, supplierName, date, BidDocumentPrice,
            string.IsNullOrWhiteSpace(receiptNumber) ? null : receiptNumber.Trim(), BidDocumentPrice > 0m ? accountCode!.Trim() : null);
        _documentSales = [.. _documentSales, sale];
        return sale;
    }

    /// <summary>Records a supplier's bid while bidding is open (one bid per supplier, on or before the closing date).</summary>
    public Bid AddBid(Guid supplierId, string supplierName, DateOnly submittedOn, IReadOnlyList<decimal> unitPrices, IReadOnlyDictionary<string, string?> offered)
    {
        ArgumentNullException.ThrowIfNull(unitPrices);
        ArgumentNullException.ThrowIfNull(offered);
        if (Stage != TenderStage.Open)
        {
            throw new DomainException("buying.tender_not_open", $"{Name} is not open for bids.");
        }

        if (submittedOn > ClosingDate)
        {
            throw new DomainException("buying.tender_late", $"Bidding on {Name} closed on {ClosingDate:yyyy-MM-dd}; a late bid is not accepted.");
        }

        if (_bids.Any(b => b.SupplierId == supplierId))
        {
            throw new DomainException("buying.tender_bid_twice", $"{supplierName} has already bid on {Name}.");
        }

        if (!_documentSales.Any(d => d.SupplierId == supplierId))
        {
            throw new DomainException("buying.tender_no_document", $"{supplierName} has not bought the bid document of {Name}; only suppliers with the document may bid.");
        }

        if (BidType == TenderBidType.Technical)
        {
            if (unitPrices.Count > 0)
            {
                throw new DomainException("buying.tender_prices", $"{Name} is a technical tender: bids carry no prices.");
            }
        }
        else if (unitPrices.Count != _lines.Count || unitPrices.Any(p => p <= 0m || Rounding.ToCurrency(p) != p))
        {
            throw new DomainException("buying.tender_prices", "Give a positive unit price (birr and cents) for every item asked for.");
        }

        var byName = offered.ToDictionary(p => p.Key.Trim(), p => p.Value, StringComparer.OrdinalIgnoreCase);
        var bid = new Bid(Guid.CreateVersion7(), supplierId, supplierName, submittedOn, unitPrices.ToList(),
            _criteria.Select(c => new BidCriterion(c.Name, byName.TryGetValue(c.Name, out var spec) && !string.IsNullOrWhiteSpace(spec) ? spec.Trim() : null, null)).ToList(),
            null, null);
        if (BidType == TenderBidType.Commercial)
        {
            bid = bid with { ScoredBy = "price only", ScoredAt = new DateTimeOffset(submittedOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) }; // nothing to score
        }
        _bids = [.. _bids, bid];
        return bid;
    }

    /// <summary>Closes bidding; the committee then scores the bids.</summary>
    public void CloseBidding()
    {
        if (Stage != TenderStage.Open)
        {
            throw new DomainException("buying.tender_not_open", $"{Name} is not open for bids.");
        }

        if (_bids.Count == 0)
        {
            throw new DomainException("buying.tender_no_bids", $"{Name} has no bids to evaluate.");
        }

        BiddingClosed = true;
    }

    /// <summary>A committee member scores one bid: points for every criterion, each from 0 to its merit points.</summary>
    public void Score(Guid bidId, IReadOnlyDictionary<string, decimal> points, string by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (Stage != TenderStage.Evaluation)
        {
            throw new DomainException("buying.tender_not_evaluation", $"Bids on {Name} are scored after bidding closes and before the award.");
        }

        if (BidType == TenderBidType.Commercial)
        {
            throw new DomainException("buying.tender_commercial", $"{Name} is judged on price only; there is nothing to score.");
        }

        if (_committee.Count > 0 && !_committee.Contains(by.ToLowerInvariant()))
        {
            throw new DomainException("buying.tender_committee", $"Only the committee of {Name} scores its bids.");
        }

        var index = _bids.FindIndex(b => b.Id == bidId);
        if (index < 0)
        {
            throw new DomainException("buying.tender_bid", "That bid is not on this tender.");
        }

        var byName = points.ToDictionary(p => p.Key.Trim(), p => p.Value, StringComparer.OrdinalIgnoreCase);
        var scored = _bids[index].Criteria.Select(c =>
        {
            var merit = _criteria.Single(x => x.Name == c.Name).MeritPoints;
            if (!byName.TryGetValue(c.Name, out var value))
            {
                throw new DomainException("buying.tender_score", $"Score every criterion: {c.Name} has no points.");
            }

            if (value < 0m || value > merit || decimal.Round(value, 2) != value)
            {
                throw new DomainException("buying.tender_score", $"The points for {c.Name} are between 0 and {merit}.");
            }

            return c with { Points = value };
        }).ToList();
        var list = _bids.ToList();
        list[index] = list[index] with { Criteria = scored, ScoredBy = by, ScoredAt = at };
        _bids = list;
    }

    public decimal TotalOf(Bid bid)
    {
        ArgumentNullException.ThrowIfNull(bid);
        return bid.UnitPrices.Count == 0 ? 0m : _lines.Select((l, i) => Rounding.ToCurrency(l.Qty * bid.UnitPrices[i])).Sum();
    }

    /// <summary>
    /// The evaluation: technical percent of each scored bid, qualified at the minimum; price percent (lowest qualified total over the bid's total) and the
    /// combined score for qualified bids (with one envelope, a bid that did not qualify still shows its price score, but is not ranked); ranks by combined score.
    /// </summary>
    public IReadOnlyList<BidResult> Results()
    {
        var possible = PossiblePoints;
        var technical = _bids.ToDictionary(b => b.Id, b => !b.IsScored || BidType == TenderBidType.Commercial ? (decimal?)null
            : possible == 0m ? 100m : Math.Round(b.Criteria.Sum(c => c.Points ?? 0m) * 100m / possible, 2));
        var qualified = _bids.Where(b => BidType == TenderBidType.Commercial || technical[b.Id] is { } t && t >= MinimumTechnicalScore).ToList();
        var lowest = BidType != TenderBidType.Technical && qualified.Count > 0 ? qualified.Min(TotalOf) : (decimal?)null;
        var results = _bids.Select(b =>
        {
            var total = TotalOf(b);
            var isQualified = qualified.Contains(b);
            decimal? price = lowest is { } low && (isQualified || (!TwoEnvelope && b.IsScored)) ? Math.Round(Math.Min(low, total) * 100m / total, 2) : null;
            decimal? combined = !isQualified ? null
                : BidType switch
                {
                    TenderBidType.Technical => technical[b.Id],
                    TenderBidType.Commercial => price,
                    _ => price is { } p ? Math.Round((technical[b.Id]!.Value * TechnicalWeight + p * PriceWeight) / 100m, 2) : null,
                };
            return new BidResult(b.Id, b.SupplierName, total, technical[b.Id], isQualified, price, combined, null);
        }).ToList();
        var ranked = results.Where(r => r.Combined is not null).OrderByDescending(r => r.Combined).ThenBy(r => r.Total).Select((r, i) => (r.BidId, Rank: i + 1))
            .ToDictionary(x => x.BidId, x => x.Rank);
        return results.Select(r => r with { Rank = ranked.TryGetValue(r.BidId, out var rank) ? rank : null }).OrderBy(r => r.Rank ?? int.MaxValue).ToList();
    }

    /// <summary>Awards the tender to a qualified bid (the best ranked when none is named) once every bid is scored; the caller makes the purchase order.</summary>
    public Bid Award(Guid? bidId)
    {
        if (Stage != TenderStage.Evaluation)
        {
            throw new DomainException("buying.tender_not_evaluation", $"{Name} is awarded after bidding closes, once.");
        }

        if (_bids.Any(b => !b.IsScored))
        {
            throw new DomainException("buying.tender_unscored", $"Score every bid on {Name} first.");
        }

        var results = Results();
        var winner = bidId is { } chosen ? results.SingleOrDefault(r => r.BidId == chosen) : results.FirstOrDefault(r => r.Rank == 1);
        if (winner is null || !winner.Qualified)
        {
            throw new DomainException("buying.tender_award", "Only a bid that qualified technically can win.");
        }

        AwardedBidId = winner.BidId;
        return _bids.Single(b => b.Id == winner.BidId);
    }

    public void RecordOrder(Guid orderId, string orderNumber) => (OrderId, OrderNumber) = (orderId, orderNumber);
}

public interface ITenderRepository
{
    Task<Tender?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Tender>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(Tender tender);
}
