using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Transfers through transit: dispatch from the factory, the shop counts what arrived, damaged bags kept aside, missing cartons written off.</summary>
public class TransferReceiptApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Goods_wait_in_transit_until_the_receiving_store_counts_them_and_cancelling_the_receipt_puts_them_back()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Transit Foods PLC", abbreviation = "TRF", legalForm = "PrivateLimitedCompany", tin = "0800000171" }, Ct)).Content.ReadFromJsonAsync<CompanyDto>(Ct);
        var id = company!.Id;
        async Task<ItemDto> Item(string code) =>
            (await (await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = code, uom = "bag", isStockItem = true }, Ct)).Content.ReadFromJsonAsync<ItemDto>(Ct))!;
        async Task<WarehouseDto> Store(string code, bool isTransit = false) =>
            (await (await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code, name = code, isTransit }, Ct)).Content.ReadFromJsonAsync<WarehouseDto>(Ct))!;
        var flour = await Item("FLOUR");
        var pasta = await Item("PASTA");
        var (factoryStore, shop, rejects, road) = (await Store("FACT"), await Store("SHOP"), await Store("REJ"), await Store("TRANSIT", isTransit: true));
        Assert.True(road.IsTransit);

        async Task<HttpResponseMessage> Submit(string path) => await admin.PostAsync(U(path), null, Ct);
        async Task<StockEntryDto> Post(object body)
        {
            var created = await admin.PostAsJsonAsync(U("/api/stock/entries"), body, Ct);
            Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
            var response = await Submit($"/api/stock/entries/{(await created.Content.ReadFromJsonAsync<StockEntryDto>(Ct))!.Id}/submit");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<StockEntryDto>(Ct))!;
        }

        async Task<decimal> Qty(ItemDto item, WarehouseDto w) =>
            (await admin.GetFromJsonAsync<StockBalanceDto>(U($"/api/stock/reports/balance?companyId={id}&asOf=2026-11-30"), Ct))!.Rows
            .Where(r => r.ItemId == item.Id && r.WarehouseId == w.Id).Sum(r => r.Qty);

        await Post(new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-02",
            lines = new[] { new { itemId = flour.Id, qty = 200m, rate = 2_000m, targetWarehouseId = factoryStore.Id }, new { itemId = pasta.Id, qty = 80m, rate = 900m, targetWarehouseId = factoryStore.Id } },
        });

        // Nothing goes into a transit warehouse without a destination, nor leaves it except by a transfer receipt.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Transfer", postingDate = "2026-11-05", lines = new[] { new { itemId = flour.Id, qty = 1m, sourceWarehouseId = factoryStore.Id, targetWarehouseId = road.Id } },
        }, Ct)).StatusCode);

        var dispatch = await Post(new
        {
            companyId = id, purpose = "Transfer", postingDate = "2026-11-05", remark = "Truck 3-A12345",
            lines = new[]
            {
                new { itemId = flour.Id, qty = 100m, sourceWarehouseId = factoryStore.Id, targetWarehouseId = road.Id, finalWarehouseId = shop.Id },
                new { itemId = pasta.Id, qty = 50m, sourceWarehouseId = factoryStore.Id, targetWarehouseId = road.Id, finalWarehouseId = shop.Id },
            },
        });
        Assert.True(dispatch.ViaTransit);
        Assert.Equal(("TRANSIT", "SHOP"), (dispatch.Lines[0].TargetWarehouse, dispatch.Lines[0].FinalWarehouse));
        Assert.Equal((100m, 0m), (await Qty(flour, road), await Qty(flour, shop)));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Issue", postingDate = "2026-11-06", lines = new[] { new { itemId = flour.Id, qty = 1m, sourceWarehouseId = road.Id } },
        }, Ct)).StatusCode);
        Assert.Equal(dispatch.Id, Assert.Single((await admin.GetFromJsonAsync<List<StockEntryDto>>(U($"/api/stock/in-transit?companyId={id}"), Ct))!).Id);

        // The shop counts: 3 flour bags torn (kept in rejects), 2 pasta cartons missing (written off against the transporter's account).
        var mismatch = await admin.PostAsJsonAsync(U("/api/stock/transfer-receipts"), new
        {
            dispatchId = dispatch.Id, date = "2026-11-07",
            lines = new[] { new { lineIndex = 0, receivedQty = 96m, rejectedQty = 3m, reason = "Damaged" }, new { lineIndex = 1, receivedQty = 48m, rejectedQty = 2m, reason = "Missing" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        Assert.Contains("100 bag were sent", await mismatch.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        var receipt = await (await admin.PostAsJsonAsync(U("/api/stock/transfer-receipts"), new
        {
            dispatchId = dispatch.Id, date = "2026-11-07", rejectsWarehouseId = rejects.Id, writeOffAccountCode = "1290", remark = "Driver signed for the shortage",
            lines = new[]
            {
                new { lineIndex = 0, receivedQty = 97m, rejectedQty = 3m, reason = (string?)"Damaged", remark = (string?)"Torn bags" },
                new { lineIndex = 1, receivedQty = 48m, rejectedQty = 2m, reason = (string?)"Missing", remark = (string?)null },
            },
        }, Ct)).Content.ReadFromJsonAsync<TransferReceiptDto>(Ct);
        Assert.Equal(("TRR-2019-00001", "Draft", 5m), (receipt!.Number, receipt.Status, receipt.TotalRejected));
        var submitted = await Submit($"/api/stock/transfer-receipts/{receipt.Id}/submit");
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync(Ct));
        receipt = await submitted.Content.ReadFromJsonAsync<TransferReceiptDto>(Ct);
        Assert.Equal("Submitted", receipt!.Status);
        Assert.NotNull(receipt.TransferEntryNumber);
        Assert.NotNull(receipt.WriteOffEntryNumber);
        Assert.Equal((97m, 3m, 0m), (await Qty(flour, shop), await Qty(flour, rejects), await Qty(flour, road)));
        Assert.Equal((48m, 0m), (await Qty(pasta, shop), await Qty(pasta, road)));
        var writeOff = await admin.GetFromJsonAsync<StockEntryDto>(U($"/api/stock/entries/{receipt.WriteOffEntryId}"), Ct);
        Assert.Equal(("Issue", "1290", 1_800m), (writeOff!.Purpose, writeOff.CounterAccountCode, writeOff.TotalValue)); // 2 cartons at 900
        Assert.Empty((await admin.GetFromJsonAsync<List<StockEntryDto>>(U($"/api/stock/in-transit?companyId={id}"), Ct))!);

        // The receipt's own entries, and the dispatch, cannot be cancelled while the receipt stands; cancelling it puts the goods back in transit.
        Assert.Equal(HttpStatusCode.BadRequest, (await Submit($"/api/stock/entries/{receipt.TransferEntryId}/cancel")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Submit($"/api/stock/entries/{dispatch.Id}/cancel")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Submit($"/api/stock/transfer-receipts/{receipt.Id}/cancel")).StatusCode);
        Assert.Equal((0m, 0m, 100m, 50m), (await Qty(flour, shop), await Qty(flour, rejects), await Qty(flour, road), await Qty(pasta, road)));
        Assert.Single((await admin.GetFromJsonAsync<List<StockEntryDto>>(U($"/api/stock/in-transit?companyId={id}"), Ct))!);
        Assert.Equal(HttpStatusCode.OK, (await Submit($"/api/stock/entries/{dispatch.Id}/cancel")).StatusCode);
        Assert.Equal(200m, await Qty(flour, factoryStore));
    }
}
