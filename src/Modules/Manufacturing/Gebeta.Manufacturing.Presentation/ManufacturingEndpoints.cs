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
            .WithName("CreateWorkstation").RequirePermission(ManufacturingPermissions.WorkstationsCreate);
        ws.MapPut("/{id:guid}", async (Guid id, WorkstationBody body, ICommandHandler<UpdateWorkstationCommand, WorkstationDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateWorkstationCommand(id, body.ToInput()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateWorkstation").RequirePermission(ManufacturingPermissions.WorkstationsEdit);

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
            .WithName("CreateBom").RequirePermission(ManufacturingPermissions.BomsCreate);
        boms.MapPut("/{id:guid}", async (Guid id, BomBody body, ICommandHandler<UpdateBomCommand, BomDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateBomCommand(id, body.ToInput()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateBom").RequirePermission(ManufacturingPermissions.BomsEdit);
        boms.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteBomCommand, BomDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteBomCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DeleteBom").RequirePermission(ManufacturingPermissions.BomsDelete);
        boms.MapPost("/{id:guid}/new-version", async (Guid id, ICommandHandler<NewBomVersionCommand, BomDto> h, CancellationToken ct) =>
                (await h.Handle(new NewBomVersionCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("NewBomVersion").RequirePermission(ManufacturingPermissions.BomsCreate);
        MapWorkOrders(endpoints);
        MapMaintenance(endpoints);
        foreach (var (action, path) in new[] { (BomAction.Submit, "submit"), (BomAction.MakeDefault, "make-default"), (BomAction.Deactivate, "deactivate") })
        {
            boms.MapPost($"/{{id:guid}}/{path}", async (Guid id, ICommandHandler<BomActionCommand, BomDto> h, CancellationToken ct) =>
                    (await h.Handle(new BomActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}Bom").RequirePermission(ManufacturingPermissions.BomsSubmit);
        }
    }

    private static void MapMaintenance(IEndpointRouteBuilder endpoints)
    {
        var dep = endpoints.MapGroup("/api/manufacturing/maintenance-departments").WithTags("Manufacturing: Maintenance");
        dep.MapGet("/", async (Guid companyId, IQueryHandler<ListDepartmentsQuery, IReadOnlyList<MaintenanceDepartmentDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListDepartmentsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMaintenanceDepartments").RequirePermission(ManufacturingPermissions.MaintenanceRead);
        dep.MapPost("/", async (CreateDepartmentCommand command, ICommandHandler<CreateDepartmentCommand, MaintenanceDepartmentDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateMaintenanceDepartment").RequirePermission(ManufacturingPermissions.MaintenanceCreate);
        dep.MapPut("/{id:guid}", async (Guid id, DepartmentBody body, ICommandHandler<UpdateDepartmentCommand, MaintenanceDepartmentDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateDepartmentCommand(id, body.Code, body.Name, body.IsActive), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateMaintenanceDepartment").RequirePermission(ManufacturingPermissions.MaintenanceEdit);

        var plans = endpoints.MapGroup("/api/manufacturing/maintenance-plans").WithTags("Manufacturing: Maintenance");
        plans.MapGet("/", async (Guid companyId, IQueryHandler<ListMaintenancePlansQuery, IReadOnlyList<MaintenancePlanDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListMaintenancePlansQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMaintenancePlans").RequirePermission(ManufacturingPermissions.MaintenanceRead);
        plans.MapPost("/", async (MaintenancePlanBody body, ICommandHandler<CreateMaintenancePlanCommand, MaintenancePlanDto> h, CancellationToken ct) =>
                (await h.Handle(new CreateMaintenancePlanCommand(body.CompanyId, body.ToInput()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateMaintenancePlan").RequirePermission(ManufacturingPermissions.MaintenanceCreate);
        plans.MapPut("/{id:guid}", async (Guid id, MaintenancePlanBody body, ICommandHandler<UpdateMaintenancePlanCommand, MaintenancePlanDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateMaintenancePlanCommand(id, body.ToInput()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateMaintenancePlan").RequirePermission(ManufacturingPermissions.MaintenanceEdit);
        plans.MapPost("/raise", async (Guid companyId, Guid? planId, ICommandHandler<RaiseFromPlansCommand, IReadOnlyList<MaintenanceRequestDto>> h, CancellationToken ct) =>
                (await h.Handle(new RaiseFromPlansCommand(companyId, planId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RaiseFromMaintenancePlans").RequirePermission(ManufacturingPermissions.MaintenanceEdit);

        endpoints.MapGet("/api/manufacturing/reports/downtime", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<DowntimeReportQuery, DowntimeReportDto> h,
                CancellationToken ct) => (await h.Handle(new DowntimeReportQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithTags("Manufacturing: Maintenance").WithName("DowntimeReport").RequirePermission(ManufacturingPermissions.MaintenanceRead);

        var mr = endpoints.MapGroup("/api/manufacturing/maintenance").WithTags("Manufacturing: Maintenance");
        mr.MapGet("/", async (Guid companyId, DateOnly? from, DateOnly? to, bool? openOnly, IQueryHandler<ListMaintenanceRequestsQuery, IReadOnlyList<MaintenanceRequestDto>> h,
                CancellationToken ct) =>
                (await h.Handle(new ListMaintenanceRequestsQuery(companyId, from ?? DateOnly.MinValue, to ?? DateOnly.MaxValue, openOnly == true), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMaintenanceRequests").RequirePermission(ManufacturingPermissions.MaintenanceRead);
        mr.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetMaintenanceRequestQuery, MaintenanceRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new GetMaintenanceRequestQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetMaintenanceRequest").RequirePermission(ManufacturingPermissions.MaintenanceRead);
        mr.MapPost("/", async (CreateMaintenanceRequestCommand command, ICommandHandler<CreateMaintenanceRequestCommand, MaintenanceRequestDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(command, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/manufacturing/maintenance/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateMaintenanceRequest").RequirePermission(ManufacturingPermissions.MaintenanceRequest);
        mr.MapPost("/{id:guid}/labour", async (Guid id, LabourBody body, ICommandHandler<LogMaintenanceLabourCommand, MaintenanceRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new LogMaintenanceLabourCommand(id, body.EmployeeId, body.Date, body.Hours, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LogMaintenanceLabour").RequirePermission(ManufacturingPermissions.MaintenanceEdit);
        mr.MapPost("/{id:guid}/parts", async (Guid id, PartsBody body, ICommandHandler<UseMaintenancePartsCommand, MaintenanceRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new UseMaintenancePartsCommand(id, body.Date, body.WarehouseId, body.Parts ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UseMaintenanceParts").RequirePermission(ManufacturingPermissions.MaintenanceEdit);
        mr.MapPost("/{id:guid}/complete", async (Guid id, CompleteBody body, ICommandHandler<CompleteMaintenanceCommand, MaintenanceRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new CompleteMaintenanceCommand(id, body.DownTo, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CompleteMaintenanceRequest").RequirePermission(ManufacturingPermissions.MaintenanceEdit);
        mr.MapPost("/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelMaintenanceCommand, MaintenanceRequestDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelMaintenanceCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelMaintenanceRequest").RequirePermission(ManufacturingPermissions.MaintenanceCancel);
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
            .WithName("CreateWorkOrder").RequirePermission(ManufacturingPermissions.WorkOrdersCreate);
        wo.MapPut("/{id:guid}", async (Guid id, WorkOrderBody body, ICommandHandler<UpdateWorkOrderCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateWorkOrderCommand(id, body.Quantity, body.PlannedStart, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateWorkOrder").RequirePermission(ManufacturingPermissions.WorkOrdersEdit);
        wo.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteWorkOrderCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteWorkOrderCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteWorkOrder").RequirePermission(ManufacturingPermissions.WorkOrdersCreate);
        foreach (var action in Enum.GetValues<WorkOrderAction>())
        {
            wo.MapPost($"/{{id:guid}}/{action.ToString().ToLowerInvariant()}", async (Guid id, ICommandHandler<WorkOrderActionCommand, WorkOrderDto> h, CancellationToken ct) =>
                    (await h.Handle(new WorkOrderActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}WorkOrder").RequirePermission(action == WorkOrderAction.Cancel ? ManufacturingPermissions.WorkOrdersCancel : ManufacturingPermissions.WorkOrdersSubmit);
        }

        wo.MapPost("/{id:guid}/production", async (Guid id, ProductionBody body, ICommandHandler<RecordProductionCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordProductionCommand(id, body.Qty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordProduction").RequirePermission(ManufacturingPermissions.WorkOrdersEdit);
        wo.MapPut("/{id:guid}/materials-used", async (Guid id, MaterialsUsedBody body, ICommandHandler<RecordMaterialsUsedCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordMaterialsUsedCommand(id, body.Lines ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordMaterialsUsed").RequirePermission(ManufacturingPermissions.WorkOrdersEdit);

        wo.MapPost("/{id:guid}/issue", async (Guid id, IssueBody body, ICommandHandler<IssueMaterialsCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new IssueMaterialsCommand(id, body.Date, body.Lines ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("IssueWorkOrderMaterials").RequirePermission(ManufacturingPermissions.WorkOrdersEdit);
        wo.MapPost("/{id:guid}/receive", async (Guid id, ReceiveBody body, ICommandHandler<ReceiveProductionCommand, WorkOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new ReceiveProductionCommand(id, body.Date, body.Qty, body.WarehouseId, body.OutputWarehouseId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReceiveWorkOrderProduction").RequirePermission(ManufacturingPermissions.WorkOrdersEdit);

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

/// <summary>A maintenance plan as sent by the web app; the company is used only when it is created.</summary>
public sealed record MaintenancePlanBody(Guid CompanyId, string Name, Guid? WorkstationId, string? Equipment, Guid? DepartmentId,
    Gebeta.Manufacturing.Domain.Maintenance.MaintenanceType Type, Gebeta.Manufacturing.Domain.Maintenance.MaintenancePriority Priority, string Work, int? EveryDays,
    decimal? EveryRunningHours, DateOnly StartDate, bool? IsActive)
{
    public MaintenancePlanInput ToInput() => new(Name, WorkstationId, Equipment, DepartmentId, Type, Priority, Work, EveryDays, EveryRunningHours, StartDate, IsActive ?? true);
}

public sealed record DepartmentBody(string Code, string Name, bool IsActive);

public sealed record LabourBody(Guid EmployeeId, DateOnly Date, decimal Hours, string? Note);

public sealed record PartsBody(DateOnly Date, Guid? WarehouseId, IReadOnlyList<PartInput>? Parts);

public sealed record CompleteBody(DateTimeOffset? DownTo, string? Note);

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
