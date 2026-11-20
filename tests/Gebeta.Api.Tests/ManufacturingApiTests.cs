using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Workstations and bills of materials, costed through sub-assemblies and stock valuation (docs/modules/manufacturing.md).</summary>
public class ManufacturingApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_sugar_bom_costs_cane_through_the_juice_bom_takes_lime_at_its_stock_value_and_credits_molasses()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Sugar Factory", Ct);
        var id = company.Id;
        async Task<ItemDto> Item(string code, string name, string uom) =>
            await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name, uom, isStockItem = true }, Ct));
        var cane = await Item("CANE", "Sugar cane", "t");
        var juice = await Item("JUICE", "Mixed juice", "m3");
        var sugar = await Item("SUGAR", "White sugar", "qt");
        var lime = await Item("LIME", "Burnt lime", "kg");
        var molasses = await Item("MOL", "Molasses", "qt");
        var cake = await Item("CAKE", "Filter cake", "t");

        // Workstations: the mill's hourly rate from electricity (EEU tariff), operators and depreciation; the pan at a flat 900 an hour.
        var mill = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new
        {
            companyId = id, code = "MILL", name = "Mill tandem", machines = 2,
            components = new object[]
            {
                new { name = "Electricity", kind = "Electricity", quantityPerHour = 250m, rate = 1.25m, unit = "kWh" },
                new { name = "Operators", kind = "Labour", quantityPerHour = 3m, rate = 60m, unit = "person" },
                new { name = "Depreciation", kind = "Depreciation", quantityPerHour = 1m, rate = 400m },
            },
        }, Ct));
        Assert.Equal(892.50m, mill.HourRate);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new { companyId = id, code = "mill", name = "Again", machines = 1 }, Ct)).StatusCode);
        var pan = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new
        {
            companyId = id, code = "PAN", name = "Vacuum pan", machines = 1, components = new[] { new { name = "All in", kind = "Other", quantityPerHour = 1m, rate = 900m } },
        }, Ct));

        // Lime is in stock at 18 a kg; the BOM's estimate of 15 gives way to it.
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "STORE", name = "Store" }, Ct));
        var receipt = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-02", lines = new[] { new { itemId = lime.Id, qty = 1_000m, rate = 18m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));

        // Juice: 12 t of cane at 600 and 30 minutes on the mill for 10 m3, filter cake as scrap.
        var juiceBom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = juice.Id, quantity = 10m,
            materials = new[] { new { itemId = cane.Id, qty = 12m, rate = (decimal?)600m } },
            operations = new[] { new { sequence = 10, name = "Milling", workstationId = mill.Id, minutes = 30m } },
            outputs = new[] { new { itemId = cake.Id, qty = 0.5m, kind = "Scrap", rate = 0m } },
        }, Ct));
        Assert.Equal(("BOM-JUICE-001", "Draft", false), (juiceBom.Name, juiceBom.Status, juiceBom.IsDefault));
        juiceBom = await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{juiceBom.Id}/submit"), null, Ct));
        Assert.True(juiceBom.IsDefault); // the item's first submitted BOM
        Assert.Equal((7_646.25m, 764.625m), (juiceBom.TotalCost, juiceBom.UnitCost)); // 7,200 + 30 min × 892.50/h

        var sugarBom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = sugar.Id, quantity = 10m,
            materials = new[] { new { itemId = juice.Id, qty = 10m, rate = (decimal?)null }, new { itemId = lime.Id, qty = 20m, rate = (decimal?)15m } },
            operations = new[] { new { sequence = 10, name = "Boiling", workstationId = pan.Id, minutes = 60m } },
            outputs = new[] { new { itemId = molasses.Id, qty = 3m, kind = "ByProduct", rate = 500m } },
        }, Ct));
        Assert.Equal(("SubAssembly", 7_646.25m, juiceBom.Id), (sugarBom.Materials[0].Source, sugarBom.Materials[0].Amount, sugarBom.Materials[0].SubBomId));
        Assert.Equal(("Valuation", 18m), (sugarBom.Materials[1].Source, sugarBom.Materials[1].Rate));
        Assert.Equal((900m, 1_500m, 7_406.25m, 740.625m), (sugarBom.OperatingCost, sugarBom.OutputCredit, sugarBom.TotalCost, sugarBom.UnitCost));
        sugarBom = await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{sugarBom.Id}/submit"), null, Ct));

        // A submitted BOM is locked; a new version is a draft copy, and becomes the default only when made so.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/manufacturing/boms/{juiceBom.Id}"), new
        {
            companyId = id, itemId = juice.Id, quantity = 5m, materials = new[] { new { itemId = cane.Id, qty = 6m } },
        }, Ct)).StatusCode);
        var v2 = await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{juiceBom.Id}/new-version"), null, Ct));
        Assert.Equal(("BOM-JUICE-002", "Draft"), (v2.Name, v2.Status));
        await OkAsync<BomDto>(await admin.PutAsJsonAsync(U($"/api/manufacturing/boms/{v2.Id}"), new
        {
            companyId = id, itemId = juice.Id, quantity = 10m,
            materials = new[] { new { itemId = cane.Id, qty = 11m, rate = (decimal?)600m } },
            operations = new[] { new { sequence = 10, name = "Milling", workstationId = mill.Id, minutes = 30m } },
        }, Ct));
        v2 = await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{v2.Id}/submit"), null, Ct));
        Assert.False(v2.IsDefault);
        await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{v2.Id}/make-default"), null, Ct));
        var juiceBoms = await admin.GetFromJsonAsync<List<BomDto>>(U($"/api/manufacturing/boms?companyId={id}&itemId={juice.Id}"), Ct);
        Assert.Equal([("BOM-JUICE-002", true), ("BOM-JUICE-001", false)], juiceBoms!.Select(b => (b.Name, b.IsDefault)));
        var sugarNow = await admin.GetFromJsonAsync<BomDto>(U($"/api/manufacturing/boms/{sugarBom.Id}"), Ct);
        Assert.Equal(7_046.25m, sugarNow!.Materials[0].Amount); // the sugar BOM now costs juice by the new default: 6,600 + 446.25

        // A juice BOM that contains sugar would contain itself through the sugar BOM: refused on submit.
        var loop = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = juice.Id, quantity = 1m, materials = new[] { new { itemId = sugar.Id, qty = 1m } },
        }, Ct));
        Assert.NotNull(loop.CostProblem);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/manufacturing/boms/{loop.Id}/submit"), null, Ct)).StatusCode);

        // Reading needs only the read right; changing needs more.
        var (reader, _, _) = await factory.UserWithAsync(admin, "bom.reader", id, ManufacturingPermissions.BomsRead, ManufacturingPermissions.WorkstationsRead);
        using var readerClient = reader;
        Assert.Equal(HttpStatusCode.OK, (await readerClient.GetAsync(U($"/api/manufacturing/boms?companyId={id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.PostAsync(U($"/api/manufacturing/boms/{loop.Id}/submit"), null, Ct)).StatusCode);
    }
}
