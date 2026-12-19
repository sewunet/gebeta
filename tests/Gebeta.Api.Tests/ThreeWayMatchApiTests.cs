using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A supplier invoice checked against its purchase order and the goods received (docs/requirements/competitive-features.md #10).</summary>
public class ThreeWayMatchApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task An_invoice_for_more_than_was_received_or_above_the_order_rate_is_held_until_someone_allowed_accepts_it()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Match PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var supplier = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Awash Chemicals", type = "Supplier", tin = TestData.Tin() }, Ct));
        var other = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Other Supplier", type = "Supplier" }, Ct));
        var caustic = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "CAUSTIC", name = "Caustic soda", uom = "bag", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "STORE", name = "Store" }, Ct));
        var order = await OkAsync<PurchaseOrderDto>(await admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = id, supplierId = supplier.Id, orderDate = "2026-11-10", lines = new[] { new { itemId = caustic.Id, qty = 100m, rate = 2_000m, warehouseId = store.Id } },
        }, Ct));
        await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{order.Id}/submit"), null, Ct));
        var receipt = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-12", partyId = supplier.Id, reference = order.Number,
            lines = new[] { new { itemId = caustic.Id, qty = 60m, rate = 2_000m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));

        Task<HttpResponseMessage> Bill(Guid party, decimal qty, decimal rate, string number) => admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Purchase", companyId = id, partyId = party, postingDate = "2026-11-14", supplierInvoiceNumber = number, orderReference = order.Number,
            lines = new[] { new { itemId = caustic.Id, description = "Caustic soda", quantity = qty, rate, accountCode = "2150", isService = false } },
        }, Ct);
        var (clerk, _, _) = await factory.UserWithAsync(admin, "match.clerk", id, InvoicingPermissions.InvoicesRead, InvoicingPermissions.InvoicesSubmit, InvoicingPermissions.InvoicesCancel);
        using var clerkClient = clerk;

        // 100 billed, 60 received, at 2,100 instead of 2,000: two differences.
        var invoice = await OkAsync<InvoiceDto>(await Bill(supplier.Id, 100m, 2_100m, "AC-9001"));
        var match = await admin.GetFromJsonAsync<InvoiceMatchDto>(U($"/api/accounting/invoices/{invoice.Id}/match"), Ct);
        Assert.Equal("Differences", match!.Result);
        Assert.Equal(["MoreThanReceived", "RateAboveOrder"], match.Lines.Single().Issues);
        Assert.Equal((60m, 100m), (match.Lines.Single().ReceivedQty, match.Lines.Single().InvoiceQty));

        var held = await clerkClient.PostAsync(U($"/api/accounting/invoices/{invoice.Id}/submit"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, held.StatusCode);
        Assert.Contains("billed 100 in all, but 60 received", await held.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await clerkClient.PostAsync(U($"/api/accounting/invoices/{invoice.Id}/submit?acceptMatchDifferences=true"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/accounting/invoices/{invoice.Id}/submit"), null, Ct)).StatusCode); // allowed, but must say so

        var accepted = await OkAsync<InvoiceDto>(await admin.PostAsync(U($"/api/accounting/invoices/{invoice.Id}/submit?acceptMatchDifferences=true"), null, Ct));
        Assert.Equal("Submitted", accepted.Status);
        var recorded = await admin.GetFromJsonAsync<InvoiceMatchDto>(U($"/api/accounting/invoices/{invoice.Id}/match"), Ct);
        Assert.Equal(GebetaApiFactory.AdminUser, recorded!.AcceptedBy);
        var orderNow = await admin.GetFromJsonAsync<PurchaseOrderDto>(U($"/api/buying/purchase-orders/{order.Id}"), Ct);
        Assert.True(orderNow!.BilledBeyondReceived); // the order shows the exception

        // A second order and an invoice that matches go straight through; another supplier's invoice naming the order does not.
        var second = await OkAsync<PurchaseOrderDto>(await admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = id, supplierId = supplier.Id, orderDate = "2026-11-15", lines = new[] { new { itemId = caustic.Id, qty = 10m, rate = 2_000m, warehouseId = store.Id } },
        }, Ct));
        await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{second.Id}/submit"), null, Ct));
        var r2 = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-16", partyId = supplier.Id, reference = second.Number,
            lines = new[] { new { itemId = caustic.Id, qty = 10m, rate = 2_000m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{r2.Id}/submit"), null, Ct));
        async Task<InvoiceDto> BillSecond(Guid party, string number) => await OkAsync<InvoiceDto>(await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Purchase", companyId = id, partyId = party, postingDate = "2026-11-17", supplierInvoiceNumber = number, orderReference = second.Number,
            lines = new[] { new { itemId = caustic.Id, description = "Caustic soda", quantity = 10m, rate = 1_980m, accountCode = "2150", isService = false } },
        }, Ct));
        var wrongSupplier = await BillSecond(other.Id, "OS-1");
        var problems = (await admin.GetFromJsonAsync<InvoiceMatchDto>(U($"/api/accounting/invoices/{wrongSupplier.Id}/match"), Ct))!.Problems;
        Assert.Contains("the order is from Awash Chemicals, not Other Supplier", problems);
        var fits = await BillSecond(supplier.Id, "AC-9002");
        Assert.Equal("Matched", (await admin.GetFromJsonAsync<InvoiceMatchDto>(U($"/api/accounting/invoices/{fits.Id}/match"), Ct))!.Result);
        Assert.Equal(HttpStatusCode.OK, (await clerkClient.PostAsync(U($"/api/accounting/invoices/{fits.Id}/submit"), null, Ct)).StatusCode);
    }
}
