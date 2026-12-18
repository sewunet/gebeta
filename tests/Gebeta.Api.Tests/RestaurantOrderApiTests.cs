using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Restaurant.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Service in a restaurant: a cashier opens a shift, waiters take orders at tables and for delivery, and change them.</summary>
public class RestaurantOrderApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task RefusedAsync(HttpResponseMessage response, string because, HttpStatusCode status = HttpStatusCode.Conflict)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Contains(because, await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    internal sealed record Place(Guid CompanyId, OutletDto Outlet, MenuDto Menu, Guid Shiro, Guid Buna)
    {
        public Guid Table(string name) => Outlet.Rooms.SelectMany(r => r.Tables).Single(t => t.Name == name).Id;
    }

    internal static async Task<Place> PlaceAsync(HttpClient admin)
    {
        var company = await admin.NewCompanyAsync("Order Kitchen", Ct);
        async Task<Guid> Item(string code, string group) => (await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"),
            new { companyId = company.Id, code, name = code, uom = "Plate", group, isStockItem = false }, Ct))).Id;
        var (shiro, buna) = (await Item("SHIRO", "Wot"), await Item("BUNA", "Hot drinks"));
        var outlet = await OkAsync<OutletDto>(await admin.PostAsJsonAsync(U("/api/restaurant/outlets"), new
        {
            companyId = company.Id,
            outlet = new
            {
                code = "BOLE", name = "Bole", services = new[] { "DineIn", "Delivery" }, dayStartsAt = "05:00:00", serviceChargePercent = 10m, pricesIncludeCharges = false,
                fastingRule = "ShowFastingFirst", isActive = true,
            },
        }, Ct));
        await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{outlet.Id}/floor"), new
        {
            rooms = new[] { new { name = "Hall", tables = Enumerable.Range(1, 4).Select(i => new { name = $"{i}", seats = 4, shape = "Square", x = i, y = 0 }) } },
        }, Ct));
        var menu = await OkAsync<MenuDto>(await admin.PostAsJsonAsync(U("/api/restaurant/menus"), new { companyId = company.Id, name = "Main" }, Ct));
        menu = await OkAsync<MenuDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/menus/{menu.Id}/contents"), new
        {
            sections = new object[] { new { name = "Wot", addOns = new[] { new { name = "Extra injera", amharicName = "ተጨማሪ እንጀራ", price = 20m } } }, new { name = "Hot drinks" } },
            lines = new[]
            {
                new { itemId = shiro, section = "Wot", price = 200m, isFasting = true }, new { itemId = buna, section = "Hot drinks", price = 40m, isFasting = true },
            },
        }, Ct));
        outlet = await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{outlet.Id}/menus"), new { menuId = menu.Id }, Ct));
        return new Place(company.Id, outlet, menu, shiro, buna);
    }

    internal static object Order(Place p, string table, Guid? id = null, decimal quantity = 1m, Guid? waiterId = null) => new
    {
        id = id ?? Guid.NewGuid(), outletId = p.Outlet.Id, service = "DineIn", tableIds = new[] { p.Table(table) }, waiterId, guest = new { guests = 2 },
        dishes = new[] { new { itemId = p.Shiro, quantity } },
    };

    [Fact]
    public async Task Orders_are_taken_added_to_moved_put_together_and_cancelled_while_a_shift_is_open()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await PlaceAsync(admin);
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1"), Ct), "No cashier shift is open");
        var shift = await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 1_000m }, Ct));
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 1_000m }, Ct), "still open here");

        // The connection drops and the tablet sends the same order again: still one order.
        var id = Guid.NewGuid();
        var order = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1", id), Ct));
        Assert.Equal(order.Number, (await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1", id), Ct))).Number);
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1"), Ct), $"Table 1 has order {order.Number} already");

        var more = new { key = Guid.NewGuid(), dishes = new[] { new { itemId = p.Shiro, quantity = 0.5m, addOns = new[] { "Extra injera" }, note = "no salt" } } };
        await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{id}/dishes"), more, Ct));
        order = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{id}/dishes"), more, Ct));
        Assert.Equal([(1, 200m, 220m), (2, 220m, 121m)], order.Lines.Select(l => (l.Round, l.UnitPrice, l.Amount))); // no VAT: the company is not registered
        Assert.Equal((310m, 31m, 0m, 341m), (order.Net, order.ServiceCharge, order.Tax, order.Total));
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{id}/dishes"),
            new { key = Guid.NewGuid(), dishes = new[] { new { itemId = p.Buna, quantity = 1m, addOns = new[] { "Extra injera" } } } }, Ct), "is not offered with BUNA");
        await OkAsync<MenuDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/menus/{p.Menu.Id}/items/{p.Buna}/sold-out"), new { soldOut = true }, Ct));
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{id}/dishes"),
            new { key = Guid.NewGuid(), dishes = new[] { new { itemId = p.Buna, quantity = 1m } } }, Ct), "BUNA is sold out");

        // Moving to a taken table is refused; to a free one it works, and the table they left is free for others.
        var second = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "2"), Ct));
        await RefusedAsync(await admin.PutAsJsonAsync(U($"/api/restaurant/orders/{id}/tables"), new { tableIds = new[] { p.Table("3"), p.Table("2") } }, Ct), "Table 2 has order");
        order = await OkAsync<OrderDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/orders/{id}/tables"), new { tableIds = new[] { p.Table("3") } }, Ct));
        Assert.Equal("3", Assert.Single(order.Tables).Name);
        await RefusedAsync(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/floor"), new { rooms = Array.Empty<object>() }, Ct), "sit at a table you removed");

        order = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{id}/merge"), new { otherId = second.Id }, Ct));
        Assert.Equal((561m, 4, "3,2"), (order.Total, order.Guests, string.Join(',', order.Tables.Select(t => t.Name))));
        Assert.Equal(("Merged", order.Id), await StateAsync(admin, second.Id));

        order = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{id}/dishes/{order.Lines[0].Id}/cancel"), new { reason = "Guest changed their mind" }, Ct));
        Assert.Equal((341m, "Guest changed their mind"), (order.Total, order.Lines[0].CancelReason));

        // A delivery needs a phone and an address.
        object Delivery(string? address) => new
        {
            id = Guid.NewGuid(), outletId = p.Outlet.Id, service = "Delivery", guest = new { guests = 1, name = "Hana", phone = "0911223344", address },
            dishes = new[] { new { itemId = p.Shiro, quantity = 1m } },
        };
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Delivery(null), Ct), "a landmark", HttpStatusCode.BadRequest);
        var delivery = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Delivery("Bole, behind Edna Mall"), Ct));

        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/restaurant/shifts/{shift.Id}/close"), new { countedCash = 1_000m }, Ct), "2 orders are still open");
        foreach (var open in new[] { id, delivery.Id })
        {
            await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{open}/cancel"), new { reason = "Test over" }, Ct));
        }

        Assert.Empty((await admin.GetFromJsonAsync<List<OrderDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/orders"), Ct))!);
        Assert.Equal(3, (await admin.GetFromJsonAsync<List<OrderDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/orders?day={shift.BusinessDay:yyyy-MM-dd}"), Ct))!.Count);
        shift = await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/shifts/{shift.Id}/close"), new { countedCash = 1_000m }, Ct));
        Assert.False(shift.IsOpen);
    }

    private static async Task<(string, Guid?)> StateAsync(HttpClient client, Guid id)
    {
        var order = (await client.GetFromJsonAsync<OrderDto>(U($"/api/restaurant/orders/{id}"), Ct))!;
        return (order.Status, order.MergedIntoId);
    }

    [Fact]
    public async Task Of_waiters_taking_one_table_at_the_same_moment_one_gets_it()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await PlaceAsync(admin);
        var opened = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 0m }, Ct)));
        Assert.Single(opened, r => r.IsSuccessStatusCode);
        var same = Guid.NewGuid();
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, i < 4 ? "1" : "2", i < 4 ? null : same), Ct)));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict], answers.Take(4).Select(a => a.StatusCode).Order());
        Assert.All(answers.Skip(4), a => Assert.Equal(HttpStatusCode.OK, a.StatusCode)); // one order sent four times
        Assert.Equal(2, (await admin.GetFromJsonAsync<List<OrderDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/orders"), Ct))!.Count);

        // Dishes sent at the same moment are all kept.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ => await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{same}/dishes"),
            new { key = Guid.NewGuid(), dishes = new[] { new { itemId = p.Buna, quantity = 1m } } }, Ct))));
        var order = (await admin.GetFromJsonAsync<OrderDto>(U($"/api/restaurant/orders/{same}"), Ct))!;
        Assert.Equal(Enumerable.Range(1, 7), order.Lines.Select(l => l.Round));
    }

    [Fact]
    public async Task A_waiter_works_on_their_own_orders_and_cannot_cancel_what_was_sent()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await PlaceAsync(admin);
        var stranger = await PlaceAsync(admin);
        var shift = await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 0m }, Ct));
        var abebe = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = p.CompanyId, firstName = "Abebe", fatherName = "Kebede", gender = "Male", dateOfJoining = "2026-01-01" }, Ct));
        var (client, me, _) = await factory.UserWithAsync(admin, "restaurant.waiter", p.CompanyId, RestaurantPermissions.SetupRead, RestaurantPermissions.OrdersRead,
            RestaurantPermissions.OrdersTake, RestaurantPermissions.ShiftsOperate);
        using (client)
        {
            await OkAsync<UserDto>(await admin.PutAsJsonAsync(U($"/api/core/users/{me.Id}/employee"), new { employeeId = abebe.Id }, Ct));
            var mine = await OkAsync<OrderDto>(await client.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1"), Ct));
            Assert.Equal((abebe.Id, true), (mine.WaiterId!.Value, mine.MayChange)); // the waiter is the signed-in employee
            var other = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "2"), Ct));
            var dishes = new { key = Guid.NewGuid(), dishes = new[] { new { itemId = p.Buna, quantity = 1m } } };
            await RefusedAsync(await client.PostAsJsonAsync(U($"/api/restaurant/orders/{other.Id}/dishes"), dishes, Ct), "belongs to");
            await RefusedAsync(await client.PutAsJsonAsync(U($"/api/restaurant/orders/{other.Id}/tables"), new { tableIds = new[] { p.Table("4") } }, Ct), "belongs to");
            Assert.Equal([true, false], (await client.GetFromJsonAsync<List<OrderDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/orders"), Ct))!.Select(o => o.MayChange));

            // Given to the waiter, the order is theirs.
            await OkAsync<OrderDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/orders/{other.Id}/waiter"), new { waiterId = abebe.Id }, Ct));
            await OkAsync<OrderDto>(await client.PostAsJsonAsync(U($"/api/restaurant/orders/{other.Id}/dishes"), dishes, Ct));

            foreach (var path in new[] { $"orders/{mine.Id}/cancel", $"orders/{mine.Id}/dishes/{mine.Lines[0].Id}/cancel", $"orders/{mine.Id}/merge" })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(U($"/api/restaurant/{path}"), new { reason = "x", otherId = other.Id }, Ct)).StatusCode);
            }

            // Another cashier's shift is not theirs to see or close, and another company's outlet is not there at all.
            Assert.Empty((await client.GetFromJsonAsync<List<ShiftDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/shifts"), Ct))!);
            await RefusedAsync(await client.PostAsJsonAsync(U($"/api/restaurant/shifts/{shift.Id}/close"), new { countedCash = 0m }, Ct), "another cashier");
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U($"/api/restaurant/outlets/{stranger.Outlet.Id}/orders"), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(U("/api/restaurant/orders"), Order(stranger, "1"), Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task The_kitchen_prepares_tickets_and_the_waiter_serves_them()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await PlaceAsync(admin);
        var kitchen = p.Outlet.Stations.Single();
        var outlet = await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/stations"), new
        {
            stations = new object[] { kitchen, new { name = "Buna", isDefault = false, itemGroups = new[] { "Hot drinks" } } },
        }, Ct));
        await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 0m }, Ct));
        var order = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1"), Ct));
        order = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{order.Id}/dishes"),
            new { key = Guid.NewGuid(), dishes = new object[] { new { itemId = p.Buna, quantity = 2m, note = "strong" }, new { itemId = p.Shiro, quantity = 1m } } }, Ct));
        var (cook, _, _) = await factory.UserWithAsync(admin, "restaurant.cook", p.CompanyId, RestaurantPermissions.SetupRead, RestaurantPermissions.KitchenWork);
        using (cook)
        {
            async Task<List<KitchenTicketDto>> At(string station) =>
                (await cook.GetFromJsonAsync<List<KitchenTicketDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/kitchen?stationId={outlet.Stations.Single(s => s.Name == station).Id}"), Ct))!;
            async Task<HttpResponseMessage> Move(Guid ticket, string status) => await cook.PutAsJsonAsync(U($"/api/restaurant/orders/{order.Id}/tickets/{ticket}"), new { status }, Ct);

            var coffee = Assert.Single(await At("Buna"));
            Assert.Equal(("1", 2, "strong", 2m), (Assert.Single(coffee.Tables), coffee.Round, coffee.Lines[0].Note, coffee.Lines[0].Quantity));
            var food = await At("Kitchen");
            Assert.Equal([1, 2], food.Select(t => t.Round));
            await OkAsync<KitchenTicketDto>(await Move(food[0].Id, "Ready"));
            await RefusedAsync(await Move(food[0].Id, "New"), "one step back", HttpStatusCode.BadRequest);

            // The waiter sees it is ready, and serves it; the kitchen's list gets shorter.
            order = (await admin.GetFromJsonAsync<OrderDto>(U($"/api/restaurant/orders/{order.Id}"), Ct))!;
            Assert.Equal("Ready", order.Tickets.Single(t => t.Id == food[0].Id).Status);
            await OkAsync<OrderDto>(await admin.PostAsync(U($"/api/restaurant/orders/{order.Id}/tickets/{food[0].Id}/serve"), null, Ct));
            Assert.Single(await At("Kitchen"));

            // A cancelled order stays on the screen until the station has seen it.
            await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{order.Id}/cancel"), new { reason = "Guests left" }, Ct));
            var gone = Assert.Single(await At("Kitchen"));
            Assert.True(gone.AllCancelled);
            await OkAsync<KitchenTicketDto>(await Move(gone.Id, "Dismissed"));
            Assert.Empty(await At("Kitchen"));

            // The coffee station is taken away: its ticket is not forgotten but shows at the default one.
            await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/stations"), new { stations = new[] { kitchen } }, Ct));
            Assert.Equal(coffee.Id, Assert.Single(await At("Kitchen")).Id);

            // The cook sees no prices and takes no orders.
            Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(U($"/api/restaurant/orders/{order.Id}"), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsync(U($"/api/restaurant/orders/{order.Id}/tickets/{coffee.Id}/serve"), null, Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task A_bill_is_split_paid_once_and_refunded_in_the_cashiers_own_shift()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await PlaceAsync(admin);
        await OkAsync<MenuDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/menus/{p.Menu.Id}/contents"), new
        {
            sections = new object[] { new { name = "Wot" }, new { name = "Hot drinks" } },
            lines = new object[] { new { itemId = p.Shiro, section = "Wot", price = 200m, isFasting = true, packaging = 15m }, new { itemId = p.Buna, section = "Hot drinks", price = 40m, isFasting = true } },
        }, Ct));
        await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 500m }, Ct));
        var order = await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), new
        {
            id = Guid.NewGuid(), outletId = p.Outlet.Id, service = "Delivery", guest = new { guests = 1, name = "Hana", phone = "0911223344", address = "Bole" },
            dishes = new[] { new { itemId = p.Shiro, quantity = 2m }, new { itemId = p.Buna, quantity = 1m } },
        }, Ct));
        Assert.Equal((470m, 30m, 44m, 514m), (order.Net, order.Packaging, order.ServiceCharge, order.Total));
        var shiro = order.Lines.Single(l => l.Packaging == 15m);

        // One portion first: 200 + 20 service charge + 15 box; this company charges no VAT.
        var preview = await OkAsync<BillDto>(await admin.PostAsJsonAsync(U("/api/restaurant/bills/preview"), new { orderId = order.Id, lines = new[] { new { lineId = shiro.Id, quantity = 1m } } }, Ct));
        Assert.Equal(235m, preview.Total);
        var number = Guid.NewGuid().ToString("N")[..10];
        object First(Guid id, decimal amount) => new
        {
            id, orderId = order.Id, lines = new[] { new { lineId = shiro.Id, quantity = 1m } }, payments = new[] { new { method = "Telebirr", amount, transactionNumber = number } },
            buyer = new { name = "Abay Trading PLC", tin = "0012345678" }, fiscalReceiptNumber = "FS-77",
        };
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/restaurant/bills"), First(Guid.NewGuid(), 230m), Ct), "must add up", HttpStatusCode.BadRequest);
        var id = Guid.NewGuid();
        var sent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => admin.PostAsJsonAsync(U("/api/restaurant/bills"), First(id, 235m), Ct)));
        var bills = await Task.WhenAll(sent.Select(OkAsync<BillDto>));
        Assert.Single(bills.Select(b => b.Number).Distinct()); // pressed three times, paid once
        Assert.Equal(("0012345678", "FS-77"), (bills[0].BuyerTin, bills[0].FiscalReceiptNumber));
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/restaurant/bills"), First(Guid.NewGuid(), 235m), Ct), "already paid bill");

        // A credit customer takes the rest, with some of it in cash; the order is then finished.
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = p.CompanyId, name = "Blue Nile NGO", type = "Customer" }, Ct));
        var rest = await OkAsync<BillDto>(await admin.PostAsJsonAsync(U("/api/restaurant/bills"), new
        {
            id = Guid.NewGuid(), orderId = order.Id, discountAmount = 19m, discountReason = "Late delivery", buyer = new { customerId = customer.Id },
            payments = new object[] { new { method = "Credit", amount = 200m }, new { method = "Cash", amount = 60m, tendered = 100m } },
        }, Ct));
        Assert.Equal((260m, "Blue Nile NGO", 40m), (rest.Total, rest.BuyerName, rest.Payments.Single(x => x.Method == "Cash").Change));
        Assert.Equal("Paid", (await OkAsync<OrderDto>(await admin.GetAsync(U($"/api/restaurant/orders/{order.Id}"), Ct))).Status);

        object Refund(Guid key, decimal amount) => new { key, method = "Cash", amount, reason = "Cold food" };
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/restaurant/bills/{rest.Id}/refund"), Refund(Guid.NewGuid(), 61m), Ct), "on credit", HttpStatusCode.BadRequest);
        Assert.Equal(40m, (await OkAsync<BillDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/bills/{rest.Id}/refund"), Refund(Guid.NewGuid(), 40m), Ct))).Refunded);
        var day = await OkAsync<List<BillDto>>(await admin.GetAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/bills"), Ct));
        Assert.Equal([rest.Id, id], day.Select(b => b.Id));
        Assert.Equal(-40m, day[0].Payments.Sum(x => x.Amount) - 260m);
    }

    [Fact]
    public async Task A_cashier_takes_payment_and_cancels_dishes_but_gives_no_discount_or_refund()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await PlaceAsync(admin);
        var (cashier, _, _) = await factory.UserWithAsync(admin, "restaurant.cashier.bills", p.CompanyId, RestaurantPermissions.SetupRead, RestaurantPermissions.OrdersRead,
            RestaurantPermissions.OrdersTake, RestaurantPermissions.OrdersManage, RestaurantPermissions.OrdersCancel, RestaurantPermissions.BillsTake, RestaurantPermissions.ShiftsOperate);
        using var closing = cashier;
        await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 0m }, Ct));
        var order = await OkAsync<OrderDto>(await cashier.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1", quantity: 2m), Ct));
        await OkAsync<OrderDto>(await cashier.PostAsJsonAsync(U($"/api/restaurant/orders/{order.Id}/dishes/{order.Lines[0].Id}/cancel"), new { quantity = 1m, reason = "Wrong dish" }, Ct));
        object Pay(decimal? discount, decimal amount) => new
        {
            id = Guid.NewGuid(), orderId = order.Id, discountAmount = discount, discountReason = "Friend", payments = new[] { new { method = "Cash", amount } },
        };
        await RefusedAsync(await cashier.PostAsJsonAsync(U("/api/restaurant/bills"), Pay(null, 220m), Ct), "Open your own shift");
        await OkAsync<ShiftDto>(await cashier.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 0m }, Ct));
        await RefusedAsync(await cashier.PostAsJsonAsync(U("/api/restaurant/bills"), Pay(20m, 200m), Ct), "may not give a discount");
        var bill = await OkAsync<BillDto>(await cashier.PostAsJsonAsync(U("/api/restaurant/bills"), Pay(null, 220m), Ct));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync(U($"/api/restaurant/bills/{bill.Id}/refund"),
            new { key = Guid.NewGuid(), method = "Cash", amount = 1m, reason = "x" }, Ct)).StatusCode);
        // The table is free again.
        await OkAsync<OrderDto>(await cashier.PostAsJsonAsync(U("/api/restaurant/orders"), Order(p, "1"), Ct));
    }
}
