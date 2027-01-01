using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>An internal vacancy: applications from lower grades, scoring on weighted criteria, ranking with seniority on a tie, and the winner's promotion prepared.</summary>
public class VacancyTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Employees_applying_at_the_same_moment_all_keep_their_application()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Same Moment Vacancy PLC", Ct);
        var id = company.Id;
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        async Task<SalaryGradeDto> Grade(string code, int rank) => await OkAsync<SalaryGradeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades"),
            new { companyId = id, grade = new { code, name = $"Grade {code}", rank, steps = new[] { 4_000m, 4_400m } } }, Ct));
        var two = await Grade("II", 2);
        var five = await Grade("V", 5);
        var staff = new List<EmployeeDto>();
        for (var n = 1; n <= 8; n++)
        {
            var e = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
                new { companyId = id, firstName = $"Clerk{n}", fatherName = "Alemu", gender = "Female", dateOfJoining = "2020-07-08" }, Ct));
            await OkAsync<SalaryStructureAssignmentDto>(await admin.PostAsJsonAsync(U("/api/payroll/assignments"),
                new { employeeId = e.Id, structureId = structure.Id, fromDate = "2020-07-08", gradeId = two.Id, step = 1 }, Ct));
            staff.Add(e);
        }

        var draft = await OkAsync<VacancyDto>(await admin.PostAsJsonAsync(U("/api/hr/vacancies"), new
        {
            companyId = id, date = "2026-11-02", designation = "Store supervisor", department = "Stores", gradeId = five.Id, positions = 1,
            closingDate = "2099-12-31", passMark = 60m, criteria = new[] { new { name = "Interview", weight = 100m } },
        }, Ct));
        var v = await OkAsync<VacancyDto>(await admin.PostAsync(U($"/api/hr/vacancies/{draft.Id}/open"), null, Ct));

        // All eight at once: each waits for the one before, so none writes over another's application.
        var results = await Task.WhenAll(staff.Select(e => admin.PostAsJsonAsync(U($"/api/hr/vacancies/{v.Id}/applicants"), new { employeeId = e.Id }, Ct)));
        foreach (var result in results)
        {
            Assert.True(result.IsSuccessStatusCode, await result.Content.ReadAsStringAsync(Ct));
        }

        v = (await admin.GetFromJsonAsync<VacancyDto>(U($"/api/hr/vacancies/{v.Id}"), Ct))!;
        Assert.Equal(staff.Select(e => e.Id).Order(), v.Applicants.Select(a => a.EmployeeId).Order());
    }

    [Fact]
    public async Task The_best_scored_applicant_wins_and_seniority_breaks_a_tie()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Vacancy PLC", Ct);
        var id = company.Id;
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        async Task<SalaryGradeDto> Grade(string code, int rank, decimal[] steps) => await OkAsync<SalaryGradeDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-grades"),
            new { companyId = id, grade = new { code, name = $"Grade {code}", rank, steps } }, Ct));
        var two = await Grade("II", 2, [4_000m, 4_400m]);
        var five = await Grade("V", 5, [7_000m, 7_400m, 7_800m]);
        async Task<EmployeeDto> Hire(string first, string joined, SalaryGradeDto grade)
        {
            var e = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"), new { companyId = id, firstName = first, fatherName = "Alemu", gender = "Male", dateOfJoining = joined }, Ct));
            await OkAsync<SalaryStructureAssignmentDto>(await admin.PostAsJsonAsync(U("/api/payroll/assignments"), new { employeeId = e.Id, structureId = structure.Id, fromDate = joined, gradeId = grade.Id, step = 2 }, Ct));
            await OkAsync<EmployeeJobDto>(await admin.PostAsJsonAsync(U($"/api/hr/employees/{e.Id}/jobs"), new { fromDate = joined, designation = "Clerk", department = "Stores", reason = "Hire" }, Ct));
            return e;
        }

        var senior = await Hire("Senior", "2015-07-08", two);
        var junior = await Hire("Junior", "2022-07-08", two);
        var weak = await Hire("Weak", "2020-07-08", two);
        var already = await Hire("Already", "2018-07-08", five);

        // The closing date is far ahead: applications are taken "today", whatever day the tests run.
        var draft = await OkAsync<VacancyDto>(await admin.PostAsJsonAsync(U("/api/hr/vacancies"), new
        {
            companyId = id, date = "2026-11-02", designation = "Store supervisor", department = "Stores", location = "Adama", gradeId = five.Id, positions = 1,
            closingDate = "2099-12-31", passMark = 60m, requirements = "Diploma in supply management and three years in the store",
            criteria = new[] { new { name = "Written test", weight = 50m }, new { name = "Interview", weight = 30m }, new { name = "Experience", weight = 20m } },
        }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/hr/vacancies"), new
        {
            companyId = id, designation = "X", department = "Y", positions = 1, closingDate = "2099-12-31", passMark = 50m, criteria = new[] { new { name = "Only", weight = 90m } },
        }, Ct)).StatusCode); // criteria weigh 90, not 100
        var v = await OkAsync<VacancyDto>(await admin.PostAsync(U($"/api/hr/vacancies/{draft.Id}/open"), null, Ct));
        Assert.Equal(("VAC-2019-00001", "Open"), (v.Number, v.State));

        async Task<HttpResponseMessage> Apply(EmployeeDto e) => await admin.PostAsJsonAsync(U($"/api/hr/vacancies/{v.Id}/applicants"), new { employeeId = e.Id }, Ct);
        foreach (var e in new[] { senior, junior, weak }) await OkAsync<VacancyDto>(await Apply(e));
        var notPromotion = await Apply(already);
        Assert.Equal(HttpStatusCode.BadRequest, notPromotion.StatusCode); // already on grade V
        Assert.Equal(HttpStatusCode.BadRequest, (await Apply(senior)).StatusCode); // applied once already

        async Task<HttpResponseMessage> Score(EmployeeDto e, decimal written, decimal interview, decimal experience) => await admin.PutAsJsonAsync(U($"/api/hr/vacancies/{v.Id}/applicants/{e.Id}/scores"),
            new { scores = new Dictionary<string, decimal> { ["Written test"] = written, ["Interview"] = interview, ["Experience"] = experience } }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await Score(senior, 40, 20, 15)).StatusCode); // still open
        await OkAsync<VacancyDto>(await admin.PostAsync(U($"/api/hr/vacancies/{v.Id}/close"), null, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await Score(senior, 51, 20, 15)).StatusCode); // more than the weight
        await OkAsync<VacancyDto>(await Score(senior, 40, 20, 15)); // 75
        await OkAsync<VacancyDto>(await Score(junior, 45, 25, 5));  // 75: a tie, the senior ranks first
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/hr/vacancies/{v.Id}/award"), new { }, Ct)).StatusCode); // Weak not scored
        v = await OkAsync<VacancyDto>(await admin.PostAsJsonAsync(U($"/api/hr/vacancies/{v.Id}/applicants/{weak.Id}/reject"), new { reason = "Did not sit the written test" }, Ct));
        Assert.Equal([("Senior Alemu", 1), ("Junior Alemu", 2)], v.Applicants.Where(a => a.Rank != null).Select(a => (a.EmployeeName, a.Rank!.Value)));

        v = await OkAsync<VacancyDto>(await admin.PostAsJsonAsync(U($"/api/hr/vacancies/{v.Id}/award"), new { effectiveDate = "2027-01-09" }, Ct));
        Assert.Equal(("Awarded", "PRM-2019-00001"), (v.State, v.PromotionNumber));
        Assert.Equal(["Selected", "Applied", "Rejected"], v.Applicants.Select(a => a.Status));
        var promotion = await OkAsync<JobChangeDto>(await admin.GetAsync(U($"/api/hr/job-changes/{v.PromotionId}"), Ct));
        var line = Assert.Single(promotion.Lines);
        Assert.Equal(("Draft", "Senior Alemu", "Store supervisor", "V", 1, 7_000m), (promotion.Status, line.EmployeeName, line.ToDesignation, line.ToGradeCode, line.ToStep, line.ToBase));
    }
}
