using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The document life cycle in Stock (step 137): entries, landed costs, material requests, supply plans and transfer receipts.</summary>
public class StockLifecycleApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string> RefusedAsync(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task Stock_documents_are_edited_deleted_cancelled_and_amended()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Stock Life", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        async Task<ItemDto> Item(string code) => await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company, code, name = code, uom = "bag", isStockItem = true }, Ct));
        async Task<WarehouseDto> Store(string code, bool isTransit = false) =>
            await OkAsync<WarehouseDto>(admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company, code, name = code, isTransit }, Ct));
        var flour = await Item("FLOUR");
        var (main, shop, road) = (await Store("MAIN"), await Store("SHOP"), await Store("ROAD", isTransit: true));
        Task<HttpResponseMessage> Post(string path) => admin.PostAsync(U(path), null, Ct);

        // Stock entry: a draft receipt edited (same number), another deleted; posted, cancelled and amended under the next number.
        object Receipt(decimal qty, Guid? amendedFromId = null) => new
        {
            companyId = company, purpose = "Receipt", postingDate = "2026-11-02", remark = "From the mill", amendedFromId,
            lines = new[] { new { itemId = flour.Id, qty, rate = 2_000m, targetWarehouseId = main.Id } },
        };
        var receipt = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), Receipt(100m), Ct));
        var edited = await OkAsync<StockEntryDto>(admin.PutAsJsonAsync(U($"/api/stock/entries/{receipt.Id}"), Receipt(120m), Ct));
        Assert.Equal((receipt.Number, 120m), (edited.Number, edited.Lines[0].Qty));
        var unwanted = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), Receipt(1m), Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/stock/entries/{unwanted.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U($"/api/stock/entries/{unwanted.Id}"), Ct)).StatusCode);
        await OkAsync<StockEntryDto>(Post($"/api/stock/entries/{receipt.Id}/submit"));
        Assert.Contains("only a draft is edited", await RefusedAsync(admin.PutAsJsonAsync(U($"/api/stock/entries/{receipt.Id}"), Receipt(130m), Ct)), StringComparison.Ordinal);
        Assert.Contains("Cancel it instead", await RefusedAsync(admin.DeleteAsync(U($"/api/stock/entries/{receipt.Id}"), Ct)), StringComparison.Ordinal);
        Assert.Contains("Only a cancelled", await RefusedAsync(admin.PostAsJsonAsync(U("/api/stock/entries"), Receipt(110m, receipt.Id), Ct)), StringComparison.Ordinal);
        await OkAsync<StockEntryDto>(Post($"/api/stock/entries/{receipt.Id}/cancel"));
        var amended = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), Receipt(110m, receipt.Id), Ct));
        Assert.Equal((receipt.Id, receipt.Number, "Draft"), (amended.AmendedFromId, amended.AmendedFromNumber, amended.Status));
        Assert.NotEqual(receipt.Number, amended.Number);
        Assert.Contains("already replaced by", await RefusedAsync(admin.PostAsJsonAsync(U("/api/stock/entries"), Receipt(110m, receipt.Id), Ct)), StringComparison.Ordinal);
        var entries = (await admin.GetFromJsonAsync<List<StockEntryDto>>(U($"/api/stock/entries?companyId={company}&from=2026-11-01&to=2026-11-30"), Ct))!;
        Assert.Equal(amended.Number, entries.Single(e => e.Id == receipt.Id).AmendedByNumber);
        var posted = await OkAsync<StockEntryDto>(Post($"/api/stock/entries/{amended.Id}/submit"));

        // Landed cost on the posted receipt: a draft edited, then posted, cancelled and amended.
        object Cost(decimal freight, Guid? amendedFromId = null) => new
        {
            receiptId = posted.Id, postingDate = "2026-11-03", remark = "Freight Adama", amendedFromId,
            charges = new[] { new { description = "Freight", amount = freight, basis = "Value" } },
        };
        var cost = await OkAsync<LandedCostDto>(admin.PostAsJsonAsync(U("/api/stock/landed-costs"), Cost(3_000m), Ct));
        Assert.Equal(3_300m, (await OkAsync<LandedCostDto>(admin.PutAsJsonAsync(U($"/api/stock/landed-costs/{cost.Id}"), Cost(3_300m), Ct))).TotalCharges);
        await OkAsync<LandedCostDto>(Post($"/api/stock/landed-costs/{cost.Id}/submit"));
        await OkAsync<LandedCostDto>(Post($"/api/stock/landed-costs/{cost.Id}/cancel"));
        var recosted = await OkAsync<LandedCostDto>(admin.PostAsJsonAsync(U("/api/stock/landed-costs"), Cost(3_500m, cost.Id), Ct));
        Assert.Equal(cost.Number, recosted.AmendedFromNumber);
        Assert.Equal(recosted.Number, (await admin.GetFromJsonAsync<List<LandedCostDto>>(U($"/api/stock/landed-costs?receiptId={posted.Id}"), Ct))!.Single(c => c.Id == cost.Id).AmendedByNumber);

        // Material request: a draft edited; sent, rejected, cancelled and asked again under a new number.
        object Request(decimal qty, Guid? amendedFromId = null) => new
        {
            companyId = company, type = "Issue", date = "2026-11-04", department = "Bakery", warehouseId = main.Id, amendedFromId,
            lines = new[] { new { itemId = flour.Id, qty } },
        };
        var request = await OkAsync<MaterialRequestDto>(admin.PostAsJsonAsync(U("/api/stock/material-requests"), Request(10m), Ct));
        Assert.Equal(12m, (await OkAsync<MaterialRequestDto>(admin.PutAsJsonAsync(U($"/api/stock/material-requests/{request.Id}"), Request(12m), Ct))).Lines[0].Qty);
        await OkAsync<MaterialRequestDto>(Post($"/api/stock/material-requests/{request.Id}/submit"));
        await OkAsync<MaterialRequestDto>(admin.PostAsJsonAsync(U($"/api/stock/material-requests/{request.Id}/reject"), new { reason = "Ask for a week, not a month" }, Ct));
        await OkAsync<MaterialRequestDto>(Post($"/api/stock/material-requests/{request.Id}/cancel"));
        var asked = await OkAsync<MaterialRequestDto>(admin.PostAsJsonAsync(U("/api/stock/material-requests"), Request(5m, request.Id), Ct));
        Assert.Equal((request.Number, "Draft"), (asked.AmendedFromNumber, asked.State));
        Assert.Equal(asked.Number, (await OkAsync<MaterialRequestDto>(admin.GetAsync(U($"/api/stock/material-requests/{request.Id}"), Ct))).AmendedByNumber);

        // Supply plan: one live plan a department a year. The draft is edited (it does not clash with itself); approved, cancelled and revised.
        object Plan(string department, decimal qty, Guid? amendedFromId = null) => new
        {
            companyId = company, date = "2026-11-20", inYear = "2027-07-20", department, amendedFromId,
            lines = new[] { new { itemId = flour.Id, qty, estimatedRate = 2_000m } },
        };
        var plan = await OkAsync<SupplyPlanDto>(admin.PostAsJsonAsync(U("/api/stock/supply-plans"), Plan("Bakery", 500m), Ct));
        Assert.Equal(600m, (await OkAsync<SupplyPlanDto>(admin.PutAsJsonAsync(U($"/api/stock/supply-plans/{plan.Id}"), Plan("Bakery", 600m), Ct))).Lines[0].Qty);
        var other = await OkAsync<SupplyPlanDto>(admin.PostAsJsonAsync(U("/api/stock/supply-plans"), Plan("Kitchen", 50m), Ct));
        Assert.Contains("already has a plan", await RefusedAsync(admin.PutAsJsonAsync(U($"/api/stock/supply-plans/{other.Id}"), Plan("Bakery", 50m), Ct)), StringComparison.Ordinal);
        await OkAsync<SupplyPlanDto>(Post($"/api/stock/supply-plans/{plan.Id}/submit"));
        await OkAsync<SupplyPlanDto>(Post($"/api/stock/supply-plans/{plan.Id}/cancel"));
        var revised = await OkAsync<SupplyPlanDto>(admin.PostAsJsonAsync(U("/api/stock/supply-plans"), Plan("Bakery", 650m, plan.Id), Ct));
        Assert.Equal(plan.Number, revised.AmendedFromNumber);
        Assert.Equal(revised.Number, (await admin.GetFromJsonAsync<List<SupplyPlanDto>>(U($"/api/stock/supply-plans?companyId={company}"), Ct))!.Single(p => p.Id == plan.Id).AmendedByNumber);

        // Transfer receipt: received and posted, cancelled (the goods are back on the road), and received again under a new number.
        var dispatch = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = company, purpose = "Transfer", postingDate = "2026-11-05",
            lines = new[] { new { itemId = flour.Id, qty = 40m, sourceWarehouseId = main.Id, targetWarehouseId = road.Id, finalWarehouseId = shop.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(Post($"/api/stock/entries/{dispatch.Id}/submit"));
        object Count(decimal received, Guid? amendedFromId = null) => new
        {
            dispatchId = dispatch.Id, date = "2026-11-06", rejectsWarehouseId = (Guid?)null, writeOffAccountCode = "5100", remark = (string?)null, amendedFromId,
            lines = new[] { new { lineIndex = 0, receivedQty = received, rejectedQty = 40m - received, reason = received < 40m ? "Damaged" : null, remark = (string?)null } },
        };
        var counted = await OkAsync<TransferReceiptDto>(admin.PostAsJsonAsync(U("/api/stock/transfer-receipts"), Count(40m), Ct));
        Assert.Equal(2m, (await OkAsync<TransferReceiptDto>(admin.PutAsJsonAsync(U($"/api/stock/transfer-receipts/{counted.Id}"), Count(38m), Ct))).TotalRejected);
        await OkAsync<TransferReceiptDto>(Post($"/api/stock/transfer-receipts/{counted.Id}/submit"));
        await OkAsync<TransferReceiptDto>(Post($"/api/stock/transfer-receipts/{counted.Id}/cancel"));
        var recount = await OkAsync<TransferReceiptDto>(admin.PostAsJsonAsync(U("/api/stock/transfer-receipts"), Count(39m, counted.Id), Ct));
        Assert.Equal(counted.Number, recount.AmendedFromNumber);
        Assert.Equal("Submitted", (await OkAsync<TransferReceiptDto>(Post($"/api/stock/transfer-receipts/{recount.Id}/submit"))).Status);
        Assert.Equal(recount.Number, (await OkAsync<TransferReceiptDto>(admin.GetAsync(U($"/api/stock/transfer-receipts/{counted.Id}"), Ct))).AmendedByNumber);
    }
}
