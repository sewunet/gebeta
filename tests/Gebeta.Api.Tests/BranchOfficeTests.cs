using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Branch offices: once a company lists them, a job's work location is one of them.</summary>
public class BranchOfficeTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Work_locations_come_from_the_branch_offices_and_each_branch_counts_its_employees()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Branches PLC", Ct);
        var id = company.Id;
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Mekdes", fatherName = "Alemu", gender = "Female", dateOfJoining = "2025-07-08" }, Ct));
        async Task<HttpResponseMessage> Job(string location) => await admin.PostAsJsonAsync(U($"/api/hr/employees/{employee.Id}/jobs"),
            new { fromDate = "2025-07-08", designation = "Cashier", department = "Finance", location, reason = "Hire" }, Ct);

        await OkAsync<EmployeeJobDto>(await Job("Anywhere")); // no branches yet: free text

        var head = await OkAsync<BranchOfficeDto>(await admin.PostAsJsonAsync(U("/api/hr/branch-offices"),
            new { companyId = id, branch = new { name = "Head Office", address = "Bole, Addis Ababa", phone = "+251 11 555 0100" } }, Ct));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/hr/branch-offices"), new { companyId = id, branch = new { name = "head office" } }, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await Job("Anywhere")).StatusCode);
        Assert.Equal("Head Office", (await OkAsync<EmployeeJobDto>(await Job("head office"))).Location);
        Assert.Equal(1, (await admin.GetFromJsonAsync<List<BranchOfficeDto>>(U($"/api/hr/branch-offices?companyId={id}"), Ct))!.Single().Employees);

        // A staffed branch is not renamed (jobs keep the name); it can be made inactive.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(U($"/api/hr/branch-offices/{head.Id}"), new { name = "HQ" }, Ct)).StatusCode);
        Assert.False((await OkAsync<BranchOfficeDto>(await admin.PutAsJsonAsync(U($"/api/hr/branch-offices/{head.Id}"), new { name = "Head Office", isActive = false }, Ct))).IsActive);
    }
}
