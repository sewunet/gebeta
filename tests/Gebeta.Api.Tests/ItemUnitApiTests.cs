using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Bought and sold by the carton, counted by the piece: documents show the carton, stock and orders count pieces, and no santim is lost between them.</summary>
public class ItemUnitApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static Task<ItemDto> CartonOfAsync(HttpClient admin, ItemDto item, decimal size) => OkAsync<ItemDto>(admin.PutAsJsonAsync(U($"/api/core/items/{item.Id}"),
        new { name = item.Name, uom = item.Uom, isStockItem = true, units = new[] { new { name = "ctn", size } }, buyingUnit = "ctn", sellingUnit = "ctn" }, Ct));

    private static async Task<(Guid Company, PartyDto Supplier, PartyDto Customer, ItemDto Item, WarehouseDto Store)> SetUpAsync(HttpClient admin, string name)
    {
        var company = (await admin.NewCompanyAsync(name, Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        var supplier = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Highland Bottling", type = "Supplier", tin = "0011223344" }, Ct));
        var customer = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Merkato Kiosk", type = "Customer" }, Ct));
        var item = await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company, code = "WATER", name = "Water 0.5 l", uom = "pcs", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company, code = "STORE", name = "Store" }, Ct));
        return (company, supplier, customer, await CartonOfAsync(admin, item, 24m), store);
    }

    private static string Today => DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Cartons_ordered_received_and_billed_count_pieces_and_match()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var (company, supplier, _, item, store) = await SetUpAsync(admin, "Carton Buyer");

        var order = await OkAsync<PurchaseOrderDto>(admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = company, supplierId = supplier.Id, orderDate = Today, lines = new[] { new { itemId = item.Id, qty = 10m, rate = 100m, unit = "ctn", warehouseId = store.Id } },
        }, Ct));
        var line = Assert.Single(order.Lines);
        Assert.Equal((240m, "pcs", "ctn", 24m, 10m, 100m, 1_000m), (line.Qty, line.Uom, line.Unit, line.UnitSize, line.UnitQty, line.UnitRate, line.Amount));
        await OkAsync<PurchaseOrderDto>(admin.PostAsync(U($"/api/buying/purchase-orders/{order.Id}/submit"), null, Ct));

        // Six cartons and then the rest in pieces.
        async Task<StockEntryDto> ReceiveAsync(object what)
        {
            var entry = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), new { companyId = company, purpose = "Receipt", postingDate = Today, partyId = supplier.Id, reference = order.Number, lines = new[] { what } }, Ct));
            return await OkAsync<StockEntryDto>(admin.PostAsync(U($"/api/stock/entries/{entry.Id}/submit"), null, Ct));
        }

        Assert.Equal((600m, 144m), (await ReceiveAsync(new { itemId = item.Id, qty = 6m, rate = 100m, unit = "ctn", targetWarehouseId = store.Id })) is var first ? (first.TotalValue, first.Lines[0].Qty) : default);
        Assert.Equal(400m, (await ReceiveAsync(new { itemId = item.Id, qty = 96m, rate = line.Rate, targetWarehouseId = store.Id })).TotalValue);
        var received = await admin.GetFromJsonAsync<PurchaseOrderDto>(U($"/api/buying/purchase-orders/{order.Id}"), Ct);
        Assert.Equal((240m, 100m), (received!.Lines[0].ReceivedQty, received.PercentReceived));

        // Billed by the carton at the agreed price: nothing to accept.
        var bill = await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Purchase", companyId = company, partyId = supplier.Id, postingDate = Today, supplierInvoiceNumber = "HB-1", orderReference = order.Number,
            lines = new[] { new { itemId = item.Id, description = "Water", quantity = 10m, rate = 100m, unit = "ctn", accountCode = "2150", isService = false } },
        }, Ct));
        Assert.Equal((1_000m, 240m, "ctn"), (bill.NetTotal, bill.Lines[0].Quantity, bill.Lines[0].Unit));
        var match = await admin.GetFromJsonAsync<InvoiceMatchDto>(U($"/api/accounting/invoices/{bill.Id}/match"), Ct);
        Assert.Empty(match!.Problems);
        await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U($"/api/accounting/invoices/{bill.Id}/submit"), new { }, Ct));
    }

    [Fact]
    public async Task A_quotation_by_the_carton_keeps_its_size_through_order_delivery_invoice_and_credit_note()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var (company, _, customer, item, store) = await SetUpAsync(admin, "Carton Seller");
        var stocked = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = company, purpose = "Receipt", postingDate = Today, lines = new[] { new { itemId = item.Id, qty = 20m, rate = 72m, unit = "ctn", targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(admin.PostAsync(U($"/api/stock/entries/{stocked.Id}/submit"), null, Ct));

        var quote = await OkAsync<SalesQuotationDto>(admin.PostAsJsonAsync(U("/api/selling/quotations"), new
        {
            companyId = company, customerId = customer.Id, lines = new[] { new { itemId = item.Id, qty = 10m, rate = 100m, unit = "ctn", discountPercent = 5m, warehouseId = store.Id } },
        }, Ct));
        Assert.Equal((950m, 50m, 240m), (quote.NetTotal, quote.DiscountTotal, quote.Lines[0].Qty));
        Assert.Equal(24.21m, quote.Lines[0].MarginPercent); // 95 a carton that cost 72
        await OkAsync<SalesQuotationDto>(admin.PostAsync(U($"/api/selling/quotations/{quote.Id}/send"), null, Ct));

        // The factory changes the carton to 20: what was quoted stays a carton of 24.
        await CartonOfAsync(admin, item, 20m);
        var accepted = await OkAsync<SalesQuotationDto>(admin.PostAsJsonAsync(U($"/api/selling/quotations/{quote.Id}/accept"), new { }, Ct));
        var order = (await admin.GetFromJsonAsync<SalesOrderDto>(U($"/api/selling/sales-orders/{accepted.OrderId}"), Ct))!;
        Assert.Equal((240m, 24m, 950m), (order.Lines[0].Qty, order.Lines[0].UnitSize, order.NetTotal));
        await OkAsync<SalesOrderDto>(admin.PostAsync(U($"/api/selling/sales-orders/{order.Id}/submit"), null, Ct));

        // Today's carton is 20, so 12 of them are the 240 pieces ordered.
        var delivery = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = company, purpose = "Issue", postingDate = Today, partyId = customer.Id, reference = order.Number, lines = new[] { new { itemId = item.Id, qty = 12m, unit = "ctn", sourceWarehouseId = store.Id } },
        }, Ct));
        Assert.Equal(720m, (await OkAsync<StockEntryDto>(admin.PostAsync(U($"/api/stock/entries/{delivery.Id}/submit"), null, Ct))).TotalValue);
        Assert.Equal(100m, (await admin.GetFromJsonAsync<SalesOrderDto>(U($"/api/selling/sales-orders/{order.Id}"), Ct))!.PercentDelivered);

        // A carton of 20 at 79.50; the size changes again, and the credit note still gives back cartons of 20.
        var invoice = await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Sales", companyId = company, partyId = customer.Id, postingDate = Today, orderReference = order.Number,
            lines = new[] { new { itemId = item.Id, description = "Water", quantity = 12m, rate = 79.5m, unit = "ctn", accountCode = "4100", isService = false } },
        }, Ct));
        Assert.Equal(954m, invoice.NetTotal);
        await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U($"/api/accounting/invoices/{invoice.Id}/submit"), new { }, Ct));
        await CartonOfAsync(admin, item, 30m);
        object Back(string unit) => new { postingDate = Today, lines = new[] { new { description = "Water", quantity = 2m, rate = 79.5m, unit, accountCode = "4100", isService = false } } };
        var note = await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U($"/api/accounting/invoices/{invoice.Id}/return"), Back("ctn"), Ct));
        Assert.Equal((159m, 40m, 20m), (note.NetTotal, note.Lines[0].Quantity, note.Lines[0].UnitSize));
        Assert.False((await admin.PostAsJsonAsync(U($"/api/accounting/invoices/{invoice.Id}/return"), Back("box"), Ct)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task A_unit_the_item_does_not_have_is_refused_and_an_older_client_keeps_the_units()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var (company, supplier, _, item, _) = await SetUpAsync(admin, "Unit Checks");
        var wrong = await admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = company, supplierId = supplier.Id, orderDate = Today, lines = new[] { new { itemId = item.Id, qty = 1m, rate = 1m, unit = "pallet" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("no unit pallet", await wrong.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Saving without naming units leaves them; naming none takes them away, and only then can the stock unit change.
        var same = await OkAsync<ItemDto>(admin.PutAsJsonAsync(U($"/api/core/items/{item.Id}"), new { name = "Water", uom = "pcs", isStockItem = true }, Ct));
        Assert.Equal(("ctn", 24m, "ctn"), (same.Units![0].Name, same.Units[0].Size, same.BuyingUnit));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/core/items/{item.Id}"), new { name = "Water", uom = "bottle", isStockItem = true }, Ct)).StatusCode);
        var none = await OkAsync<ItemDto>(admin.PutAsJsonAsync(U($"/api/core/items/{item.Id}"), new { name = "Water", uom = "bottle", isStockItem = true, units = Array.Empty<object>() }, Ct));
        Assert.Empty(none.Units!);
    }
}
