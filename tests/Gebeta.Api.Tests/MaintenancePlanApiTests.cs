using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Preventive maintenance: a plan by running hours from job cards raises a request, and completing it restarts the count.</summary>
public class MaintenancePlanApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_mill_due_by_running_hours_gets_a_request_raised_once_and_completing_it_restarts_the_count()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Plan Factory", Ct);
        var id = company.Id;
        var mill = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new { companyId = id, code = "MILL1", name = "Mill 1", machines = 1 }, Ct));
        var cane = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "CANE", name = "Cane", uom = "t", isStockItem = false }, Ct));
        var juice = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "JUICE", name = "Juice", uom = "m3", isStockItem = false }, Ct));
        var bom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = juice.Id, quantity = 1m, materials = new[] { new { itemId = cane.Id, qty = 1m, rate = (decimal?)1m } },
            operations = new[] { new { sequence = 10, name = "Milling", workstationId = mill.Id, minutes = 1m } },
        }, Ct));
        await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{bom.Id}/submit"), null, Ct));

        var plan = await OkAsync<MaintenancePlanDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/maintenance-plans"), new
        {
            companyId = id, name = "Mill 1 gearbox service", workstationId = mill.Id, type = "Preventive", priority = "Normal",
            work = "Change gearbox oil; check bearings and coupling.", everyDays = 365, everyRunningHours = 100m, startDate = "2026-11-01",
        }, Ct));
        Assert.Equal((false, 0m, "MILL1 · Mill 1"), (plan.Due, plan.RunningHoursSince, plan.Equipment));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/manufacturing/maintenance-plans"), new
        {
            companyId = id, name = "No interval", type = "Preventive", priority = "Normal", equipment = "Pump", work = "Grease", startDate = "2026-11-01",
        }, Ct)).StatusCode);

        // 101 hours on the mill's job card over six days.
        var order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), new { companyId = id, bomId = bom.Id, quantity = 100000m, plannedStart = "2026-11-02" }, Ct));
        order = await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/submit"), null, Ct));
        var addis = TimeSpan.FromHours(3);
        foreach (var (day, hours) in new[] { (2, 20), (3, 20), (4, 20), (5, 20), (6, 20), (7, 1) })
        {
            var from = new DateTimeOffset(2026, 11, day, 2, 0, 0, addis);
            await OkAsync<JobCardDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/job-cards/{order.JobCards.Single().Id}/time-logs"),
                new { @operator = "Crew A", from, to = from.AddHours(hours), completedQty = 0m }, Ct));
        }

        plan = (await admin.GetFromJsonAsync<List<MaintenancePlanDto>>(U($"/api/manufacturing/maintenance-plans?companyId={id}"), Ct))!.Single();
        Assert.Equal((true, 101m, 1.01m), (plan.Due, plan.RunningHoursSince, plan.Progress));

        var raised = await OkAsync<List<MaintenanceRequestDto>>(await admin.PostAsync(U($"/api/manufacturing/maintenance-plans/raise?companyId={id}"), null, Ct));
        var request = raised.Single();
        Assert.Equal(("Preventive", plan.Id, mill.Id), (request.Type, request.PlanId, request.WorkstationId));
        Assert.Contains("Change gearbox oil", request.Description, StringComparison.Ordinal);
        Assert.Empty(await OkAsync<List<MaintenanceRequestDto>>(await admin.PostAsync(U($"/api/manufacturing/maintenance-plans/raise?companyId={id}"), null, Ct))); // one at a time
        plan = (await admin.GetFromJsonAsync<List<MaintenancePlanDto>>(U($"/api/manufacturing/maintenance-plans?companyId={id}"), Ct))!.Single();
        Assert.Equal((false, request.Number), (plan.Due, plan.OpenRequestNumber));

        await OkAsync<MaintenanceRequestDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/maintenance/{request.Id}/complete"), new { note = "Oil changed." }, Ct));
        plan = (await admin.GetFromJsonAsync<List<MaintenancePlanDto>>(U($"/api/manufacturing/maintenance-plans?companyId={id}"), Ct))!.Single();
        Assert.Equal((false, 0m, (string?)null), (plan.Due, plan.RunningHoursSince, plan.OpenRequestNumber)); // the count starts again from the service
        Assert.NotNull(plan.LastDoneAt);
    }
}
