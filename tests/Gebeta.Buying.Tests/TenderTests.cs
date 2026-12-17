using Gebeta.Buying.Domain.Tenders;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Tests;

public class TenderTests
{
    private static readonly Guid Company = Guid.CreateVersion7();

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static Tender Tender(bool twoEnvelope) => Gebeta.Buying.Domain.Tenders.Tender.Create(Company, D(2026, 11, 1), "Water pumps for the plant", D(2026, 11, 15), 70m, 30m, 60m,
        twoEnvelope, ["almaz"], [new TenderLine(Guid.CreateVersion7(), "PUMP", "Water pump", "pcs", 10m)],
        [new TenderCriterion("Flow rate", "At least 50 m³/h", 40m), new TenderCriterion("Warranty", "Two years", 30m), new TenderCriterion("Delivery", "Within 30 days", 30m)]);

    private static (Tender Tender, Guid X, Guid Y, Guid Z) Scored(bool twoEnvelope)
    {
        var t = Tender(twoEnvelope);
        t.AssignName("TND-1");
        t.Submit();
        var x = BuyAndBid(t, "Supplier X", D(2026, 11, 10), [1_000m], new Dictionary<string, string?> { ["Flow rate"] = "60 m³/h" });
        var y = BuyAndBid(t, "Supplier Y", D(2026, 11, 12), [900m], new Dictionary<string, string?>());
        var z = BuyAndBid(t, "Supplier Z", D(2026, 11, 15), [700m], new Dictionary<string, string?>());
        t.CloseBidding();
        Dictionary<string, decimal> P(decimal a, decimal b, decimal c) => new() { ["Flow rate"] = a, ["Warranty"] = b, ["Delivery"] = c };
        t.Score(x.Id, P(40m, 25m, 20m), "almaz", DateTimeOffset.UtcNow); // 85%
        t.Score(y.Id, P(30m, 20m, 20m), "almaz", DateTimeOffset.UtcNow); // 70%
        t.Score(z.Id, P(20m, 20m, 10m), "almaz", DateTimeOffset.UtcNow); // 50%: below the 60% minimum
        return (t, x.Id, y.Id, z.Id);
    }

    [Fact]
    public void The_best_combined_score_of_the_qualified_bids_wins_and_with_two_envelopes_an_unqualified_price_is_never_weighed()
    {
        var (t, x, y, z) = Scored(twoEnvelope: true);
        var r = t.Results().ToDictionary(b => b.BidId);
        // Lowest qualified total 9,000: X 10,000 scores 90 on price, (85 × 70 + 90 × 30) / 100 = 86.5; Y (70 × 70 + 100 × 30) / 100 = 79.
        Assert.Equal((85m, 90m, 86.5m, 1), (r[x].TechnicalPercent!.Value, r[x].PricePercent!.Value, r[x].Combined!.Value, r[x].Rank!.Value));
        Assert.Equal((79m, 2), (r[y].Combined!.Value, r[y].Rank!.Value));
        Assert.Equal((false, (decimal?)null, (int?)null), (r[z].Qualified, r[z].PricePercent, r[z].Rank)); // the cheapest, but never opened
        Assert.Equal(x, t.Award(null).Id);
    }

    [Fact]
    public void Bids_close_on_the_closing_date_only_the_committee_scores_and_an_unqualified_bid_cannot_win()
    {
        var t = Tender(twoEnvelope: false);
        t.AssignName("TND-2");
        t.Submit();
        Assert.Throws<DomainException>(() => t.AddBid(Guid.CreateVersion7(), "Late", D(2026, 11, 16), [1m], new Dictionary<string, string?>()));
        var (scored, _, _, z) = Scored(twoEnvelope: false);
        Assert.NotNull(scored.Results().Single(b => b.BidId == z).PricePercent); // one envelope: shown, though not ranked
        Assert.Throws<DomainException>(() => scored.Award(z));

        var u = Tender(twoEnvelope: true);
        u.AssignName("TND-3");
        u.Submit();
        var bid = BuyAndBid(u, "X", D(2026, 11, 2), [1m], new Dictionary<string, string?>());
        u.CloseBidding();
        Assert.Throws<DomainException>(() => u.Score(bid.Id, new Dictionary<string, decimal> { ["Flow rate"] = 1m, ["Warranty"] = 1m, ["Delivery"] = 1m }, "someone", DateTimeOffset.UtcNow));
        Assert.Throws<DomainException>(() => u.Award(null)); // not scored yet
    }

    /// <summary>A supplier collects the bid document, then bids.</summary>
    private static Bid BuyAndBid(Tender t, string name, DateOnly date, IReadOnlyList<decimal> prices, Dictionary<string, string?> specs)
    {
        var supplier = Guid.CreateVersion7();
        t.SellDocument(supplier, name, date, $"R-{name}", "1110");
        return t.AddBid(supplier, name, date, prices, specs);
    }

