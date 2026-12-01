using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Annual supply plans: one per department and fiscal year, measured against the department's approved material requests.</summary>
public class SupplyPlanTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Approved_requests_of_the_department_in_the_year_count_against_its_plan_and_unplanned_items_are_listed()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Planning PLC", abbreviation = "PLN", legalForm = "PrivateLimitedCompany", tin = "0800000991" }, Ct)).Content.ReadFromJsonAsync<CompanyDto>(Ct);
        var id = company!.Id;
        async Task<Guid> Item(string code, string uom) =>
            (await (await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = code, uom, isStockItem = true }, Ct)).Content.ReadFromJsonAsync<ItemDto>(Ct))!.Id;
        var (bearings, grease, belt) = (await Item("BRG-6205", "pcs"), await Item("GRS-EP2", "tin"), await Item("BELT-B52", "pcs"));
        var store = (await (await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "SPARES", name = "Spares" }, Ct))
            .Content.ReadFromJsonAsync<WarehouseDto>(Ct))!.Id;

        async Task<SupplyPlanDto> Ok(HttpResponseMessage response)
        {
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<SupplyPlanDto>(Ct))!;
        }

        // Prepared in Sene 2018 for the year Hamle 2018 – Sene 2019 (FY 2019 E.C.).
        object PlanBody(string department) => new
        {
            companyId = id, date = "2026-06-20", inYear = "2026-07-08", department,
            lines = new object[] { new { itemId = bearings, qty = 24m, estimatedRate = 850m }, new { itemId = grease, qty = 10m, estimatedRate = 1_200.5m } },
        };
        var plan = await Ok(await admin.PostAsJsonAsync(U("/api/stock/supply-plans"), PlanBody("Maintenance"), Ct));
        Assert.Equal(("SPL-2019-00001", "FY 2019 E.C.", new DateOnly(2026, 7, 8), new DateOnly(2027, 7, 7), 32_405m),
            (plan.Number, plan.FiscalYear, plan.YearStart, plan.YearEnd, plan.EstimatedTotal));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/stock/supply-plans"), PlanBody(" maintenance "), Ct)).StatusCode); // one per year
        plan = await Ok(await admin.PostAsync(U($"/api/stock/supply-plans/{plan.Id}/submit"), null, Ct));

        async Task Request(string department, string date, bool approve, params (Guid Item, decimal Qty)[] lines)
        {
            var r = await (await admin.PostAsJsonAsync(U("/api/stock/material-requests"), new
            {
                companyId = id, type = "Issue", date, department, warehouseId = store, lines = lines.Select(l => new { itemId = l.Item, qty = l.Qty }).ToArray(),
            }, Ct)).Content.ReadFromJsonAsync<MaterialRequestDto>(Ct);
            await admin.PostAsync(U($"/api/stock/material-requests/{r!.Id}/submit"), null, Ct);
            if (approve)
            {
                await admin.PostAsync(U($"/api/stock/material-requests/{r.Id}/approve"), null, Ct);
            }
        }

        await Request("Maintenance", "2026-09-10", true, (bearings, 20m), (belt, 2m));
        await Request("MAINTENANCE", "2026-11-16", true, (bearings, 6m), (grease, 3m));
        await Request("Maintenance", "2026-11-17", false, (grease, 5m)); // awaiting approval: not counted
        await Request("Production", "2026-11-17", true, (grease, 4m)); // another department
        await Request("Maintenance", "2026-07-01", true, (bearings, 9m)); // the year before

        plan = (await admin.GetFromJsonAsync<SupplyPlanDto>(U($"/api/stock/supply-plans/{plan.Id}"), Ct))!;
        Assert.Equal([(26m, 0m, true), (3m, 7m, false)], plan.Lines.Select(l => (l.RequestedQty, l.RemainingQty, l.OverPlan)));
        var unplanned = Assert.Single(plan.Unplanned);
        Assert.Equal(("BELT-B52", 2m), (unplanned.ItemCode, unplanned.RequestedQty));

        // Revised: cancel, then a new plan for the same department and year.
        await Ok(await admin.PostAsync(U($"/api/stock/supply-plans/{plan.Id}/cancel"), null, Ct));
        var revised = await Ok(await admin.PostAsJsonAsync(U("/api/stock/supply-plans"), PlanBody("Maintenance"), Ct));
        Assert.Equal("SPL-2019-00002", revised.Number);
        Assert.Equal(2, (await admin.GetFromJsonAsync<List<SupplyPlanDto>>(U($"/api/stock/supply-plans?companyId={id}"), Ct))!.Count);
    }
}
