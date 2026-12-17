using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A company not registered for VAT charges turnover tax on its sales and declares it monthly.</summary>
public class TurnoverTaxTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Sales_of_a_company_without_vat_carry_turnover_tax_and_the_declaration_adds_them_up()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Kombolcha Mill", abbreviation = "KMB", legalForm = "SoleProprietorship", tin = TestData.Tin(), turnoverTax = "Charged" }, Ct)).Content.ReadFromJsonAsync<CompanyDto>(Ct))!;
        var id = company.Id;
        var bakery = (await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Dessie Bakery", type = "Customer", tin = TestData.Tin() }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct))!;

        async Task<InvoiceDto> Sale(params object[] lines)
        {
            var draft = (await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new { kind = "Sales", companyId = id, partyId = bakery.Id, postingDate = "2026-11-20", lines }, Ct))
                .Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
            return (await (await admin.PostAsync(U($"/api/accounting/invoices/{draft.Id}/submit"), null, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        }

        // Goods 2%, services 10%.
        var first = await Sale(new { description = "Flour", quantity = 20, rate = 500m, accountCode = "4100", isService = false },
            new { description = "Milling", quantity = 1, rate = 2_000m, accountCode = "4100", isService = true });
        Assert.Equal((0m, 400m, 12_400m), (first.VatAmount, first.TotAmount, first.GrandTotal));

        // A grain mill's milling is at the lower 2%.
        var updated = (await (await admin.PutAsJsonAsync(U($"/api/core/companies/{id}"), new { name = company.Name, turnoverTax = "ChargedServicesAtLowerRate" }, Ct))
            .Content.ReadFromJsonAsync<CompanyDto>(Ct))!;
        Assert.Equal(("Charged", "ChargedServicesAtLowerRate"), (company.TurnoverTax, updated.TurnoverTax));
        var second = await Sale(new { description = "Milling", quantity = 1, rate = 2_000m, accountCode = "4100", isService = true });
        Assert.Equal(40m, second.TotAmount);

        var report = (await admin.GetFromJsonAsync<TurnoverTaxReportDto>(U($"/api/accounting/reports/turnover-tax?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct))!;
        Assert.Equal((10_000m, 4_000m, 440m), (report.Goods, report.Services, report.TotalTot));
        var csv = await (await admin.GetAsync(U($"/api/accounting/reports/turnover-tax?companyId={id}&from=2026-11-01&to=2026-11-30&format=csv"), Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("Total,,,,10000.00,,4000.00,,440.00", csv, StringComparison.Ordinal);

        // Posted to Turnover Tax Payable.
        var tb = await admin.GetStringAsync(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-11-30"), Ct);
        Assert.Contains("2310", tb, StringComparison.Ordinal);
    }
}
