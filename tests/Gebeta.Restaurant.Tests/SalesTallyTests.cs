using Gebeta.Restaurant.Application;
using Gebeta.Restaurant.Domain;

namespace Gebeta.Restaurant.Tests;

public class SalesTallyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 30, 0, TimeSpan.Zero); // 13:30 in Addis Ababa
    private static readonly DateOnly Today = new(2026, 12, 18); // Tahsas 9, 2019
    private static readonly (Guid Shiro, Guid Coffee) Item = (Guid.NewGuid(), Guid.NewGuid());

    private static Outlet Place()
    {
        var outlet = Outlet.Create(Guid.NewGuid(), new OutletDetails("BOLE", "Bole", null, null, [ServiceType.DineIn, ServiceType.Takeaway], new TimeOnly(5, 0), 10m, false, FastingRule.ShowFastingFirst, null, true));
        outlet.ReplaceRooms([new Room(Guid.Empty, "Hall", null, [new(Guid.Empty, "1", 4, TableShape.Square, 0, 0)])]);
        return outlet;
    }

    private static GuestOrder Order(Outlet outlet, DateOnly day, string? phone = null)
    {
        var order = GuestOrder.Open(Guid.NewGuid(), outlet, phone is null ? ServiceType.DineIn : ServiceType.Takeaway, phone is null ? [outlet.Rooms[0].Tables[0].Id] : [], day, new OrderCharges(false, 10m, "VAT", 15m),
            new OrderGuest(3, phone is null ? null : "Hana", phone, null, null));
        OrderedDish Dish(Guid id, string name, decimal price, params ChosenAddOn[] addOns) => new(id, name, name, null, 1m, price, addOns, null, true, Guid.Empty, "Kitchen");
        order.Send(Guid.NewGuid(), [Dish(Item.Shiro, "Shiro", 180m, new ChosenAddOn("Extra injera", null, 20m)), Dish(Item.Coffee, "Coffee", 40m)], "abebe", Now.AddMinutes(-40));
        order.CreatedAt = Now.AddMinutes(-40);
        return order;
    }

    private static Bill Pay(GuestOrder order, DateOnly day, DateTimeOffset at, decimal? discountPercent = null, params (Guid, decimal)[] lines)
    {
        var bill = Bill.Draft(Guid.NewGuid(), order, lines, discountPercent, null, "Regular guest");
        bill.Pay("BIL-1", day, Guid.NewGuid(), null, [new(PaymentMethod.Cash, bill.Total, null, null)], null, "sara", at);
        (bill.CreatedAt, bill.CreatedBy) = (at, "sara");
        order.Settle(bill);
        return bill;
    }

    private static SoldBill Sold(GuestOrder order, Bill bill) => new(bill, order.Service, "Abebe", order.Guests, order.CreatedAt, order.GuestName, order.Phone);

    [Fact]
    public void A_split_bill_counts_its_guests_once_and_dishes_share_discounts_and_refunds()
    {
        var outlet = Place();
        var tally = new SalesTally([outlet], new DateTime(2026, 12, 18, 13, 30, 0));
        var order = Order(outlet, Today);
        var first = Pay(order, Today, Now, null, (order.Lines[1].Id, 1m)); // coffee 50.60
        var rest = Pay(order, Today, Now.AddMinutes(10), 10m); // shiro 253.00 less 25.30
        rest.Refund(Guid.NewGuid(), rest.ShiftId, PaymentMethod.Cash, 113.85m, null, "Cold food", "sara", Now.AddMinutes(20)); // half
        tally.Add(Sold(order, first));
        tally.Add(Sold(order, rest));

        var r = tally.Report(Today, Today);
        Assert.Equal((2, 1, 3, 130m, 164.45m), (r.Totals.Bills, r.Totals.Orders, r.Totals.Guests, r.Totals.Net, r.Totals.Total));
        Assert.Equal((25.30m, 113.85m, 50), (r.Totals.Discounts, r.Totals.Refunds, r.Totals.TableMinutes!.Value));
        Assert.Equal(r.Totals.Total, r.Totals.Net + r.Totals.ServiceCharge + r.Totals.Tax);
        Assert.Equal([("Shiro", 1m, 90m), ("Coffee", 1m, 40m)], r.Dishes.Select(d => (d.Name, d.Quantity, d.Net)));
        Assert.Equal(("Extra injera", 20m), (r.AddOns[0].Name, r.AddOns[0].Net));
        Assert.Equal(("13", "2019-04", "DineIn", "Bole"), (Assert.Single(r.Hours).Key, Assert.Single(r.Months).Key, Assert.Single(r.Services).Key, Assert.Single(r.Outlets).Name));
        Assert.Equal(164.45m, Assert.Single(r.Payments).Amount);
        Assert.Equal(["Refund", "Discount"], r.Corrections.Select(c => c.Kind));
    }

    [Fact]
    public void Cancelled_after_the_bill_unpaid_orders_and_regular_guests_stand_out()
    {
        var outlet = Place();
        var tally = new SalesTally([outlet], new DateTime(2026, 12, 18, 13, 30, 0));
        var forgotten = Order(outlet, Today.AddDays(-1));
        forgotten.MarkBillPrinted(Now);
        forgotten.CancelLine(forgotten.Lines[1].Id, null, "Not wanted", "abebe", Now);
        tally.Add(forgotten);
        tally.Add(Order(outlet, Today)); // guests still eating
        var gone = Assert.Single(tally.Report(Today, Today).Cancelled);
        Assert.Equal((50.60m, "abebe", true), (gone.Amount, gone.By, gone.AfterBill));
        Assert.Equal(253m, Assert.Single(tally.Report(Today, Today).Unpaid).Amount);

        foreach (var phone in new[] { "0911 22 33 44", "+251911223344", "0922000000" })
        {
            var order = Order(outlet, Today, phone);
            tally.Add(Sold(order, Pay(order, Today, Now)));
        }

        var regular = Assert.Single(tally.Report(Today, Today).Regulars);
        Assert.Equal(("Hana", "+251911223344", 2), (regular.Name, regular.Phone, regular.Orders));
    }
}
