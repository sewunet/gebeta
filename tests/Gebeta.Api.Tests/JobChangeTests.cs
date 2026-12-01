using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

/// <summary>Jobs, a promotion onto a higher grade that never lowers pay, and a transfer that moves salary costs to another cost centre.</summary>
public class JobChangeTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands HR's messages for Payroll to its consumers, as RabbitMQ would.</summary>
    private async Task DeliverAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HrDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var payroll = inner.ServiceProvider.GetRequiredService<IPayrollUnitOfWork>();
            async Task Run<TEvent, TConsumer>() where TEvent : class where TConsumer : Gebeta.Application.IIntegrationEventConsumer<TEvent>
            {
                await using var transaction = await payroll.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<TConsumer>().HandleAsync(JsonSerializer.Deserialize<TEvent>(message.Payload, MessagingModel.Json)!, Ct);
                await transaction.CommitAsync(Ct);
                message.ProcessedAt = DateTimeOffset.UtcNow;
            }

            if (message.ClrType.Contains(nameof(PromotionApproved), StringComparison.Ordinal)) await Run<PromotionApproved, PromotionApprovedConsumer>();
            else if (message.ClrType.Contains(nameof(EmployeeCostCenterChanged), StringComparison.Ordinal)) await Run<EmployeeCostCenterChanged, EmployeeCostCenterChangedConsumer>();
        }

        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_promotion_raises_grade_without_lowering_pay_and_a_transfer_moves_cost_centre()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Career PLC", Ct);
        var id = company.Id;
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        async Task<SalaryGradeDto> Grade(string code, int rank, decimal[] steps) => await OkAsync<SalaryGradeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades"),
            new { companyId = id, grade = new { code, name = $"Grade {code}", rank, steps } }, Ct));
        var two = await Grade("II", 2, [4_000m, 4_200m, 4_400m, 4_600m]);
        var three = await Grade("III", 3, [4_300m, 4_500m, 4_700m, 4_900m]);
        var four = await Grade("IV", 4, [5_000m, 5_250m, 5_500m]);

        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Abel", fatherName = "Tesfaye", gender = "Male", dateOfJoining = "2024-07-08" }, Ct));
        await OkAsync<SalaryStructureAssignmentDto>(await admin.PostAsJsonAsync(U("/api/payroll/assignments"),
            new { employeeId = employee.Id, structureId = structure.Id, fromDate = "2024-07-08", gradeId = three.Id, step = 3 }, Ct)); // 4,700
        await OkAsync<EmployeeJobDto>(await admin.PostAsJsonAsync(U($"/api/hr/employees/{employee.Id}/jobs"),
            new { fromDate = "2024-07-08", designation = "Store clerk", department = "Stores", location = "Adama", reason = "Hire" }, Ct));

        // A promotion must go up the scale: grade II is refused.
        var down = await admin.PostAsJsonAsync(U("/api/hr/job-changes"), new
        {
            companyId = id, kind = "Promotion", effectiveDate = "2026-11-10", reason = "Vacancy filled", employeeIds = new[] { employee.Id }, toGradeId = two.Id,
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, down.StatusCode);

        // To store keeper on grade IV: the lowest step paying at least 4,700 is step 1 (5,000).
        var promotion = await OkAsync<JobChangeDto>(await admin.PostAsJsonAsync(U("/api/hr/job-changes"), new
        {
            companyId = id, kind = "Promotion", effectiveDate = "2026-11-10", reason = "Store keeper vacancy filled by internal competition",
            employeeIds = new[] { employee.Id }, toDesignation = "Store keeper", toGradeId = four.Id,
        }, Ct));
        var line = Assert.Single(promotion.Lines);
        Assert.Equal(("PRM-2019-00001", "III", 4_700m, "IV", 1, 5_000m), (promotion.Number, line.FromGradeCode, line.FromBase, line.ToGradeCode, line.ToStep, line.ToBase));
        Assert.Equal(("Store clerk", "Store keeper", "Stores"), (line.FromDesignation, line.ToDesignation, line.ToDepartment));
        promotion = await OkAsync<JobChangeDto>(await admin.PostAsync(U($"/api/hr/job-changes/{promotion.Id}/approve"), null, Ct));
        Assert.Equal("Submitted", promotion.Status);
        await DeliverAsync();
        var pay = (await admin.GetFromJsonAsync<List<SalaryStructureAssignmentDto>>(U($"/api/payroll/employees/{employee.Id}/assignments"), Ct))!.Single(a => a.FromDate == new DateOnly(2026, 11, 10));
        Assert.Equal(("IV", 1, 5_000m), (pay.GradeCode, pay.Step, pay.Base));

        // Transferred to the Addis depot, salary costs to its cost centre; the designation and grade stay.
        var depot = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "ADDIS", name = "Addis depot" }, Ct));
        var transfer = await OkAsync<JobChangeDto>(await admin.PostAsJsonAsync(U("/api/hr/job-changes"), new
        {
            companyId = id, kind = "Transfer", effectiveDate = "2026-12-10", reason = "Depot opened", employeeIds = new[] { employee.Id }, toDepartment = "Sales depot",
            toLocation = "Addis Ababa (Kality)", costCenterId = depot.Id,
        }, Ct));
        Assert.Equal(("TRF-2019-00001", "Store keeper"), (transfer.Number, transfer.Lines.Single().ToDesignation));
        await OkAsync<JobChangeDto>(await admin.PostAsync(U($"/api/hr/job-changes/{transfer.Id}/approve"), null, Ct));
        await DeliverAsync();
        var profile = (await admin.GetFromJsonAsync<PayrollProfileDto>(U($"/api/payroll/employees/{employee.Id}/profile"), Ct))!;
        Assert.Equal(depot.Id, profile.CostCenterId);

        var history = (await admin.GetFromJsonAsync<List<EmployeeJobDto>>(U($"/api/hr/employees/{employee.Id}/jobs"), Ct))!;
        Assert.Equal(["Transfer", "Promotion", "Hire"], history.Select(h => h.Reason));
        Assert.Equal(("TRF-2019-00001", "Addis Ababa (Kality)"), (history[0].SourceNumber, history[0].Location));

        // Approved changes stay; a draft can be discarded.
        var draft = await OkAsync<JobChangeDto>(await admin.PostAsJsonAsync(U("/api/hr/job-changes"), new
        {
            companyId = id, kind = "Transfer", effectiveDate = "2027-01-09", reason = "Planned", employeeIds = new[] { employee.Id }, toLocation = "Hawassa",
        }, Ct));
        await OkAsync<JobChangeDto>(await admin.PostAsync(U($"/api/hr/job-changes/{draft.Id}/discard"), null, Ct));
        Assert.Equal(2, (await admin.GetFromJsonAsync<List<JobChangeDto>>(U($"/api/hr/job-changes?companyId={id}"), Ct))!.Count);
    }
}
