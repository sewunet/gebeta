using Gebeta.Selling.Domain.Guarantees;
using Gebeta.Selling.Domain.Margins;
using Gebeta.Selling.Domain.Quotations;
using Gebeta.SharedKernel;

namespace Gebeta.Selling.Tests;

public class TenderBidTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly DateOnly Day = new(2026, 12, 1);
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static QuotationLine Line(decimal rate, decimal? cost, decimal? min, decimal discount = 0m) =>
        new(Guid.CreateVersion7(), "CEM", "Cement", "bag", 10m, rate, discount, null, cost, min, "Building materials");

    private static SalesQuotation Bid(TenderTerms? tender, params QuotationLine[] lines)
    {
        var q = SalesQuotation.Create(Company, Day, Guid.CreateVersion7(), "ERA", null, null, Day.AddDays(100), lines, null, null, null, tender, "abebe");
        q.AssignName("QTN-1");
        q.CreatedBy = "abebe";
        return q;
    }

    [Fact]
    public void Margin_is_on_the_net_selling_price_and_an_unknown_cost_counts_as_below()
    {
        Assert.Equal(20m, Line(1_000m, 800m, 15m).MarginPercent);
        Assert.Equal(11.11m, Line(1_000m, 800m, 15m, discount: 10m).MarginPercent); // net 900
        Assert.True(Line(1_000m, 800m, 25m).BelowMinimum);
        Assert.False(Line(1_000m, 800m, 20m).BelowMinimum); // exactly at the minimum is allowed
        Assert.True(Line(1_000m, null, 10m).BelowMinimum);
        Assert.False(Line(1_000m, null, null).BelowMinimum); // no rule: not checked
        Assert.Equal(-25m, Line(800m, 1_000m, null).MarginPercent); // selling at a loss
    }

    [Fact]
    public void A_group_rule_wins_over_the_default()
    {
        var p = MarginPolicy.For(Company);
        p.Set(10m, [new MarginRule(" Steel ", 8m)]);
        Assert.Equal((8m, 10m, 10m), (p.MinimumFor("STEEL")!.Value, p.MinimumFor("Cement")!.Value, p.MinimumFor(null)!.Value));
        p.Set(null, []);
        Assert.Null(p.MinimumFor("Steel"));
        Assert.Throws<DomainException>(() => p.Set(100m, []));
    }

    [Fact]
    public void Under_the_minimum_it_is_sent_only_once_someone_else_approves()
    {
        var q = Bid(null, Line(900m, 800m, 15m));
        Assert.True(q.NeedsApproval);
        Assert.Throws<DomainException>(() => q.Send(Day));
        q.RequestApproval("abebe", At);
        Assert.Throws<DomainException>(() => q.Approve("abebe", At, null)); // the preparer never approves
        Assert.Throws<DomainException>(() => q.Revise(Day.AddDays(30), [Line(1_000m, 800m, 15m)], null, null, null, null, "abebe", At)); // waiting
        q.Approve("hana", At, "ok");
        q.Send(Day);
        Assert.Equal(QuotationState.Sent, q.State);
    }

    [Fact]
    public void Revising_raises_the_revision_and_drops_the_approval()
    {
        var q = Bid(null, Line(900m, 800m, 15m));
        q.RequestApproval("abebe", At);
        q.Approve("hana", At, null);
        q.Revise(Day.AddDays(30), [Line(850m, 800m, 15m)], null, null, null, null, "abebe", At);
        Assert.Equal((1, QuotationApproval.NotRequired), (q.Revision, q.Approval));
        Assert.Throws<DomainException>(() => q.Send(Day)); // the approval was for the old price
        Assert.Throws<DomainException>(() => Bid(null, Line(1_000m, 800m, 15m)).RequestApproval("abebe", At)); // nothing to approve
    }

    [Fact]
    public void A_tender_bid_goes_before_closing_and_with_its_bid_bond()
    {
        var tender = new TenderTerms("ERA/NCB/1", Day.AddDays(10), "Cement", 20_000m);
        Assert.Throws<DomainException>(() => Bid(tender with { ClosingDate = null }, Line(1_000m, 800m, 15m)));
        Assert.Throws<DomainException>(() => Bid(tender with { ClosingDate = Day.AddDays(200) }, Line(1_000m, 800m, 15m))); // valid only 100 days
        var q = Bid(tender, Line(1_000m, 800m, 15m));
        Assert.Throws<DomainException>(() => q.Send(Day, 19_999m));
        Assert.Throws<DomainException>(() => q.Send(Day.AddDays(11), 20_000m)); // closed
        q.Send(Day.AddDays(10), 20_000m);
        Assert.Equal(QuotationState.Sent, q.State);
    }

    [Fact]
    public void A_guarantee_covers_a_bid_only_while_active_until_the_closing_date()
    {
        var g = SalesGuarantee.Create(Company, GuaranteeKind.BidBond, GuaranteeForm.Cpo, null, null, "ERA", 20_000m, "CBE", "CPO 1", Day, Day.AddDays(9), null);
        Assert.False(g.Covers(Day.AddDays(10)));
        g.Extend(Day.AddDays(40));
        Assert.True(g.Covers(Day.AddDays(10)));
        Assert.Throws<DomainException>(() => g.Settle(GuaranteeState.Forfeited, Day, null)); // why it was kept
        g.Settle(GuaranteeState.Returned, Day.AddDays(20), null);
        Assert.False(g.Covers(Day.AddDays(10)));
        Assert.Throws<DomainException>(() => g.Extend(Day.AddDays(60)));
    }
}
