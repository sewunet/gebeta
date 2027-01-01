using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The document life cycle in Selling (step 137): sales orders, quotations and the guarantees given to buyers.</summary>
public class SellingLifecycleApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);
    private static readonly string Today = DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly string Closing = DateTime.UtcNow.AddHours(3).AddDays(20).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly string Later = DateTime.UtcNow.AddHours(3).AddDays(40).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string> RefusedAsync(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task Selling_documents_are_edited_deleted_cancelled_and_amended()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Selling Life", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        var customer = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Ethiopian Roads Authority", type = "Customer" }, Ct));
        var sugar = await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company, code = "SUG", name = "Sugar", uom = "qt", isStockItem = true }, Ct));

        // Sales order: edited as a draft, a second draft deleted, submitted, cancelled and amended under the next number.
        object Order(decimal qty, Guid? amendedFromId = null) => new
        {
            companyId = company, customerId = customer.Id, orderDate = Today, remark = "Delivered to Kombolcha", amendedFromId,
            lines = new[] { new { itemId = sugar.Id, qty, rate = 4_800m } },
        };
        var order = await OkAsync<SalesOrderDto>(admin.PostAsJsonAsync(U("/api/selling/sales-orders"), Order(10m), Ct));
        var edited = await OkAsync<SalesOrderDto>(admin.PutAsJsonAsync(U($"/api/selling/sales-orders/{order.Id}"), Order(12m), Ct));
        Assert.Equal((order.Number, 57_600m), (edited.Number, edited.NetTotal));
        var unwanted = await OkAsync<SalesOrderDto>(admin.PostAsJsonAsync(U("/api/selling/sales-orders"), Order(1m), Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/selling/sales-orders/{unwanted.Id}"), Ct)).StatusCode);
        await OkAsync<SalesOrderDto>(admin.PostAsync(U($"/api/selling/sales-orders/{order.Id}/submit"), null, Ct));
        Assert.Contains("only a draft is edited", await RefusedAsync(admin.PutAsJsonAsync(U($"/api/selling/sales-orders/{order.Id}"), Order(13m), Ct)), StringComparison.Ordinal);
        await OkAsync<SalesOrderDto>(admin.PostAsync(U($"/api/selling/sales-orders/{order.Id}/cancel"), null, Ct));
        var amended = await OkAsync<SalesOrderDto>(admin.PostAsJsonAsync(U("/api/selling/sales-orders"), Order(11m, order.Id), Ct));
        Assert.Equal((order.Id, order.Number), (amended.AmendedFromId, amended.AmendedFromNumber));
        Assert.NotEqual(order.Number, amended.Number);
        Assert.Equal(amended.Number, (await OkAsync<SalesOrderDto>(admin.GetAsync(U($"/api/selling/sales-orders/{order.Id}"), Ct))).AmendedByNumber);

        // Quotation: a draft deleted; a sent one cancelled and quoted again under a new number.
        object Quote(decimal rate, Guid? amendedFromId = null) => new
        {
            companyId = company, customerId = customer.Id, validUntil = Later, deliveryTerms = "Ex-factory", amendedFromId, tenderReference = "ERA/NCB/045/2026",
            tenderClosingDate = Closing,
            lines = new[] { new { itemId = sugar.Id, qty = 100m, rate, discountPercent = (decimal?)null, warehouseId = (Guid?)null } },
        };
        var scrap = await OkAsync<SalesQuotationDto>(admin.PostAsJsonAsync(U("/api/selling/quotations"), Quote(4_700m), Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/selling/quotations/{scrap.Id}"), Ct)).StatusCode);
        var quote = await OkAsync<SalesQuotationDto>(admin.PostAsJsonAsync(U("/api/selling/quotations"), Quote(4_700m), Ct));
        await OkAsync<SalesQuotationDto>(admin.PostAsync(U($"/api/selling/quotations/{quote.Id}/send"), null, Ct));
        Assert.Contains("Cancel it instead", await RefusedAsync(admin.DeleteAsync(U($"/api/selling/quotations/{quote.Id}"), Ct)), StringComparison.Ordinal);
        await OkAsync<SalesQuotationDto>(admin.PostAsync(U($"/api/selling/quotations/{quote.Id}/cancel"), null, Ct));
        var requoted = await OkAsync<SalesQuotationDto>(admin.PostAsJsonAsync(U("/api/selling/quotations"), Quote(4_650m, quote.Id), Ct));
        Assert.Equal((quote.Number, "Draft"), (requoted.AmendedFromNumber, requoted.Status));
        var quotes = (await admin.GetFromJsonAsync<List<SalesQuotationDto>>(U($"/api/selling/quotations?companyId={company}&from={Today}&to={Today}"), Ct))!;
        Assert.Equal((requoted.Number, "Cancelled"), (quotes.Single(q => q.Id == quote.Id).AmendedByNumber, quotes.Single(q => q.Id == quote.Id).Status));

        // A guarantee recorded in error is cancelled (no longer out with the buyer), and recorded again under a new number.
        object Bond(decimal amount, Guid? amendedFromId = null) => new
        {
            companyId = company, kind = "BidBond", form = "Cpo", quotationId = requoted.Id, beneficiary = "Ethiopian Roads Authority", amount, issuer = "Commercial Bank of Ethiopia",
            reference = "CPO-77812", issueDate = Today, expiryDate = Later, remark = (string?)null, amendedFromId,
        };
        var bond = await OkAsync<SalesGuaranteeDto>(admin.PostAsJsonAsync(U("/api/selling/guarantees"), Bond(5_000m), Ct));
        var cancelled = await OkAsync<SalesGuaranteeDto>(admin.PostAsJsonAsync(U($"/api/selling/guarantees/{bond.Id}/cancel"), new { }, Ct));
        Assert.Equal(("Cancelled", "Cancelled"), (cancelled.State, cancelled.Status));
        Assert.Contains("is Cancelled", await RefusedAsync(admin.PostAsJsonAsync(U($"/api/selling/guarantees/{bond.Id}/extend"), new { date = Later }, Ct)), StringComparison.Ordinal);
        Assert.Equal(0m, (await OkAsync<SalesQuotationDto>(admin.GetAsync(U($"/api/selling/quotations/{requoted.Id}"), Ct))).BidBondHeld);
        var corrected = await OkAsync<SalesGuaranteeDto>(admin.PostAsJsonAsync(U("/api/selling/guarantees"), Bond(50_000m, bond.Id), Ct));
        Assert.Equal((bond.Number, "Active"), (corrected.AmendedFromNumber, corrected.State));
        var bonds = (await admin.GetFromJsonAsync<List<SalesGuaranteeDto>>(U($"/api/selling/guarantees?companyId={company}"), Ct))!;
        Assert.Equal(corrected.Number, bonds.Single(g => g.Id == bond.Id).AmendedByNumber);
        Assert.Equal(50_000m, (await OkAsync<SalesQuotationDto>(admin.GetAsync(U($"/api/selling/quotations/{requoted.Id}"), Ct))).BidBondHeld);
    }
}
