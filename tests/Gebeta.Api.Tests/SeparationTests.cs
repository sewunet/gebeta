using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Core.Application.Companies;
using Gebeta.Core.Application.Employees;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Infrastructure.Persistence;
using Gebeta.Messaging;
using Gebeta.Payroll.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>An employee made redundant: severance under the labour law, unused annual leave paid out, clearance by department, and the leaving date recorded.</summary>
public class SeparationTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands HR's requests to Core (leaving date) and Payroll (final pay, advance deductions) for one employee, as RabbitMQ would.</summary>
    private async Task DeliverAsync(Guid employeeId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HrDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            async Task Run<TEvent, TConsumer>(Gebeta.Application.IUnitOfWork unitOfWork, Func<TEvent, Guid> employee)
                where TEvent : class
                where TConsumer : Gebeta.Application.IIntegrationEventConsumer<TEvent>
            {
                var e = JsonSerializer.Deserialize<TEvent>(message.Payload, MessagingModel.Json)!;
                if (employee(e) != employeeId)
                {
                    return;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<TConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
                message.ProcessedAt = DateTimeOffset.UtcNow;
            }

            var core = inner.ServiceProvider.GetRequiredService<ICoreUnitOfWork>();
            var payroll = inner.ServiceProvider.GetRequiredService<IPayrollUnitOfWork>();
            if (message.ClrType.Contains(nameof(EmployeeLeavingRequested), StringComparison.Ordinal))
            {
                await Run<EmployeeLeavingRequested, EmployeeLeavingRequestedConsumer>(core, e => e.EmployeeId);
            }
            else if (message.ClrType.Contains(nameof(FinalPayRequested), StringComparison.Ordinal))
            {
                await Run<FinalPayRequested, FinalPayRequestedConsumer>(payroll, e => e.EmployeeId);
            }
            else if (message.ClrType.Contains(nameof(SalaryDeductionRequested), StringComparison.Ordinal))
            {
                await Run<SalaryDeductionRequested, SalaryDeductionRequestedConsumer>(payroll, e => e.EmployeeId);
            }
        }

        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_redundancy_is_settled_cleared_by_each_department_and_the_employee_leaves()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Leaving PLC", Ct);
        var id = company.Id;
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Tigist", fatherName = "Haile", gender = "Female", dateOfJoining = "2022-07-08" }, Ct));
        await OkAsync<AllocationResultDto>(await admin.PostAsJsonAsync(U("/api/hr/leave-allocations"), new { companyId = id, fiscalYear = 2019 }, Ct)); // 17 days after 4 years (16 + 1 for each 2 more years)

        var template = await OkAsync<ClearanceTemplateDto>(await admin.PostAsJsonAsync(U("/api/hr/clearance-templates"),
            new { companyId = id, name = "Production staff", departments = new[] { "Store", "Finance", "Store" } }, Ct));
        Assert.Equal(["Store", "Finance"], template.Departments);

        var draft = await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U("/api/hr/separations"), new
        {
            employeeId = employee.Id, noticeDate = "2026-11-01", reason = "Redundancy", lastWorkingDay = "2026-11-30", monthlyWage = 9_000m, templateId = template.Id,
        }, Ct));
        Assert.Equal(("SEP-2019-00001", 4.40m, true, 64m, 30m, 28_200m), (draft.Number, draft.ServiceYears, draft.SeverancePayable, draft.SeveranceDays, draft.AdditionalDays,
            draft.SeveranceAmount));
        Assert.Equal((17m, 5_100m, 33_300m), (draft.LeaveDays, draft.LeavePay, draft.NetSettlement));

        // One separation at a time for an employee.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/hr/separations"), new
        {
            employeeId = employee.Id, reason = "Resignation", lastWorkingDay = "2026-12-31", monthlyWage = 9_000m,
        }, Ct)).StatusCode);

        var s = await OkAsync<SeparationDto>(await admin.PostAsync(U($"/api/hr/separations/{draft.Id}/submit"), null, Ct));
        Assert.Equal("Clearance", s.State);
        s = await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U($"/api/hr/separations/{s.Id}/clear"), new { department = "Store", remark = "Overalls and tools returned" }, Ct));
        var notYet = await admin.PostAsync(U($"/api/hr/separations/{s.Id}/complete"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, notYet.StatusCode);
        Assert.Contains("Finance", await notYet.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U($"/api/hr/separations/{s.Id}/clear"), new { department = "finance" }, Ct));
        s = await OkAsync<SeparationDto>(await admin.PostAsync(U($"/api/hr/separations/{s.Id}/complete"), null, Ct));
        Assert.Equal(("Completed", "admin"), (s.State, s.CompletedBy));

        // Core records the leaving date.
        await DeliverAsync(employee.Id);
        var left = (await admin.GetFromJsonAsync<EmployeeDto>(U($"/api/core/employees/{employee.Id}"), Ct))!;
        Assert.Equal(("Left", new DateOnly(2026, 11, 30)), (left.Status, left.DateOfLeaving));
    }

    [Fact]
    public async Task Completing_through_payroll_puts_severance_and_leave_pay_on_the_final_slip_and_deducts_the_advance()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Final Pay PLC", Ct);
        var id = company.Id;
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Meseret", fatherName = "Bekele", gender = "Female", dateOfJoining = "2022-07-08" }, Ct));
        (await admin.PostAsJsonAsync(U("/api/payroll/assignments"), new { employeeId = employee.Id, structureId = structure.Id, @base = 9_000m, fromDate = "2022-07-08" }, Ct))
            .EnsureSuccessStatusCode();

        // An advance of 1,000 not accounted for.
        var advance = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U("/api/hr/advances"),
            new { employeeId = employee.Id, date = "2026-11-03", purpose = "Workshop materials", amount = 1_000m, settleBy = "2026-11-20" }, Ct));
        foreach (var action in new[] { "submit", "approve" })
        {
            await OkAsync<EmployeeAdvanceDto>(await admin.PostAsync(U($"/api/hr/advances/{advance.Id}/{action}"), null, Ct));
        }

        await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U($"/api/hr/advances/{advance.Id}/pay"), new { date = "2026-11-03", fromAccountCode = "1110" }, Ct));

        // Redundancy on 30 November: 94 days' severance (28,200), no leave allocated here; completed through payroll with severance not taxed.
        var s = await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U("/api/hr/separations"), new
        {
            employeeId = employee.Id, noticeDate = "2026-11-01", reason = "Redundancy", lastWorkingDay = "2026-11-30", monthlyWage = 9_000m,
        }, Ct));
        s = await OkAsync<SeparationDto>(await admin.PostAsync(U($"/api/hr/separations/{s.Id}/submit"), null, Ct));
        foreach (var c in s.Clearance)
        {
            await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U($"/api/hr/separations/{s.Id}/clear"), new { department = c.Department }, Ct));
        }

        s = await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U($"/api/hr/separations/{s.Id}/complete"), new { payThroughPayroll = true, severanceTaxable = false }, Ct));
        Assert.Equal((true, false, 28_200m, 1_000m), (s.PaidThroughPayroll, s.SeveranceTaxable, s.SeveranceAmount, s.AdvancesOutstanding));
        Assert.Equal("Settled", (await admin.GetFromJsonAsync<EmployeeAdvanceDto>(U($"/api/hr/advances/{advance.Id}"), Ct))!.State);

        await DeliverAsync(employee.Id);
        var slip = await OkAsync<SalarySlipDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-slips"),
            new { employeeId = employee.Id, periodStart = "2026-11-01", periodEnd = "2026-11-30" }, Ct));
        decimal Line(string abbreviation) => slip.Lines.Where(l => l.Abbreviation == abbreviation).Sum(l => l.Amount);
        Assert.Equal((28_200m, 1_000m), (Line("SEVERANCE"), Line("LOAN")));
        Assert.Equal(slip.GrossPay - 28_200m, slip.TaxableEarnings); // severance left out of income tax as decided
    }
}
