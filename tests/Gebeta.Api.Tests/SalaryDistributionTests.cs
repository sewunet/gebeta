using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Part of net pay in cash: requested, approved, and the bank transfer list paying the rest to the bank; overlaps refused.</summary>
public class SalaryDistributionTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task An_approved_cash_amount_is_taken_out_of_the_bank_transfer_for_its_months()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Cash Part PLC", Ct);
        var id = company.Id;
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        async Task<EmployeeDto> Hire(string first, bool bank)
        {
            var e = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
                new { companyId = id, firstName = first, fatherName = "Abebe", gender = "Male", dateOfJoining = "2025-01-01" }, Ct));
            (await admin.PostAsJsonAsync(U("/api/payroll/assignments"), new { employeeId = e.Id, structureId = structure.Id, @base = 13_000m, fromDate = "2025-01-01" }, Ct))
                .EnsureSuccessStatusCode();
            (await admin.PutAsJsonAsync(U($"/api/payroll/employees/{e.Id}/profile"), bank
                ? new { paymentMethod = "BankTransfer", bankName = "Commercial Bank of Ethiopia", bankAccountNumber = "1000123456789" }
                : (object)new { paymentMethod = "Cash" }, Ct)).EnsureSuccessStatusCode();
            return e;
        }

        var kebede = await Hire("Kebede", bank: true);
        var cashPaid = await Hire("Lemma", bank: false);

        // Someone already paid in cash has nothing to split.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/payroll/distributions"),
            new { employeeId = cashPaid.Id, effectiveFrom = "2026-11-01", cashAmount = 2_000m }, Ct)).StatusCode);

        var request = await OkAsync<SalaryPaymentDistributionDto>(await admin.PostAsJsonAsync(U("/api/payroll/distributions"),
            new { employeeId = kebede.Id, effectiveFrom = "2026-11-01", effectiveTo = "2027-01-08", cashAmount = 3_000m, reason = "Pays his family in the village in cash" }, Ct));
        Assert.Equal(("SPD-2019-00001", "Draft"), (request.Number, request.Status));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/payroll/distributions"),
            new { employeeId = kebede.Id, effectiveFrom = "2026-12-01", cashAmount = 1_000m }, Ct)).StatusCode);
        request = await OkAsync<SalaryPaymentDistributionDto>(await admin.PostAsync(U($"/api/payroll/distributions/{request.Id}/approve"), null, Ct));
        Assert.Equal(("Approved", "admin"), (request.Status, request.DecidedBy));

        var run = await OkAsync<PayrollRunDto>(await admin.PostAsJsonAsync(U("/api/payroll/runs"), new { companyId = id, periodStart = "2026-11-01", periodEnd = "2026-11-30" }, Ct));
        await OkAsync<PayrollRunDto>(await admin.PostAsync(U($"/api/payroll/runs/{run.Id}/generate"), null, Ct));
        await OkAsync<PayrollRunDto>(await admin.PostAsync(U($"/api/payroll/runs/{run.Id}/submit"), null, Ct));

        // Net pay 9,540: 3,000 in cash, 6,540 to the bank; the cash-paid colleague's whole 9,540 in cash.
        var list = (await admin.GetFromJsonAsync<BankTransferDto>(U($"/api/payroll/reports/bank-transfer?companyId={id}&periodStart=2026-11-01&periodEnd=2026-11-30"), Ct))!;
        var toBank = Assert.Single(list.BankTransfers);
        Assert.Equal((6_540m, "SPD-2019-00001"), (toBank.NetPay, toBank.Distribution));
        Assert.Equal(3_000m, list.Cash.Single(r => r.Distribution == "SPD-2019-00001").NetPay);
        Assert.Equal((6_540m, 12_540m), (list.TotalBank, list.TotalCash));

        // Cancelled: the whole net pay goes to the bank again.
        await OkAsync<SalaryPaymentDistributionDto>(await admin.PostAsync(U($"/api/payroll/distributions/{request.Id}/cancel"), null, Ct));
        list = (await admin.GetFromJsonAsync<BankTransferDto>(U($"/api/payroll/reports/bank-transfer?companyId={id}&periodStart=2026-11-01&periodEnd=2026-11-30"), Ct))!;
        Assert.Equal(9_540m, Assert.Single(list.BankTransfers).NetPay);

        // A rejection needs a reason.
        var second = await OkAsync<SalaryPaymentDistributionDto>(await admin.PostAsJsonAsync(U("/api/payroll/distributions"),
            new { employeeId = kebede.Id, effectiveFrom = "2027-01-09", cashAmount = 500m }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/payroll/distributions/{second.Id}/reject"), new { }, Ct)).StatusCode);
        Assert.Equal("Rejected", (await OkAsync<SalaryPaymentDistributionDto>(await admin.PostAsJsonAsync(U($"/api/payroll/distributions/{second.Id}/reject"),
            new { reason = "Ask again after the audit" }, Ct))).Status);
    }
}