    [Fact]
    public void Only_a_supplier_who_bought_the_bid_document_may_bid_and_it_is_sold_once_while_the_tender_is_open()
    {
        var t = Gebeta.Buying.Domain.Tenders.Tender.Create(Company, D(2026, 11, 1), "Cement", D(2026, 11, 15), 70m, 30m, 60m, true, [],
            [new TenderLine(Guid.CreateVersion7(), "CEM", "Cement", "bag", 100m)], [new TenderCriterion("Grade", "42.5R", 100m)], TenderBidType.TechnicalAndCommercial, 500m);
        var supplier = Guid.CreateVersion7();
        Assert.Throws<DomainException>(() => t.SellDocument(supplier, "Dangote", D(2026, 11, 2), "R-1", "1110")); // still a draft
        t.AssignName("TND-4");
        t.Submit();
        Assert.Throws<DomainException>(() => t.AddBid(supplier, "Dangote", D(2026, 11, 3), [900m], new Dictionary<string, string?>())); // no document
        Assert.Throws<DomainException>(() => t.SellDocument(supplier, "Dangote", D(2026, 11, 2), "R-1", null)); // 500 birr paid into which account?
        var sale = t.SellDocument(supplier, "Dangote", D(2026, 11, 2), "R-1", "1110");
        Assert.Equal((500m, "1110"), (sale.Amount, sale.AccountCode));
        Assert.Throws<DomainException>(() => t.SellDocument(supplier, "Dangote", D(2026, 11, 3), "R-2", "1110")); // once
        Assert.Throws<DomainException>(() => t.SellDocument(Guid.CreateVersion7(), "Late", D(2026, 11, 16), "R-3", "1110")); // after closing
        t.AddBid(supplier, "Dangote", D(2026, 11, 3), [900m], new Dictionary<string, string?> { ["Grade"] = "42.5R" });
    }

    [Fact]
    public void A_commercial_tender_ranks_on_price_alone_and_a_technical_one_on_the_technical_score_without_prices()
    {
        var line = new TenderLine(Guid.CreateVersion7(), "CEM", "Cement", "bag", 100m);
        var commercial = Gebeta.Buying.Domain.Tenders.Tender.Create(Company, D(2026, 11, 1), "Cement", D(2026, 11, 15), 0m, 0m, 0m, false, [], [line], [],
            TenderBidType.Commercial);
        commercial.AssignName("TND-5");
        commercial.Submit();
        var dear = BuyAndBid(commercial, "Dear", D(2026, 11, 2), [1_000m], new Dictionary<string, string?>());
        var cheap = BuyAndBid(commercial, "Cheap", D(2026, 11, 3), [800m], new Dictionary<string, string?>());
        commercial.CloseBidding();
        Assert.Throws<DomainException>(() => commercial.Score(cheap.Id, new Dictionary<string, decimal>(), "x", DateTimeOffset.UtcNow)); // nothing to score
        var r = commercial.Results().ToDictionary(b => b.BidId);
        Assert.Equal((100m, 1, 80m, 2), (r[cheap.Id].Combined!.Value, r[cheap.Id].Rank!.Value, r[dear.Id].Combined!.Value, r[dear.Id].Rank!.Value));
        Assert.Equal(cheap.Id, commercial.Award(null).Id);

        var technical = Gebeta.Buying.Domain.Tenders.Tender.Create(Company, D(2026, 11, 1), "Design of the warehouse", D(2026, 11, 15), 0m, 0m, 70m, true, [], [line],
            [new TenderCriterion("Approach", null, 60m), new TenderCriterion("Team", null, 40m)], TenderBidType.Technical);
        Assert.Equal((100m, 0m, false), (technical.TechnicalWeight, technical.PriceWeight, technical.TwoEnvelope));
        technical.AssignName("TND-6");
        technical.Submit();
        var supplier = Guid.CreateVersion7();
        technical.SellDocument(supplier, "Consultant", D(2026, 11, 2), null, null); // free document
        Assert.Throws<DomainException>(() => technical.AddBid(supplier, "Consultant", D(2026, 11, 3), [1m], new Dictionary<string, string?>())); // no prices
        var proposal = technical.AddBid(supplier, "Consultant", D(2026, 11, 3), [], new Dictionary<string, string?> { ["Approach"] = "Steel frame" });
        technical.CloseBidding();
        technical.Score(proposal.Id, new Dictionary<string, decimal> { ["Approach"] = 50m, ["Team"] = 30m }, "x", DateTimeOffset.UtcNow);
        var result = technical.Results().Single();
        Assert.Equal((80m, (decimal?)null, 80m, 1), (result.TechnicalPercent!.Value, result.PricePercent, result.Combined!.Value, result.Rank!.Value));
        Assert.Equal(proposal.Id, technical.Award(null).Id);
        Assert.Equal(TenderStage.Awarded, technical.Stage);
    }
}
