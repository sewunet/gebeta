using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A customer's advance: VAT due when received, held in Customer Advances, set against the invoice with its VAT taken back, so VAT is charged once.</summary>
public class CustomerAdvanceTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task An_advance_carries_its_VAT_and_is_set_against_the_invoice()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await OkAsync<CompanyDto>(await admin.PostAsJsonAsync(U("/api/core/companies"), new
        {
            name = $"Advance PLC {TestData.Abbreviation()}", abbreviation = TestData.Abbreviation(), legalForm = "PrivateLimitedCompany", tin = TestData.Tin(), vatRegistrationNumber = "VAT-ADV-1",
        }, Ct));
        var id = company.Id;
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Hawassa Bakery", type = "Customer", tin = TestData.Tin(), isSubjectToWithholding = false }, Ct));

        var advance = await OkAsync<CustomerAdvanceDto>(await admin.PostAsJsonAsync(U("/api/accounting/advances"), new
        {
            companyId = id, customerId = customer.Id, postingDate = "2026-11-05", amount = 115_000m, reference = "CBE transfer 7781", orderReference = "SO-2019-00042",
        }, Ct));
        Assert.StartsWith("ADV-", advance.Number);
        Assert.Equal((15m, 15_000m, 115_000m), (advance.VatPercent, advance.VatAmount, advance.Remaining));

        var tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-11-30"), Ct))!;
        decimal Balance(TrialBalanceDto t, string code) => t.Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        Assert.Equal((115_000m, 100_000m, 15_000m), (Balance(tb, "1120"), Balance(tb, "2120"), Balance(tb, "2300")));

        var invoice = await OkAsync<InvoiceDto>(await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Sales", companyId = id, partyId = customer.Id, postingDate = "2026-11-20", orderReference = "SO-2019-00042",
            lines = new object[] { new { description = "Flour 50 kg", quantity = 100m, rate = 2_000m, accountCode = "4100", isService = false } },
        }, Ct));
        invoice = await OkAsync<InvoiceDto>(await admin.PostAsync(U($"/api/accounting/invoices/{invoice.Id}/submit"), null, Ct));
        Assert.Equal((30_000m, 230_000m), (invoice.VatAmount, invoice.Outstanding));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/accounting/advances/{advance.Id}/apply"), new { invoiceId = invoice.Id, amount = 120_000m }, Ct)).StatusCode); // more than the advance
        advance = await OkAsync<CustomerAdvanceDto>(await admin.PostAsJsonAsync(U($"/api/accounting/advances/{advance.Id}/apply"), new { invoiceId = invoice.Id }, Ct));
        Assert.Equal((0m, 15_000m), (advance.Remaining, Assert.Single(advance.Applications).VatAmount));
        invoice = await OkAsync<InvoiceDto>(await admin.GetAsync(U($"/api/accounting/invoices/{invoice.Id}"), Ct));
        Assert.Equal(115_000m, invoice.Outstanding); // 230,000 less the advance

        tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-11-30"), Ct))!;
        Assert.Equal((0m, 30_000m, 115_000m), (Balance(tb, "2120"), Balance(tb, "2300"), Balance(tb, "1200"))); // VAT charged once, on the whole sale
        var vat = (await admin.GetFromJsonAsync<VatReportDto>(U($"/api/accounting/reports/vat?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct))!;
        Assert.Equal(30_000m, vat.OutputVat);
        Assert.Contains(vat.Rows, r => r.Kind == "Advance" && r.Vat == 15_000m);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/accounting/advances/{advance.Id}/cancel"), null, Ct)).StatusCode); // already set against an invoice
        var other = await OkAsync<CustomerAdvanceDto>(await admin.PostAsJsonAsync(U("/api/accounting/advances"), new { companyId = id, customerId = customer.Id, postingDate = "2026-11-25", amount = 23_000m }, Ct));
        other = await OkAsync<CustomerAdvanceDto>(await admin.PostAsync(U($"/api/accounting/advances/{other.Id}/cancel"), null, Ct));
        Assert.Equal("Cancelled", other.Status);
        var forOrder = await OkAsync<List<CustomerAdvanceDto>>(await admin.GetAsync(U($"/api/accounting/advances?companyId={id}&orderReference=SO-2019-00042"), Ct));
        Assert.Single(forOrder);
    }
}
