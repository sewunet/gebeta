using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Every submittable document: a draft is edited or deleted, a submitted one cancelled, a cancelled one amended into a new one with the next number.</summary>
public class DocumentLifecycleTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);
    private static readonly string Today = DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task An_invoice_is_edited_as_a_draft_and_amended_after_cancelling()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Lifecycle", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        var supplier = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Office Supplies PLC", type = "Supplier", tin = "0012345671" }, Ct));
        object Bill(decimal rate, string number, Guid? amendedFromId = null) => new
        {
            kind = "Purchase", companyId = company, partyId = supplier.Id, postingDate = Today, supplierInvoiceNumber = number, amendedFromId,
            lines = new[] { new { description = "Paper", quantity = 10m, rate, accountCode = "6300", isService = true } },
        };

        // A draft is edited: same number, new amount, the same supplier invoice number is not a duplicate of itself; the history shows what changed.
        var draft = await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U("/api/accounting/invoices"), Bill(100m, "OS-1"), Ct));
        var edited = await OkAsync<InvoiceDto>(admin.PutAsJsonAsync(U($"/api/accounting/invoices/{draft.Id}"), Bill(120m, "OS-1"), Ct));
        Assert.Equal((draft.Number, 1_200m, "Draft"), (edited.Number, edited.NetTotal, edited.Status));
        var history = await admin.GetStringAsync(U($"/api/history/{draft.Id}"), Ct);
        Assert.Contains("Lines", history, StringComparison.OrdinalIgnoreCase);

        // A draft not wanted is deleted; a submitted invoice is neither edited nor deleted.
        var unwanted = await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U("/api/accounting/invoices"), Bill(5m, "OS-9"), Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/accounting/invoices/{unwanted.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U($"/api/accounting/invoices/{unwanted.Id}"), Ct)).StatusCode);
        await OkAsync<InvoiceDto>(admin.PostAsync(U($"/api/accounting/invoices/{draft.Id}/submit"), null, Ct));
        Assert.Contains("only a draft is edited", await (await admin.PutAsJsonAsync(U($"/api/accounting/invoices/{draft.Id}"), Bill(130m, "OS-1"), Ct)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync(U($"/api/accounting/invoices/{draft.Id}"), Ct)).StatusCode);

        // Cancelled and amended: the next number, linked both ways; only one amendment.
        await OkAsync<InvoiceDto>(admin.PostAsync(U($"/api/accounting/invoices/{draft.Id}/cancel"), null, Ct));
        var amended = await OkAsync<InvoiceDto>(admin.PostAsJsonAsync(U("/api/accounting/invoices"), Bill(125m, "OS-1", draft.Id), Ct));
        Assert.NotEqual(draft.Number, amended.Number);
        var again = await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{amended.Id}"), Ct);
        Assert.Equal((draft.Id, draft.Number), (again!.AmendedFromId, again.AmendedFromNumber));
        var old = await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{draft.Id}"), Ct);
        Assert.Equal((amended.Id, amended.Number), (old!.AmendedById, old.AmendedByNumber));
        Assert.Contains("already replaced by", await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), Bill(125m, "OS-2", draft.Id), Ct)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), Bill(1m, "OS-3", amended.Id), Ct)).StatusCode); // not cancelled
    }

    [Fact]
    public async Task A_manual_journal_is_edited_deleted_and_amended()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Journal Life", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        object Journal(decimal amount, Guid? amendedFromId = null) => new
        {
            companyId = company, postingDate = Today, remark = "Rent accrual", amendedFromId,
            lines = new[] { new { accountCode = "6300", debit = amount, credit = 0m }, new { accountCode = "2100", debit = 0m, credit = amount } },
        };

        var draft = await OkAsync<JournalEntryDto>(admin.PostAsJsonAsync(U("/api/accounting/journals"), Journal(500m), Ct));
        var edited = await OkAsync<JournalEntryDto>(admin.PutAsJsonAsync(U($"/api/accounting/journals/{draft.Id}"), Journal(700m), Ct));
        Assert.Equal((draft.Number, 700m), (edited.Number, edited.TotalDebit));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/accounting/journals/{draft.Id}"), new
        {
            companyId = company, postingDate = Today, remark = "Unbalanced", lines = new[] { new { accountCode = "6300", debit = 1m, credit = 0m } },
        }, Ct)).StatusCode);

        await OkAsync<JournalEntryDto>(admin.PostAsync(U($"/api/accounting/journals/{draft.Id}/submit"), null, Ct));
        await OkAsync<JournalEntryDto>(admin.PostAsync(U($"/api/accounting/journals/{draft.Id}/cancel"), null, Ct));
        var amended = await OkAsync<JournalEntryDto>(admin.PostAsJsonAsync(U("/api/accounting/journals"), Journal(650m, draft.Id), Ct));
        Assert.Equal(draft.Number, (await admin.GetFromJsonAsync<JournalEntryDto>(U($"/api/accounting/journals/{amended.Id}"), Ct))!.AmendedFromNumber);
        Assert.Equal(amended.Number, (await admin.GetFromJsonAsync<JournalEntryDto>(U($"/api/accounting/journals/{draft.Id}"), Ct))!.AmendedByNumber);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/accounting/journals/{amended.Id}"), Ct)).StatusCode);
        await OkAsync<JournalEntryDto>(admin.PostAsJsonAsync(U("/api/accounting/journals"), Journal(650m, draft.Id), Ct)); // the deleted amendment no longer counts
    }
}
