using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Tests;

public class FastingCalendarTests
{
    private static string? Fast(string date) => FastingCalendar.On(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture))?.Name;

    [Theory]
    [InlineData("2026-02-02", "Fast of Nineveh")]               // Easter 2026 is 12 April
    [InlineData("2026-02-04", "Fast of Nineveh")]
    [InlineData("2026-02-05", null)]
    [InlineData("2026-02-15", null)]                            // the Sunday before Lent
    [InlineData("2026-02-16", "Great Lent")]
    [InlineData("2026-04-11", "Great Lent")]
    [InlineData("2026-04-12", null)]                            // Easter
    [InlineData("2026-04-15", null)]                            // a Wednesday between Easter and Pentecost
    [InlineData("2026-05-29", null)]                            // the last Friday before Pentecost (31 May)
    [InlineData("2026-06-01", "Fast of the Apostles")]
    [InlineData("2026-07-11", "Fast of the Apostles")]          // Hamle 4
    [InlineData("2026-07-12", null)]                            // Hamle 5, Peter and Paul
    [InlineData("2026-07-15", "Wednesday fast")]
    [InlineData("2026-08-06", null)]                            // Hamle 30, a Thursday
    [InlineData("2026-08-07", "Fast of the Assumption")]        // Nehase 1
    [InlineData("2026-08-21", "Fast of the Assumption")]        // Nehase 15
    [InlineData("2026-08-22", null)]
    [InlineData("2026-11-23", null)]                            // Hidar 14, a Monday
    [InlineData("2026-11-24", "Fast of the Prophets (Advent)")] // Hidar 15
    [InlineData("2027-01-06", "Fast of the Prophets (Advent)")]
    [InlineData("2027-01-07", null)]                            // Christmas
    [InlineData("2027-01-08", "Friday fast")]
    [InlineData("2027-01-18", "Eve of Epiphany")]
    [InlineData("2026-12-18", "Fast of the Prophets (Advent)")]
    [InlineData("2026-09-14", null)]
    public void Knows_the_fasts(string date, string? name) => Assert.Equal(name, Fast(date));

    [Fact]
    public void Christmas_and_Epiphany_on_a_Wednesday_or_Friday_are_not_fasts()
    {
        Assert.Null(Fast("2028-01-07")); // a Friday, and Tahsas 28 after the leap year 2019
        Assert.Null(Fast("2022-01-07")); // a Friday
        Assert.Null(Fast("2022-01-19")); // Epiphany, a Wednesday
    }
}

public class GuestPriceTests
{
    [Fact]
    public void Service_charge_and_vat_come_on_top_of_the_menu_price() =>
        Assert.Equal(new GuestPrice(200m, 20m, 33m, 253m), GuestPrice.For(200m, false, 10m, 15m));

    [Fact]
    public void An_inclusive_price_is_split_into_parts_that_add_up_to_it()
    {
        Assert.Equal(new GuestPrice(200m, 20m, 33m, 253m), GuestPrice.For(253m, true, 10m, 15m));
        var odd = GuestPrice.For(99.99m, true, 10m, 15m);
        Assert.Equal(99.99m, odd.Net + odd.ServiceCharge + odd.Tax);
    }
}

public class OutletTests
{
    private static OutletDetails Details(params ServiceType[] services) =>
        new(" bole ", "Bole branch", null, null, services.Length == 0 ? [ServiceType.DineIn, ServiceType.Delivery] : services, new TimeOnly(5, 0), 10m, false,
            FastingRule.ShowFastingFirst, null, true);

    private static DiningTable Table(string name, Guid id = default) => new(id, name, 4, TableShape.Square, 0, 0);

    [Fact]
    public void Tables_keep_their_identity_when_the_floor_is_saved_again_and_names_are_unique()
    {
        var outlet = Outlet.Create(Guid.NewGuid(), Details());
        Assert.Equal("BOLE", outlet.Code);
        outlet.ReplaceRooms([new Room(Guid.Empty, "Hall", null, [Table("1"), Table("2")])]);
        var room = outlet.Rooms[0];
        outlet.ReplaceRooms([room with { Name = "Main hall", Tables = [room.Tables[1] with { Seats = 6 }, Table("3")] }]);
        Assert.Equal((room.Id, room.Tables[1].Id, 6), (outlet.Rooms[0].Id, outlet.Rooms[0].Tables[0].Id, outlet.Rooms[0].Tables[0].Seats));

        Assert.Throws<DomainException>(() => outlet.ReplaceRooms([new Room(Guid.Empty, "Hall", null, [Table("1")]), new Room(Guid.Empty, "Terrace", null, [Table("1")])]));
        Assert.Throws<DomainException>(() => outlet.ReplaceRooms([new Room(Guid.Empty, "Hall", null, [Table("1", Guid.NewGuid())])])); // removed by someone else
        Assert.Throws<DomainException>(() => outlet.Update(Details(ServiceType.Takeaway)));
    }

