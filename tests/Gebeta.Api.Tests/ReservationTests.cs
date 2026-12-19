using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Open sales orders hold stock: an order beyond what is available is refused unless the user may take back orders; the stock balance shows what is held.</summary>
public class ReservationTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Open_orders_hold_stock_and_overselling_needs_permission()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Reserve PLC", Ct);
        var id = company.Id;
        var sugar = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "SUGAR", name = "Sugar 50 kg", uom = "bag", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "MAIN", name = "Main store" }, Ct));
        var a = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Merkato Shop", type = "Customer" }, Ct));
        var b = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Piassa Shop", type = "Customer" }, Ct));
        async Task<StockEntryDto> Stock(object body)
        {
            var d = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), body, Ct));
            return await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{d.Id}/submit"), null, Ct));
        }

        await Stock(new { companyId = id, purpose = "Receipt", postingDate = "2026-11-02", lines = new[] { new { itemId = sugar.Id, qty = 100m, rate = 4_000m, targetWarehouseId = store.Id } } });
        var (clerk, _, _) = await factory.UserWithAsync(admin, "reserve.clerk", id, SellingPermissions.OrdersRead, SellingPermissions.OrdersCreate, SellingPermissions.OrdersSubmit, SellingPermissions.OrdersCancel,
            CorePermissions.PartiesRead);
        async Task<SalesOrderDto> Order(PartyDto c, decimal qty) => await OkAsync<SalesOrderDto>(await clerk.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = id, customerId = c.Id, orderDate = "2026-11-03", lines = new[] { new { itemId = sugar.Id, qty, rate = 5_000m, warehouseId = store.Id } },
        }, Ct));

        var first = await Order(a, 70m);
        first = await OkAsync<SalesOrderDto>(await clerk.PostAsync(U($"/api/selling/sales-orders/{first.Id}/submit"), null, Ct));
        var second = await Order(b, 40m);
        var refused = await clerk.PostAsync(U($"/api/selling/sales-orders/{second.Id}/submit"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("30 available (100 on hand, 70 held for other orders)", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Twenty bags delivered on the first order: it still holds fifty, and thirty are free.
        await Stock(new { companyId = id, purpose = "Issue", postingDate = "2026-11-04", partyId = a.Id, reference = first.Number, lines = new[] { new { itemId = sugar.Id, qty = 20m, sourceWarehouseId = store.Id } } });
        Assert.Equal(HttpStatusCode.BadRequest, (await clerk.PostAsync(U($"/api/selling/sales-orders/{second.Id}/submit"), null, Ct)).StatusCode);
        var fits = await Order(b, 30m);
        await OkAsync<SalesOrderDto>(await clerk.PostAsync(U($"/api/selling/sales-orders/{fits.Id}/submit"), null, Ct));

        var balance = await OkAsync<StockBalanceDto>(await admin.GetAsync(U($"/api/stock/reports/balance?companyId={id}&asOf=2026-11-30"), Ct));
        var row = Assert.Single(balance.Rows);
        Assert.Equal((80m, 80m, 0m), (row.Qty, row.Reserved, row.Available));

        // Someone allowed to take back orders submits the forty anyway.
        var backOrder = await OkAsync<SalesOrderDto>(await admin.PostAsync(U($"/api/selling/sales-orders/{second.Id}/submit"), null, Ct));
        Assert.Equal("Submitted", backOrder.Status);
    }
}
