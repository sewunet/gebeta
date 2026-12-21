using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Api.Tests;

/// <summary>Recurring journals and invoices by Ethiopian month (docs/requirements/competitive-features.md #9).</summary>
public class RecurringApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static string Eth(int year, int month, int day) => new EthiopianDate(year, month, day).ToGregorian().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Monthly_rent_by_ethiopian_month_becomes_drafts_with_vat_and_withholding_once_per_month()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Recurring PLC", Ct);
        await admin.PostAsync(U($"/api/accounting/companies/{company.Id}/chart"), null, Ct);
        var landlord = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = company.Id, name = "Bole Properties", type = "Supplier", tin = TestData.Tin(), vatRegistrationNumber = "VAT-BP" }, Ct));

        // Refused: a 31st in an Ethiopian month, an account that is not postable, a customer as the landlord.
        object Rent(int day = 1, string account = "6200", Guid? party = null) => new
        {
            companyId = company.Id, kind = "PurchaseInvoice", name = "Office rent", calendar = "Ethiopian", frequency = "Monthly", dayOfMonth = day,
            startDate = Eth(2019, 1, 1), endDate = Eth(2019, 12, 1), partyId = party ?? landlord.Id, dueDays = 10,
            invoiceLines = new[] { new { description = "Office rent {month}", quantity = 1m, rate = 45_000m, accountCode = account, isService = true, vatApplicable = true } },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/recurring"), Rent(day: 31), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/recurring"), Rent(account: "6000"), Ct)).StatusCode);
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company.Id, name = "Only Customer", type = "Customer" }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/recurring"), Rent(party: customer.Id), Ct)).StatusCode);

        var rent = await OkAsync<RecurringDocumentDto>(await admin.PostAsJsonAsync(U("/api/accounting/recurring"), Rent(), Ct));
        Assert.Equal((Eth(2019, 1, 1), "Bole Properties"), (rent.NextDate!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), rent.PartyName));

        // On Hidar 15, Meskerem, Tikimt and Hidar are due; they become three drafts, oldest first.
        var listed = await admin.GetFromJsonAsync<List<RecurringDocumentDto>>(U($"/api/accounting/recurring?companyId={company.Id}&asOf={Eth(2019, 3, 15)}"), Ct);
        Assert.Equal(3, listed!.Single().DueDates.Count);
        var run = await OkAsync<RecurringRunDto>(await admin.PostAsJsonAsync(U("/api/accounting/recurring/generate"), new { companyId = company.Id, asOf = Eth(2019, 3, 15) }, Ct));
        Assert.Empty(run.Failed);
        Assert.Equal([Eth(2019, 1, 1), Eth(2019, 2, 1), Eth(2019, 3, 1)], run.Created.Select(c => c.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

        var hidar = await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{run.Created[2].DocumentId}"), Ct);
        Assert.Equal(("Draft", "Office rent Hidar 2019"), (hidar!.Status, hidar.Lines.Single().Description));
        Assert.Equal((6_750m, 1_350m, 50_400m), (hidar.VatAmount, hidar.WithholdingAmount, hidar.PayableAmount)); // 15% VAT; 3% withheld on rent above 3,000
        Assert.Equal(new EthiopianDate(2019, 3, 11).ToGregorian(), hidar.DueDate);

        // Running again makes nothing more for those months.
        var again = await OkAsync<RecurringRunDto>(await admin.PostAsJsonAsync(U("/api/accounting/recurring/generate"), new { companyId = company.Id, asOf = Eth(2019, 3, 15) }, Ct));
        Assert.Empty(again.Created);

        // The landlord's invoice arrives: its number goes on the draft, once only, then it is submitted.
        await OkAsync<InvoiceDto>(await admin.PutAsJsonAsync(U($"/api/accounting/invoices/{hidar.Id}/supplier-invoice-number"), new { supplierInvoiceNumber = "BP-0311" }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/accounting/invoices/{run.Created[1].DocumentId}/supplier-invoice-number"),
            new { supplierInvoiceNumber = "bp-0311" }, Ct)).StatusCode);
        Assert.Equal("BP-0311", (await OkAsync<InvoiceDto>(await admin.PostAsync(U($"/api/accounting/invoices/{hidar.Id}/submit"), null, Ct))).SupplierInvoiceNumber);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/accounting/invoices/{hidar.Id}/supplier-invoice-number"),
            new { supplierInvoiceNumber = "BP-9999" }, Ct)).StatusCode); // submitted: no longer changed

        // Paused, nothing is due.
        await OkAsync<RecurringDocumentDto>(await admin.PostAsync(U($"/api/accounting/recurring/{rent.Id}/pause"), null, Ct));
        Assert.Empty((await admin.GetFromJsonAsync<RecurringDocumentDto>(U($"/api/accounting/recurring/{rent.Id}?asOf={Eth(2019, 6, 1)}"), Ct))!.DueDates);
    }

    [Fact]
    public async Task A_monthly_accrual_journal_needs_the_right_to_create_journals_and_the_alert_reminds_before_it_is_due()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Accrual PLC", Ct);
        await admin.PostAsync(U($"/api/accounting/companies/{company.Id}/chart"), null, Ct);
        var accrual = await OkAsync<RecurringDocumentDto>(await admin.PostAsJsonAsync(U("/api/accounting/recurring"), new
        {
            companyId = company.Id, kind = "Journal", name = "EEU electricity accrual", calendar = "Ethiopian", frequency = "Monthly", dayOfMonth = 30,
            startDate = Eth(2019, 1, 1), remark = "Electricity accrual {month}",
            journalLines = new[] { new { accountCode = "6300", debit = 12_000m, credit = 0m }, new { accountCode = "2100", debit = 0m, credit = 12_000m } },
        }, Ct));

        var (clerk, _, _) = await factory.UserWithAsync(admin, "recurring.clerk", company.Id, RecurringPermissions.Read, RecurringPermissions.Create, RecurringPermissions.Edit, RecurringPermissions.Delete);
        using var clerkClient = clerk;
        var refused = await OkAsync<RecurringRunDto>(await clerkClient.PostAsJsonAsync(U("/api/accounting/recurring/generate"), new { companyId = company.Id, asOf = Eth(2019, 1, 30) }, Ct));
        Assert.Equal(("You may not create journals.", 0), (refused.Failed.Single().Message, refused.Created.Count));

        var rule = await OkAsync<AlertRuleDto>(await admin.PostAsJsonAsync(U("/api/core/alerts/rules"),
            new { companyId = company.Id, conditionId = "accounting.recurring-due", threshold = 3, userNames = new[] { GebetaApiFactory.AdminUser }, roleNames = Array.Empty<string>() }, Ct));
        var early = await OkAsync<AlertRunDto>(await admin.PostAsync(U($"/api/core/alerts/rules/{rule.Id}/run?asOf={Eth(2019, 1, 27)}"), null, Ct));
        Assert.Equal((1, 1), (early.Matched, early.Notified)); // three days ahead

        var made = await OkAsync<RecurringRunDto>(await admin.PostAsJsonAsync(U("/api/accounting/recurring/generate"),
            new { companyId = company.Id, asOf = Eth(2019, 1, 30), templateIds = new[] { accrual.Id } }, Ct));
        var journal = await admin.GetFromJsonAsync<JournalEntryDto>(U($"/api/accounting/journals/{made.Created.Single().DocumentId}"), Ct);
        Assert.Equal(("Draft", "Electricity accrual Meskerem 2019", 12_000m), (journal!.Status, journal.Remark, journal.TotalDebit));
        var after = await OkAsync<AlertRunDto>(await admin.PostAsync(U($"/api/core/alerts/rules/{rule.Id}/run?asOf={Eth(2019, 1, 30)}"), null, Ct));
        Assert.Equal((0, 1), (after.Matched, after.Cleared)); // made: the reminder clears; Tikimt 30 is not within 3 days yet
    }
}
