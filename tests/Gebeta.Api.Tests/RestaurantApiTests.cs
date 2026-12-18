using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Restaurant.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Setting up a restaurant: outlet, floor, stations and menus, and the menu it offers on an ordinary and on a fasting day.</summary>
public class RestaurantApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static object Outlet(string code, string name, decimal serviceCharge = 10m, bool inclusive = false, string fasting = "ShowFastingFirst") => new
    {
        code, name, services = new[] { "DineIn", "Delivery" }, dayStartsAt = "05:00:00", serviceChargePercent = serviceCharge, pricesIncludeCharges = inclusive,
        fastingRule = fasting, fiscalMachineNumber = "FGE0012345", isActive = true,
    };

    private static async Task<ItemDto> ItemAsync(HttpClient admin, Guid companyId, string code, string name, string group) =>
        await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId, code, name, uom = "Plate", group, isStockItem = false }, Ct));

    [Fact]
    public async Task An_outlet_offers_its_menu_with_service_charge_and_vat_and_fasting_dishes_on_fasting_days()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var created = await admin.PostAsJsonAsync(U("/api/core/companies"), new
        {
            name = "Habesha Kitchen PLC", abbreviation = TestData.Abbreviation(), legalForm = "PrivateLimitedCompany", tin = TestData.Tin(), vatRegistrationNumber = "98000001",
        }, Ct);
        var company = await OkAsync<CompanyDto>(created);
        var doro = await ItemAsync(admin, company.Id, "DORO", "Doro wot", "Wot");
        var shiro = await ItemAsync(admin, company.Id, "SHIRO", "Shiro", "Wot");
        var buna = await ItemAsync(admin, company.Id, "BUNA", "Coffee", "Hot drinks");

        var outlet = await OkAsync<OutletDto>(await admin.PostAsJsonAsync(U("/api/restaurant/outlets"), new { companyId = company.Id, outlet = Outlet("bole", "Bole branch") }, Ct));
        Assert.Equal(("BOLE", "VAT", 15m, "Kitchen"), (outlet.Code, outlet.TaxName, outlet.TaxPercent, outlet.Stations.Single().Name));
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync(U("/api/restaurant/outlets"), new { companyId = company.Id, outlet = Outlet("BOLE", "Another") }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(U($"/api/restaurant/outlets/{outlet.Id}/menu?service=DineIn"), Ct)).StatusCode); // no menu yet

        outlet = await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{outlet.Id}/floor"), new
        {
            rooms = new object[]
            {
                new { name = "Hall", tables = new[] { new { name = "1", seats = 4, shape = "Round", x = 2, y = 3 } } },
                new { name = "VIP", tables = new[] { new { name = "V1", seats = 8, shape = "Rectangle", x = 0, y = 0 } } },
            },
        }, Ct));
        outlet = await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{outlet.Id}/stations"), new
        {
            stations = new object[] { outlet.Stations[0], new { name = "Buna", isDefault = false, itemGroups = new[] { "Hot drinks" } } },
        }, Ct));

        async Task<MenuDto> MenuAsync(string name, decimal factor)
        {
            var menu = await OkAsync<MenuDto>(await admin.PostAsJsonAsync(U("/api/restaurant/menus"), new { companyId = company.Id, name }, Ct));
            return await OkAsync<MenuDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/menus/{menu.Id}/contents"), new
            {
                sections = new object[] { new { name = "Wot", amharicName = "ወጥ" }, new { name = "Hot drinks", amharicName = "ትኩስ መጠጦች" } },
                lines = new object[]
                {
                    new { itemId = doro.Id, amharicName = "ዶሮ ወጥ", section = "Wot", price = 600m * factor, isFasting = false },
                    new { itemId = shiro.Id, amharicName = "ሽሮ", section = "Wot", price = 200m * factor, isFasting = true },
                    new { itemId = buna.Id, amharicName = "ቡና", section = "Hot drinks", price = 40m * factor, isFasting = true },
                },
            }, Ct));
        }

        var main = await MenuAsync("Main menu", 1m);
        var vip = await MenuAsync("VIP menu", 2m);
        outlet = await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{outlet.Id}/menus"),
            new { menuId = main.Id, serviceMenus = Array.Empty<object>(), roomMenus = new[] { new { roomId = outlet.Rooms[1].Id, menuId = vip.Id } } }, Ct));

        // Thursday 24 September 2026 is an ordinary day; Friday the 25th is a fast.
        var thursday = (await admin.GetFromJsonAsync<OfferedMenuDto>(U($"/api/restaurant/outlets/{outlet.Id}/menu?service=DineIn&roomId={outlet.Rooms[0].Id}&date=2026-09-24"), Ct))!;
        Assert.Null(thursday.Fast);
        Assert.Equal(["Doro wot", "Shiro", "Coffee"], thursday.Dishes.Select(d => d.Name));
        Assert.Equal((200m, 20m, 33m, 253m, "Kitchen"), (thursday.Dishes[1].Net, thursday.Dishes[1].ServiceCharge, thursday.Dishes[1].Tax, thursday.Dishes[1].GuestPays, thursday.Dishes[1].Station));
        Assert.Equal("Buna", thursday.Dishes[2].Station);
        var friday = (await admin.GetFromJsonAsync<OfferedMenuDto>(U($"/api/restaurant/outlets/{outlet.Id}/menu?service=DineIn&roomId={outlet.Rooms[1].Id}&date=2026-09-25"), Ct))!;
        Assert.Equal(("VIP menu", "የዓርብ ጾም"), (friday.MenuName, friday.Fast!.AmharicName));
        Assert.Equal(["Shiro", "Doro wot", "Coffee"], friday.Dishes.Select(d => d.Name));

        // The owner prints prices with everything included, and serves only fasting food on fasting days.
        await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{outlet.Id}"), Outlet("BOLE", "Bole branch", 10m, true, "FastingOnly"), Ct));
        await OkAsync<MenuDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/menus/{main.Id}/items/{shiro.Id}/sold-out"), new { soldOut = true }, Ct));
        friday = (await admin.GetFromJsonAsync<OfferedMenuDto>(U($"/api/restaurant/outlets/{outlet.Id}/menu?service=Delivery&date=2026-09-25"), Ct))!;
        Assert.Equal([("Shiro", 200m, true), ("Coffee", 40m, false)], friday.Dishes.Select(d => (d.Name, d.GuestPays, d.IsSoldOut)));

        // A menu in use stays active.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(U($"/api/restaurant/menus/{main.Id}"), new { name = "Main menu", isActive = false }, Ct)).StatusCode);
        Assert.Equal(15, (await admin.GetFromJsonAsync<List<FastingDayDto>>(U("/api/restaurant/fasting-days?from=2026-08-07&to=2026-08-25"), Ct))!.Count);
    }

    [Fact]
    public async Task Only_people_of_the_company_with_the_permission_see_or_change_the_setup()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var mine = await admin.NewCompanyAsync("Restaurant Mine", Ct);
        var other = await admin.NewCompanyAsync("Restaurant Other", Ct);
        var outlet = await OkAsync<OutletDto>(await admin.PostAsJsonAsync(U("/api/restaurant/outlets"), new { companyId = other.Id, outlet = Outlet("O1", "Other") }, Ct));
        var (client, _, _) = await factory.UserWithAsync(admin, "restaurant.reader", mine.Id, RestaurantPermissions.SetupRead);
        using (client)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(U($"/api/restaurant/outlets?companyId={mine.Id}"), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U($"/api/restaurant/outlets?companyId={other.Id}"), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U($"/api/restaurant/outlets/{outlet.Id}"), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(U("/api/restaurant/outlets"), new { companyId = mine.Id, outlet = Outlet("M1", "Mine") }, Ct)).StatusCode);
        }
    }
}
