using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Reorder levels per item and warehouse, the "below reorder level" list and its alert (docs/requirements/competitive-features.md #6).</summary>
public class ReorderApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task MoveAsync(HttpClient admin, Guid companyId, string purpose, string date, Guid itemId, decimal qty, Guid warehouseId)
    {
        var entry = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId, purpose, postingDate = date,
            lines = new[] { new { itemId, qty, rate = purpose == "Receipt" ? 10m : (decimal?)null,
                sourceWarehouseId = purpose == "Receipt" ? null : (Guid?)warehouseId, targetWarehouseId = purpose == "Receipt" ? (Guid?)warehouseId : null } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{entry.Id}/submit"), null, Ct));
    }

    [Fact]
    public async Task Levels_are_set_per_warehouse_the_list_shows_what_is_at_or_below_them_and_the_alert_tells_it_once()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Reorder PLC", Ct);
        var other = await admin.NewCompanyAsync("Reorder Other PLC", Ct);
        var bolt = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company.Id, code = "BOLT", name = "Bolt M12", uom = "pcs", isStockItem = true }, Ct));
        var oil = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company.Id, code = "OIL", name = "Gear oil", uom = "litre", isStockItem = true }, Ct));
        var service = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company.Id, code = "SRV", name = "Service", uom = "hour", isStockItem = false }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company.Id, code = "STORE", name = "Main store" }, Ct));
        var shop = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company.Id, code = "SHOP", name = "Workshop" }, Ct));
        var elsewhere = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = other.Id, code = "FAR", name = "Far" }, Ct));

        // Refused: a warehouse of another company, the same warehouse twice, a negative level, levels on a non-stock item.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/stock/items/{bolt.Id}/reorder-levels"),
            new { levels = new[] { new { warehouseId = elsewhere.Id, level = 5m, reorderQty = 10m } } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/stock/items/{bolt.Id}/reorder-levels"),
            new { levels = new[] { new { warehouseId = store.Id, level = 5m, reorderQty = 10m }, new { warehouseId = store.Id, level = 6m, reorderQty = 10m } } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/stock/items/{bolt.Id}/reorder-levels"),
            new { levels = new[] { new { warehouseId = store.Id, level = -1m, reorderQty = 10m } } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/stock/items/{service.Id}/reorder-levels"),
            new { levels = new[] { new { warehouseId = store.Id, level = 1m, reorderQty = 1m } } }, Ct)).StatusCode);

        // Bolts: 100 in the store (reorder at 20, order 200), and 10 in the workshop (at 10, order 30). Oil: 50 litres short of its 60 in the store.
        var boltLevels = await OkAsync<List<ReorderLevelDto>>(await admin.PutAsJsonAsync(U($"/api/stock/items/{bolt.Id}/reorder-levels"), new
        {
            levels = new[] { new { warehouseId = store.Id, level = 20m, reorderQty = 200m }, new { warehouseId = shop.Id, level = 10m, reorderQty = 30m } },
        }, Ct));
        Assert.Equal(["SHOP", "STORE"], boltLevels.Select(l => l.Warehouse));
        await OkAsync<List<ReorderLevelDto>>(await admin.PutAsJsonAsync(U($"/api/stock/items/{oil.Id}/reorder-levels"),
            new { levels = new[] { new { warehouseId = store.Id, level = 60m, reorderQty = 20m } } }, Ct));
        await MoveAsync(admin, company.Id, "Receipt", "2026-11-02", bolt.Id, 100m, store.Id);
        await MoveAsync(admin, company.Id, "Receipt", "2026-11-02", bolt.Id, 10m, shop.Id);
        await MoveAsync(admin, company.Id, "Receipt", "2026-11-02", oil.Id, 10m, store.Id);

        var report = await admin.GetFromJsonAsync<ReorderReportDto>(U($"/api/stock/reports/reorder?companyId={company.Id}&asOf=2026-11-03"), Ct);
        Assert.Equal([("BOLT", "SHOP", 10m, 30m), ("OIL", "STORE", 10m, 50m)], report!.Rows.Select(r => (r.ItemCode, r.Warehouse, r.OnHand, r.SuggestedQty)));
        var onlyStore = await admin.GetFromJsonAsync<ReorderReportDto>(U($"/api/stock/reports/reorder?companyId={company.Id}&asOf=2026-11-03&warehouseId={store.Id}"), Ct);
        Assert.Equal(["OIL"], onlyStore!.Rows.Select(r => r.ItemCode));
        var before = await admin.GetFromJsonAsync<ReorderReportDto>(U($"/api/stock/reports/reorder?companyId={company.Id}&asOf=2026-11-01"), Ct);
        Assert.Equal(3, before!.Rows.Count); // nothing received yet: every level is at or below, bolts in the store too (0 of 20)

        // The alert tells the two, once; issuing 85 bolts from the store (15 left) adds the third; receiving oil above its level clears it.
        var rule = await OkAsync<AlertRuleDto>(await admin.PostAsJsonAsync(U("/api/core/alerts/rules"),
            new { companyId = company.Id, conditionId = "stock.below-reorder-level", userNames = new[] { GebetaApiFactory.AdminUser }, roleNames = Array.Empty<string>() }, Ct));
        var first = await OkAsync<AlertRunDto>(await admin.PostAsync(U($"/api/core/alerts/rules/{rule.Id}/run?asOf=2026-11-03"), null, Ct));
        Assert.Equal((2, 2, 0), (first.Matched, first.Notified, first.Cleared));
        var told = (await admin.GetFromJsonAsync<NotificationPageDto>(U("/api/notifications?pageSize=100"), Ct))!.Items
            .Single(n => n.CompanyId == company.Id && n.Title.StartsWith("OIL", StringComparison.Ordinal));
        Assert.Equal(("OIL Gear oil in STORE: 10 litre left, reorder level 60", "Item", oil.Id), (told.Title, told.LinkKind, told.LinkId));
        Assert.EndsWith("Suggested order: 50 litre.", told.Body, StringComparison.Ordinal); // Core puts the rule's name first

        await MoveAsync(admin, company.Id, "Issue", "2026-11-04", bolt.Id, 85m, store.Id);
        await MoveAsync(admin, company.Id, "Receipt", "2026-11-04", oil.Id, 100m, store.Id);
        var second = await OkAsync<AlertRunDto>(await admin.PostAsync(U($"/api/core/alerts/rules/{rule.Id}/run?asOf=2026-11-05"), null, Ct));
        Assert.Equal((2, 1, 1), (second.Matched, second.Notified, second.Cleared)); // bolts in the store are new, bolts in the workshop not repeated, oil cleared

        // An empty list removes an item's levels; it then leaves the list.
        Assert.Empty(await OkAsync<List<ReorderLevelDto>>(await admin.PutAsJsonAsync(U($"/api/stock/items/{bolt.Id}/reorder-levels"), new { levels = Array.Empty<object>() }, Ct)));
        Assert.Empty((await admin.GetFromJsonAsync<ReorderReportDto>(U($"/api/stock/reports/reorder?companyId={company.Id}&asOf=2026-11-05"), Ct))!.Rows);
    }

    [Fact]
    public async Task Setting_levels_needs_the_warehouse_permission_and_the_list_needs_the_company()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Reorder Rights PLC", Ct);
        var outsider = await admin.NewCompanyAsync("Reorder Outsider PLC", Ct);
        var item = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company.Id, code = "NUT", name = "Nut", uom = "pcs", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company.Id, code = "STORE", name = "Store" }, Ct));
        var (reader, _, _) = await factory.UserWithAsync(admin, "reorder.reader", company.Id, StockPermissions.ReportsRead, StockPermissions.WarehousesRead);
        using var readerClient = reader;

        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.PutAsJsonAsync(U($"/api/stock/items/{item.Id}/reorder-levels"),
            new { levels = new[] { new { warehouseId = store.Id, level = 1m, reorderQty = 5m } } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await readerClient.GetAsync(U($"/api/stock/items/{item.Id}/reorder-levels"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await readerClient.GetAsync(U($"/api/stock/reports/reorder?companyId={company.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await readerClient.GetAsync(U($"/api/stock/reports/reorder?companyId={outsider.Id}"), Ct)).StatusCode);
    }
}
