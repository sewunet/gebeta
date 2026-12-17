using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Monthly VAT closing: output less input VAT less the credit brought forward, payable to the Ministry of Revenue or carried forward.</summary>
public class VatClosingTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Months_close_in_order_carry_the_credit_forward_are_paid_and_lock_the_vat_accounts()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "VAT Close PLC", abbreviation = "VCL", legalForm = "PrivateLimitedCompany", tin = "0800000791", vatRegistrationNumber = "VAT-791" }, Ct))
            .Content.ReadFromJsonAsync<CompanyDto>(Ct);
        var id = company!.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var supplier = await (await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "Adama Grain Union", type = "Supplier", tin = "0800000792", vatRegistrationNumber = "VAT-792" }, Ct)).Content.ReadFromJsonAsync<PartyDto>(Ct);
        var customer = await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Merkato Bakery", type = "Customer" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct);

        async Task<InvoiceDto> Draft(string kind, string date, decimal net) => (await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind, companyId = id, partyId = kind == "Sales" ? customer!.Id : supplier!.Id, postingDate = date, supplierInvoiceNumber = kind == "Sales" ? null : $"AGU-{date}",
            lines = new object[] { new { description = "Flour", quantity = 1, rate = net, accountCode = kind == "Sales" ? "4100" : "6900", isService = false } },
        }, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Task<HttpResponseMessage> Submit(InvoiceDto invoice) => admin.PostAsync(U($"/api/accounting/invoices/{invoice.Id}/submit"), null, Ct);
        async Task Invoice(string kind, string date, decimal net) => (await Submit(await Draft(kind, date, net))).EnsureSuccessStatusCode();
        async Task<HttpResponseMessage> Close(string date) => await admin.PostAsJsonAsync(U("/api/accounting/vat-closings"), new { companyId = id, date }, Ct);

        // Meskerem 2019 (2026-09-11 … 2026-10-10): sales VAT 15,000; purchases VAT 6,000 and VAT paid at customs 2,000 (by journal).
        await Invoice("Sales", "2026-09-20", 100_000m);
        await Invoice("Purchase", "2026-09-25", 40_000m);
        var customs = await (await admin.PostAsJsonAsync(U("/api/accounting/journals"), new
        {
            companyId = id, postingDate = "2026-10-01", remark = "Import VAT at customs, declaration 4711",
            lines = new object[] { new { accountCode = "1250", debit = 2_000m, credit = 0m }, new { accountCode = "1120", debit = 0m, credit = 2_000m } },
        }, Ct)).Content.ReadFromJsonAsync<JournalEntryDto>(Ct);
        (await admin.PostAsync(U($"/api/accounting/journals/{customs!.Id}/submit"), null, Ct)).EnsureSuccessStatusCode();

        var preview = await admin.GetFromJsonAsync<VatClosingDto>(U($"/api/accounting/vat-closings/preview?companyId={id}&date=2026-09-15"), Ct);
        Assert.Equal(("Preview", "Meskerem 2019", 15_000m, 8_000m, 6_000m, 7_000m, 0m), (preview!.Status, preview.Label, preview.OutputVat, preview.InputVat,
            preview.InvoiceInputVat, preview.Payable, preview.CreditCarriedForward));
        Assert.Equal(new DateOnly(2026, 11, 9), preview.DueDate); // the end of Tikimt

        var meskerem = await (await Close("2026-09-15")).Content.ReadFromJsonAsync<VatClosingDto>(Ct);
        Assert.Equal(("Closed", 8_000m, 7_000m), (meskerem!.Status, meskerem.Offset, meskerem.Payable));
        Assert.Equal(HttpStatusCode.Conflict, (await Close("2026-10-01")).StatusCode);

        // The closing journal cannot be cancelled on its own; only through the VAT closing.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/accounting/journals/{meskerem.JournalId}/cancel"), null, Ct)).StatusCode);

        // Paid to the Ministry of Revenue in Tikimt; the payment does not count as Tikimt's VAT.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/accounting/vat-closings/{meskerem.Id}/pay"),
            new { postingDate = "2026-10-10" }, Ct)).StatusCode); // not before the month ends
        var paid = await (await admin.PostAsJsonAsync(U($"/api/accounting/vat-closings/{meskerem.Id}/pay"),
            new { postingDate = "2026-10-30", reference = "MoR receipt 55012" }, Ct)).Content.ReadFromJsonAsync<VatClosingDto>(Ct);
        Assert.Equal(("Paid", "MoR receipt 55012", "1120"), (paid!.Status, paid.PaymentReference, paid.BankAccountCode));
        Assert.NotNull(paid.PaymentJournalNumber);

        // Tikimt 2019 (2026-10-11 … 2026-11-09): more input than output, so the credit is carried forward. A draft invoice blocks the closing.
        await Invoice("Purchase", "2026-10-15", 100_000m);
        var draft = await Draft("Sales", "2026-10-20", 20_000m);
        var blocked = await Close("2026-10-20");
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains("draft", await blocked.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        (await Submit(draft)).EnsureSuccessStatusCode();

        var tikimt = await (await Close("2026-10-20")).Content.ReadFromJsonAsync<VatClosingDto>(Ct);
        Assert.Equal((3_000m, 15_000m, 0m, 0m, 12_000m), (tikimt!.OutputVat, tikimt.InputVat, tikimt.CreditBroughtForward, tikimt.Payable, tikimt.CreditCarriedForward));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/accounting/vat-closings/{tikimt.Id}/pay"),
            new { postingDate = "2026-11-20" }, Ct)).StatusCode); // nothing payable

        // A month that has not ended cannot be closed.
        var early = await Close("2099-01-15");
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Contains("has not ended", await early.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // The VAT lock: an invoice with VAT dated in Tikimt is refused now; Hidar starts from Tikimt's credit.
        var late = await Draft("Purchase", "2026-11-05", 10_000m);
        var refused = await Submit(late);
        Assert.False(refused.IsSuccessStatusCode);
        Assert.Contains("VAT is closed up to 2026-11-09", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var hidar = await admin.GetFromJsonAsync<VatClosingDto>(U($"/api/accounting/vat-closings/preview?companyId={id}&date=2026-11-15"), Ct);
        Assert.Equal(12_000m, hidar!.CreditBroughtForward);

        // Correcting Tikimt: Meskerem cannot be cancelled before it; cancelling Tikimt reverses its journal, the late invoice goes in, Tikimt closes again.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/accounting/vat-closings/{meskerem.Id}/cancel"), new { reason = "Error" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/accounting/vat-closings/{tikimt.Id}/cancel"), new { reason = "" }, Ct)).StatusCode);
        var cancelled = await (await admin.PostAsJsonAsync(U($"/api/accounting/vat-closings/{tikimt.Id}/cancel"),
            new { reason = "Supplier invoice AGU-77 arrived late" }, Ct)).Content.ReadFromJsonAsync<VatClosingDto>(Ct);
        Assert.Equal("Cancelled", cancelled!.Status);
        (await Submit(late)).EnsureSuccessStatusCode();
        var again = await (await Close("2026-10-20")).Content.ReadFromJsonAsync<VatClosingDto>(Ct);
        Assert.Equal((16_500m, 13_500m), (again!.InputVat, again.CreditCarriedForward));

        var list = await admin.GetFromJsonAsync<List<VatClosingDto>>(U($"/api/accounting/vat-closings?companyId={id}"), Ct);
        Assert.Equal(["Closed", "Cancelled", "Paid"], list!.Select(c => c.Status));

        // The ledger agrees: VAT payable is cleared by the payment, input VAT holds the credit carried forward.
        var tb = await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-11-09"), Ct);
        Assert.Equal(13_500m, tb!.Rows.Single(r => r.Code == "1250").Balance);
        Assert.Equal(0m, tb.Rows.SingleOrDefault(r => r.Code == "2300")?.Balance ?? 0m);
    }
}
