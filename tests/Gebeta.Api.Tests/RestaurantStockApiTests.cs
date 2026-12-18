using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Core.Contracts;
using Gebeta.Persistence;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Infrastructure.Persistence;
using Gebeta.Stock.Application;
using Gebeta.Stock.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>Recipes in Restaurant, and what paid and wasted dishes take from the store in Stock.</summary>
public class RestaurantStockApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands the company's ingredient messages to Stock's consumer, twice each, as a message broker may.</summary>
    private async Task<int> DeliverAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
        var pending = (await db.Set<OutboxMessage>().Where(m => m.RoutingKey.Contains("ingredients-used") && m.ProcessedAt == null).ToListAsync(Ct))
            .Select(m => (Message: m, Event: JsonSerializer.Deserialize<RestaurantIngredientsUsed>(m.Payload, MessagingModel.Json)!)).Where(x => x.Event.CompanyId == companyId)
            .OrderBy(x => x.Event.OccurredAt).ToList();
        foreach (var (message, used) in pending.SelectMany(x => new[] { x, x }))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            await using var transaction = await inner.ServiceProvider.GetRequiredService<IStockUnitOfWork>().BeginTransactionAsync(Ct);
            await inner.ServiceProvider.GetRequiredService<RestaurantIngredientsUsedConsumer>().HandleAsync(used, Ct);
            await transaction.CommitAsync(Ct);
            message.ProcessedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(Ct);
        return pending.Count;
    }

    [Fact]
    public async Task Paid_dishes_take_their_ingredients_and_a_store_that_shows_too_little_never_stops_the_till()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await RestaurantOrderApiTests.PlaceAsync(admin);
        async Task<Guid> Item(string code, string uom) =>
            (await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = p.CompanyId, code, name = code, uom, isStockItem = true }, Ct))).Id;
        var (flour, injera, box) = (await Item("SHIRO-FLOUR", "kg"), await Item("INJERA", "pcs"), await Item("BOX", "pcs"));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = p.CompanyId, code = "KIT", name = "Kitchen store" }, Ct));
        var earlier = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2);
        async Task Enter(string purpose, params (Guid Item, decimal Qty, decimal Rate)[] lines)
        {
            var draft = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
            {
                companyId = p.CompanyId, purpose, postingDate = earlier, lines = lines.Select(l => new { itemId = l.Item, qty = l.Qty, rate = l.Rate, targetWarehouseId = store.Id }),
            }, Ct));
            await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{draft.Id}/submit"), null, Ct));
        }

        await Enter("Receipt", (flour, 1m, 100m), (injera, 3m, 10m), (box, 10m, 5m));

        // The recipe: ten portions of shiro, one injera each, and a box when taken away.
        Task<HttpResponseMessage> Recipe(Guid item, decimal yield, params object[] ingredients) =>
            admin.PutAsJsonAsync(U($"/api/restaurant/recipes/{item}"), new { companyId = p.CompanyId, yield, ingredients }, Ct);
        Assert.Contains("neither kept in stock", await (await Recipe(p.Shiro, 1m, new { itemId = p.Buna, quantity = 1m })).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var recipe = await OkAsync<RecipeDto>(await Recipe(p.Shiro, 10m, new { itemId = flour, quantity = 1.5m }, new { itemId = injera, quantity = 10m }, new { itemId = box, quantity = 10m, takeawayOnly = true }));
        Assert.Equal(("kg", 1.5m), (recipe.Ingredients[0].Uom, recipe.Ingredients[0].Quantity));
        Assert.Contains("made from itself", await (await Recipe(flour, 1m, new { itemId = p.Shiro, quantity = 1m })).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await OkAsync<MenuDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/menus/{p.Menu.Id}/contents"), new
        {
            sections = new object[] { new { name = "Wot", addOns = new[] { new { name = "Extra injera", price = 20m, itemId = injera, quantity = 1m } } }, new { name = "Hot drinks" } },
            lines = new[] { new { itemId = p.Shiro, section = "Wot", price = 200m, packaging = 20m }, new { itemId = p.Buna, section = "Hot drinks", price = 40m, packaging = 0m } },
        }, Ct));
        var costs = await admin.GetFromJsonAsync<List<DishCostDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/dish-costs"), Ct);
        Assert.Equal([(200m, 25m, 12.5m), (40m, null, null)], costs!.Select(c => (c.Price!.Value, c.Cost, c.FoodCostPercent)));

        Assert.Equal("KIT", Assert.Single((await admin.GetFromJsonAsync<List<RestaurantWarehouse>>(U($"/api/restaurant/stores?companyId={p.CompanyId}"), Ct))!).Code);
        Assert.False((await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/store"), new { warehouseId = Guid.NewGuid() }, Ct)).IsSuccessStatusCode);
        await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/store"), new { warehouseId = store.Id }, Ct));
        var shift = await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 0m }, Ct));
        async Task<OrderDto> Order(object order) => await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U("/api/restaurant/orders"), order, Ct));
        async Task<BillDto> Pay(OrderDto order) => await OkAsync<BillDto>(await admin.PostAsJsonAsync(U("/api/restaurant/bills"),
            new { id = Guid.NewGuid(), orderId = order.Id, payments = new[] { new { method = "Cash", amount = order.Total } } }, Ct));
        async Task<FoodCostDto> Cost() => (await admin.GetFromJsonAsync<FoodCostDto>(U($"/api/restaurant/outlets/{p.Outlet.Id}/food-cost?from={earlier:yyyy-MM-dd}&to={earlier.AddDays(4):yyyy-MM-dd}"), Ct))!;
        async Task<decimal> Stock(Guid item) => (await admin.GetFromJsonAsync<StockBalanceDto>(U($"/api/stock/reports/balance?companyId={p.CompanyId}&asOf={DateTime.UtcNow:yyyy-MM-dd}"), Ct))!
            .Rows.Where(r => r.ItemId == item).Sum(r => r.Qty);

        // Two shiro with extra injera need four injera; the store shows three.
        var bill = await Pay(await Order(new
        {
            id = Guid.NewGuid(), outletId = p.Outlet.Id, service = "DineIn", tableIds = new[] { p.Table("1") }, guest = new { guests = 2 },
            dishes = new[] { new { itemId = p.Shiro, quantity = 2m, addOns = new[] { "Extra injera" } } },
        }));
        Assert.Equal(1, await DeliverAsync(p.CompanyId));
        var cost = await Cost();
        Assert.Equal((440m, 60m, 0m), (cost.Sales, cost.Ingredients, cost.Waste));
        Assert.Equal(new RestaurantShortageDto("INJERA", "pcs", 1m, bill.Number), Assert.Single(cost.Shortages));

        // Cancelled before the kitchen began it costs nothing; afterwards it is waste.
        var early = await Order(RestaurantOrderApiTests.Order(p, "2"));
        await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{early.Id}/cancel"), new { reason = "Left" }, Ct));
        var late = await Order(RestaurantOrderApiTests.Order(p, "2"));
        await OkAsync<KitchenTicketDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/orders/{late.Id}/tickets/{late.Tickets[0].Id}"), new { status = "Preparing" }, Ct));
        await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{late.Id}/dishes/{late.Lines[0].Id}/cancel"), new { reason = "Too slow" }, Ct));
        Assert.Equal(1, await DeliverAsync(p.CompanyId));
        Assert.Equal((60m, 15m, 2m), ((await Cost()).Ingredients, (await Cost()).Waste, (await Cost()).Shortages[0].Quantity));

        // The injera that had come is entered late: the next bill takes what was missing as well, and a box.
        await Enter("Receipt", (injera, 10m, 10m));
        var delivered = await Pay(await Order(new
        {
            id = Guid.NewGuid(), outletId = p.Outlet.Id, service = "Delivery", guest = new { guests = 1, phone = "0911223344", address = "Bole" }, dishes = new[] { new { itemId = p.Shiro, quantity = 1m } },
        }));
        Assert.Equal(1, await DeliverAsync(p.CompanyId));
        cost = await Cost();
        Assert.Equal((660m, 100m, 15m, 17.4m), (cost.Sales, cost.Ingredients, cost.Waste, cost.FoodCostPercent!.Value));
        Assert.Equal((0.4m, 8m, 9m), (await Stock(flour), await Stock(injera), await Stock(box)));

        // Half the delivery given back lowers the sales; the food is gone all the same.
        await OkAsync<BillDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/bills/{delivered.Id}/refund"),
            new { key = Guid.NewGuid(), method = "Cash", amount = delivered.Total / 2m, reason = "Cold food" }, Ct));
        Assert.Equal(0, await DeliverAsync(p.CompanyId));
        Assert.Equal((550m, 100m, 20.9m), ((await Cost()).Sales, (await Cost()).Ingredients, (await Cost()).FoodCostPercent!.Value));

        // The sales report over the same days.
        var path = $"/api/restaurant/reports/sales?companyId={p.CompanyId}&from={earlier:yyyy-MM-dd}&to={earlier.AddDays(4):yyyy-MM-dd}";
        var report = (await admin.GetFromJsonAsync<SalesReportDto>(U($"{path}&outletId={p.Outlet.Id}"), Ct))!;
        Assert.Equal((2, 550m, delivered.Total / 2m), (report.Totals.Bills, report.Totals.Net, report.Totals.Refunds));
        Assert.Equal((3m, 550m, 100m), (Assert.Single(report.Dishes).Quantity, report.Dishes[0].Net, report.Dishes[0].Percent!.Value));
        Assert.Equal(["DineIn", "Delivery"], report.Services.Select(x => x.Key));
        Assert.Equal([true, false], report.Cancelled.Select(c => c.WasPrepared)); // newest first
        Assert.Equal(report.Totals.Total, report.Payments.Sum(x => x.Amount));
        Assert.Equal((2, 550m), (report.Days.Sum(d => d.Bills), report.Months.Sum(m => m.Net)));
        Assert.Contains("Cooked already", await (await admin.GetAsync(U($"{path}&format=csv&part=cancelled"), Ct)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await admin.GetAsync(U($"{path}&format=csv&part=x"), Ct)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await admin.GetAsync(U($"{path}&outletId={Guid.NewGuid()}"), Ct)).StatusCode);
        var (cashierClient, _, _) = await factory.UserWithAsync(admin, "restaurant.report.cashier", p.CompanyId, RestaurantPermissions.BillsTake, RestaurantPermissions.ShiftsOperate);
        using var cashier = cashierClient;
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await cashier.GetAsync(U(path), Ct)).StatusCode);

        // A count settles what is still missing.
        Assert.Equal(late.Number, Assert.Single(cost.Shortages).LastReference);
        await Enter("Reconciliation", (injera, 7m, 10m));
        Assert.Empty((await Cost()).Shortages);
        // Closing the empty order wastes nothing more.
        await OkAsync<OrderDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/orders/{late.Id}/cancel"), new { reason = "Left" }, Ct));
        Assert.Equal(0, await DeliverAsync(p.CompanyId));
        await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U($"/api/restaurant/shifts/{shift.Id}/close"), new { countedCash = 0m }, Ct));
    }
}
