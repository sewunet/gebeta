using Gebeta.SharedKernel;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Tests;

public class SalesRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Etbc = Guid.NewGuid();
    private static readonly Guid Product = Guid.NewGuid();
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Store = Guid.NewGuid();

    private static AllocationLine Line(decimal qty = 300m, Guid? buyer = null, string region = "Addis Ababa") =>
        new(Guid.Empty, buyer ?? Etbc, "ETBC", "0012345678", BuyerChannel.Trading, region, Product, "PW50", "Plantation white, 50 kg", 50m, Item, Store, qty, 3_000m);

    private static SugarAllocation Submitted(params AllocationLine[] lines)
    {
        var allocation = SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 8), "Tahsas 2019", lines.Length == 0 ? [Line()] : lines, null);
        allocation.AssignName("ALC-1");
        allocation.Submit();
        return allocation;
    }

    private static SalePayment Cpo(decimal amount, decimal withheld = 0m, string? receipt = "WH-1") =>
        new(SalePaymentMethod.Cpo, "CPO-1", "CBE", new DateOnly(2026, 12, 14), amount, "1120", withheld, withheld > 0m ? receipt : null);

    private static LoadingOrder Order(SugarAllocation allocation, decimal qty, SalePayment payment, decimal? available = null) =>
        LoadingOrder.Create(allocation, allocation.Lines[0].Id, new DateOnly(2026, 12, 15), qty, available ?? allocation.Lines[0].Qty, 15m, payment, "3-a1", "Getachew", null);

    [Fact]
    public void An_allocation_gives_each_buyer_one_line_per_product_and_region_within_a_quarter()
    {
        var allocation = SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 8), "Tahsas 2019", [Line(), Line(100m, region: "Oromia")], null);
        Assert.Equal((400m, 20m, 1_200_000m), (allocation.Qty, allocation.Tonnes, allocation.Amount));
        Assert.All(allocation.Lines, l => Assert.NotEqual(Guid.Empty, l.Id));
        Assert.Throws<DomainException>(() => SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 8), "x", [Line(), Line(region: " addis ababa ")], null));
        Assert.Throws<DomainException>(() => SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2027, 6, 8), "x", [Line()], null)); // half a year
        Assert.Throws<DomainException>(() => SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1), "x", [Line()], null));
        Assert.Throws<DomainException>(() => SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 8), "x", [Line(0m)], null));
        Assert.Throws<DomainException>(() => SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 8), "x", [], null));
    }

    [Fact]
    public void An_order_is_taken_on_a_submitted_allocation_within_its_period_and_balance()
    {
        var draft = SugarAllocation.Create(Company, new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 8), "Tahsas 2019", [Line()], null);
        Assert.Throws<DomainException>(() => Order(draft, 10m, Cpo(34_500m)));
        var allocation = Submitted();
        Assert.Throws<DomainException>(() => Order(allocation, 150m, Cpo(0m), available: 100m));
        Assert.Throws<DomainException>(() => LoadingOrder.Create(allocation, allocation.Lines[0].Id, new DateOnly(2027, 1, 9), 10m, 300m, 15m, Cpo(0m), null, "x", null));
        var order = Order(allocation, 200m, Cpo(672_000m, 18_000m));
        Assert.Equal((600_000m, 90_000m, 690_000m, 672_000m, 3m, 10m), (order.Net, order.Vat, order.Total, order.Payable, order.WithholdingPercent, order.Tonnes));
        Assert.Equal("3-A1", order.TruckPlate);
    }

    [Fact]
    public void The_buyer_pays_the_order_exactly_before_it_is_submitted()
    {
        var allocation = Submitted();
        Order(allocation, 200m, Cpo(690_000m)).EnsurePaid();                                                                  // 600,000 and 15% VAT, nothing withheld
        var short_ = Order(allocation, 200m, Cpo(600_000m));
        Assert.Throws<DomainException>(short_.EnsurePaid);                                                                    // VAT left out
        Assert.Throws<DomainException>(() => Order(allocation, 200m, Cpo(672_000m, 18_000m, receipt: null)));                 // withheld without the receipt
        Assert.Throws<DomainException>(() => Order(allocation, 10m, Cpo(0m, 40_000m)));                                       // more than the price
        var unpaid = Order(allocation, 200m, new SalePayment(SalePaymentMethod.Cpo, null, null, null, 0m, null, 0m, null));
        Assert.Throws<DomainException>(unpaid.EnsurePaid);
        var late = Order(allocation, 200m, Cpo(690_000m) with { PaidOn = new DateOnly(2026, 12, 16) });
        Assert.Throws<DomainException>(late.EnsurePaid);                                                                      // paid after the order
        var paid = Order(allocation, 200m, Cpo(672_000m, 18_000m));
        paid.EnsurePaid();
        Assert.True(paid.IsPaid);
    }

    [Fact]
    public void A_paid_order_is_loaded_truck_by_truck_never_beyond_it_and_cancelled_only_while_nothing_is_loaded()
    {
        var order = Order(Submitted(), 200m, Cpo(690_000m));
        Assert.Throws<DomainException>(() => GatePass.Create(order, new DateOnly(2026, 12, 15), 10m, "3-A1", null, "Getachew", null, null, null)); // not submitted
        order.AssignName("LO-1");
        order.Submit();
        Assert.Throws<DomainException>(() => GatePass.Create(order, new DateOnly(2026, 12, 14), 10m, "3-A1", null, "Getachew", null, null, null)); // before the order
        Assert.Throws<DomainException>(() => GatePass.Create(order, new DateOnly(2026, 12, 15), 10m, " ", null, "Getachew", null, null, null));    // no plate
        var pass = GatePass.Create(order, new DateOnly(2026, 12, 15), 120m, "3-a1", "tr-9", "Getachew", null, "Gate 2", null);
        Assert.Equal(("3-A1", "TR-9", 6m, true), (pass.TruckPlate, pass.Trailer, pass.Tonnes, pass.IssuesStock));
        order.RecordLoading(120m);
        Assert.Throws<DomainException>(() => order.RecordLoading(81m));
        Assert.Throws<DomainException>(() => GatePass.Create(order, new DateOnly(2026, 12, 15), 81m, "3-B2", null, "Abebe", null, null, null));
        Assert.Throws<DomainException>(() => order.CancelSale(Guid.NewGuid()));
        order.UndoLoading(120m);
        var note = Guid.NewGuid();
        order.CancelSale(note);
        Assert.Equal((DocStatus.Cancelled, (Guid?)note), (order.DocStatus, order.CreditNoteId));
    }
}
