using System.Net.Http.Json;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Sales and purchase analysis: orders by customer, supplier, item and Ethiopian month; discounts; what awarding on three quotations saved.</summary>
public class AnalysisTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Orders_are_summed_by_customer_item_and_month_and_quotation_savings_shown()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Analysis PLC", Ct);
        var id = company.Id;
        async Task<PartyDto> Party(string name, string type) => await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name, type }, Ct));
        var flour = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "FLOUR50", name = "Flour 50 kg", uom = "bag", isStockItem = true }, Ct));
        var bakery = await Party("Hawassa Bakery", "Customer");
        var hotel = await Party("Bole Hotel", "Customer");
        async Task Sell(PartyDto c, string date, decimal qty, decimal? discount)
        {
            var o = await OkAsync<SalesOrderDto>(await admin.PostAsJsonAsync(U("/api/selling/sales-orders"), new
            {
                companyId = id, customerId = c.Id, orderDate = date, lines = new[] { new { itemId = flour.Id, qty, rate = 3_000m, warehouseId = (Guid?)null, discountPercent = discount } },
            }, Ct));
            await OkAsync<SalesOrderDto>(await admin.PostAsync(U($"/api/selling/sales-orders/{o.Id}/submit"), null, Ct));
        }

        await Sell(bakery, "2026-10-15", 100m, 5m);   // Tikimt 2019: 285,000 (15,000 discount)
        await Sell(hotel, "2026-11-12", 20m, null);   // Hidar 2019: 60,000
        await Sell(bakery, "2026-11-20", 10m, null);  // Hidar: 30,000
        var s = await OkAsync<SalesAnalysisDto>(await admin.GetAsync(U($"/api/selling/analysis?companyId={id}&from=2026-10-01&to=2026-11-30"), Ct));
        Assert.Equal((3, 375_000m, 125_000m, 15_000m), (s.Orders, s.NetOrdered, s.AverageOrder, s.Discounts));
        Assert.Equal([("Hawassa Bakery", 2, 315_000m), ("Bole Hotel", 1, 60_000m)], s.ByCustomer.Select(r => (r.Name, r.Orders, r.Amount)));
        Assert.Equal((130m, 375_000m), (s.ByItem.Single().Qty, s.ByItem.Single().Amount));
        Assert.Equal([(2019, 2, 285_000m), (2019, 3, 90_000m)], s.ByMonth.Select(m => (m.EthiopianYear, m.EthiopianMonth, m.Amount)));

        // Three quotations for ten bearings at 1,000, 950 and 990: awarding 950 saves 300 against the 980 average.
        var bearing = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "BEARING", name = "Bearing", uom = "pcs", isStockItem = true }, Ct));
        var suppliers = new[] { await Party("Abay Trading", "Supplier"), await Party("Bole Supplies", "Supplier"), await Party("Chaka Import", "Supplier") };
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
        string D(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var rfq = await OkAsync<RfqDto>(await admin.PostAsJsonAsync(U("/api/buying/rfqs"), new
        {
            companyId = id, closingDate = D(today.AddDays(5)), requiredBy = D(today.AddDays(20)), supplierIds = suppliers.Select(x => x.Id), lines = new[] { new { itemId = bearing.Id, qty = 10m } },
        }, Ct));
        await OkAsync<RfqDto>(await admin.PostAsync(U($"/api/buying/rfqs/{rfq.Id}/open"), null, Ct));
        foreach (var (sup, rate) in suppliers.Zip(new[] { 1_000m, 950m, 990m }))
        {
            await OkAsync<RfqDto>(await admin.PutAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/quotations/{sup.Id}"), new
            {
                quotedOn = D(today), validUntil = D(today.AddDays(30)), prices = new[] { new { itemId = bearing.Id, rate = (decimal?)rate } },
            }, Ct));
        }

        await OkAsync<RfqDto>(await admin.PostAsync(U($"/api/buying/rfqs/{rfq.Id}/close"), null, Ct));
        rfq = await OkAsync<RfqDto>(await admin.PostAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/award"), new { choices = Array.Empty<object>() }, Ct));
        var orders = await OkAsync<List<PurchaseOrderDto>>(await admin.GetAsync(U($"/api/buying/purchase-orders?companyId={id}&from={D(today.AddDays(-1))}&to={D(today.AddDays(1))}"), Ct));
        await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{orders.Single().Id}/submit"), null, Ct));
        var p = await OkAsync<PurchaseAnalysisDto>(await admin.GetAsync(U($"/api/buying/analysis?companyId={id}&from={D(today.AddDays(-1))}&to={D(today.AddDays(1))}"), Ct));
        Assert.Equal((1, 9_500m, 1, 1, 300m, 0), (p.Orders, p.NetOrdered, p.FromQuotations, p.RfqsAwarded, p.QuotationSavings, p.AwardsWithFewerQuotes));
        Assert.Equal("Bole Supplies", p.BySupplier.Single().SupplierName);
    }
}
