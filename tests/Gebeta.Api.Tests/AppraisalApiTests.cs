using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>An appraisal from a weighted template: the employee assesses themselves in self-service, the reviewer scores it and names areas to improve.</summary>
public class AppraisalApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task An_employee_assesses_themselves_and_the_reviewer_scores_the_appraisal()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Appraisal PLC", Ct);
        var id = company.Id;
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Selam", fatherName = "Desta", gender = "Female", dateOfJoining = "2024-01-01" }, Ct));

        // The employee signs in to self-service.
        using var selam = factory.ClientFor("selam-appraisal");
        var me = (await selam.GetFromJsonAsync<MeDto>(U("/api/me"), Ct))!;
        var roles = (await admin.GetFromJsonAsync<List<RoleDto>>(U("/api/core/roles"), Ct))!;
        await admin.PutAsync(U($"/api/core/users/{me.Id}/roles/{roles.Single(r => r.Name == "Employee").Id}"), null, Ct);
        (await admin.PutAsJsonAsync(U($"/api/core/users/{me.Id}/employee"), new { employeeId = employee.Id }, Ct)).EnsureSuccessStatusCode();

        var template = await OkAsync<AppraisalTemplateDto>(await admin.PostAsJsonAsync(U("/api/hr/appraisal-templates"), new
        {
            companyId = id, template = new { name = "Office staff", criteria = new[] { new { name = "Quality of work", weight = 60m }, new { name = "Attendance", weight = 40m } } },
        }, Ct));
        await OkAsync<ImprovementAreaDto>(await admin.PostAsJsonAsync(U("/api/hr/improvement-areas"), new { companyId = id, name = "Computer skills" }, Ct));

        var appraisal = await OkAsync<AppraisalDto>(await admin.PostAsJsonAsync(U("/api/hr/appraisals"),
            new { employeeId = employee.Id, templateId = template.Id, periodFrom = "2026-07-08", periodTo = "2027-01-07" }, Ct));
        Assert.Equal(("APR-2019-00001", "Open"), (appraisal.Number, appraisal.State));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/hr/appraisals"),
            new { employeeId = employee.Id, templateId = template.Id, periodFrom = "2026-10-01", periodTo = "2026-12-31" }, Ct)).StatusCode);

        // Self-service: the employee sees and assesses only their own appraisal.
        var mine = Assert.Single((await selam.GetFromJsonAsync<List<AppraisalDto>>(U("/api/hr/me/appraisals"), Ct))!);
        var self = await OkAsync<AppraisalDto>(await selam.PutAsJsonAsync(U($"/api/hr/me/appraisals/{mine.Id}/self"),
            new { scores = new Dictionary<string, decimal> { ["Quality of work"] = 55m, ["Attendance"] = 38m }, reflection = "Finished the archive project" }, Ct));
        Assert.Equal(("SelfAssessed", 93m), (self.State, self.SelfTotal));
        Assert.Equal(HttpStatusCode.Forbidden, (await selam.PostAsJsonAsync(U($"/api/hr/appraisals/{mine.Id}/review"), new { scores = new Dictionary<string, decimal>() }, Ct)).StatusCode);

        var reviewed = await OkAsync<AppraisalDto>(await admin.PostAsJsonAsync(U($"/api/hr/appraisals/{mine.Id}/review"), new
        {
            scores = new Dictionary<string, decimal> { ["Quality of work"] = 45m, ["Attendance"] = 36m }, improvementAreas = new[] { "Computer skills" }, comment = "Solid work",
        }, Ct));
        Assert.Equal(("Reviewed", 81m, "VeryGood", "admin"), (reviewed.State, reviewed.Total, reviewed.Rating, reviewed.ReviewedBy));
        Assert.Equal(["Computer skills"], reviewed.ImprovementAreas);
    }
}