    [Fact]
    public void Dishes_go_to_the_station_of_their_group_or_the_default_one()
    {
        var outlet = Outlet.Create(Guid.NewGuid(), Details());
        outlet.ReplaceStations([outlet.Stations[0], new Station(Guid.Empty, "Buna", false, ["Hot drinks"])]);
        Assert.Equal(["Buna", "Kitchen", "Kitchen"], new[] { "hot drinks", "Wot", null }.Select(g => outlet.StationFor(g).Name));
        Assert.Throws<DomainException>(() => outlet.ReplaceStations([outlet.Stations[0], new Station(Guid.Empty, "Bar", false, ["Beer"]), new Station(Guid.Empty, "Bar 2", false, ["beer"])]));
        Assert.Throws<DomainException>(() => outlet.ReplaceStations([new Station(Guid.Empty, "Bar", false, [])]));
    }

    [Fact]
    public void The_rooms_menu_comes_before_the_service_menu_and_the_usual_one()
    {
        var (usual, vip, delivery) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var outlet = Outlet.Create(Guid.NewGuid(), Details());
        outlet.ReplaceRooms([new Room(Guid.Empty, "Hall", null, [Table("1")]), new Room(Guid.Empty, "VIP", null, [Table("V1")])]);
        outlet.AssignMenus(usual, [new ServiceMenu(ServiceType.Delivery, delivery)], new Dictionary<Guid, Guid?> { [outlet.Rooms[1].Id] = vip });
        Assert.Equal((usual, vip, delivery), (outlet.MenuFor(ServiceType.DineIn, outlet.Rooms[0].Id), outlet.MenuFor(ServiceType.DineIn, outlet.Rooms[1].Id),
            outlet.MenuFor(ServiceType.Delivery, null)));
        Assert.Throws<DomainException>(() => outlet.AssignMenus(usual, [new ServiceMenu(ServiceType.Takeaway, delivery)], new Dictionary<Guid, Guid?>()));
    }

    [Fact]
    public void Sales_after_midnight_belong_to_the_evening_before()
    {
        var outlet = Outlet.Create(Guid.NewGuid(), Details());
        Assert.Equal(new DateOnly(2026, 12, 18), outlet.BusinessDay(new DateTime(2026, 12, 19, 2, 30, 0)));
        Assert.Equal(new DateOnly(2026, 12, 19), outlet.BusinessDay(new DateTime(2026, 12, 19, 5, 0, 0)));
    }
}

public class MenuTests
{
    private static MenuLine Line(string name, decimal price, bool fasting, string section = "Wot") => new(Guid.NewGuid(), name, name, null, section, price, fasting, false);

    [Fact]
    public void On_a_fasting_day_fasting_dishes_come_first_or_alone()
    {
        var menu = Menu.Create(Guid.NewGuid(), "Main");
        menu.ReplaceContents([new("Wot", "ወጥ"), new("Drinks", null)], [Line("Coffee", 40, true, "drinks"), Line("Doro wot", 650, false), Line("Shiro", 220, true)]);
        Assert.Equal(["Doro wot", "Shiro", "Coffee"], menu.Offered(false, FastingRule.FastingOnly).Select(l => l.Name));
        Assert.Equal(["Shiro", "Doro wot", "Coffee"], menu.Offered(true, FastingRule.ShowFastingFirst).Select(l => l.Name));
        Assert.Equal(["Shiro", "Coffee"], menu.Offered(true, FastingRule.FastingOnly).Select(l => l.Name));
    }

    [Fact]
    public void Changing_prices_keeps_a_dish_sold_out()
    {
        var menu = Menu.Create(Guid.NewGuid(), "Main");
        var kitfo = Line("Kitfo", 700, false);
        menu.ReplaceContents([new("Wot", null)], [kitfo]);
        menu.SetSoldOut(kitfo.ItemId, true);
        menu.ReplaceContents([new("Wot", null)], [kitfo with { Price = 750 }]);
        Assert.True(menu.Lines[0].IsSoldOut);
        Assert.Throws<DomainException>(() => menu.SetSoldOut(Guid.NewGuid(), true));
        Assert.Throws<DomainException>(() => menu.ReplaceContents([new("Wot", null)], [kitfo with { Price = 10.005m }]));
        Assert.Throws<DomainException>(() => menu.ReplaceContents([new("Wot", null)], [kitfo with { Section = "Tibs" }]));
    }
}
