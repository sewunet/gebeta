using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A pro-forma to a prospect with a discount and VAT, sent, accepted once the customer is set up, the order made at the net prices; another lost with a reason.</summary>
public class SalesQuotationTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_proforma_is_sent_accepted_into_an_order_or_lost()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await OkAsync<CompanyDto>(await admin.PostAsJsonAsync(U("/api/core/companies"), new
        {
            name = $"Proforma PLC {TestData.Abbreviation()}", abbreviation = TestData.Abbreviation(), legalForm = "PrivateLimitedCompany", tin = TestData.Tin(), vatRegistrationNumber = "VAT-PF-1",
        }, Ct)); // VAT-registered: the pro-forma adds 15%
        var id = company.Id;
        var flour = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "FLOUR50", name = "Flour 50 kg", uom = "bag", isStockItem = true }, Ct));
        var pasta = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "PASTA", name = "Pasta 500 g", uom = "carton", isStockItem = true }, Ct));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

        object Lines(decimal discount) => new[] { new { itemId = flour.Id, qty = 100m, rate = 3_000m, discountPercent = (decimal?)discount }, new { itemId = pasta.Id, qty = 20m, rate = 900m, discountPercent = (decimal?)0m } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/selling/quotations"), new { companyId = id, lines = Lines(5) }, Ct)).StatusCode); // to nobody
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/selling/quotations"), new { companyId = id, prospectName = "Hawassa Bakery", prospectTin = "123", lines = Lines(5) }, Ct)).StatusCode);
        var q = await OkAsync<SalesQuotationDto>(await admin.PostAsJsonAsync(U("/api/selling/quotations"), new
        {
            companyId = id, prospectName = "Hawassa Bakery", prospectTin = "0012345678", lines = Lines(5), deliveryTerms = "Delivered to Hawassa within 7 days", paymentTerms = "50% advance, rest on delivery",
        }, Ct));
        Assert.StartsWith("QTN-", q.Number);
        Assert.Equal((today.AddDays(30), 15_000m, 303_000m), (q.ValidUntil, q.DiscountTotal, q.NetTotal)); // 100 × 2,850 + 20 × 900
        Assert.Equal((15m, 45_450m, 348_450m), (q.VatPercent, q.VatAmount, q.GrandTotal));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/selling/quotations/{q.Id}/accept"), new { }, Ct)).StatusCode); // not sent
        q = await OkAsync<SalesQuotationDto>(await admin.PostAsync(U($"/api/selling/quotations/{q.Id}/send"), null, Ct));
        Assert.Equal("Sent", q.State);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/selling/quotations/{q.Id}/accept"), new { }, Ct)).StatusCode); // a prospect: no customer yet
        var bakery = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Hawassa Bakery PLC", type = "Customer" }, Ct));
        q = await OkAsync<SalesQuotationDto>(await admin.PostAsJsonAsync(U($"/api/selling/quotations/{q.Id}/accept"), new { customerId = bakery.Id }, Ct));
        Assert.Equal(("Accepted", bakery.Id), (q.State, q.CustomerId));
        var order = await OkAsync<SalesOrderDto>(await admin.GetAsync(U($"/api/selling/sales-orders/{q.OrderId}"), Ct));
        Assert.Equal((303_000m, 2_850m, "Draft"), (order.NetTotal, order.Lines.Single(l => l.ItemId == flour.Id).Rate, order.Status));

        var lost = await OkAsync<SalesQuotationDto>(await admin.PostAsJsonAsync(U("/api/selling/quotations"), new { companyId = id, customerId = bakery.Id, lines = Lines(0), validUntil = today.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }, Ct));
        await OkAsync<SalesQuotationDto>(await admin.PostAsync(U($"/api/selling/quotations/{lost.Id}/send"), null, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/selling/quotations/{lost.Id}/lost"), new { reason = "" }, Ct)).StatusCode);
        lost = await OkAsync<SalesQuotationDto>(await admin.PostAsJsonAsync(U($"/api/selling/quotations/{lost.Id}/lost"), new { reason = "A competitor offered 2,700 a bag" }, Ct));
        Assert.Equal(("Lost", "A competitor offered 2,700 a bag"), (lost.State, lost.LostReason));
        var list = await OkAsync<List<SalesQuotationDto>>(await admin.GetAsync(U($"/api/selling/quotations?companyId={id}&from={today.AddDays(-1):yyyy-MM-dd}&to={today:yyyy-MM-dd}"), Ct));
        Assert.Equal(2, list.Count);
    }
}
