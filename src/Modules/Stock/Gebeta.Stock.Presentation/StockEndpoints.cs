using Gebeta.Application;
using Gebeta.Modularity;
using Gebeta.Stock.Application;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Stock.Presentation;

public static class StockEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var st = endpoints.MapGroup("/api/stock").WithTags("Stock");

        st.MapGet("/warehouses", async (Guid companyId, IQueryHandler<ListWarehousesQuery, IReadOnlyList<WarehouseDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListWarehousesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListWarehouses").RequirePermission(StockPermissions.WarehousesRead);
        st.MapPost("/warehouses", async (CreateWarehouseCommand command, ICommandHandler<CreateWarehouseCommand, WarehouseDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateWarehouse").RequirePermission(StockPermissions.WarehousesCreate);

        st.MapGet("/items/{itemId:guid}/settings", async (Guid itemId, IQueryHandler<GetItemStockSettingQuery, ItemStockSettingDto> h, CancellationToken ct) =>
                (await h.Handle(new GetItemStockSettingQuery(itemId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetItemStockSetting").RequirePermission(StockPermissions.WarehousesRead);
        st.MapPut("/items/{itemId:guid}/settings", async (Guid itemId, ValuationBody body, ICommandHandler<SetItemValuationCommand, ItemStockSettingDto> h, CancellationToken ct) =>
                (await h.Handle(new SetItemValuationCommand(itemId, body.Method), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetItemValuation").RequirePermission(StockPermissions.WarehousesEdit);

        st.MapGet("/items/{itemId:guid}/reorder-levels", async (Guid itemId, IQueryHandler<GetReorderLevelsQuery, IReadOnlyList<ReorderLevelDto>> h, CancellationToken ct) =>
                (await h.Handle(new GetReorderLevelsQuery(itemId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetReorderLevels").RequirePermission(StockPermissions.WarehousesRead);
        st.MapPut("/items/{itemId:guid}/reorder-levels", async (Guid itemId, ReorderLevelsBody body, ICommandHandler<SetReorderLevelsCommand, IReadOnlyList<ReorderLevelDto>> h,
                CancellationToken ct) =>
                (await h.Handle(new SetReorderLevelsCommand(itemId, body.Levels ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetReorderLevels").RequirePermission(StockPermissions.WarehousesEdit);

        // Batches of an item: what each holds where, stock in no batch yet, assigning it, correcting dates.
        st.MapGet("/items/{itemId:guid}/batches", async (Guid itemId, IQueryHandler<ItemBatchesQuery, ItemBatchesDto> h, CancellationToken ct) =>
                (await h.Handle(new ItemBatchesQuery(itemId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetItemBatches").RequirePermission(StockPermissions.EntriesRead);
        st.MapPost("/items/{itemId:guid}/batches/assign", async (Guid itemId, AssignBatchBody body, ICommandHandler<AssignBatchCommand, ItemBatchesDto> h, CancellationToken ct) =>
                (await h.Handle(new AssignBatchCommand(itemId, body.WarehouseId, body.Number ?? string.Empty, body.Qty, body.Expiry, body.MadeOn), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AssignBatch").RequirePermission(StockPermissions.EntriesSubmit);
        st.MapPut("/batches/{id:guid}", async (Guid id, BatchDatesBody body, ICommandHandler<SetBatchDatesCommand, ItemBatchesDto> h, CancellationToken ct) =>
                (await h.Handle(new SetBatchDatesCommand(id, body.Expiry, body.MadeOn), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetBatchDates").RequirePermission(StockPermissions.EntriesSubmit);

        // Serial numbers: found by number (part of it), item, warehouse and state; one with its movements.
        st.MapGet("/serials", async (Guid companyId, Guid? itemId, Guid? warehouseId, string? state, string? search,
                IQueryHandler<SearchSerialsQuery, IReadOnlyList<SerialDto>> h, CancellationToken ct) =>
                Enum.TryParse<Gebeta.Stock.Domain.Ledger.SerialState>(state, true, out var s) || string.IsNullOrEmpty(state)
                    ? (await h.Handle(new SearchSerialsQuery(companyId, itemId, warehouseId, string.IsNullOrEmpty(state) ? null : s, search), ct).ConfigureAwait(false)).ToHttp()
                    : Results.Problem(statusCode: 400, title: "State is InStock, Delivered, Consumed or Removed."))
            .WithName("SearchSerials").RequirePermission(StockPermissions.EntriesRead);
        st.MapGet("/serials/{id:guid}", async (Guid id, IQueryHandler<GetSerialQuery, SerialDetailDto> h, CancellationToken ct) =>
                (await h.Handle(new GetSerialQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSerial").RequirePermission(StockPermissions.EntriesRead);

        // Transfers through transit: a dispatch puts goods in a transit warehouse; the receiving store's transfer receipt takes them in.
        st.MapGet("/in-transit", async (Guid companyId, IQueryHandler<InTransitQuery, IReadOnlyList<StockEntryDto>> h, CancellationToken ct) =>
                (await h.Handle(new InTransitQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListInTransit").RequirePermission(StockPermissions.EntriesRead);
        st.MapGet("/transfer-receipts", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListTransferReceiptsQuery, IReadOnlyList<TransferReceiptDto>> h,
                CancellationToken ct) =>
                (await h.Handle(new ListTransferReceiptsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTransferReceipts").RequirePermission(StockPermissions.EntriesRead);
        st.MapGet("/transfer-receipts/{id:guid}", async (Guid id, IQueryHandler<GetTransferReceiptQuery, TransferReceiptDto> h, CancellationToken ct) =>
                (await h.Handle(new GetTransferReceiptQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetTransferReceipt").RequirePermission(StockPermissions.EntriesRead);
        st.MapPost("/transfer-receipts", async (CreateTransferReceiptCommand command, ICommandHandler<CreateTransferReceiptCommand, TransferReceiptDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateTransferReceipt").RequirePermission(StockPermissions.EntriesCreate);
        st.MapPut("/transfer-receipts/{id:guid}", async (Guid id, CreateTransferReceiptCommand body, ICommandHandler<UpdateTransferReceiptCommand, TransferReceiptDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateTransferReceiptCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateTransferReceipt").RequirePermission(StockPermissions.EntriesCreate);
        st.MapDelete("/transfer-receipts/{id:guid}", async (Guid id, ICommandHandler<DeleteTransferReceiptCommand, TransferReceiptDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteTransferReceiptCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteTransferReceipt").RequirePermission(StockPermissions.EntriesCreate);
        st.MapPost("/transfer-receipts/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitTransferReceiptCommand, TransferReceiptDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitTransferReceiptCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitTransferReceipt").RequirePermission(StockPermissions.EntriesSubmit);
        st.MapPost("/transfer-receipts/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelTransferReceiptCommand, TransferReceiptDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelTransferReceiptCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelTransferReceipt").RequirePermission(StockPermissions.EntriesCancel);

        // Material requests: a department asks; an approver approves or rejects; stock entries and purchase orders naming the request fulfil it.
        // Annual supply plans per department, measured against its approved material requests.
        st.MapGet("/supply-plans", async (Guid companyId, IQueryHandler<ListSupplyPlansQuery, IReadOnlyList<SupplyPlanDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSupplyPlansQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSupplyPlans").RequirePermission(StockPermissions.RequestsRead);
        st.MapGet("/supply-plans/{id:guid}", async (Guid id, IQueryHandler<GetSupplyPlanQuery, SupplyPlanDto> h, CancellationToken ct) =>
                (await h.Handle(new GetSupplyPlanQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSupplyPlan").RequirePermission(StockPermissions.RequestsRead);
        st.MapPost("/supply-plans", async (CreateSupplyPlanCommand command, ICommandHandler<CreateSupplyPlanCommand, SupplyPlanDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSupplyPlan").RequirePermission(StockPermissions.RequestsCreate);
        st.MapPut("/supply-plans/{id:guid}", async (Guid id, CreateSupplyPlanCommand body, ICommandHandler<UpdateSupplyPlanCommand, SupplyPlanDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateSupplyPlanCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSupplyPlan").RequirePermission(StockPermissions.RequestsCreate);
        st.MapDelete("/supply-plans/{id:guid}", async (Guid id, ICommandHandler<DeleteSupplyPlanCommand, SupplyPlanDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteSupplyPlanCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSupplyPlan").RequirePermission(StockPermissions.RequestsCreate);
        foreach (var (route, action) in new[] { ("submit", SupplyPlanAction.Submit), ("cancel", SupplyPlanAction.Cancel) })
        {
            st.MapPost($"/supply-plans/{{id:guid}}/{route}", async (Guid id, ICommandHandler<SupplyPlanActionCommand, SupplyPlanDto> h, CancellationToken ct) =>
                    (await h.Handle(new SupplyPlanActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}SupplyPlan").RequirePermission(StockPermissions.RequestsApprove); // approving the plan is the department head's or manager's
        }

        st.MapGet("/material-requests", async (Guid companyId, DateOnly from, DateOnly to, bool? openOnly,
                IQueryHandler<ListMaterialRequestsQuery, IReadOnlyList<MaterialRequestDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListMaterialRequestsQuery(companyId, from, to, openOnly ?? false), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMaterialRequests").RequirePermission(StockPermissions.RequestsRead);
        st.MapGet("/material-requests/{id:guid}", async (Guid id, IQueryHandler<GetMaterialRequestQuery, MaterialRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new GetMaterialRequestQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetMaterialRequest").RequirePermission(StockPermissions.RequestsRead);
        st.MapPost("/material-requests", async (CreateMaterialRequestCommand command, ICommandHandler<CreateMaterialRequestCommand, MaterialRequestDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateMaterialRequest").RequirePermission(StockPermissions.RequestsCreate);
        st.MapPut("/material-requests/{id:guid}", async (Guid id, CreateMaterialRequestCommand body, ICommandHandler<UpdateMaterialRequestCommand, MaterialRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateMaterialRequestCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateMaterialRequest").RequirePermission(StockPermissions.RequestsCreate);
        st.MapDelete("/material-requests/{id:guid}", async (Guid id, ICommandHandler<DeleteMaterialRequestCommand, MaterialRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteMaterialRequestCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteMaterialRequest").RequirePermission(StockPermissions.RequestsCreate);
        foreach (var (route, action, permission) in new[]
                 {
                     ("submit", MaterialRequestAction.Submit, StockPermissions.RequestsCreate),
                     ("cancel", MaterialRequestAction.Cancel, StockPermissions.RequestsCancel),
                     ("approve", MaterialRequestAction.Approve, StockPermissions.RequestsApprove),
                     ("reject", MaterialRequestAction.Reject, StockPermissions.RequestsApprove),
                     ("stop", MaterialRequestAction.Stop, StockPermissions.RequestsApprove),
                 })
        {
            st.MapPost($"/material-requests/{{id:guid}}/{route}", async (Guid id, RequestReasonBody? body, ICommandHandler<MaterialRequestActionCommand, MaterialRequestDto> h,
                    CancellationToken ct) =>
                    (await h.Handle(new MaterialRequestActionCommand(id, action, body?.Reason), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}MaterialRequest").RequirePermission(permission);
        }

        st.MapGet("/entries", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListStockEntriesQuery, IReadOnlyList<StockEntryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListStockEntriesQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListStockEntries").RequirePermission(StockPermissions.EntriesRead);
        st.MapGet("/entries/{id:guid}", async (Guid id, IQueryHandler<GetStockEntryQuery, StockEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new GetStockEntryQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetStockEntry").RequirePermission(StockPermissions.EntriesRead);
        st.MapPost("/entries", async (CreateStockEntryCommand command, ICommandHandler<CreateStockEntryCommand, StockEntryDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateStockEntry").RequirePermission(StockPermissions.EntriesCreate);
        st.MapPut("/entries/{id:guid}", async (Guid id, CreateStockEntryCommand body, ICommandHandler<UpdateStockEntryCommand, StockEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateStockEntryCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateStockEntry").RequirePermission(StockPermissions.EntriesCreate);
        st.MapDelete("/entries/{id:guid}", async (Guid id, ICommandHandler<DeleteStockEntryCommand, StockEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteStockEntryCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteStockEntry").RequirePermission(StockPermissions.EntriesCreate);
        st.MapPost("/entries/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitStockEntryCommand, StockEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitStockEntryCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitStockEntry").RequirePermission(StockPermissions.EntriesSubmit);
        st.MapPost("/entries/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelStockEntryCommand, StockEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelStockEntryCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelStockEntry").RequirePermission(StockPermissions.EntriesCancel);

        st.MapGet("/landed-costs", async (Guid receiptId, IQueryHandler<ListLandedCostsQuery, IReadOnlyList<LandedCostDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLandedCostsQuery(receiptId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListLandedCosts").RequirePermission(StockPermissions.LandedCostsRead);
        st.MapGet("/landed-costs/{id:guid}", async (Guid id, IQueryHandler<GetLandedCostQuery, LandedCostDto> h, CancellationToken ct) =>
                (await h.Handle(new GetLandedCostQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetLandedCost").RequirePermission(StockPermissions.LandedCostsRead);
        st.MapPost("/landed-costs", async (CreateLandedCostCommand command, ICommandHandler<CreateLandedCostCommand, LandedCostDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateLandedCost").RequirePermission(StockPermissions.LandedCostsCreate);
        st.MapPut("/landed-costs/{id:guid}", async (Guid id, CreateLandedCostCommand body, ICommandHandler<UpdateLandedCostCommand, LandedCostDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateLandedCostCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateLandedCost").RequirePermission(StockPermissions.LandedCostsCreate);
        st.MapDelete("/landed-costs/{id:guid}", async (Guid id, ICommandHandler<DeleteLandedCostCommand, LandedCostDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteLandedCostCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteLandedCost").RequirePermission(StockPermissions.LandedCostsCreate);
        st.MapPost("/landed-costs/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitLandedCostCommand, LandedCostDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitLandedCostCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitLandedCost").RequirePermission(StockPermissions.LandedCostsSubmit);
        st.MapPost("/landed-costs/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelLandedCostCommand, LandedCostDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelLandedCostCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelLandedCost").RequirePermission(StockPermissions.LandedCostsCancel);

        st.MapGet("/reports/balance", async (Guid companyId, DateOnly asOf, IQueryHandler<StockBalanceQuery, StockBalanceDto> h, CancellationToken ct) =>
                (await h.Handle(new StockBalanceQuery(companyId, asOf), ct).ConfigureAwait(false)).ToHttp())
            .WithName("StockBalance").RequirePermission(StockPermissions.ReportsRead);
        st.MapGet("/reports/ledger", async (Guid companyId, Guid itemId, Guid? warehouseId, DateOnly from, DateOnly to, IQueryHandler<StockLedgerQuery, StockLedgerDto> h,
                CancellationToken ct) =>
                (await h.Handle(new StockLedgerQuery(companyId, itemId, warehouseId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("StockLedger").RequirePermission(StockPermissions.ReportsRead);
        st.MapGet("/reports/reorder", async (Guid companyId, DateOnly? asOf, Guid? warehouseId, IQueryHandler<ReorderReportQuery, ReorderReportDto> h, CancellationToken ct) =>
                (await h.Handle(new ReorderReportQuery(companyId, asOf, warehouseId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReorderReport").RequirePermission(StockPermissions.ReportsRead);
    }
}

public sealed record ValuationBody(ValuationMethod Method);

public sealed record ReorderLevelsBody(IReadOnlyList<ReorderLevelInput>? Levels);

public sealed record RequestReasonBody(string? Reason);

public sealed record AssignBatchBody(Guid WarehouseId, string? Number, decimal Qty, DateOnly? Expiry = null, DateOnly? MadeOn = null);

public sealed record BatchDatesBody(DateOnly? Expiry, DateOnly? MadeOn);
