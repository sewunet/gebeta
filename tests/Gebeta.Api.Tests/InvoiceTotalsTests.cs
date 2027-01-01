using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The totals shown while an invoice is typed are the ones it is saved with, and working them out saves nothing.</summary>
public class InvoiceTotalsTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Theory]
    [InlineData(1, "Sales", "Customer", "0800000091", false, 8_000, 5_000)]
    [InlineData(2, "Sales", "Customer", "0800000091", true, 8_000, 5_000)]
    [InlineData(3, "Purchase", "Supplier", "0800000092", false, 20_000.55, 333.33)]
    [InlineData(4, "Purchase", "Supplier", null, false, 40_000, 1)]
    [InlineData(5, "Purchase", "Supplier", "0800000093", false, 100, 100)]
    public async Task Totals_while_typing_equal_the_saved_invoice(int n, string kind, string type, string? tin, bool customerWithholds, double goods, double service)
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await OkAsync<CompanyDto>(await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = $"Totals {Guid.NewGuid():N}", abbreviation = $"TO{n}", legalForm = "PrivateLimitedCompany", tin = $"080000{n}090", vatRegistrationNumber = "VAT-90" }, Ct));
        var party = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = company.Id, name = "Totals party", type, tin, vatRegistrationNumber = tin is null ? null : "VAT-91", transactionType = "B2B" }, Ct));
        var lines = new object[]
        {
            new { description = "Goods", quantity = 1.5m, rate = (decimal)goods, accountCode = kind == "Sales" ? "4100" : "6900", isService = false, vatApplicable = true },
            new { description = "Exempt service", quantity = 1m, rate = (decimal)service, accountCode = kind == "Sales" ? "4100" : "6900", isService = true, vatApplicable = false },
        };
        var body = new { kind, companyId = company.Id, partyId = party.Id, postingDate = "2026-11-21", lines, customerWithholds };

        var totals = await OkAsync<InvoiceTotalsDto>(await admin.PostAsJsonAsync(U("/api/accounting/invoices/totals"), body, Ct));
        var list = U($"/api/accounting/invoices?companyId={company.Id}&from=2026-11-01&to=2026-11-30");
        Assert.Empty((await admin.GetFromJsonAsync<InvoiceDto[]>(list, Ct))!);

        var saved = await OkAsync<InvoiceDto>(await admin.PostAsJsonAsync(U("/api/accounting/invoices"), body, Ct));
        Assert.Equal((saved.NetTotal, saved.VatAmount, saved.TotAmount, saved.GrandTotal, saved.WithholdingAmount, saved.PayableAmount),
            (totals.NetTotal, totals.VatAmount, totals.TotAmount, totals.GrandTotal, totals.WithholdingAmount, totals.PayableAmount));
        Assert.Equal(1.5m * (decimal)goods + (decimal)service, totals.NetTotal, 2);
    }

    /// <summary>Withholding follows the law on the invoice's own date: Proclamation 1395/2025 (3% above ETB 20,000 for goods) or the rules before it.</summary>
    [Theory]
    [InlineData("2025-07-01", 12_000, 240)]    // before the amendment: 2% above ETB 10,000
    [InlineData("2026-11-21", 12_000, 0)]      // after it: below ETB 20,000, nothing withheld
    [InlineData("2026-11-21", 30_000, 900)]    // after it: 3% above ETB 20,000
    public async Task Withholding_uses_the_rules_of_the_invoice_date(string postingDate, double goods, double withheld)
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync($"Dated WHT {Guid.NewGuid():N}", Ct);
        var supplier = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = company.Id, name = "Dated supplier", type = "Supplier", tin = "0800000094", transactionType = "B2B" }, Ct));
        var body = new
        {
            kind = "Purchase", companyId = company.Id, partyId = supplier.Id, postingDate,
            lines = new[] { new { quantity = 1m, rate = (decimal)goods, isService = false, vatApplicable = false } },
        };

        var totals = await OkAsync<InvoiceTotalsDto>(await admin.PostAsJsonAsync(U("/api/accounting/invoices/totals"), body, Ct));
        Assert.Equal((decimal)withheld, totals.WithholdingAmount);
    }

    [Fact]
    public async Task Only_for_someone_who_may_enter_invoices_and_for_the_companys_own_customers()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Totals Access PLC", Ct);
        var other = await admin.NewCompanyAsync("Totals Other PLC", Ct);
        var stranger = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = other.Id, name = "Stranger", type = "Customer" }, Ct));
        object Body(Guid party) => new { kind = "Sales", companyId = company.Id, partyId = party, postingDate = "2026-11-21", lines = new[] { new { quantity = 1, rate = 10, isService = false } } };
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(U("/api/accounting/invoices/totals"), Body(stranger.Id), Ct)).StatusCode);

        var (reader, _, _) = await factory.UserWithAsync(admin, "totals.reader", company.Id, InvoicingPermissions.InvoicesRead);
        using var readerClient = reader;
        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.PostAsJsonAsync(U("/api/accounting/invoices/totals"), Body(stranger.Id), Ct)).StatusCode);
    }
}
