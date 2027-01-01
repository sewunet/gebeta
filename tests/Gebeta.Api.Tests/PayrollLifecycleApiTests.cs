using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The document life cycle in Payroll (step 137): additional salary, loans, overtime, back pay, salary slips and payroll runs.</summary>
public class PayrollLifecycleApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Payroll_documents_are_edited_deleted_cancelled_and_amended()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Payroll Life", Ct)).Id;
        var structure = await OkAsync<SalaryStructureDto>(admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = company, name = "Staff" }, Ct));
        async Task<EmployeeDto> Hire(string first, decimal basic)
        {
            var e = await OkAsync<EmployeeDto>(admin.PostAsJsonAsync(U("/api/core/employees"),
                new { companyId = company, firstName = first, fatherName = "Bekele", gender = "Female", dateOfJoining = "2025-07-01" }, Ct));
            await OkAsync<SalaryStructureAssignmentDto>(admin.PostAsJsonAsync(U("/api/payroll/assignments"),
                new { employeeId = e.Id, structureId = structure.Id, @base = basic, fromDate = "2025-07-01" }, Ct));
            return e;
        }

        var almaz = await Hire("Almaz", 12_000m);
        var hana = await Hire("Hana", 8_000m);
        Task<HttpResponseMessage> Post(string path) => admin.PostAsync(U(path), null, Ct);
        async Task Deleted(string path) => Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U(path), Ct)).StatusCode);

        // Additional salary: the draft's amounts change, it is submitted, cancelled and entered again under a new number.
        object Allowance(decimal amount, Guid? amendedFromId = null) => new
        {
            companyId = company, payrollDate = "2026-11-15", component = "Hardship allowance", abbreviation = "HARD", type = "Earning", isTaxable = true,
            lines = new[] { new { employeeId = almaz.Id, amount, note = (string?)null } }, remark = (string?)null, amendedFromId,
        };
        var allowance = await OkAsync<AdditionalSalaryDto>(admin.PostAsJsonAsync(U("/api/payroll/additional-salaries"), Allowance(500m), Ct));
        var changed = await OkAsync<AdditionalSalaryDto>(admin.PutAsJsonAsync(U($"/api/payroll/additional-salaries/{allowance.Id}"), Allowance(750m), Ct));
        Assert.Equal((allowance.Number, 750m), (changed.Number, changed.Total));
        var spare = await OkAsync<AdditionalSalaryDto>(admin.PostAsJsonAsync(U("/api/payroll/additional-salaries"), Allowance(100m), Ct));
        await Deleted($"/api/payroll/additional-salaries/{spare.Id}");
        await OkAsync<AdditionalSalaryDto>(Post($"/api/payroll/additional-salaries/{allowance.Id}/submit"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/payroll/additional-salaries/{allowance.Id}"), Allowance(800m), Ct)).StatusCode);
        await OkAsync<AdditionalSalaryDto>(Post($"/api/payroll/additional-salaries/{allowance.Id}/cancel"));
        var again = await OkAsync<AdditionalSalaryDto>(admin.PostAsJsonAsync(U("/api/payroll/additional-salaries"), Allowance(700m, allowance.Id), Ct));
        Assert.Equal(allowance.Number, again.AmendedFromNumber);
        Assert.Equal(again.Number, (await OkAsync<AdditionalSalaryDto>(admin.GetAsync(U($"/api/payroll/additional-salaries/{allowance.Id}"), Ct))).AmendedByNumber);

        // Loan: the draft's instalment changes; submitted, cancelled before any slip took one, and recorded again.
        object Loan(decimal instalment, Guid? amendedFromId = null) => new
        {
            companyId = company, employeeId = hana.Id, kind = "Loan", component = "Salary advance", principal = 3_000m, instalment, startMonth = "2026-12-15", amendedFromId,
        };
        var loan = await OkAsync<EmployeeLoanDto>(admin.PostAsJsonAsync(U("/api/payroll/loans"), Loan(500m), Ct));
        Assert.Equal(1_000m, (await OkAsync<EmployeeLoanDto>(admin.PutAsJsonAsync(U($"/api/payroll/loans/{loan.Id}"), Loan(1_000m), Ct))).Instalment);
        await OkAsync<EmployeeLoanDto>(Post($"/api/payroll/loans/{loan.Id}/submit"));
        await OkAsync<EmployeeLoanDto>(Post($"/api/payroll/loans/{loan.Id}/cancel"));
        Assert.Equal(loan.Number, (await OkAsync<EmployeeLoanDto>(admin.PostAsJsonAsync(U("/api/payroll/loans"), Loan(750m, loan.Id), Ct))).AmendedFromNumber);

        // Overtime sheet: a draft is deleted; a submitted one cancelled (its pay with it) and entered again.
        object Overtime(decimal hours, Guid? amendedFromId = null) => new
        {
            companyId = company, payrollDate = "2026-11-30", remark = "Stock count", amendedFromId,
            lines = new[] { new { employeeId = hana.Id, date = new DateOnly(2026, 11, 18), kind = "Day", hours } },
        };
        var draftSheet = await OkAsync<OvertimeSheetDto>(admin.PostAsJsonAsync(U("/api/payroll/overtime"), Overtime(2m), Ct));
        await Deleted($"/api/payroll/overtime/{draftSheet.Id}");
        var sheet = await OkAsync<OvertimeSheetDto>(admin.PostAsJsonAsync(U("/api/payroll/overtime"), Overtime(3m), Ct));
        await OkAsync<OvertimeSheetDto>(Post($"/api/payroll/overtime/{sheet.Id}/submit"));
        await OkAsync<OvertimeSheetDto>(Post($"/api/payroll/overtime/{sheet.Id}/cancel"));
        var resheet = await OkAsync<OvertimeSheetDto>(admin.PostAsJsonAsync(U("/api/payroll/overtime"), Overtime(2.5m, sheet.Id), Ct));
        Assert.Equal((sheet.Number, 2.5m), (resheet.AmendedFromNumber, resheet.TotalHours));

        // Payroll run: moved to another month before its slips are made; once they are, deleting it takes its draft slips with it.
        var run = await OkAsync<PayrollRunDto>(admin.PostAsJsonAsync(U("/api/payroll/runs"), new { companyId = company, periodStart = "2026-09-01", periodEnd = "2026-09-30" }, Ct));
        var moved = await OkAsync<PayrollRunDto>(admin.PutAsJsonAsync(U($"/api/payroll/runs/{run.Id}"), new { periodStart = "2026-10-01", periodEnd = "2026-10-31" }, Ct));
        Assert.Equal((run.Number, new DateOnly(2026, 10, 1)), (moved.Number, moved.PeriodStart));
        Assert.Equal(2, (await OkAsync<PayrollRunDto>(Post($"/api/payroll/runs/{run.Id}/generate"))).SlipCount);
        Assert.Contains("delete the run", await (await admin.PutAsJsonAsync(U($"/api/payroll/runs/{run.Id}"),
            new { periodStart = "2026-09-01", periodEnd = "2026-09-30" }, Ct)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await Deleted($"/api/payroll/runs/{run.Id}");
        Assert.Empty((await admin.GetFromJsonAsync<List<SalarySlipDto>>(U($"/api/payroll/salary-slips?companyId={company}&from=2026-10-01&to=2026-10-31"), Ct))!);

        // Salary slip: a submitted slip is cancelled and amended into a corrected one that shows what it replaces.
        var slip = await OkAsync<SalarySlipDto>(admin.PostAsJsonAsync(U("/api/payroll/salary-slips"), new { employeeId = almaz.Id, periodStart = "2026-10-01", periodEnd = "2026-10-31" }, Ct));
        await OkAsync<SalarySlipDto>(Post($"/api/payroll/salary-slips/{slip.Id}/submit"));
        await OkAsync<SalarySlipDto>(Post($"/api/payroll/salary-slips/{slip.Id}/cancel"));
        var corrected = await OkAsync<SalarySlipDto>(admin.PostAsJsonAsync(U("/api/payroll/salary-slips"),
            new { employeeId = almaz.Id, periodStart = "2026-10-01", periodEnd = "2026-10-31", paymentDays = 25m, amendedFromId = slip.Id }, Ct));
        Assert.Equal((slip.Number, "Draft"), (corrected.AmendedFromNumber, corrected.Status));
        Assert.NotEqual(slip.Number, corrected.Number);

        // Back payment: the draft's period changes; submitted, cancelled and worked out again.
        var revised = await OkAsync<SalaryStructureAssignmentDto>(admin.PostAsJsonAsync(U("/api/payroll/assignments"),
            new { employeeId = almaz.Id, structureId = structure.Id, @base = 13_000m, fromDate = "2026-10-01" }, Ct));
        await OkAsync<SalarySlipDto>(Post($"/api/payroll/salary-slips/{corrected.Id}/submit"));
        object BackPay(string payrollDate, Guid? amendedFromId = null) => new
        {
            employeeId = almaz.Id, assignmentId = revised.Id, effectiveFrom = "2026-10-01", effectiveTo = "2026-10-31", payrollDate, reason = "Increment approved late", amendedFromId,
        };
        var back = await OkAsync<SalaryBackPaymentDto>(admin.PostAsJsonAsync(U("/api/payroll/back-payments"), BackPay("2026-11-20"), Ct));
        var reback = await OkAsync<SalaryBackPaymentDto>(admin.PutAsJsonAsync(U($"/api/payroll/back-payments/{back.Id}"), BackPay("2026-11-25"), Ct));
        Assert.Equal((back.Number, new DateOnly(2026, 11, 25)), (reback.Number, reback.PayrollDate));
        await OkAsync<SalaryBackPaymentDto>(Post($"/api/payroll/back-payments/{back.Id}/submit"));
        await OkAsync<SalaryBackPaymentDto>(Post($"/api/payroll/back-payments/{back.Id}/cancel"));
        Assert.Equal(back.Number, (await OkAsync<SalaryBackPaymentDto>(admin.PostAsJsonAsync(U("/api/payroll/back-payments"), BackPay("2026-11-25", back.Id), Ct))).AmendedFromNumber);
    }
}
