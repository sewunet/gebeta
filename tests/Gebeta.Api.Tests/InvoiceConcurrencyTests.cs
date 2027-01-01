using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// Payments, credit notes and cancellations of one invoice made at the same moment: each takes off what the others left, so what is outstanding
/// agrees with the receivable in the ledger and nothing is written over.
/// </summary>
public class InvoiceConcurrencyTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Credit_notes_payments_and_a_cancelled_payment_at_the_same_moment_leave_the_invoice_and_the_ledger_in_agreement()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Same Moment PLC", Ct);
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company.Id, name = "Kality Builders", type = "Customer" }, Ct));
        var draft = await OkAsync<InvoiceDto>(await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Sales", companyId = company.Id, partyId = customer.Id, postingDate = "2026-11-20",
            lines = new object[] { new { description = "Cement", quantity = 10, rate = 1_000, accountCode = "4100", isService = false } },
        }, Ct));
        var sale = await OkAsync<InvoiceDto>(await admin.PostAsync(U($"/api/accounting/invoices/{draft.Id}/submit"), null, Ct));

        async Task<InvoiceDto> NoteAsync(int bags) => await OkAsync<InvoiceDto>(await admin.PostAsJsonAsync(U($"/api/accounting/invoices/{sale.Id}/return"), new
        {
            postingDate = "2026-11-21", lines = new object[] { new { description = "Cement", quantity = bags, rate = 1_000, accountCode = "4100", isService = false } },
        }, Ct));

        var first = await NoteAsync(2);
        var second = await NoteAsync(2);
        var early = await OkAsync<PaymentDto>(await admin.PostAsJsonAsync(U("/api/accounting/payments"),
            new { invoiceId = sale.Id, amount = 1_000m, postingDate = "2026-11-21" }, Ct));
        var rest = sale.PayableAmount - first.PayableAmount - second.PayableAmount - 1_000m; // what is left once both notes and the early payment are in

        // Both notes, a payment of the rest and the cancelling of the early payment, all at once: they only fit if each sees what the others did.
        var results = await Task.WhenAll(
            admin.PostAsync(U($"/api/accounting/invoices/{first.Id}/submit"), null, Ct),
            admin.PostAsync(U($"/api/accounting/invoices/{second.Id}/submit"), null, Ct),
            admin.PostAsJsonAsync(U("/api/accounting/payments"), new { invoiceId = sale.Id, amount = rest, postingDate = "2026-11-22" }, Ct),
            admin.PostAsync(U($"/api/accounting/payments/{early.Id}/cancel"), null, Ct));
        foreach (var result in results)
        {
            Assert.True(result.IsSuccessStatusCode, await result.Content.ReadAsStringAsync(Ct));
        }

        // The early payment's 1,000 is owed again: nothing else is, on the invoice and in the ledger alike.
        sale = (await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{sale.Id}"), Ct))!;
        Assert.Equal(1_000m, sale.Outstanding);
        var tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={company.Id}&asOf=2026-11-30"), Ct))!;
        Assert.Equal(1_000m, tb.Rows.Single(r => r.Code == "1200").Balance);
    }
}
