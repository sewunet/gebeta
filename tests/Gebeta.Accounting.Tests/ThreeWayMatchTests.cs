using Gebeta.Accounting.Domain.Invoicing;

namespace Gebeta.Accounting.Tests;

public class ThreeWayMatchTests
{
    private static readonly Guid Caustic = Guid.CreateVersion7();
    private static readonly Guid Haulage = Guid.CreateVersion7();
    private static readonly Guid Lime = Guid.CreateVersion7();

    // 100 bags of caustic soda at 2,000 (60 received on the goods received note), and haulage as a service at 15,000.
    private static readonly MatchOrderLine[] Order =
    [
        new(Caustic, "CAUSTIC", 100m, 2_000m, 60m, IsStockItem: true),
        new(Haulage, "HAUL", 1m, 15_000m, 0m, IsStockItem: false),
    ];

    private static readonly Dictionary<Guid, decimal> Nothing = [];

    [Fact]
    public void Goods_are_billed_up_to_what_was_received_and_services_up_to_what_was_ordered()
    {
        var ok = ThreeWayMatch.Check(Order, Nothing, [(Caustic, "CAUSTIC", 60m, 2_000m), (Haulage, "HAUL", 1m, 15_000m)], receiptsTracked: true);
        Assert.All(ok, r => Assert.Empty(r.Issues));

        var tooMuch = ThreeWayMatch.Check(Order, Nothing, [(Caustic, "CAUSTIC", 61m, 2_000m)], receiptsTracked: true).Single();
        Assert.Equal([MatchIssue.MoreThanReceived], tooMuch.Issues);
        Assert.Equal((60m, true), (tooMuch.Limit, tooMuch.AgainstReceipts));

        var service = ThreeWayMatch.Check(Order, Nothing, [(Haulage, "HAUL", 2m, 15_000m)], receiptsTracked: true).Single();
        Assert.Equal([MatchIssue.MoreThanOrdered], service.Issues); // a service is never "received" on a GRN
    }

    [Fact]
    public void What_earlier_invoices_billed_counts_and_a_debit_note_gives_it_back()
    {
        var billed = new Dictionary<Guid, decimal> { [Caustic] = 50m };
        Assert.Equal([MatchIssue.MoreThanReceived], ThreeWayMatch.Check(Order, billed, [(Caustic, "CAUSTIC", 20m, 2_000m)], true).Single().Issues);
        Assert.Empty(ThreeWayMatch.Check(Order, billed, [(Caustic, "CAUSTIC", 10m, 2_000m)], true).Single().Issues);
        var afterDebitNote = new Dictionary<Guid, decimal> { [Caustic] = 40m }; // 50 billed, 10 sent back on a debit note
        Assert.Empty(ThreeWayMatch.Check(Order, afterDebitNote, [(Caustic, "CAUSTIC", 20m, 2_000m)], true).Single().Issues);
    }

    [Fact]
    public void A_rate_above_the_order_and_an_item_not_on_it_are_differences()
    {
        var dearer = ThreeWayMatch.Check(Order, Nothing, [(Caustic, "CAUSTIC", 10m, 2_000m), (Caustic, "CAUSTIC", 10m, 2_100m)], true).Single();
        Assert.Equal([MatchIssue.RateAboveOrder], dearer.Issues);
        Assert.Equal((20m, 2_100m), (dearer.InvoiceQty, dearer.InvoiceRate));
        Assert.Empty(ThreeWayMatch.Check(Order, Nothing, [(Caustic, "CAUSTIC", 10m, 1_950m)], true).Single().Issues); // cheaper is fine
        Assert.Equal([MatchIssue.NotOnOrder], ThreeWayMatch.Check(Order, Nothing, [(Lime, "LIME", 1m, 10m)], true).Single().Issues);
    }

    [Fact]
    public void Without_stock_receipts_goods_are_checked_against_the_order()
    {
        var r = ThreeWayMatch.Check(Order, Nothing, [(Caustic, "CAUSTIC", 100m, 2_000m)], receiptsTracked: false).Single();
        Assert.Equal((false, 100m), (r.AgainstReceipts, r.Limit));
        Assert.Empty(r.Issues);
    }
}
