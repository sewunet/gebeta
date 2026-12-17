using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The salary scale: an employee placed on a grade and step takes the scale's salary; a revision and a step increase are new assignments.</summary>
public class SalaryScaleTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Pay_follows_the_scale_through_a_revision_and_a_step_increase()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Scale PLC", Ct);
        var id = company.Id;
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        var grade = await OkAsync<SalaryGradeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades"),
            new { companyId = id, grade = new { code = "vii", name = "Clerk", rank = 7, steps = new[] { 6_000m, 6_300m, 6_600m } } }, Ct));
        Assert.Equal("VII", grade.Code);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/payroll/salary-grades"),
            new { companyId = id, grade = new { code = "VIII", name = "X", rank = 8, steps = new[] { 7_000m, 6_900m } } }, Ct)).StatusCode); // a step paying less

        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Hana", fatherName = "Tesfaye", gender = "Female", dateOfJoining = "2025-07-08" }, Ct));
        var placed = await OkAsync<SalaryStructureAssignmentDto>(await admin.PostAsJsonAsync(U("/api/payroll/assignments"),
            new { employeeId = employee.Id, structureId = structure.Id, fromDate = "2025-07-08", gradeId = grade.Id, step = 2 }, Ct));
        Assert.Equal((6_300m, "VII", 2), (placed.Base, placed.GradeCode, placed.Step));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/payroll/assignments"),
            new { employeeId = employee.Id, structureId = structure.Id, fromDate = "2025-08-08", gradeId = grade.Id, step = 2, @base = 7_000m }, Ct)).StatusCode);

        // The scale is revised by 10% from Hamle 2018 (8 July 2026) and applied.
        await OkAsync<SalaryGradeDto>(await admin.PutAsJsonAsync(U($"/api/payroll/salary-grades/{grade.Id}"),
            new { code = "VII", name = "Clerk", rank = 7, steps = new[] { 6_600m, 6_930m, 7_260m } }, Ct));
        var applied = await OkAsync<ScaleChangeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades/apply"), new { companyId = id, fromDate = "2026-07-08" }, Ct));
        var row = Assert.Single(applied.Changed);
        Assert.Equal((6_300m, 6_930m, 2, 2), (row.FromBase, row.ToBase, row.FromStep, row.ToStep));
        Assert.Empty((await OkAsync<ScaleChangeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades/apply"), new { companyId = id, fromDate = "2026-08-07" }, Ct))).Changed);

        // A step up, then the top of the grade.
        var up = await OkAsync<ScaleChangeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades/step-increase"),
            new { companyId = id, fromDate = "2026-09-11", employeeIds = new[] { employee.Id } }, Ct));
        Assert.Equal((3, 7_260m), (up.Changed.Single().ToStep, up.Changed.Single().ToBase));
        var top = await OkAsync<ScaleChangeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades/step-increase"),
            new { companyId = id, fromDate = "2027-09-11", employeeIds = new[] { employee.Id } }, Ct));
        Assert.Contains("top step", Assert.Single(top.Skipped), StringComparison.Ordinal);
        var placed2 = Assert.Single((await admin.GetFromJsonAsync<List<ScalePlacementDto>>(U($"/api/payroll/salary-grades/placements?companyId={id}&asOf=2026-10-01"), Ct))!);
        Assert.Equal(("VII", 3, 7_260m, (decimal?)null), (placed2.GradeCode, placed2.Step, placed2.Base, placed2.NextStepBase));
        Assert.Equal(3, (await admin.GetFromJsonAsync<List<SalaryStructureAssignmentDto>>(U($"/api/payroll/employees/{employee.Id}/assignments"), Ct))!.Count);
    }
}
