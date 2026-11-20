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
        foreach (var (action, path) in new[] { (BomAction.Submit, "submit"), (BomAction.MakeDefault, "make-default"), (BomAction.Deactivate, "deactivate") })
        {
            boms.MapPost($"/{{id:guid}}/{path}", async (Guid id, ICommandHandler<BomActionCommand, BomDto> h, CancellationToken ct) =>
                    (await h.Handle(new BomActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}Bom").RequirePermission(ManufacturingPermissions.BomsSubmit);
        }
    }
}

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
