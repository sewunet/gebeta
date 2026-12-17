using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Maintenance requests: a breakdown during the crushing season, its technicians, spare parts from the store, and downtime.</summary>
public class MaintenanceApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_breakdown_is_raised_by_the_operator_worked_by_technicians_given_spare_parts_from_stock_and_completed_with_its_downtime()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Maintenance Factory", Ct);
        var id = company.Id;
        var mill = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new { companyId = id, code = "MILL3", name = "Mill 3", machines = 1 }, Ct));
        var mechanical = await OkAsync<MaintenanceDepartmentDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/maintenance-departments"),
            new { companyId = id, code = "mech", name = "Mechanical workshop" }, Ct));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/manufacturing/maintenance-departments"), new { companyId = id, code = "MECH", name = "Again" }, Ct)).StatusCode);
        var bearing = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "BRG-22320", name = "Bearing 22320", uom = "pcs", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "SPARES", name = "Spare parts store" }, Ct));
        var receipt = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-02", lines = new[] { new { itemId = bearing.Id, qty = 4m, rate = 18_500m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));
        var technician = (await (await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Abebe", fatherName = "Kebede", gender = "Male", dateOfJoining = "2025-01-01" }, Ct)).Content.ReadFromJsonAsync<EmployeeDto>(Ct))!;

        // The operator raises it; only the request right is needed.
        var (operatorClient, _, _) = await factory.UserWithAsync(admin, "mr.operator", id, ManufacturingPermissions.MaintenanceRead, ManufacturingPermissions.MaintenanceRequest);
        using var floor = operatorClient;
        var stopped = new DateTimeOffset(2026, 11, 20, 8, 30, 0, TimeSpan.FromHours(3));
        var request = await OkAsync<MaintenanceRequestDto>(await floor.PostAsJsonAsync(U("/api/manufacturing/maintenance"), new
        {
            companyId = id, requestDate = "2026-11-20", type = "Breakdown", priority = "Urgent", workstationId = mill.Id, departmentId = mechanical.Id,
            description = "Gearbox bearing overheating; mill stopped.", downFrom = stopped,
        }, Ct));
        Assert.Equal(("Open", "MILL3 · Mill 3", "Mechanical workshop", "mr.operator"), (request.Status, request.Equipment, request.DepartmentName, request.RequestedBy));
        Assert.StartsWith("MR-", request.Number, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await floor.PostAsJsonAsync(U($"/api/manufacturing/maintenance/{request.Id}/labour"),
            new { employeeId = technician.Id, date = "2026-11-20", hours = 2m }, Ct)).StatusCode);

        request = await OkAsync<MaintenanceRequestDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/maintenance/{request.Id}/labour"),
            new { employeeId = technician.Id, date = "2026-11-20", hours = 6m, note = "Replaced the bearing" }, Ct));
        Assert.Equal(("InProgress", 6m, "Abebe Kebede"), (request.Status, request.LabourHours, request.Labour.Single().EmployeeName));

        // More bearings than the store has: refused. Two are issued at their stock value to 6500 Repairs and Maintenance.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/manufacturing/maintenance/{request.Id}/parts"),
            new { date = "2026-11-20", warehouseId = store.Id, parts = new[] { new { itemId = bearing.Id, qty = 10m } } }, Ct)).StatusCode);
        request = await OkAsync<MaintenanceRequestDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/maintenance/{request.Id}/parts"),
            new { date = "2026-11-20", warehouseId = store.Id, parts = new[] { new { itemId = bearing.Id, qty = 2m } } }, Ct));
        Assert.Equal((37_000m, true), (request.PartsValue, request.StockTracked));
        var issue = await admin.GetFromJsonAsync<StockEntryDto>(U($"/api/stock/entries/{request.Parts.Single().StockEntryId}"), Ct);
        Assert.Equal(("6500", request.Number), (issue!.CounterAccountCode, issue.Reference));

        var open = await admin.GetFromJsonAsync<List<MaintenanceRequestDto>>(U($"/api/manufacturing/maintenance?companyId={id}&openOnly=true"), Ct);
        Assert.Equal([request.Id], open!.Select(r => r.Id));

        request = await OkAsync<MaintenanceRequestDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/maintenance/{request.Id}/complete"),
            new { downTo = stopped.AddHours(6.5), note = "Running; check alignment at the next stop." }, Ct));
        Assert.Equal(("Completed", 6.5m), (request.Status, request.DowntimeHours));
        Assert.Empty((await admin.GetFromJsonAsync<List<MaintenanceRequestDto>>(U($"/api/manufacturing/maintenance?companyId={id}&openOnly=true"), Ct))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/manufacturing/maintenance/{request.Id}/cancel"), null, Ct)).StatusCode);
    }
}
