using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Suggested supplier payments: what falls due by a date, paid as one payment per supplier, never twice.</summary>
public class PaymentProposalTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Invoices_due_by_a_date_are_paid_in_one_run_one_payment_per_supplier_after_withholding()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Proposal PLC", abbreviation = "PRP", legalForm = "PrivateLimitedCompany", tin = "0800000781" }, Ct)).Content.ReadFromJsonAsync<CompanyDto>(Ct);
        var id = company!.Id;
        async Task<PartyDto> Supplier(string name) => (await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name, type = "Supplier", transactionType = "B2B" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct))!;
        async Task<InvoiceDto> Purchase(PartyDto supplier, decimal amount, string date, string due, string number)
        {
            var draft = await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
            {
                kind = "Purchase", companyId = id, partyId = supplier.Id, postingDate = date, dueDate = due, supplierInvoiceNumber = number,
                lines = new object[] { new { description = "Wheat", quantity = 1, rate = amount, accountCode = "6900", isService = false } },
            }, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct);
            return (await (await admin.PostAsync(U($"/api/accounting/invoices/{draft!.Id}/submit"), null, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        }

        var mill = await Supplier("Adama Grain Union");
        var sacks = await Supplier("Bishoftu Sacks");
        var overdue = await Purchase(mill, 50_000m, "2026-10-01", "2026-10-31", "AGU-1");   // withholding is deducted from this one
        var dueSoon = await Purchase(mill, 4_000m, "2026-11-10", "2026-11-25", "AGU-2");
        var later = await Purchase(mill, 6_000m, "2026-11-20", "2026-12-20", "AGU-3");      // not due by the run date
        var bags = await Purchase(sacks, 2_500m, "2026-11-01", "2026-11-15", "BS-77");
        Assert.True(overdue.WithholdingAmount > 0m);

        var proposal = await admin.GetFromJsonAsync<PaymentProposalDto>(U($"/api/accounting/payment-proposal?companyId={id}&dueBy=2026-11-30"), Ct);
        Assert.Equal(["Adama Grain Union", "Bishoftu Sacks"], proposal!.Suppliers.Select(s => s.PartyName));
        var millRow = proposal.Suppliers[0];
        Assert.Equal([overdue.Id, dueSoon.Id], millRow.Invoices.Select(i => i.InvoiceId));
        Assert.Equal(30, millRow.Invoices[0].DaysOverdue);
        Assert.Equal(overdue.PayableAmount, millRow.Invoices[0].Outstanding);   // after withholding: that part goes to the Ministry of Revenue
        Assert.Equal(overdue.PayableAmount + dueSoon.PayableAmount, millRow.Total);
        Assert.Equal(millRow.Total + bags.PayableAmount, proposal.Total);
        Assert.DoesNotContain(proposal.Suppliers.SelectMany(s => s.Invoices), i => i.InvoiceId == later.Id);

        // A part payment of the small invoice first: the run pays only what is left.
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(U("/api/accounting/payments"),
            new { invoiceId = dueSoon.Id, amount = 1_000m, postingDate = "2026-11-24" }, Ct)).StatusCode);

        var run = await (await admin.PostAsJsonAsync(U("/api/accounting/payment-proposal/pay"), new
        {
            companyId = id, postingDate = "2026-11-30", reference = "CBE transfer 30 Nov", invoiceIds = new[] { overdue.Id, dueSoon.Id, bags.Id },
        }, Ct)).Content.ReadFromJsonAsync<PaymentRunDto>(Ct);
        Assert.Equal(2, run!.Payments.Count);
        var toMill = run.Payments.Single(p => p.PartyId == mill.Id);
        Assert.Equal(overdue.PayableAmount + dueSoon.PayableAmount - 1_000m, toMill.Amount);
        Assert.Equal(2, toMill.Allocations!.Count);
        Assert.Equal("CBE transfer 30 Nov", toMill.Reference);
        Assert.Equal(bags.PayableAmount, run.Payments.Single(p => p.PartyId == sacks.Id).Amount);
        Assert.Equal(run.Payments.Sum(p => p.Amount), run.Total);

        foreach (var paid in new[] { overdue, dueSoon, bags })
        {
            Assert.Equal(0m, (await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{paid.Id}"), Ct))!.Outstanding);
        }

        Assert.Empty((await admin.GetFromJsonAsync<PaymentProposalDto>(U($"/api/accounting/payment-proposal?companyId={id}&dueBy=2026-11-30"), Ct))!.Suppliers);

        // Paying an invoice again is refused, and nothing of the run is made.
        var again = await admin.PostAsJsonAsync(U("/api/accounting/payment-proposal/pay"),
            new { companyId = id, postingDate = "2026-11-30", invoiceIds = new[] { later.Id, bags.Id } }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("already paid", await again.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(later.PayableAmount, (await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{later.Id}"), Ct))!.Outstanding);

        // Not a bank account, nothing ticked, another company's invoice.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/payment-proposal/pay"),
            new { companyId = id, postingDate = "2026-11-30", bankAccountCode = "6900", invoiceIds = new[] { later.Id } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/payment-proposal/pay"),
            new { companyId = id, postingDate = "2026-11-30", invoiceIds = Array.Empty<Guid>() }, Ct)).StatusCode);
        var other = await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Other Proposal PLC", abbreviation = "OPR", legalForm = "PrivateLimitedCompany", tin = "0800000782" }, Ct)).Content.ReadFromJsonAsync<CompanyDto>(Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(U("/api/accounting/payment-proposal/pay"),
            new { companyId = other!.Id, postingDate = "2026-11-30", invoiceIds = new[] { later.Id } }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Two_runs_paying_the_same_invoice_at_once_pay_it_only_once()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Race PLC", abbreviation = "RCE", legalForm = "PrivateLimitedCompany", tin = "0800000783" }, Ct)).Content.ReadFromJsonAsync<CompanyDto>(Ct);
        var id = company!.Id;
        var supplier = await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Modjo Packaging", type = "Supplier" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct);
        var draft = await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Purchase", companyId = id, partyId = supplier!.Id, postingDate = "2026-11-01", dueDate = "2026-11-10", supplierInvoiceNumber = "MP-5",
            lines = new object[] { new { description = "Cartons", quantity = 1, rate = 3_000m, accountCode = "6900", isService = false } },
        }, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct);
        var invoice = (await (await admin.PostAsync(U($"/api/accounting/invoices/{draft!.Id}/submit"), null, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;

        using var second = factory.ClientFor(GebetaApiFactory.AdminUser);
        var body = new { companyId = id, postingDate = "2026-11-20", invoiceIds = new[] { invoice.Id } };
        var results = await Task.WhenAll(admin.PostAsJsonAsync(U("/api/accounting/payment-proposal/pay"), body, Ct),
            second.PostAsJsonAsync(U("/api/accounting/payment-proposal/pay"), body, Ct));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], results.Select(r => r.StatusCode).Order());
        Assert.Single((await admin.GetFromJsonAsync<List<PaymentDto>>(U($"/api/accounting/invoices/{invoice.Id}/payments"), Ct))!);
        Assert.Equal(0m, (await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{invoice.Id}"), Ct))!.Outstanding);
    }
}
