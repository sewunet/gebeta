using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Price lists: the default and an agents' list, prices falling with quantity, a dated promotion, a customer on one list; discounts on sales order lines.</summary>
public class PriceListTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Customers_get_their_list_price_by_quantity_and_orders_take_a_discount()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Prices PLC", Ct);
        var id = company.Id;
        var flour = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "FLOUR50", name = "Flour 50 kg", uom = "bag", isStockItem = true }, Ct));
        var bran = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "BRAN", name = "Bran", uom = "bag", isStockItem = true }, Ct));
        var agent = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Adama Agent", type = "Customer" }, Ct));
        var walkIn = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Walk-in buyer", type = "Customer" }, Ct));

        var retail = await OkAsync<PriceListDto>(await admin.PostAsJsonAsync(U("/api/selling/price-lists"), new { companyId = id, name = "Retail", isDefault = false }, Ct));
        Assert.True(retail.IsDefault); // the first list is the default
        var agents = await OkAsync<PriceListDto>(await admin.PostAsJsonAsync(U("/api/selling/price-lists"), new { companyId = id, name = "Agents", isDefault = false }, Ct));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/selling/price-lists"), new { companyId = id, name = "agents", isDefault = false }, Ct)).StatusCode);

        await OkAsync<PriceListDto>(await admin.PutAsJsonAsync(U($"/api/selling/price-lists/{retail.Id}/prices"), new object[]
        {
            new { itemId = flour.Id, minQty = 0m, rate = 3_000m, from = (string?)null, to = (string?)null },
            new { itemId = flour.Id, minQty = 100m, rate = 2_900m, from = (string?)null, to = (string?)null },
            new { itemId = bran.Id, minQty = 0m, rate = 800m, from = (string?)null, to = (string?)null },
        }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/selling/price-lists/{agents.Id}/prices"), new object[]
        {
            new { itemId = flour.Id, minQty = 0m, rate = 2_800m, from = (string?)null, to = (string?)null }, new { itemId = flour.Id, minQty = 0m, rate = 2_700m, from = (string?)null, to = (string?)null },
        }, Ct)).StatusCode); // the same item twice for the same quantity
        await OkAsync<PriceListDto>(await admin.PutAsJsonAsync(U($"/api/selling/price-lists/{agents.Id}/prices"), new object[]
        {
            new { itemId = flour.Id, minQty = 0m, rate = 2_800m, from = (string?)null, to = (string?)null },
            new { itemId = flour.Id, minQty = 0m, rate = 2_650m, from = "2026-12-01", to = "2026-12-31" }, // a December promotion
        }, Ct));
        await OkAsync<PriceListDto>(await admin.PutAsJsonAsync(U($"/api/selling/price-lists/{agents.Id}/customers"), new[] { agent.Id }, Ct));

        async Task<List<ItemPriceDto>> Prices(Guid customer, decimal qty, string on) => await OkAsync<List<ItemPriceDto>>(await admin.PostAsJsonAsync(U("/api/selling/prices"),
            new { companyId = id, customerId = customer, on, items = new[] { new { itemId = flour.Id, qty }, new { itemId = bran.Id, qty } } }, Ct));
        var p = await Prices(walkIn.Id, 10, "2026-11-20");
        Assert.Equal([(3_000m, "Retail"), (800m, "Retail")], p.Select(x => (x.Rate!.Value, x.PriceList!)));
        Assert.Equal(2_900m, (await Prices(walkIn.Id, 150, "2026-11-20"))[0].Rate); // 100 bags or more
        p = await Prices(agent.Id, 10, "2026-11-20");
        Assert.Equal([(2_800m, "Agents"), (800m, "Retail")], p.Select(x => (x.Rate!.Value, x.PriceList!))); // bran is not on the agents' list: the default's price
        Assert.Equal(2_650m, (await Prices(agent.Id, 10, "2026-12-10"))[0].Rate); // the promotion

        // Moving the agent to the retail list takes them off the agents' list.
        await OkAsync<PriceListDto>(await admin.PutAsJsonAsync(U($"/api/selling/price-lists/{retail.Id}/customers"), new[] { agent.Id }, Ct));
        var lists = await OkAsync<List<PriceListDto>>(await admin.GetAsync(U($"/api/selling/price-lists?companyId={id}"), Ct));
        Assert.Empty(lists.Single(l => l.Name == "Agents").Customers);

        // A discount on an order line: the customer pays the net rate, the list rate and discount stay on the line.
        var order = await OkAsync<SalesOrderDto>(await admin.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = id, customerId = walkIn.Id, orderDate = "2026-11-20",
            lines = new[] { new { itemId = flour.Id, qty = 10m, rate = 3_000m, warehouseId = (Guid?)null, discountPercent = (decimal?)2.5m }, new { itemId = bran.Id, qty = 4m, rate = 800m, warehouseId = (Guid?)null, discountPercent = (decimal?)null } },
        }, Ct));
        var line = order.Lines.Single(l => l.ItemId == flour.Id);
        Assert.Equal((2_925m, 3_000m, 2.5m, 29_250m), (line.Rate, line.ListRate, line.DiscountPercent, line.Amount));
        Assert.Equal(32_450m, order.NetTotal);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = id, customerId = walkIn.Id, orderDate = "2026-11-20", lines = new[] { new { itemId = flour.Id, qty = 1m, rate = 3_000m, warehouseId = (Guid?)null, discountPercent = (decimal?)120m } },
        }, Ct)).StatusCode);
    }
}
