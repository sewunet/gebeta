using System.Net;
using System.Net.Http.Json;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A tender from bids to the winner's purchase order: technical scores, the two-envelope rule, and the award at the winner's prices.</summary>
public class TenderApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Bids_are_scored_and_the_tender_is_awarded_to_the_best_qualified_bid_as_a_purchase_order()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Tendering PLC", Ct);
        var id = company.Id;
        var pump = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "PUMP", name = "Water pump", uom = "pcs", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "STORE", name = "Store" }, Ct));
        async Task<PartyDto> Supplier(string name) =>
            await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name, type = "Supplier", tin = TestData.Tin() }, Ct));
        var abay = await Supplier("Abay Pumps PLC");
        var cheap = await Supplier("Cheap Pumps Trading");

        var tender = await OkAsync<TenderDto>(await admin.PostAsJsonAsync(U("/api/buying/tenders"), new
        {
            companyId = id, title = "Water pumps for the plant", date = "2026-11-01", closingDate = "2026-11-15", technicalWeight = 70m, priceWeight = 30m,
            minimumTechnicalScore = 60m, twoEnvelope = true, bidType = "TechnicalAndCommercial", bidDocumentPrice = 300m, lines = new[] { new { itemId = pump.Id, qty = 10m } },
            criteria = new[] { new { name = "Flow rate", recommendedSpec = "At least 50 m³/h", meritPoints = 60m }, new { name = "Warranty", recommendedSpec = "Two years", meritPoints = 40m } },
        }, Ct));
        Assert.Equal(("TND-2019-00001", "Draft"), (tender.Number, tender.Stage));
        tender = await OkAsync<TenderDto>(await admin.PostAsync(U($"/api/buying/tenders/{tender.Id}/publish"), null, Ct));

        async Task<TenderDto> Bid(PartyDto supplier, decimal price) => await OkAsync<TenderDto>(await admin.PostAsJsonAsync(U($"/api/buying/tenders/{tender.Id}/bids"),
            new { supplierId = supplier.Id, submittedOn = "2026-11-10", unitPrices = new[] { price }, offeredSpecs = new Dictionary<string, string> { ["Flow rate"] = "55 m³/h" } }, Ct));

        // Only a supplier who bought the bid document (300 birr) may bid.
        var noDocument = await admin.PostAsJsonAsync(U($"/api/buying/tenders/{tender.Id}/bids"),
            new { supplierId = abay.Id, submittedOn = "2026-11-10", unitPrices = new[] { 58_000m } }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noDocument.StatusCode);
        Assert.Contains("bid document", await noDocument.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        foreach (var (supplier, receipt) in new[] { (abay, "CR-0101"), (cheap, "CR-0102") })
        {
            tender = await OkAsync<TenderDto>(await admin.PostAsJsonAsync(U($"/api/buying/tenders/{tender.Id}/documents"),
                new { supplierId = supplier.Id, date = "2026-11-05", receiptNumber = receipt, accountCode = "1110" }, Ct));
        }

        Assert.Equal([300m, 300m], tender.DocumentSales!.Select(d => d.Amount));
        await Bid(abay, 58_000m);
        tender = await Bid(cheap, 41_000m);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/buying/tenders/{tender.Id}/bids"),
            new { supplierId = cheap.Id, submittedOn = "2026-11-11", unitPrices = new[] { 40_000m } }, Ct)).StatusCode); // one bid per supplier

        tender = await OkAsync<TenderDto>(await admin.PostAsync(U($"/api/buying/tenders/{tender.Id}/close-bidding"), null, Ct));
        async Task Score(PartyDto supplier, decimal flow, decimal warranty) =>
            tender = await OkAsync<TenderDto>(await admin.PutAsJsonAsync(U($"/api/buying/tenders/{tender.Id}/bids/{tender.Bids.Single(b => b.SupplierId == supplier.Id).Id}/score"),
                new { points = new Dictionary<string, decimal> { ["Flow rate"] = flow, ["Warranty"] = warranty } }, Ct));
        await Score(abay, 55m, 35m);  // 90%
        await Score(cheap, 30m, 20m); // 50%: below the minimum, its price is never weighed
        var best = tender.Bids[0];
        Assert.Equal(("Abay Pumps PLC", 1, 93m), (best.SupplierName, best.Rank!.Value, best.Combined!.Value)); // 90 × 0.7 + 100 × 0.3
        Assert.Equal((false, (decimal?)null), (tender.Bids[1].Qualified, tender.Bids[1].PricePercent));

        tender = await OkAsync<TenderDto>(await admin.PostAsJsonAsync(U($"/api/buying/tenders/{tender.Id}/award"), new { requiredBy = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), warehouseId = store.Id }, Ct));
        Assert.Equal("Awarded", tender.Stage);
        var order = (await admin.GetFromJsonAsync<PurchaseOrderDto>(U($"/api/buying/purchase-orders/{tender.OrderId}"), Ct))!;
        Assert.Equal(("Abay Pumps PLC", 580_000m, "Draft"), (order.SupplierName, order.NetTotal, order.State));
        Assert.Equal(tender.OrderNumber, order.Number);
    }
}
