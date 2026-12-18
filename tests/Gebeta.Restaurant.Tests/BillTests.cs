using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Tests;

public class BillTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 16, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static GuestOrder Order(ServiceType service = ServiceType.Takeaway, bool includes = false, params OrderedDish[] dishes)
    {
        var outlet = Outlet.Create(Guid.NewGuid(), new OutletDetails("BOLE", "Bole", null, null, [ServiceType.DineIn, ServiceType.Takeaway], new TimeOnly(5, 0), 10m, includes,
            FastingRule.ShowFastingFirst, null, true));
        outlet.ReplaceRooms([new Room(Guid.Empty, "Hall", null, [new(Guid.Empty, "1", 4, TableShape.Square, 0, 0)])]);
        var order = GuestOrder.Open(Guid.NewGuid(), outlet, service, service == ServiceType.DineIn ? [outlet.Rooms[0].Tables[0].Id] : [], Today, new OrderCharges(includes, 10m, "VAT", 15m),
            new OrderGuest(1, "Hana", "0911223344", null, null));
        order.Send(Guid.NewGuid(), dishes, "abebe", Now);
        return order;
    }

    private static OrderedDish Dish(decimal price, decimal quantity = 1m, decimal packaging = 0m) =>
        new(Guid.NewGuid(), "SHIRO", "Shiro", null, quantity, price, [], null, true, Guid.NewGuid(), "Kitchen", packaging);

    private static PaymentInput Pay(PaymentMethod method, decimal amount, string? number = null, decimal? tendered = null) => new(method, amount, number, tendered);

    private static Bill Paid(GuestOrder order, Buyer? buyer, params PaymentInput[] payments)
    {
        var bill = Bill.Draft(Guid.NewGuid(), order, [], null, null, null);
        bill.Pay("BIL-1", Today, Guid.NewGuid(), buyer, payments, null, "sara", Now);
        order.Settle(bill);
        return bill;
    }

    [Fact]
    public void Packaging_is_charged_per_portion_taken_away_with_vat_but_no_service_charge()
    {
        var order = Order(dishes: [Dish(200m, 2m, 15m), Dish(100m, 0.5m, 15m), Dish(40m)]);
        // dishes 490, boxes 3 x 15; service charge on the dishes only
        Assert.Equal(new GuestPrice(535m, 49m, 87.60m, 671.60m, 45m), order.Total());
        Assert.Equal(0m, Order(ServiceType.DineIn, dishes: [Dish(200m, 2m, 15m)]).Total().Packaging);
        Assert.Equal(268m, Order(includes: true, dishes: [Dish(253m, 1m, 15m)]).Total().Total); // a price with charges includes the box's VAT
    }

    [Fact]
    public void An_order_is_split_and_finished_when_everything_is_paid()
    {
        var order = Order(dishes: [Dish(100m, 3m), Dish(40m)]);
        var beer = order.Lines[0].Id;
        var first = Bill.Draft(Guid.NewGuid(), order, [(beer, 1m)], null, null, null);
        Assert.Equal(126.50m, first.Total);
        first.Pay("BIL-1", Today, Guid.NewGuid(), null, [Pay(PaymentMethod.Cash, 126.50m, tendered: 200m)], " FS-12 ", "sara", Now);
        order.Settle(first);
        Assert.Equal((OrderStatus.Open, 2m, "FS-12"), (order.Status, order.Lines[0].Unbilled, first.FiscalReceiptNumber));
        Assert.Throws<DomainException>(() => Bill.Draft(Guid.NewGuid(), order, [(beer, 3m)], null, null, null));
        Assert.Throws<DomainException>(() => order.Cancel("Left", "sara", Now)); // part is paid
        Assert.Throws<DomainException>(() => order.CancelLine(beer, 3m, "Left", "sara", Now));

        var rest = Bill.Draft(Guid.NewGuid(), order, [], null, null, null);
        Assert.Equal(order.Total().Total, first.Total + rest.Total);
        order.CancelLine(beer, 2m, "Left", "sara", Now);
        order.CancelLine(order.Lines.Single(l => l.UnitPrice == 40m).Id, null, "Left", "sara", Now);
        Assert.Equal(OrderStatus.Paid, order.Status); // nothing is left to pay
    }

    [Fact]
    public void A_discount_lowers_tax_and_service_charge_alike_and_needs_a_reason()
    {
        var order = Order(dishes: [Dish(200m, 1m, 15m)]);
        var bill = Bill.Draft(Guid.NewGuid(), order, [], 10m, null, "Regular guest");
        Assert.Equal((27.03m, 243.22m), (bill.Discount, bill.Total)); // of 270.25
        Assert.Equal(bill.Total, bill.Net + bill.ServiceCharge + bill.Tax);
        Assert.Equal((31.72m, 18m, 13.50m), (bill.Tax, bill.ServiceCharge, bill.Packaging));
        Assert.Throws<DomainException>(() => Bill.Draft(Guid.NewGuid(), order, [], null, 271m, "Too much"));
        Assert.Throws<DomainException>(() => Bill.Draft(Guid.NewGuid(), order, [], 10m, 5m, "Both"));
        var silent = Bill.Draft(Guid.NewGuid(), order, [], null, 20.25m, " ");
        Assert.Throws<DomainException>(() => silent.Pay("B", Today, Guid.NewGuid(), null, [Pay(PaymentMethod.Cash, 250m)], null, "sara", Now));

        var free = Bill.Draft(Guid.NewGuid(), order, [], 100m, null, "Staff meal");
        free.Pay("B", Today, Guid.NewGuid(), null, [], null, "sara", Now);
        order.Settle(free);
        Assert.Equal((0m, 0m, OrderStatus.Paid), (free.Total, free.Tax, order.Status));
    }

    [Fact]
    public void Payments_must_add_up_and_show_their_transaction()
    {
        GuestOrder Fresh() => Order(dishes: [Dish(200m)]); // 253.00
        var mixed = Paid(Fresh(), null, Pay(PaymentMethod.Telebirr, 200m, " ccb1x2 "), Pay(PaymentMethod.Cash, 53m, tendered: 100m));
        Assert.Equal("CCB1X2", mixed.Payments[0].TransactionNumber);
        foreach (var wrong in new PaymentInput[][]
        {
            [Pay(PaymentMethod.Cash, 250m)], [Pay(PaymentMethod.Telebirr, 253m)], [Pay(PaymentMethod.CbeBirr, 253m, " ")], [Pay(PaymentMethod.Credit, 253m)],
            [Pay(PaymentMethod.Cash, 253m, tendered: 200m)], [Pay(PaymentMethod.Cash, 300m), Pay(PaymentMethod.Cash, -47m)],
            [Pay(PaymentMethod.Telebirr, 200m, "A"), Pay(PaymentMethod.Telebirr, 53m, "a")],
        })
        {
            Assert.Throws<DomainException>(() => Paid(Fresh(), null, wrong));
        }

        Assert.Throws<DomainException>(() => Paid(Fresh(), new Buyer(null, "Abay PLC", "123"), Pay(PaymentMethod.Cash, 253m)));
        Assert.Throws<DomainException>(() => Paid(Fresh(), new Buyer(null, null, "0012345678"), Pay(PaymentMethod.Cash, 253m)));
        Assert.Equal("0012345678", Paid(Fresh(), new Buyer(null, "Abay PLC", "0012345678"), Pay(PaymentMethod.Card, 253m)).BuyerTin);
    }

    [Fact]
    public void A_refund_is_never_more_than_was_paid_and_credit_is_not_paid_out()
    {
        var bill = Paid(Order(dishes: [Dish(200m)]), new Buyer(Guid.NewGuid(), "Abay PLC", null), Pay(PaymentMethod.Credit, 153m), Pay(PaymentMethod.Cash, 100m));
        var key = Guid.NewGuid();
        void Refund(Guid id, PaymentMethod method, decimal amount) => bill.Refund(id, Guid.NewGuid(), method, amount, null, "Cold food", "sara", Now);
        Assert.Throws<DomainException>(() => Refund(Guid.NewGuid(), PaymentMethod.Cash, 101m));
        Refund(key, PaymentMethod.Cash, 60m);
        Refund(key, PaymentMethod.Cash, 60m); // sent again
        Assert.Equal(60m, bill.Refunded);
        Refund(Guid.NewGuid(), PaymentMethod.Credit, 153m);
        Assert.Throws<DomainException>(() => Refund(Guid.NewGuid(), PaymentMethod.Credit, 1m));
        Refund(Guid.NewGuid(), PaymentMethod.Cash, 40m);
        Assert.Equal(bill.Total, bill.Refunded);
        Assert.Throws<DomainException>(() => Refund(Guid.NewGuid(), PaymentMethod.Cash, 1m));
    }

    [Fact]
    public void A_dish_cancelled_after_the_bill_was_given_is_marked()
    {
        var order = Order(dishes: [Dish(100m, 3m)]);
        order.CancelLine(order.Lines[0].Id, 1m, "Wrong", "sara", Now);
        order.MarkBillPrinted(Now);
        order.CancelLine(order.Lines[0].Id, 1m, "Guest says so", "sara", Now);
        Assert.Equal([("Guest says so", true), ("Wrong", false)], order.Lines.Where(l => l.IsCancelled).Select(l => (l.CancelReason!, l.AfterBill)));
        order.Send(Guid.NewGuid(), [Dish(40m)], "abebe", Now);
        Assert.Null(order.BillPrintedAt);
    }

    private static Shift ShiftOf(DateTimeOffset at)
    {
        var outlet = Outlet.Create(Guid.NewGuid(), new OutletDetails("BOLE", "Bole", null, null, [ServiceType.Takeaway], new TimeOnly(5, 0), 10m, false, FastingRule.ShowFastingFirst, null, true));
        var shift = Shift.Open(outlet, "sara", Today, 0m, at);
        shift.AssignNumber("SHF-1");
        return shift;
    }

    private static Bill Sell(Shift shift, Buyer? buyer, decimal price, params PaymentInput[] payments)
    {
        var bill = Bill.Draft(Guid.NewGuid(), Order(dishes: [Dish(price, 1m, 15m)]), [], null, null, null);
        bill.Pay($"BIL-{price}", Today, shift.Id, buyer, payments, null, "sara", Now);
        return bill;
    }

    [Fact]
    public void A_shift_gives_one_sale_for_walk_in_guests_and_one_for_each_buyer_who_needs_an_invoice()
    {
        var (shift, next) = (ShiftOf(Now), ShiftOf(Now.AddHours(8)));
        var cash = Sell(shift, null, 200m, Pay(PaymentMethod.Cash, 270.25m));
        var wallet = Sell(shift, null, 100m, Pay(PaymentMethod.Telebirr, 143.75m, "T1"));
        var withTin = Sell(shift, new Buyer(null, "Abay PLC", "0012345678"), 300m, Pay(PaymentMethod.Card, 396.75m));
        var credit = Sell(shift, new Buyer(Guid.NewGuid(), "Blue Nile", null), 400m, Pay(PaymentMethod.Credit, 500m), Pay(PaymentMethod.Cash, 23.25m));
        cash.Refund(Guid.NewGuid(), shift.Id, PaymentMethod.Cash, 70.25m, null, "Cold", "sara", Now); // the same shift: less was sold
        withTin.Refund(Guid.NewGuid(), next.Id, PaymentMethod.Cash, 96.75m, null, "Cold", "sara", Now.AddHours(9));

        var sales = ShiftSale.Of(shift, [cash, wallet, withTin, credit]);
        Assert.Equal([shift.Id, withTin.Id, credit.Id], sales.Select(s => s.Id).Order(Comparer<Guid>.Create((a, b) => Place(a).CompareTo(Place(b)))));
        int Place(Guid id) => id == shift.Id ? 0 : id == withTin.Id ? 1 : 2;
        var walkIn = sales[0];
        Assert.Equal((343.75m, shift.Id), (walkIn.Parts.Total, walkIn.Id));
        Assert.Equal([new(PaymentMethod.Cash, 200m), new(PaymentMethod.Telebirr, 143.75m)], walkIn.Received);
        Assert.Equal(396.75m, sales.Single(s => s.Id == withTin.Id).Parts.Total); // the later refund is not this shift's
        Assert.Equal([new(PaymentMethod.Cash, 23.25m)], sales.Single(s => s.Id == credit.Id).Received);

        var back = Assert.Single(ShiftSale.Of(next, [withTin]));
        Assert.Equal((withTin.Id, 96.75m), (back.AgainstId!.Value, back.Parts.Total));
        Assert.Equal([new(PaymentMethod.Cash, 96.75m)], back.Received);
    }

    [Fact]
    public void Refunds_in_parts_take_back_exactly_the_tax_of_the_bill()
    {
        var bill = Sell(ShiftOf(Now), null, 200m, Pay(PaymentMethod.Cash, 270.25m));
        var at = Now;
        foreach (var amount in new[] { 33.33m, 100.01m, 136.91m })
        {
            bill.Refund(Guid.NewGuid(), Guid.NewGuid(), PaymentMethod.Cash, amount, null, "Cold", "sara", at = at.AddMinutes(1));
        }

        var parts = bill.RefundParts();
        Assert.Equal([33.33m, 100.01m, 136.91m], parts.Select(p => p.Parts.Total));
        Assert.Equal(new SaleParts(200m, 15m, 20m, 35.25m), parts.Aggregate(SaleParts.None, (sum, p) => sum + p.Parts));
    }
}
