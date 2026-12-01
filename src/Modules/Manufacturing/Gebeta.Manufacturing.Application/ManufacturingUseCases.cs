using Gebeta.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Application;

public interface IManufacturingUnitOfWork : IUnitOfWork;

public interface IManufacturingNumbers : IDocumentNumbers;

/// <summary>Valuation rates from Stock (through its capability), or none without Stock.</summary>
public interface IItemCosts
{
    Task<IReadOnlyDictionary<Guid, decimal>> ValuationRatesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

public sealed record WorkstationInput(string Code, string Name, int Machines, bool IsActive, IReadOnlyList<WorkstationCostComponentInput>? Components);

/// <param name="AccountCode">The account its share of absorbed machine time is credited to; none: Manufacturing Overhead Absorbed.</param>
/// <param name="CostCenterId">The cost centre of that credit.</param>
public sealed record WorkstationCostComponentInput(string Name, CostComponentKind Kind, decimal QuantityPerHour, decimal Rate, string? Unit, string? AccountCode = null,
    Guid? CostCenterId = null);

public sealed record CreateWorkstationCommand(Guid CompanyId, WorkstationInput Input) : ICommand<WorkstationDto>;

public sealed record UpdateWorkstationCommand(Guid Id, WorkstationInput Input) : ICommand<WorkstationDto>;

public sealed record ListWorkstationsQuery(Guid CompanyId) : IQuery<IReadOnlyList<WorkstationDto>>;

public sealed record GetWorkstationQuery(Guid Id) : IQuery<WorkstationDto>;

public sealed class WorkstationHandler(IWorkstationRepository workstations, ICostCenterDirectory costCenters, ICompanyAccess access, ICurrentUser currentUser,
    IManufacturingUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<CreateWorkstationCommand, WorkstationDto>, ICommandHandler<UpdateWorkstationCommand, WorkstationDto>,
      IQueryHandler<ListWorkstationsQuery, IReadOnlyList<WorkstationDto>>, IQueryHandler<GetWorkstationQuery, WorkstationDto>
{
    public async Task<Result<WorkstationDto>> Handle(CreateWorkstationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (await workstations.CodeTakenAsync(command.CompanyId, command.Input.Code?.Trim().ToUpperInvariant() ?? string.Empty, null, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"A workstation {command.Input.Code} already exists.");
        }

        if (await CostCenterProblemAsync(command.CompanyId, command.Input, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            return Error.Validation(problem);
        }

        Workstation workstation;
        try
        {
            workstation = Workstation.Create(command.CompanyId, command.Input.Code ?? string.Empty, command.Input.Name ?? string.Empty, command.Input.Machines, Components(command.Input));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        workstation.CreatedAt = clock.GetUtcNow();
        workstation.CreatedBy = currentUser.Username;
        workstations.Add(workstation);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(workstation);
    }

    public async Task<Result<WorkstationDto>> Handle(UpdateWorkstationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var workstation = await workstations.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (workstation is null || !await access.CanAccessAsync(workstation.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Workstation", command.Id);
        }

        if (await workstations.CodeTakenAsync(workstation.CompanyId, command.Input.Code?.Trim().ToUpperInvariant() ?? string.Empty, workstation.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"A workstation {command.Input.Code} already exists.");
        }

        if (await CostCenterProblemAsync(workstation.CompanyId, command.Input, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            return Error.Validation(problem);
        }

        try
        {
            workstation.Define(command.Input.Code ?? string.Empty, command.Input.Name ?? string.Empty, command.Input.Machines, Components(command.Input), command.Input.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        workstation.ModifiedAt = clock.GetUtcNow();
        workstation.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(workstation);
    }

    public async Task<Result<IReadOnlyList<WorkstationDto>>> Handle(ListWorkstationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return Result.Success<IReadOnlyList<WorkstationDto>>((await workstations.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .OrderBy(w => w.Code, StringComparer.Ordinal).Select(ToDto).ToList());
    }

    public async Task<Result<WorkstationDto>> Handle(GetWorkstationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var workstation = await workstations.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return workstation is null || !await access.CanAccessAsync(workstation.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Error.NotFound("Workstation", query.Id)
            : ToDto(workstation);
    }

    private async Task<string?> CostCenterProblemAsync(Guid companyId, WorkstationInput input, CancellationToken cancellationToken)
    {
        foreach (var id in (input.Components ?? []).Select(c => c.CostCenterId).OfType<Guid>().Distinct())
        {
            var centre = await costCenters.GetAsync(id, cancellationToken).ConfigureAwait(false);
            if (centre is null || centre.CompanyId != companyId || !centre.IsActive)
            {
                return "A cost component's cost centre must be an active cost centre of the company.";
            }
        }

        return null;
    }

    private static List<WorkstationCostComponent> Components(WorkstationInput input) =>
        (input.Components ?? []).Select(c => new WorkstationCostComponent(c.Name ?? string.Empty, c.Kind, c.QuantityPerHour, c.Rate, c.Unit, c.AccountCode, c.CostCenterId))
            .ToList();

    public static WorkstationDto ToDto(Workstation w) => new(w.Id, w.CompanyId, w.Code, w.Name, w.Machines, w.IsActive,
        w.Components.Select(c => new WorkstationCostComponentDto(c.Name, c.Kind.ToString(), c.QuantityPerHour, c.Rate, c.Unit, c.CostPerHour, c.AccountCode, c.CostCenterId))
            .ToList(), w.HourRate);
}

public sealed record BomMaterialInput(Guid ItemId, decimal Qty, decimal? Rate);

public sealed record BomOperationInput(int Sequence, string Name, Guid WorkstationId, decimal Minutes);

public sealed record BomOutputInput(Guid ItemId, decimal Qty, BomOutputKind Kind, decimal Rate);

public sealed record BomInput(decimal Quantity, IReadOnlyList<BomMaterialInput>? Materials, IReadOnlyList<BomOperationInput>? Operations, IReadOnlyList<BomOutputInput>? Outputs,
    string? Remark);

/// <summary>A new BOM for an item, as a draft: version 1, or the next after the item's existing ones.</summary>
public sealed record CreateBomCommand(Guid CompanyId, Guid ItemId, BomInput Input) : ICommand<BomDto>;

public sealed record UpdateBomCommand(Guid Id, BomInput Input) : ICommand<BomDto>;

public enum BomAction
{
    Submit,
    MakeDefault,
    Deactivate,
}

public sealed record BomActionCommand(Guid Id, BomAction Action) : ICommand<BomDto>;

/// <summary>A draft copy of a BOM as the item's next version (to change a submitted one).</summary>
public sealed record NewBomVersionCommand(Guid Id) : ICommand<BomDto>;

public sealed record DeleteBomCommand(Guid Id) : ICommand<BomDto>;

public sealed record GetBomQuery(Guid Id) : IQuery<BomDto>;

public sealed record ListBomsQuery(Guid CompanyId, Guid? ItemId) : IQuery<IReadOnlyList<BomDto>>;

/// <summary>
/// Bills of materials and their cost (docs/modules/manufacturing.md). The cost rolls up through the default BOMs of the materials; materials without one
/// take their valuation rate from Stock, or the estimate on the line.
/// </summary>
public sealed class BomHandler(
    IBomRepository boms,
    IWorkstationRepository workstations,
    IItemDirectory items,
    IItemCosts costs,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IManufacturingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateBomCommand, BomDto>, ICommandHandler<UpdateBomCommand, BomDto>, ICommandHandler<BomActionCommand, BomDto>,
      ICommandHandler<NewBomVersionCommand, BomDto>, ICommandHandler<DeleteBomCommand, BomDto>, IQueryHandler<GetBomQuery, BomDto>,
      IQueryHandler<ListBomsQuery, IReadOnlyList<BomDto>>
{
    public async Task<Result<BomDto>> Handle(CreateBomCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        if (!catalogue.TryGetValue(command.ItemId, out var item) || !item.IsActive)
        {
            return Error.Validation("Choose an active item of this company to make.");
        }

        var parts = await PartsAsync(command.CompanyId, command.Input, catalogue, cancellationToken).ConfigureAwait(false);
        if (parts.IsFailure)
        {
            return parts.Error!;
        }

        var version = (await boms.ListAsync(command.CompanyId, item.Id, cancellationToken).ConfigureAwait(false)).Select(b => b.Version).DefaultIfEmpty(0).Max() + 1;
        Bom bom;
        try
        {
            var (materials, operations, outputs) = parts.Value;
            bom = Bom.Create(command.CompanyId, item.Id, item.Code, item.Name, item.Uom, version, command.Input.Quantity, materials, operations, outputs, command.Input.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        bom.CreatedAt = clock.GetUtcNow();
        bom.CreatedBy = currentUser.Username;
        boms.Add(bom);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(bom, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BomDto>> Handle(UpdateBomCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var bom = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (bom is null)
        {
            return Error.NotFound("BOM", command.Id);
        }

        var catalogue = (await items.ListAsync(bom.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var parts = await PartsAsync(bom.CompanyId, command.Input, catalogue, cancellationToken).ConfigureAwait(false);
        if (parts.IsFailure)
        {
            return parts.Error!;
        }

        try
        {
            var (materials, operations, outputs) = parts.Value;
            bom.Define(command.Input.Quantity, materials, operations, outputs, command.Input.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(bom, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BomDto>> Handle(BomActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var bom = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (bom is null)
        {
            return Error.NotFound("BOM", command.Id);
        }

        var siblings = (await boms.ListAsync(bom.CompanyId, bom.ItemId, cancellationToken).ConfigureAwait(false)).Where(b => b.Id != bom.Id).ToList();
        try
        {
            switch (command.Action)
            {
                case BomAction.Submit:
                    // Through the default BOMs of its materials, a BOM must not contain its own item: costing it would never end.
                    // The BOM stands for its own item here, so a material whose BOM leads back to that item is caught.
                    var all = (await boms.ListAsync(bom.CompanyId, null, cancellationToken).ConfigureAwait(false)).Where(b => b.IsDefault && b.ItemId != bom.ItemId)
                        .ToDictionary(b => b.ItemId);
                    all[bom.ItemId] = bom;
                    BomCosting.Roll(bom, i => all.GetValueOrDefault(i), _ => null, _ => 0m);
                    bom.Submit();
                    if (!siblings.Any(b => b.IsDefault))
                    {
                        bom.MakeDefault(); // the item's first submitted BOM is its default
                    }

                    break;
                case BomAction.MakeDefault:
                    bom.MakeDefault();
                    foreach (var other in siblings.Where(b => b.IsDefault))
                    {
                        (await boms.GetAsync(other.Id, cancellationToken).ConfigureAwait(false))!.ClearDefault();
                    }

                    break;
                default:
                    bom.Deactivate();
                    break;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(bom, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BomDto>> Handle(NewBomVersionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var bom = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (bom is null)
        {
            return Error.NotFound("BOM", command.Id);
        }

        var version = (await boms.ListAsync(bom.CompanyId, bom.ItemId, cancellationToken).ConfigureAwait(false)).Max(b => b.Version) + 1;
        var next = bom.NextVersion(version);
        next.CreatedAt = clock.GetUtcNow();
        next.CreatedBy = currentUser.Username;
        boms.Add(next);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(next, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BomDto>> Handle(DeleteBomCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var bom = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (bom is null)
        {
            return Error.NotFound("BOM", command.Id);
        }

        if (bom.Status != BomStatus.Draft)
        {
            return Error.Validation($"{bom.Name} is submitted; make it inactive instead of deleting it.");
        }

        var dto = await ToDtoAsync(bom, cancellationToken).ConfigureAwait(false);
        boms.Remove(bom);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return dto;
    }

    public async Task<Result<BomDto>> Handle(GetBomQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var bom = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return bom is null ? Error.NotFound("BOM", query.Id) : await ToDtoAsync(bom, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<BomDto>>> Handle(ListBomsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = (await boms.ListAsync(query.CompanyId, query.ItemId, cancellationToken).ConfigureAwait(false))
            .OrderBy(b => b.ItemCode, StringComparer.Ordinal).ThenByDescending(b => b.Version).ToList();
        var context = await CostContextAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<BomDto>>(list.Select(b => ToDto(b, context)).ToList());
    }

    private async Task<Result<(List<BomMaterial>, List<BomOperation>, List<BomOutput>)>> PartsAsync(Guid companyId, BomInput input, Dictionary<Guid, ItemInfo> catalogue,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var stations = (await workstations.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var materials = new List<BomMaterial>();
        foreach (var m in input.Materials ?? [])
        {
            if (!catalogue.TryGetValue(m.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every material must be an active item of this company.");
            }

            materials.Add(new BomMaterial(item.Id, item.Code, item.Name, item.Uom, m.Qty, m.Rate));
        }

        var operations = new List<BomOperation>();
        foreach (var o in input.Operations ?? [])
        {
            if (!stations.TryGetValue(o.WorkstationId, out var station) || !station.IsActive)
            {
                return Error.Validation("Every operation needs an active workstation of this company.");
            }

            operations.Add(new BomOperation(o.Sequence, o.Name?.Trim() ?? string.Empty, station.Id, o.Minutes));
        }

        var outputs = new List<BomOutput>();
        foreach (var o in input.Outputs ?? [])
        {
            if (!catalogue.TryGetValue(o.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every by-product or scrap must be an active item of this company.");
            }

            outputs.Add(new BomOutput(item.Id, item.Code, item.Name, item.Uom, o.Qty, o.Kind, o.Rate));
        }

        return (materials, operations, outputs);
    }

    private sealed record CostContext(Dictionary<Guid, Bom> Defaults, Dictionary<Guid, decimal> Valuation, Dictionary<Guid, Workstation> Stations);

    private async Task<CostContext> CostContextAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var all = await boms.ListAsync(companyId, null, cancellationToken).ConfigureAwait(false);
        var materialIds = all.SelectMany(b => b.Materials.Select(m => m.ItemId)).Distinct().ToList();
        var valuation = materialIds.Count == 0 ? [] : (await costs.ValuationRatesAsync(companyId, materialIds, cancellationToken).ConfigureAwait(false)).ToDictionary();
        return new CostContext(all.Where(b => b.IsDefault).ToDictionary(b => b.ItemId), valuation,
            (await workstations.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id));
    }

    private async Task<BomDto> ToDtoAsync(Bom bom, CancellationToken cancellationToken)
    {
        // The company's saved BOMs give most rates; a BOM not saved yet (or just changed) may name materials none of them has.
        var context = await CostContextAsync(bom.CompanyId, cancellationToken).ConfigureAwait(false);
        var missing = bom.Materials.Select(m => m.ItemId).Where(i => !context.Valuation.ContainsKey(i)).ToList();
        if (missing.Count > 0)
        {
            foreach (var (item, rate) in await costs.ValuationRatesAsync(bom.CompanyId, missing, cancellationToken).ConfigureAwait(false))
            {
                context.Valuation[item] = rate;
            }
        }

        return ToDto(bom, context);
    }

    private static BomDto ToDto(Bom b, CostContext context)
    {
        BomCost? cost = null;
        string? problem = null;
        try
        {
            // A BOM's own item is costed by this BOM, never by the item's default (which may be another version); a path back to it is a cycle.
            cost = BomCosting.Roll(b, i => i == b.ItemId ? b : context.Defaults.GetValueOrDefault(i),
                i => context.Valuation.TryGetValue(i, out var r) ? r : null, w => context.Stations.GetValueOrDefault(w)?.HourRate ?? 0m);
        }
        catch (DomainException ex)
        {
            problem = ex.Message;
        }

        var materials = b.Materials.Select((m, i) => new BomMaterialDto(m.ItemId, m.ItemCode, m.ItemName, m.Uom, m.Qty, m.Rate, cost?.Materials[i].Rate ?? 0m,
            cost?.Materials[i].Amount ?? 0m, (cost?.Materials[i].Source ?? CostSource.None).ToString(), context.Defaults.GetValueOrDefault(m.ItemId)?.Id)).ToList();
        var operations = b.Operations.Select((o, i) => new BomOperationDto(o.Sequence, o.Name, o.WorkstationId, context.Stations.GetValueOrDefault(o.WorkstationId)?.Code ?? "?",
            o.Minutes, cost?.Operations[i].HourRate ?? 0m, cost?.Operations[i].Amount ?? 0m)).ToList();
        var outputs = b.Outputs.Select(o => new BomOutputDto(o.ItemId, o.ItemCode, o.ItemName, o.Uom, o.Qty, o.Kind.ToString(), o.Rate, Rounding.ToCurrency(o.Qty * o.Rate))).ToList();
        return new BomDto(b.Id, b.CompanyId, b.Name, b.ItemId, b.ItemCode, b.ItemName, b.Uom, b.Version, b.Quantity, b.Status.ToString(), b.IsDefault, b.Remark,
            materials, operations, outputs, cost?.MaterialTotal ?? 0m, cost?.OperatingTotal ?? 0m, cost?.OutputCreditTotal ?? 0m, cost?.Total ?? 0m,
            cost is null ? 0m : BomCosting.UnitCost(b, cost), problem);
    }

    private async Task<Result<BomDto>> SaveAsync(Bom bom, CancellationToken cancellationToken)
    {
        bom.ModifiedAt = clock.GetUtcNow();
        bom.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(bom, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Bom?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var bom = await boms.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return bom is not null && await access.CanAccessAsync(bom.CompanyId, cancellationToken).ConfigureAwait(false) ? bom : null;
    }
}
