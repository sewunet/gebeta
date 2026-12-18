using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Tests;

public class OrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 16, 0, 0, TimeSpan.Zero);
    private static readonly OrderGuest Two = new(2, null, null, null, null);

    private static Outlet Outlet()
    {
        var outlet = Domain.Outlet.Create(Guid.NewGuid(), new OutletDetails("BOLE", "Bole", null, null, [ServiceType.DineIn, ServiceType.Delivery], new TimeOnly(5, 0), 10m, false,
            FastingRule.ShowFastingFirst, null, true));
        outlet.ReplaceRooms([
            new Room(Guid.Empty, "Hall", null, [new(Guid.Empty, "1", 4, TableShape.Square, 0, 0), new(Guid.Empty, "2", 4, TableShape.Square, 1, 0)]),
            new Room(Guid.Empty, "VIP", null, [new(Guid.Empty, "V1", 8, TableShape.Round, 0, 0)])]);
        return outlet;
    }

    private static Guid TableOf(Outlet outlet, string name) => outlet.Rooms.SelectMany(r => r.Tables).Single(t => t.Name == name).Id;

    private static GuestOrder Order(Outlet outlet, string table = "1", decimal serviceCharge = 10m) =>
        GuestOrder.Open(Guid.NewGuid(), outlet, ServiceType.DineIn, [TableOf(outlet, table)], new DateOnly(2026, 12, 18), new OrderCharges(false, serviceCharge, "VAT", 15m), Two);

    private static OrderedDish Dish(string name, decimal price, decimal quantity = 1m, params ChosenAddOn[] addOns) =>
        new(Guid.NewGuid(), name, name, null, quantity, price, addOns, null, false, Guid.NewGuid(), "Kitchen");

    [Fact]
    public void An_order_adds_up_rounds_add_ons_and_half_kilos_with_service_charge_and_vat()
    {
        var order = Order(Outlet());
        order.Send(Guid.NewGuid(), [Dish("Shiro", 200m, 1m, new ChosenAddOn("Extra injera", null, 20m)), Dish("Kitfo, kilo", 1600m, 0.5m)], "abebe", Now);
        order.Send(Guid.NewGuid(), [Dish("Coffee", 40m, 2m)], "abebe", Now);
        Assert.Equal([1, 1, 2], order.Lines.Select(l => l.Round));
        Assert.Equal(new GuestPrice(1100m, 110m, 181.50m, 1391.50m), order.Total()); // 220 + 800 + 80
    }

    [Fact]
    public void Cancelling_some_of_a_dish_keeps_the_rest_and_the_reason()
    {
        var order = Order(Outlet());
        order.Send(Guid.NewGuid(), [Dish("Beer", 100m, 3m)], "abebe", Now);
        order.CancelLine(order.Lines[0].Id, 1m, " Wrong order ", "sara", Now);
        Assert.Equal([(2m, null), (1m, "Wrong order")], order.Lines.Select(l => (l.Quantity, l.CancelReason)));
        Assert.Equal(200m, order.Total().Net);
        Assert.Throws<DomainException>(() => order.CancelLine(order.Lines[0].Id, 3m, "Too many", "sara", Now));
        Assert.Throws<DomainException>(() => order.CancelLine(order.Lines[0].Id, 1m, " ", "sara", Now)); // no reason
        Assert.Throws<DomainException>(() => order.CancelLine(order.Lines[1].Id, 1m, "Again", "sara", Now)); // cancelled already
        order.Cancel("Guests left", "sara", Now);
        Assert.Equal((OrderStatus.Cancelled, 0m), (order.Status, order.Total().Total));
        Assert.Equal("Wrong order", order.Lines[1].CancelReason); // the first reason stays
        Assert.Throws<DomainException>(() => order.Send(Guid.NewGuid(), [Dish("Beer", 100m)], "abebe", Now));
    }

    [Fact]
    public void Orders_put_together_count_once_with_both_tables()
    {
        var outlet = Outlet();
        var (first, second) = (Order(outlet), Order(outlet, "V1"));
        var key = Guid.NewGuid();
        first.Send(Guid.NewGuid(), [Dish("Shiro", 200m)], "abebe", Now);
        second.Send(key, [Dish("Doro wot", 600m)], "sara", Now);
        first.Merge(second);
        Assert.Equal((800m, 4, OrderStatus.Merged, first.Id), (first.Total().Net, first.Guests, second.Status, second.MergedIntoId!.Value));
        Assert.Equal([TableOf(outlet, "1"), TableOf(outlet, "V1")], first.TableIds);
        Assert.Equal([1, 2], first.Lines.Select(l => l.Round));
        Assert.Equal((0m, 0, true), (second.Total().Total, second.TableIds.Count, first.HasRound(key)));
        Assert.Throws<DomainException>(() => first.Merge(first));
        Assert.Throws<DomainException>(() => first.Merge(Order(outlet, "2", 0m))); // charged differently
    }

    [Fact]
    public void A_delivery_needs_a_phone_and_an_address_and_a_table_order_a_table()
    {
        var outlet = Outlet();
        GuestOrder Open(ServiceType service, Guid[] tables, OrderGuest guest) =>
            GuestOrder.Open(Guid.NewGuid(), outlet, service, tables, new DateOnly(2026, 12, 18), new OrderCharges(false, 10m, "VAT", 15m), guest);
        Assert.Throws<DomainException>(() => Open(ServiceType.Delivery, [], new(1, "Hana", "0911223344", null, null)));
        Assert.Null(Open(ServiceType.Delivery, [], new(1, "Hana", "0911223344", "Bole, behind Edna Mall", null)).RoomId);
        Assert.Throws<DomainException>(() => Open(ServiceType.DineIn, [], Two));
        Assert.Throws<DomainException>(() => Open(ServiceType.DineIn, [Guid.NewGuid()], Two));
        Assert.Throws<DomainException>(() => Open(ServiceType.Takeaway, [], Two)); // not served here
        var order = Order(outlet);
        Assert.Throws<DomainException>(() => order.Send(Guid.NewGuid(), [Dish("Shiro", 200m, 0m)], "abebe", Now));
        Assert.Throws<DomainException>(() => order.Send(Guid.NewGuid(), [], "abebe", Now));
        order.Seat(outlet, [TableOf(outlet, "V1"), TableOf(outlet, "2")]);
        Assert.Equal(outlet.Rooms[1].Id, order.RoomId);
    }

    [Fact]
    public void A_shift_closes_once_with_the_cash_counted()
    {
        var shift = Shift.Open(Outlet(), "sara", new DateOnly(2026, 12, 18), 1_500m, Now);
        Assert.Throws<DomainException>(() => shift.Close(-1m, 0m, null, Now));
        shift.Close(4_250.50m, 2_760m, null, Now);
        Assert.Equal((false, 4_250.50m, 4_260m, -9.50m), (shift.IsOpen, shift.CountedCash!.Value, shift.ExpectedCash!.Value, shift.Difference!.Value));
        Assert.Throws<DomainException>(() => shift.Close(4_000m, 0m, null, Now));
    }

    [Fact]
    public void Add_ons_have_their_own_name_and_a_price()
    {
        var menu = Menu.Create(Guid.NewGuid(), "Main");
        menu.ReplaceContents([new("Wot", null, [new(" Extra injera ", "ተጨማሪ እንጀራ", 20m), new("No berbere", null, 0m)])], []);
        Assert.Equal("Extra injera", menu.Sections[0].AddOns![0].Name);
        Assert.Throws<DomainException>(() => menu.ReplaceContents([new("Wot", null, [new("A", null, 1m), new("a", null, 2m)])], []));
        Assert.Throws<DomainException>(() => menu.ReplaceContents([new("Wot", null, [new("A", null, -1m)])], []));
    }

    [Fact]
    public void Each_station_gets_its_ticket_and_moves_it_on()
    {
        var order = Order(Outlet());
        var buna = Dish("Coffee", 40m) with { StationId = Guid.NewGuid(), Station = "Buna" };
        var kitchen = Guid.NewGuid();
        order.Send(Guid.NewGuid(), [Dish("Shiro", 200m) with { StationId = kitchen }, buna, Dish("Tibs", 380m) with { StationId = kitchen }], "abebe", Now);
        Assert.Equal([("Kitchen", 2), ("Buna", 1)], order.Tickets.Select(t => (t.Station, order.LinesOf(t).Count)));
        var (food, coffee) = (order.Tickets[0].Id, order.Tickets[1].Id);
        order.MoveTicket(coffee, TicketStatus.Served, Now); // straight from the machine to the table
        order.MoveTicket(food, TicketStatus.Ready, Now);
        Assert.Throws<DomainException>(() => order.MoveTicket(food, TicketStatus.New, Now)); // two steps back
        order.MoveTicket(food, TicketStatus.Preparing, Now);
        Assert.Null(order.Tickets[0].ReadyAt);
        Assert.Throws<DomainException>(() => order.MoveTicket(food, TicketStatus.Dismissed, Now));
        Assert.Throws<DomainException>(() => order.MoveTicket(coffee, TicketStatus.Ready, Now)); // served already
        order.MoveTicket(food, TicketStatus.Served, Now);
        order.MoveTicket(food, TicketStatus.Served, Now); // a double tap
        Assert.False(order.HasOpenTickets);
    }

    [Fact]
    public void The_kitchen_sees_what_was_cancelled_and_food_already_begun_is_waste()
    {
        var order = Order(Outlet());
        order.Send(Guid.NewGuid(), [Dish("Shiro", 200m)], "abebe", Now);
        order.Send(Guid.NewGuid(), [Dish("Tibs", 380m)], "abebe", Now);
        order.MoveTicket(order.Tickets[0].Id, TicketStatus.Preparing, Now);
        order.Cancel("Guests left", "sara", Now);
        Assert.Equal([true, false], order.Lines.Select(l => l.WasPrepared));
        Assert.True(order.HasOpenTickets);
        Assert.Throws<DomainException>(() => order.MoveTicket(order.Tickets[0].Id, TicketStatus.Ready, Now));
        order.MoveTicket(order.Tickets[0].Id, TicketStatus.Dismissed, Now);
        order.MoveTicket(order.Tickets[1].Id, TicketStatus.Dismissed, Now);
        Assert.False(order.HasOpenTickets);
    }

    [Fact]
    public void Tickets_follow_their_dishes_when_orders_are_put_together()
    {
        var outlet = Outlet();
        var (first, second) = (Order(outlet), Order(outlet, "2"));
        first.Send(Guid.NewGuid(), [Dish("Shiro", 200m)], "abebe", Now);
        second.Send(Guid.NewGuid(), [Dish("Tibs", 380m)], "abebe", Now);
        var tibs = second.Tickets[0].Id;
        first.Merge(second);
        Assert.Equal("Tibs", Assert.Single(first.LinesOf(first.Tickets.Single(t => t.Id == tibs))).Name);
        Assert.Equal((true, false), (first.HasOpenTickets, second.HasOpenTickets));
    }
}
