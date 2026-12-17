using System.Net;
using System.Net.Http.Json;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Returns against orders: goods sent back to the supplier and back from a customer, within what the order received or delivered, the order's progress netted.</summary>
public class ReturnTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Returns_are_counted_against_the_order_they_return()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Returns PLC", Ct);
        var id = company.Id;
        var supplier = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Addis Cement Factory", type = "Supplier" }, Ct));
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Bole Builders", type = "Customer" }, Ct));
        var cement = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "CEM", name = "Cement", uom = "bag", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "STORE", name = "Store" }, Ct));
        async Task<StockEntryDto> Stock(object body)
        {
            var draft = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), body, Ct));
            return await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{draft.Id}/submit"), null, Ct));
        }

        var po = await OkAsync<PurchaseOrderDto>(await admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = id, supplierId = supplier.Id, orderDate = "2026-11-02", lines = new[] { new { itemId = cement.Id, qty = 100m, rate = 1_000m, warehouseId = store.Id } },
        }, Ct));
        po = await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{po.Id}/submit"), null, Ct));
        await Stock(new { companyId = id, purpose = "Receipt", postingDate = "2026-11-05", partyId = supplier.Id, reference = po.Number,
            lines = new[] { new { itemId = cement.Id, qty = 100m, rate = 1_000m, targetWarehouseId = store.Id } } });

        // Thirty damaged bags go back to the supplier: an issue marked as a return, against 2150.
        object SupplierReturn(decimal qty) => new { companyId = id, purpose = "Issue", postingDate = "2026-11-06", partyId = supplier.Id, reference = po.Number, isReturn = true,
            remark = "Torn bags", lines = new[] { new { itemId = cement.Id, qty, sourceWarehouseId = store.Id } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/stock/entries"), SupplierReturn(120m), Ct)).StatusCode); // more than received
        var back = await Stock(SupplierReturn(30m));
        Assert.Equal((true, "2150"), (back.IsReturn, back.CounterAccountCode));
        po = await OkAsync<PurchaseOrderDto>(await admin.GetAsync(U($"/api/buying/purchase-orders/{po.Id}"), Ct));
        Assert.Equal((70m, "ToReceiveAndBill"), (po.Lines[0].ReceivedQty, po.State)); // 30 still to come (a replacement)
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/stock/entries"), SupplierReturn(71m), Ct)).StatusCode); // 70 left to return

        var so = await OkAsync<SalesOrderDto>(await admin.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = id, customerId = customer.Id, orderDate = "2026-11-10", lines = new[] { new { itemId = cement.Id, qty = 40m, rate = 1_400m, warehouseId = store.Id } },
        }, Ct));
        so = await OkAsync<SalesOrderDto>(await admin.PostAsync(U($"/api/selling/sales-orders/{so.Id}/submit"), null, Ct));
        await Stock(new { companyId = id, purpose = "Issue", postingDate = "2026-11-11", partyId = customer.Id, reference = so.Number,
            lines = new[] { new { itemId = cement.Id, qty = 40m, sourceWarehouseId = store.Id } } });

        // The customer sends ten bags back: a receipt marked as a return, at the cost they went out at, against cost of sales.
        object CustomerReturn(decimal qty) => new { companyId = id, purpose = "Receipt", postingDate = "2026-11-12", partyId = customer.Id, reference = so.Number, isReturn = true,
            lines = new[] { new { itemId = cement.Id, qty, rate = (decimal?)null, targetWarehouseId = store.Id } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/stock/entries"), CustomerReturn(41m), Ct)).StatusCode);
        var returned = await Stock(CustomerReturn(10m));
        Assert.Equal(("5000", 10_000m), (returned.CounterAccountCode, returned.TotalValue)); // 10 bags at the 1,000 they cost
        so = await OkAsync<SalesOrderDto>(await admin.GetAsync(U($"/api/selling/sales-orders/{so.Id}"), Ct));
        Assert.Equal(30m, so.Lines[0].DeliveredQty);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-12", isReturn = true, lines = new[] { new { itemId = cement.Id, qty = 1m, rate = 1m, targetWarehouseId = store.Id } },
        }, Ct)).StatusCode); // a return names the customer and the order
    }
}
