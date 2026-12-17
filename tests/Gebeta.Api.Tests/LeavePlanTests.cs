using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Annual leave plans in at most two parts, made into leave applications once approved; and leave postponed beyond two years lapsing, oldest days used first.</summary>
public class LeavePlanTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_plan_is_approved_and_taken_and_leave_older_than_two_years_lapses()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Leave Plan PLC", Ct);
        var id = company.Id;
        var e = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Tigist", fatherName = "Haile", gender = "Female", dateOfJoining = "2022-07-08" }, Ct));
        foreach (var year in new[] { 2016, 2017 })
        {
            await OkAsync<AllocationResultDto>(await admin.PostAsJsonAsync(U("/api/hr/leave-allocations"), new { companyId = id, fiscalYear = year }, Ct)); // 16 each
        }

        // Five working days taken this year come off the oldest days (2016's).
        var taken = await OkAsync<LeaveApplicationDto>(await admin.PostAsJsonAsync(U("/api/hr/leave-applications"),
            new { employeeId = e.Id, type = "Annual", fromDate = "2026-11-23", toDate = "2026-11-27" }, Ct));
        await OkAsync<LeaveApplicationDto>(await admin.PostAsync(U($"/api/hr/leave-applications/{taken.Id}/approve"), null, Ct));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(U($"/api/hr/leave-expiry?companyId={id}&fiscalYear=2017"), Ct)).StatusCode); // 2017's days last until the end of 2019
        var preview = await OkAsync<LeaveExpiryDto>(await admin.GetAsync(U($"/api/hr/leave-expiry?companyId={id}&fiscalYear=2016"), Ct));
        Assert.Equal((false, 11m), (preview.Applied, Assert.Single(preview.Rows).Days));
        var expired = await OkAsync<LeaveExpiryDto>(await admin.PostAsJsonAsync(U("/api/hr/leave-expiry"), new { companyId = id, fiscalYear = 2016 }, Ct));
        Assert.Equal((true, 11m), (expired.Applied, expired.TotalDays));
        Assert.Empty((await OkAsync<LeaveExpiryDto>(await admin.PostAsJsonAsync(U("/api/hr/leave-expiry"), new { companyId = id, fiscalYear = 2016 }, Ct))).Rows); // nothing twice
        var balance = await OkAsync<List<LeaveBalanceDto>>(await admin.GetAsync(U($"/api/hr/employees/{e.Id}/leave-balance"), Ct));
        Assert.Equal(16m, balance.Single(b => b.Type == "Annual").Balance); // 2017's 16 remain

        // The plan: available are 16 left plus 2019's 17 not yet given.
        async Task<HttpResponseMessage> Propose(int year, params (string From, string To)[] parts) => await admin.PostAsJsonAsync(U("/api/hr/leave-plans"),
            new { employeeId = e.Id, fiscalYear = year, parts = parts.Select(p => new { from = p.From, to = p.To }) }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await Propose(2018, ("2026-01-05", "2026-01-09"))).StatusCode); // a past year
        Assert.Equal(HttpStatusCode.BadRequest, (await Propose(2019, ("2027-01-11", "2027-01-12"), ("2027-02-01", "2027-02-02"), ("2027-03-01", "2027-03-02"))).StatusCode); // three parts
        Assert.Equal(HttpStatusCode.BadRequest, (await Propose(2019, ("2027-01-11", "2027-01-15"), ("2027-01-14", "2027-01-20"))).StatusCode); // overlapping
        Assert.Equal(HttpStatusCode.BadRequest, (await Propose(2019, ("2027-01-04", "2027-03-31"))).StatusCode); // more than available
        var plan = await OkAsync<LeavePlanDto>(await Propose(2019, ("2027-04-12", "2027-04-16"), ("2027-01-11", "2027-01-15")));
        Assert.Equal(("Proposed", 10m), (plan.Status, plan.TotalDays));
        Assert.Equal(new DateOnly(2027, 1, 11), plan.Parts[0].From); // in date order
        Assert.Equal(HttpStatusCode.Conflict, (await Propose(2019, ("2027-05-10", "2027-05-11"))).StatusCode); // one plan a year

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/hr/leave-plans/{plan.Id}/reject"), new { reason = "" }, Ct)).StatusCode);
        plan = await OkAsync<LeavePlanDto>(await admin.PostAsJsonAsync(U($"/api/hr/leave-plans/{plan.Id}/reject"), new { reason = "Stores stock count in January" }, Ct));
        Assert.Equal("Rejected", plan.Status);
        plan = await OkAsync<LeavePlanDto>(await admin.PutAsJsonAsync(U($"/api/hr/leave-plans/{plan.Id}"),
            new { parts = new[] { new { from = "2027-02-01", to = "2027-02-05" }, new { from = "2027-04-12", to = "2027-04-16" } } }, Ct));
        Assert.Equal(("Proposed", (string?)null), (plan.Status, plan.RejectReason));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/hr/leave-plans/{plan.Id}/parts/0/apply"), null, Ct)).StatusCode); // not approved yet
        plan = await OkAsync<LeavePlanDto>(await admin.PostAsJsonAsync(U($"/api/hr/leave-plans/{plan.Id}/approve"), new { }, Ct));

        plan = await OkAsync<LeavePlanDto>(await admin.PostAsync(U($"/api/hr/leave-plans/{plan.Id}/parts/0/apply"), null, Ct));
        Assert.NotNull(plan.Parts[0].ApplicationId);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/hr/leave-plans/{plan.Id}/parts/0/apply"), null, Ct)).StatusCode); // once
        var leave = await OkAsync<List<LeaveApplicationDto>>(await admin.GetAsync(U($"/api/hr/leave-applications?companyId={id}&from=2027-02-01&to=2027-02-28"), Ct));
        Assert.Equal((5m, "Draft"), (Assert.Single(leave).Days, leave[0].Status));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/hr/leave-plans/{plan.Id}/cancel"), new { }, Ct)).StatusCode); // already taken as leave
        Assert.Single(await OkAsync<List<LeavePlanDto>>(await admin.GetAsync(U($"/api/hr/leave-plans?companyId={id}&fiscalYear=2019"), Ct)));
    }
}
