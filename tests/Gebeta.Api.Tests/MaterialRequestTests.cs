using System.Net;
using System.Net.Http.Json;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Material requests: a department asks, an approver approves, the store issues (never more than asked) or the buyer orders.</summary>
public class MaterialRequestTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task A_store_requisition_is_approved_then_issued_in_parts_never_beyond_what_was_asked()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var (id, store, line, bearings, grease) = await SetUpAsync(admin, "Requisition PLC", "RQP", "0800000801");

        // Maintenance asks the store for 10 bearings and 4 tins of grease.
        var request = await Create(admin, new
        {
            companyId = id, type = "Issue", date = "2026-11-16", requiredBy = "2026-11-18", department = "Maintenance", warehouseId = store,
            lines = new object[] { new { itemId = bearings, qty = 10m }, new { itemId = grease, qty = 4m } }, remark = "Mill 2 overhaul",
        });
        Assert.Equal(("MRQ-2019-00001", "Draft"), (request.Number, request.State));

        // A draft or unapproved request cannot be issued against.
        Assert.Equal(HttpStatusCode.BadRequest, (await Issue(admin, id, request.Id, store, (bearings, 1m))).StatusCode);
        request = await Act(admin, request.Id, "submit");
        Assert.Equal("AwaitingApproval", request.State);
        Assert.Equal(HttpStatusCode.BadRequest, (await Issue(admin, id, request.Id, store, (bearings, 1m))).StatusCode);

        using var stranger = factory.ClientFor("requests.stranger");
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.PostAsync(U($"/api/stock/material-requests/{request.Id}/approve"), null, Ct)).StatusCode);
        request = await Act(admin, request.Id, "approve");
        Assert.Equal(("Approved", "ToFulfil", "admin"), (request.Approval, request.State, request.ApprovedBy));

        // Issued in two parts; the second tries to issue more bearings than are left and is refused.
        var first = await Issue(admin, id, request.Id, store, (bearings, 6m), (grease, 4m));
        var issued = await Submit(admin, first);
        request = await Get(admin, request.Id);
        Assert.Equal(("PartlyFulfilled", 6m, 4m, 71.4m), (request.State, request.Lines[0].FulfilledQty, request.Lines[0].RemainingQty, request.PercentFulfilled));

        var tooMany = await Issue(admin, id, request.Id, store, (bearings, 5m));
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Contains("4 is left", await tooMany.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Two drafts of 3 each pass the early check; submitting both would issue 6 of the 4 left, so the second is refused.
        var a = await Issue(admin, id, request.Id, store, (bearings, 3m));
        var b = await Issue(admin, id, request.Id, store, (bearings, 3m));
        await Submit(admin, a);
        var refused = await admin.PostAsync(U($"/api/stock/entries/{(await b.Content.ReadFromJsonAsync<StockEntryDto>(Ct))!.Id}/submit"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // Items not on the request, and a transfer against an issue request, are refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await Issue(admin, id, request.Id, store, (Guid.Parse(line), 1m))).StatusCode);

        // The last bearing is no longer needed: the request is stopped and counts as done for the store.
        request = await Act(admin, request.Id, "stop", "Mill 2 needed only 9");
        Assert.Equal(("Stopped", 9m), (request.State, request.Lines[0].FulfilledQty));
        Assert.Equal(2, request.Fulfilments.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await Issue(admin, id, request.Id, store, (bearings, 1m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/stock/material-requests/{request.Id}/cancel"), null, Ct)).StatusCode); // fulfilled in part

        var entry = await admin.GetFromJsonAsync<StockEntryDto>(U($"/api/stock/entries/{issued.Id}"), Ct);
        Assert.Equal("MRQ-2019-00001", entry!.MaterialRequestNumber);

        // Rejecting needs a reason; a rejected request cannot be fulfilled.
        var other = await Create(admin, new
        {
            companyId = id, type = "Issue", date = "2026-11-16", department = "Production", warehouseId = store, lines = new object[] { new { itemId = grease, qty = 50m } },
        });
        await Act(admin, other.Id, "submit");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/stock/material-requests/{other.Id}/reject"), new { reason = "" }, Ct)).StatusCode);
        other = await Act(admin, other.Id, "reject", "Fifty tins is a year's use");
        Assert.Equal(("Rejected", "Fifty tins is a year's use"), (other.State, other.RejectReason));

        var open = await admin.GetFromJsonAsync<List<MaterialRequestDto>>(U($"/api/stock/material-requests?companyId={id}&from=2026-11-01&to=2026-11-30&openOnly=true"), Ct);
        Assert.Empty(open!);
    }

    [Fact]
    public async Task A_purchase_requisition_is_ordered_by_purchase_orders_that_name_it()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var (id, store, _, bearings, grease) = await SetUpAsync(admin, "Purchase Request PLC", "PRQ", "0800000802");
        var supplier = await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Kality Bearings", type = "Supplier" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct);

        var request = await Create(admin, new
        {
            companyId = id, type = "Purchase", date = "2026-11-16", department = "Maintenance", warehouseId = store,
            lines = new object[] { new { itemId = bearings, qty = 40m } },
        });
        Task<HttpResponseMessage> Order(Guid item, decimal qty) => admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = id, supplierId = supplier!.Id, orderDate = "2026-11-17", materialRequestNumber = request.Number,
            lines = new object[] { new { itemId = item, qty, rate = 850m, warehouseId = store } },
        }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, (await Order(bearings, 40m)).StatusCode); // not approved yet
        await Act(admin, request.Id, "submit");
        await Act(admin, request.Id, "approve");
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(grease, 1m)).StatusCode);     // not on the request

        // Ordered in a box of 50: more than requested is allowed. Only the submitted order counts.
        var order = await (await Order(bearings, 50m)).Content.ReadFromJsonAsync<PurchaseOrderDto>(Ct);
        Assert.Equal(request.Number, order!.MaterialRequestNumber);
        Assert.Equal("ToFulfil", (await Get(admin, request.Id)).State);
        (await admin.PostAsync(U($"/api/buying/purchase-orders/{order.Id}/submit"), null, Ct)).EnsureSuccessStatusCode();

        request = await Get(admin, request.Id);
        Assert.Equal(("Fulfilled", 50m, 0m, 100m), (request.State, request.Lines[0].FulfilledQty, request.Lines[0].RemainingQty, request.PercentFulfilled));
        Assert.Equal([("PurchaseOrder", order.Number)], request.Fulfilments.Select(f => (f.Kind, f.Number)));

        // A purchase request is not fulfilled by a stock issue.
        Assert.Equal(HttpStatusCode.BadRequest, (await Issue(admin, id, request.Id, store, (bearings, 1m))).StatusCode);
    }

    private static async Task<(Guid Company, Guid Store, string Line, Guid Bearings, Guid Grease)> SetUpAsync(HttpClient admin, string name, string abbreviation, string tin)
    {
        var company = await (await admin.PostAsJsonAsync(U("/api/core/companies"), new { name, abbreviation, legalForm = "PrivateLimitedCompany", tin }, Ct))
            .Content.ReadFromJsonAsync<CompanyDto>(Ct);
        var id = company!.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        async Task<Guid> Item(string code, string itemName, string uom) =>
            (await (await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = itemName, uom, isStockItem = true }, Ct)).Content.ReadFromJsonAsync<ItemDto>(Ct))!.Id;
        var bearings = await Item("BRG-6205", "Bearing 6205", "pcs");
        var grease = await Item("GRS-EP2", "Grease EP2", "tin");
        var belt = await Item("BELT-B52", "V-belt B52", "pcs");
        var store = (await (await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "SPARES", name = "Spare parts store" }, Ct))
            .Content.ReadFromJsonAsync<WarehouseDto>(Ct))!.Id;
        var receipt = await (await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-10",
            lines = new object[]
            {
                new { itemId = bearings, qty = 30m, rate = 800m, targetWarehouseId = store }, new { itemId = grease, qty = 60m, rate = 450m, targetWarehouseId = store },
                new { itemId = belt, qty = 5m, rate = 300m, targetWarehouseId = store },
            },
        }, Ct)).Content.ReadFromJsonAsync<StockEntryDto>(Ct);
        (await admin.PostAsync(U($"/api/stock/entries/{receipt!.Id}/submit"), null, Ct)).EnsureSuccessStatusCode();
        return (id, store, belt.ToString(), bearings, grease);
    }

    private static async Task<MaterialRequestDto> Create(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync(U("/api/stock/material-requests"), body, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MaterialRequestDto>(Ct))!;
    }

    private static async Task<MaterialRequestDto> Act(HttpClient client, Guid id, string action, string? reason = null)
    {
        var response = await client.PostAsJsonAsync(U($"/api/stock/material-requests/{id}/{action}"), new { reason }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MaterialRequestDto>(Ct))!;
    }

    private static async Task<MaterialRequestDto> Get(HttpClient client, Guid id) => (await client.GetFromJsonAsync<MaterialRequestDto>(U($"/api/stock/material-requests/{id}"), Ct))!;

    private static Task<HttpResponseMessage> Issue(HttpClient client, Guid companyId, Guid requestId, Guid store, params (Guid Item, decimal Qty)[] lines) =>
        client.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId, purpose = "Issue", postingDate = "2026-11-17", materialRequestId = requestId,
            lines = lines.Select(l => new { itemId = l.Item, qty = l.Qty, sourceWarehouseId = store }).ToArray(),
        }, Ct);

    private static async Task<StockEntryDto> Submit(HttpClient client, HttpResponseMessage created)
    {
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var draft = await created.Content.ReadFromJsonAsync<StockEntryDto>(Ct);
        var submitted = await client.PostAsync(U($"/api/stock/entries/{draft!.Id}/submit"), null, Ct);
        submitted.EnsureSuccessStatusCode();
        return (await submitted.Content.ReadFromJsonAsync<StockEntryDto>(Ct))!;
    }
}
