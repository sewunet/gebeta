using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// A supplier's tax invoice is recorded once, so its input VAT is claimed once in the VAT declaration (and it is paid once). Copying an invoice makes
/// entering the same one twice easy; the number is what catches it.
/// </summary>
public class SupplierInvoiceNumberTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task The_same_supplier_invoice_number_from_one_supplier_is_refused_but_another_supplier_may_use_it()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Input VAT PLC", Ct);
        async Task<PartyDto> Supplier(string name) => (await (await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = company.Id, name, type = "Supplier", tin = TestData.Tin(), vatRegistrationNumber = $"VAT-{name}" }, Ct)).Content.ReadFromJsonAsync<PartyDto>(Ct))!;
        var awash = await Supplier("Awash Chemicals");
        var abay = await Supplier("Abay Packaging");
        Task<HttpResponseMessage> Create(Guid supplier, string number) => admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Purchase", companyId = company.Id, partyId = supplier, postingDate = "2026-11-10", supplierInvoiceNumber = number,
            lines = new object[] { new { description = "Caustic soda", quantity = 10, rate = 2_000, accountCode = "6900", isService = false } },
        }, Ct);

        var first = (await (await Create(awash.Id, "FS-004512")).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        var again = await Create(awash.Id, " fs-004512 ");
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode); // even while the first is a draft, and whatever the case or spaces
        Assert.Contains("already recorded", await again.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, (await Create(abay.Id, "FS-004512")).StatusCode); // another supplier's own numbering

        // Cancelling the recorded one frees the number (it was entered wrongly and is entered again).
        (await admin.PostAsync(U($"/api/accounting/invoices/{first.Id}/submit"), null, Ct)).EnsureSuccessStatusCode();
        (await admin.PostAsync(U($"/api/accounting/invoices/{first.Id}/cancel"), null, Ct)).EnsureSuccessStatusCode();
        var reentered = (await (await Create(awash.Id, "FS-004512")).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(U($"/api/accounting/invoices/{reentered.Id}/submit"), null, Ct)).StatusCode);
    }
}
