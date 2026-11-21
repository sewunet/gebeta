using System.Net;
using System.Net.Http.Json;
using Gebeta.Manufacturing.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The downtime report: breakdown and planned hours per machine, clipped to the period.</summary>
public class DowntimeReportApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Breakdowns_and_planned_stops_add_up_per_machine_for_the_period()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Downtime Sugar", Ct);
        var id = company.Id;
        var mill = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new { companyId = id, code = "MILL1", name = "Mill 1", machines = 1 }, Ct));
        var addis = TimeSpan.FromHours(3);
        async Task Stop(string type, DateTimeOffset down, DateTimeOffset? up, Guid? ws, string? equipment)
        {
            var r = await OkAsync<MaintenanceRequestDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/maintenance"), new
            {
                companyId = id, requestDate = DateOnly.FromDateTime(down.DateTime), type, priority = "High", workstationId = ws, equipment, description = "Stopped", downFrom = down,
            }, Ct));
            if (up is not null)
            {
                await OkAsync<MaintenanceRequestDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/maintenance/{r.Id}/complete"), new { downTo = up, note = "Running" }, Ct));
            }
        }

        await Stop("Breakdown", new DateTimeOffset(2026, 11, 5, 8, 0, 0, addis), new DateTimeOffset(2026, 11, 5, 12, 0, 0, addis), mill.Id, null);
        await Stop("Preventive", new DateTimeOffset(2026, 11, 15, 6, 0, 0, addis), new DateTimeOffset(2026, 11, 15, 14, 0, 0, addis), mill.Id, null);
        await Stop("Breakdown", new DateTimeOffset(2026, 11, 30, 12, 0, 0, addis), null, null, "Boiler 2");

        var report = await OkAsync<DowntimeReportDto>(await admin.GetAsync(U($"/api/manufacturing/reports/downtime?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct));
        Assert.Equal((2, 16m, 8m), (report.Breakdowns, report.BreakdownHours, report.PlannedHours));
        var boiler = report.Machines[0];
        Assert.Equal(("Boiler 2", 12m, 1), (boiler.Equipment, boiler.BreakdownHours, boiler.StillDown));
        var m = report.Machines.Single(x => x.WorkstationId == mill.Id);
        Assert.Equal(("MILL1 · Mill 1", 1, 4m, 8m, 4m), (m.Equipment, m.Breakdowns, m.BreakdownHours, m.PlannedHours, m.Mttr!.Value));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(U($"/api/manufacturing/reports/downtime?companyId={id}&from=2025-01-01&to=2026-11-30"), Ct)).StatusCode);
    }
}
