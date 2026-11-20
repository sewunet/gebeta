using Gebeta.Application;
using Gebeta.Manufacturing.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Manufacturing.Presentation;

public static class ManufacturingEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var ws = endpoints.MapGroup("/api/manufacturing/workstations").WithTags("Manufacturing: Workstations");
        ws.MapGet("/", async (Guid companyId, IQueryHandler<ListWorkstationsQuery, IReadOnlyList<WorkstationDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListWorkstationsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListWorkstations").RequirePermission(ManufacturingPermissions.WorkstationsRead);
        ws.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetWorkstationQuery, WorkstationDto> h, CancellationToken ct) =>
                (await h.Handle(new GetWorkstationQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetWorkstation").RequirePermission(ManufacturingPermissions.WorkstationsRead);
        ws.MapPost("/", async (WorkstationBody body, ICommandHandler<CreateWorkstationCommand, WorkstationDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new CreateWorkstationCommand(body.CompanyId, body.ToInput()), ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/manufacturing/workstations/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateWorkstation").RequirePermission(ManufacturingPermissions.WorkstationsManage);
        ws.MapPut("/{id:guid}", async (Guid id, WorkstationBody body, ICommandHandler<UpdateWorkstationCommand, WorkstationDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateWorkstationCommand(id, body.ToInput()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateWorkstation").RequirePermission(ManufacturingPermissions.WorkstationsManage);

        var boms = endpoints.MapGroup("/api/manufacturing/boms").WithTags("Manufacturing: Bills of materials");
        boms.MapGet("/", async (Guid companyId, Guid? itemId, IQueryHandler<ListBomsQuery, IReadOnlyList<BomDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListBomsQuery(companyId, itemId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListBoms").RequirePermission(ManufacturingPermissions.BomsRead);
        boms.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetBomQuery, BomDto> h, CancellationToken ct) =>
                (await h.Handle(new GetBomQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetBom").RequirePermission(ManufacturingPermissions.BomsRead);
        boms.MapPost("/", async (BomBody body, ICommandHandler<CreateBomCommand, BomDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new CreateBomCommand(body.CompanyId, body.ItemId, body.ToInput()), ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/manufacturing/boms/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateBom").RequirePermission(ManufacturingPermissions.BomsManage);
        boms.MapPut("/{id:guid}", async (Guid id, BomBody body, ICommandHandler<UpdateBomCommand, BomDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateBomCommand(id, body.ToInput()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateBom").RequirePermission(ManufacturingPermissions.BomsManage);
        boms.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteBomCommand, BomDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteBomCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DeleteBom").RequirePermission(ManufacturingPermissions.BomsManage);
        boms.MapPost("/{id:guid}/new-version", async (Guid id, ICommandHandler<NewBomVersionCommand, BomDto> h, CancellationToken ct) =>
                (await h.Handle(new NewBomVersionCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("NewBomVersion").RequirePermission(ManufacturingPermissions.BomsManage);
        MapWorkOrders(endpoints);
        foreach (var (action, path) in new[] { (BomAction.Submit, "submit"), (BomAction.MakeDefault, "make-default"), (BomAction.Deactivate, "deactivate") })
        {
            boms.MapPost($"/{{id:guid}}/{path}", async (Guid id, ICommandHandler<BomActionCommand, BomDto> h, CancellationToken ct) =>
                    (await h.Handle(new BomActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}Bom").RequirePermission(ManufacturingPermissions.BomsSubmit);
        }
    }

    private static void MapWorkOrders(IEndpointRouteBuilder endpoints)
    {
        var wo = endpoints.MapGroup("/api/manufacturing/work-orders").WithTags("Manufacturing: Work orders");
        wo.MapGet("/", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListWorkOrdersQuery, IReadOnlyList<WorkOrderDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListWorkOrdersQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListWorkOrders").RequirePermission(ManufacturingPermissions.WorkOrdersRead);
        wo.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetWorkOrderQuery, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new GetWorkOrderQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetWorkOrder").RequirePermission(ManufacturingPermissions.WorkOrdersRead);
        wo.MapPost("/", async (CreateWorkOrderCommand command, ICommandHandler<CreateWorkOrderCommand, WorkOrderDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(command, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/manufacturing/work-orders/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateWorkOrder").RequirePermission(ManufacturingPermissions.WorkOrdersManage);
        wo.MapPut("/{id:guid}", async (Guid id, WorkOrderBody body, ICommandHandler<UpdateWorkOrderCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateWorkOrderCommand(id, body.Quantity, body.PlannedStart, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateWorkOrder").RequirePermission(ManufacturingPermissions.WorkOrdersManage);
        foreach (var action in Enum.GetValues<WorkOrderAction>())
        {
            wo.MapPost($"/{{id:guid}}/{action.ToString().ToLowerInvariant()}", async (Guid id, ICommandHandler<WorkOrderActionCommand, WorkOrderDto> h, CancellationToken ct) =>
                    (await h.Handle(new WorkOrderActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}WorkOrder").RequirePermission(ManufacturingPermissions.WorkOrdersSubmit);
        }

        wo.MapPost("/{id:guid}/production", async (Guid id, ProductionBody body, ICommandHandler<RecordProductionCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordProductionCommand(id, body.Qty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordProduction").RequirePermission(ManufacturingPermissions.WorkOrdersManage);
        wo.MapPut("/{id:guid}/materials-used", async (Guid id, MaterialsUsedBody body, ICommandHandler<RecordMaterialsUsedCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordMaterialsUsedCommand(id, body.Lines ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordMaterialsUsed").RequirePermission(ManufacturingPermissions.WorkOrdersManage);

        wo.MapPost("/{id:guid}/issue", async (Guid id, IssueBody body, ICommandHandler<IssueMaterialsCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new IssueMaterialsCommand(id, body.Date, body.Lines ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("IssueWorkOrderMaterials").RequirePermission(ManufacturingPermissions.WorkOrdersManage);
        wo.MapPost("/{id:guid}/receive", async (Guid id, ReceiveBody body, ICommandHandler<ReceiveProductionCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new ReceiveProductionCommand(id, body.Date, body.Qty, body.WarehouseId, body.OutputWarehouseId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReceiveWorkOrderProduction").RequirePermission(ManufacturingPermissions.WorkOrdersManage);

        var jc = endpoints.MapGroup("/api/manufacturing/job-cards").WithTags("Manufacturing: Job cards");
        jc.MapGet("/", async (Guid companyId, IQueryHandler<ListOpenJobCardsQuery, IReadOnlyList<JobCardDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListOpenJobCardsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListOpenJobCards").RequirePermission(ManufacturingPermissions.JobCardsRead);
        jc.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetJobCardQuery, JobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new GetJobCardQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetJobCard").RequirePermission(ManufacturingPermissions.JobCardsRead);
        jc.MapPost("/{id:guid}/time-logs", async (Guid id, TimeLogBody body, ICommandHandler<LogTimeCommand, JobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new LogTimeCommand(id, body.EmployeeId, body.Operator, body.From, body.To, body.CompletedQty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LogJobCardTime").RequirePermission(ManufacturingPermissions.JobCardsLog);
        jc.MapPost("/{id:guid}/complete", async (Guid id, ICommandHandler<CompleteJobCardCommand, JobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new CompleteJobCardCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CompleteJobCard").RequirePermission(ManufacturingPermissions.JobCardsLog);
    }
}

public sealed record WorkOrderBody(decimal Quantity, DateOnly PlannedStart, string? Remark);

public sealed record ProductionBody(decimal Qty);

public sealed record IssueBody(DateOnly Date, IReadOnlyList<IssueLineInput>? Lines);

public sealed record ReceiveBody(DateOnly Date, decimal Qty, Guid WarehouseId, Guid? OutputWarehouseId);

public sealed record MaterialsUsedBody(IReadOnlyList<MaterialUsedInput>? Lines);

public sealed record TimeLogBody(Guid? EmployeeId, string? Operator, DateTimeOffset From, DateTimeOffset To, decimal CompletedQty);

public sealed record WorkstationBody(Guid CompanyId, string Code, string Name, int Machines, bool? IsActive, IReadOnlyList<WorkstationCostComponentInput>? Components)
{
    public WorkstationInput ToInput() => new(Code, Name, Machines, IsActive ?? true, Components);
}

/// <summary>A BOM as sent by the web app; the company and item are used only when it is created.</summary>
public sealed record BomBody(Guid CompanyId, Guid ItemId, decimal Quantity, IReadOnlyList<BomMaterialInput>? Materials, IReadOnlyList<BomOperationInput>? Operations,
    IReadOnlyList<BomOutputInput>? Outputs, string? Remark)
{
    public BomInput ToInput() => new(Quantity, Materials, Operations, Outputs, Remark);
}
