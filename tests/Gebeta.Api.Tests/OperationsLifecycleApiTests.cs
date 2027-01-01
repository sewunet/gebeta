using System.Net;
using System.Net.Http.Json;
using Gebeta.Assets.Contracts;
using Gebeta.Cash.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The document life cycle in Manufacturing, Assets and Cash (step 137): work orders, assets and petty cash requests.</summary>
public class OperationsLifecycleApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Work_orders_assets_and_petty_cash_requests_are_edited_deleted_cancelled_and_amended()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var id = (await admin.NewCompanyAsync("Operations Life", Ct)).Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        Task<HttpResponseMessage> Post(string path) => admin.PostAsync(U(path), null, Ct);
        async Task Deleted(string path) => Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U(path), Ct)).StatusCode);

        // Work order: a draft is changed or deleted; a released one is cancelled (its job cards too) and amended with the next number.
        var shirt = await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "SHIRT", name = "Shirt", uom = "pcs", isStockItem = false }, Ct));
        var cloth = await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "CLOTH", name = "Cloth", uom = "m", isStockItem = false }, Ct));
        var line = await OkAsync<WorkstationDto>(admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new { companyId = id, code = "SEW", name = "Sewing line", machines = 1 }, Ct));
        var bom = await OkAsync<BomDto>(admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = shirt.Id, quantity = 1m, materials = new[] { new { itemId = cloth.Id, qty = 1.5m, rate = (decimal?)80m } },
            operations = new[] { new { sequence = 10, name = "Sewing", workstationId = line.Id, minutes = 6m } },
        }, Ct));
        await OkAsync<BomDto>(Post($"/api/manufacturing/boms/{bom.Id}/submit"));
        object Order(decimal quantity, Guid? amendedFromId = null) => new { companyId = id, bomId = bom.Id, quantity, plannedStart = "2026-11-16", amendedFromId };
        var scrap = await OkAsync<WorkOrderDto>(admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), Order(10m), Ct));
        await Deleted($"/api/manufacturing/work-orders/{scrap.Id}");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U($"/api/manufacturing/work-orders/{scrap.Id}"), Ct)).StatusCode);
        var order = await OkAsync<WorkOrderDto>(admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), Order(100m), Ct));
        order = await OkAsync<WorkOrderDto>(admin.PutAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}"), new { quantity = 120m, plannedStart = "2026-11-17" }, Ct));
        Assert.Equal(120m, order.Quantity);
        order = await OkAsync<WorkOrderDto>(Post($"/api/manufacturing/work-orders/{order.Id}/submit"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync(U($"/api/manufacturing/work-orders/{order.Id}"), Ct)).StatusCode);
        order = await OkAsync<WorkOrderDto>(Post($"/api/manufacturing/work-orders/{order.Id}/cancel"));
        Assert.All(order.JobCards, c => Assert.Equal("Cancelled", c.Status));
        var reorder = await OkAsync<WorkOrderDto>(admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), Order(150m, order.Id), Ct));
        Assert.Equal((order.Number, "Draft"), (reorder.AmendedFromNumber, reorder.Status));
        Assert.NotEqual(order.Number, reorder.Number);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), Order(150m, order.Id), Ct)).StatusCode);
        var listed = await OkAsync<List<WorkOrderDto>>(admin.GetAsync(U($"/api/manufacturing/work-orders?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct));
        Assert.Equal(reorder.Number, listed.Single(o => o.Id == order.Id).AmendedByNumber);

        // Asset: a draft is corrected (it keeps its number) or deleted; a registered asset is cancelled and registered again from it.
        var category = await OkAsync<AssetCategoryDto>(admin.PostAsJsonAsync(U("/api/assets/categories"), new
        {
            companyId = id, category = new { code = "veh", name = "Vehicles", method = "StraightLine", usefulLifeMonths = 60, taxClass = "OtherBusinessAssets" },
        }, Ct));
        object Asset(string description, decimal cost, Guid? amendedFromId = null) => new
        {
            companyId = id, description, categoryId = category.Id, availableForUse = "2026-07-08", cost, residualValue = 0m, openingAccumulatedDepreciation = 0m, amendedFromId,
        };
        var mistake = await OkAsync<AssetDto>(admin.PostAsJsonAsync(U("/api/assets/assets"), Asset("Wrong entry", 1_000m), Ct));
        await Deleted($"/api/assets/assets/{mistake.Id}");
        var truck = await OkAsync<AssetDto>(admin.PostAsJsonAsync(U("/api/assets/assets"), Asset("Isuzu truck", 2_000_000m), Ct));
        var fixedTruck = await OkAsync<AssetDto>(admin.PutAsJsonAsync(U($"/api/assets/assets/{truck.Id}"), Asset("Isuzu FSR truck", 2_100_000m), Ct));
        Assert.Equal((truck.Number, "Isuzu FSR truck", 2_100_000m), (fixedTruck.Number, fixedTruck.Description, fixedTruck.Cost));
        await OkAsync<AssetDto>(Post($"/api/assets/assets/{truck.Id}/submit"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/assets/assets/{truck.Id}"), Asset("Late change", 1m), Ct)).StatusCode);
        await OkAsync<AssetDto>(Post($"/api/assets/assets/{truck.Id}/cancel"));
        var again = await OkAsync<AssetDto>(admin.PostAsJsonAsync(U("/api/assets/assets"), Asset("Isuzu FSR truck", 2_150_000m, truck.Id), Ct));
        Assert.Equal((truck.Number, "Draft"), (again.AmendedFromNumber, again.Status));
        Assert.Equal(again.Number, (await OkAsync<AssetDto>(admin.GetAsync(U($"/api/assets/assets/{truck.Id}"), Ct))).AmendedByNumber);

        // Petty cash request: a pending request is cancelled and asked again; a paid one is not cancelled and the answer says why.
        var petty = await OkAsync<CashierDto>(admin.PostAsJsonAsync(U("/api/cash/cashiers"), new { companyId = id, code = "PETTY", name = "Petty Cash Office", type = "PettyCashier" }, Ct));
        var asked = await OkAsync<PettyCashRequestDto>(admin.PostAsJsonAsync(U("/api/cash/petty-cash-requests"), new { cashierId = petty.Id, amount = 3_000m, remarks = "Float" }, Ct));
        Assert.Equal("Pending", asked.Status);
        asked = await OkAsync<PettyCashRequestDto>(Post($"/api/cash/petty-cash-requests/{asked.Id}/cancel"));
        Assert.Equal("Cancelled", asked.Status);
        var reasked = await OkAsync<PettyCashRequestDto>(admin.PostAsJsonAsync(U("/api/cash/petty-cash-requests"),
            new { cashierId = petty.Id, amount = 2_500m, remarks = "Float", amendedFromId = asked.Id }, Ct));
        Assert.Equal((asked.Number, "Pending"), (reasked.AmendedFromNumber, reasked.Status));
        Assert.NotEqual(asked.Number, reasked.Number);
        await OkAsync<PettyCashRequestDto>(admin.PostAsJsonAsync(U($"/api/cash/petty-cash-requests/{reasked.Id}/approve"), new { fundingFrom = "SourceAccount", sourceAccountCode = "1120" }, Ct));
        var refused = await admin.PostAsync(U($"/api/cash/petty-cash-requests/{reasked.Id}/cancel"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("cash transfer", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var requests = await OkAsync<List<PettyCashRequestDto>>(admin.GetAsync(U($"/api/cash/petty-cash-requests?companyId={id}"), Ct));
        Assert.Equal(reasked.Number, requests.Single(r => r.Id == asked.Id).AmendedByNumber);
    }
}
