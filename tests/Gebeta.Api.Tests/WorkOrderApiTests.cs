using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Work orders and job cards, with parallel machines (docs/modules/manufacturing.md).</summary>
public class WorkOrderApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_work_order_makes_one_job_card_per_machine_with_the_full_time_per_unit_and_tracks_time_production_and_materials()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Work Order Factory", Ct);
        var id = company.Id;
        async Task<ItemDto> Item(string code, string uom) => await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = code, uom, isStockItem = true }, Ct));
        var sugar = await Item("SUGAR", "qt");
        var juice = await Item("JUICE", "m3");
        var lime = await Item("LIME", "kg");
        async Task<WorkstationDto> Station(string code, int machines, decimal rate) => await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"),
            new { companyId = id, code, name = code, machines, components = new[] { new { name = "All in", kind = "Other", quantityPerHour = 1m, rate } } }, Ct));
        var pan = await Station("PAN", 1, 900m);
        var centrifugal = await Station("CENT", 2, 600m);
        var bom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = sugar.Id, quantity = 10m,
            materials = new[] { new { itemId = juice.Id, qty = 10m, rate = (decimal?)700m }, new { itemId = lime.Id, qty = 20m, rate = (decimal?)15m } },
            operations = new[] { new { sequence = 10, name = "Boiling", workstationId = pan.Id, minutes = 60m }, new { sequence = 20, name = "Curing", workstationId = centrifugal.Id, minutes = 6m } },
        }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"),
            new { companyId = id, bomId = bom.Id, quantity = 10m, plannedStart = "2026-11-20" }, Ct)).StatusCode); // a draft BOM
        await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{bom.Id}/submit"), null, Ct));

        // 100 quintals by the item's default BOM.
        var order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"),
            new { companyId = id, itemId = sugar.Id, quantity = 100m, plannedStart = "2026-11-20", remark = "Crushing season, week 3" }, Ct));
        Assert.Equal(("Draft", "BOM-SUGAR-001", 82_600m), (order.State, order.BomName, order.PlannedCost)); // 826 a quintal
        Assert.Equal([100m, 200m], order.Materials.Select(m => m.RequiredQty));
        Assert.Equal([600m, 60m], order.Operations.Select(o => o.PlannedMinutes));
        Assert.Equal(9_600m, order.PlannedOperatingCost);

        order = await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/submit"), null, Ct));
        Assert.Equal("NotStarted", order.State);
        // Regression (parallel workstations): two centrifugals, 50 quintals each, 30 minutes each, not 15.
        Assert.Equal([("Boiling", 1, 100m, 600m), ("Curing", 1, 50m, 30m), ("Curing", 2, 50m, 30m)],
            order.JobCards.Select(c => (c.OperationName, c.Machine, c.ForQty, c.PlannedMinutes)));

        var employee = (await (await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Abebe", fatherName = "Kebede", gender = "Male", dateOfJoining = "2025-01-01" }, Ct)).Content.ReadFromJsonAsync<EmployeeDto>(Ct))!;
        var card = order.JobCards[1];
        var shift = new DateTimeOffset(2026, 11, 20, 6, 0, 0, TimeSpan.FromHours(3));
        var (operatorClient, _, _) = await factory.UserWithAsync(admin, "jc.operator", id, ManufacturingPermissions.JobCardsRead, ManufacturingPermissions.JobCardsLog);
        using var floor = operatorClient;
        var logged = await OkAsync<JobCardDto>(await floor.PostAsJsonAsync(U($"/api/manufacturing/job-cards/{card.Id}/time-logs"),
            new { employeeId = employee.Id, from = shift, to = shift.AddMinutes(20), completedQty = 30m }, Ct));
        Assert.Equal(("InProgress", "Abebe Kebede", 20m), (logged.Status, logged.TimeLogs.Single().Operator, logged.ActualMinutes));
        Assert.Equal(HttpStatusCode.BadRequest, (await floor.PostAsJsonAsync(U($"/api/manufacturing/job-cards/{card.Id}/time-logs"),
            new { operator_ = "x", from = shift, to = shift.AddMinutes(5), completedQty = 1m }, Ct)).StatusCode); // no operator named
        logged = await OkAsync<JobCardDto>(await floor.PostAsJsonAsync(U($"/api/manufacturing/job-cards/{card.Id}/time-logs"),
            new { @operator = "Contract crew", from = shift.AddMinutes(20), to = shift.AddMinutes(35), completedQty = 20m }, Ct));
        Assert.Equal(("Completed", 50m), (logged.Status, logged.CompletedQty));
        var open = await floor.GetFromJsonAsync<List<JobCardDto>>(U($"/api/manufacturing/job-cards?companyId={id}"), Ct);
        Assert.Equal([("Boiling", 1), ("Curing", 2)], open!.Select(c => (c.OperationName, c.Machine)));

        // With Stock installed the order's own shortcuts are refused: materials are issued from stock and production received into it.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/production"), new { qty = 1m }, Ct)).StatusCode);
        var store = await OkAsync<Gebeta.Stock.Contracts.WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "STORE", name = "Store" }, Ct));
        var limeIn = await OkAsync<Gebeta.Stock.Contracts.StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-19", lines = new[] { new { itemId = lime.Id, qty = 500m, rate = 15m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<Gebeta.Stock.Contracts.StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{limeIn.Id}/submit"), null, Ct));
        order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/issue"),
            new { date = "2026-11-20", lines = new[] { new { itemId = lime.Id, qty = 130m, warehouseId = store.Id } } }, Ct));
        order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/receive"),
            new { date = "2026-11-20", qty = 60m, warehouseId = store.Id }, Ct));
        Assert.Equal(("InProcess", 60m), (order.State, order.ProducedQty));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/receive"),
            new { date = "2026-11-20", qty = 50m, warehouseId = store.Id }, Ct)).StatusCode); // never more than ordered
        Assert.Equal((1_950m, 350m), (order.UsedMaterialCost, order.ActualOperatingCost)); // 130 kg × 15; 35 min on the centrifugals at 600/h

        // Stopped: no time; resumed, then closed short. A started order is closed, never cancelled.
        await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/stop"), null, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await floor.PostAsJsonAsync(U($"/api/manufacturing/job-cards/{order.JobCards[0].Id}/time-logs"),
            new { @operator = "Almaz", from = shift, to = shift.AddMinutes(60), completedQty = 10m }, Ct)).StatusCode);
        await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/resume"), null, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/cancel"), null, Ct)).StatusCode);
        Assert.Equal("Completed", (await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/close"), null, Ct))).State);

        // An order with nothing done on it can be cancelled; its job cards go with it.
        var spare = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), new { companyId = id, bomId = bom.Id, quantity = 10m, plannedStart = "2026-11-21" }, Ct));
        await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{spare.Id}/submit"), null, Ct));
        spare = await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{spare.Id}/cancel"), null, Ct));
        Assert.All(spare.JobCards, c => Assert.Equal("Cancelled", c.Status));
        Assert.Equal(HttpStatusCode.Forbidden, (await floor.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/stop"), null, Ct)).StatusCode);
    }
}
