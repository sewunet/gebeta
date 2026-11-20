using Gebeta.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.Manufacturing.Domain.WorkOrders;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Application;

/// <summary>A work order by a BOM (<paramref name="BomId"/>), or by the item's default BOM (<paramref name="ItemId"/>).</summary>
public sealed record CreateWorkOrderCommand(Guid CompanyId, Guid? BomId, Guid? ItemId, decimal Quantity, DateOnly PlannedStart, string? Remark) : ICommand<WorkOrderDto>;

public sealed record UpdateWorkOrderCommand(Guid Id, decimal Quantity, DateOnly PlannedStart, string? Remark) : ICommand<WorkOrderDto>;

public enum WorkOrderAction
{
    Submit,
    Stop,
    Resume,
    Close,
    Cancel,
}

public sealed record WorkOrderActionCommand(Guid Id, WorkOrderAction Action) : ICommand<WorkOrderDto>;

public sealed record RecordProductionCommand(Guid Id, decimal Qty) : ICommand<WorkOrderDto>;

public sealed record MaterialUsedInput(Guid ItemId, decimal UsedQty);

public sealed record RecordMaterialsUsedCommand(Guid Id, IReadOnlyList<MaterialUsedInput> Lines) : ICommand<WorkOrderDto>;

public sealed record GetWorkOrderQuery(Guid Id) : IQuery<WorkOrderDto>;

public sealed record ListWorkOrdersQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<WorkOrderDto>>;

/// <param name="EmployeeId">An employee of the company; or give <paramref name="Operator"/>, a name, for someone who is not one (a contractor).</param>
public sealed record LogTimeCommand(Guid JobCardId, Guid? EmployeeId, string? Operator, DateTimeOffset From, DateTimeOffset To, decimal CompletedQty) : ICommand<JobCardDto>;

public sealed record CompleteJobCardCommand(Guid JobCardId) : ICommand<JobCardDto>;

public sealed record GetJobCardQuery(Guid Id) : IQuery<JobCardDto>;

/// <summary>The company's job cards still to do (open or in progress), for the shop floor.</summary>
public sealed record ListOpenJobCardsQuery(Guid CompanyId) : IQuery<IReadOnlyList<JobCardDto>>;

/// <summary>Work orders and their job cards (docs/modules/manufacturing.md).</summary>
public sealed class WorkOrderHandler(
    IWorkOrderRepository orders,
    IBomRepository boms,
    IWorkstationRepository workstations,
    IQueryHandler<GetBomQuery, BomDto> bomCosts,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IManufacturingNumbers numbers,
    IManufacturingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateWorkOrderCommand, WorkOrderDto>, ICommandHandler<UpdateWorkOrderCommand, WorkOrderDto>, ICommandHandler<WorkOrderActionCommand, WorkOrderDto>,
      ICommandHandler<RecordProductionCommand, WorkOrderDto>, ICommandHandler<RecordMaterialsUsedCommand, WorkOrderDto>, IQueryHandler<GetWorkOrderQuery, WorkOrderDto>,
      IQueryHandler<ListWorkOrdersQuery, IReadOnlyList<WorkOrderDto>>, ICommandHandler<LogTimeCommand, JobCardDto>, ICommandHandler<CompleteJobCardCommand, JobCardDto>,
      IQueryHandler<GetJobCardQuery, JobCardDto>, IQueryHandler<ListOpenJobCardsQuery, IReadOnlyList<JobCardDto>>
{
    public const string WorkOrderPattern = "WO-.FY.-.#####";
    public const string JobCardPattern = "JC-.FY.-.#####";
    private const string JobCardType = "Job Card";

    public async Task<Result<WorkOrderDto>> Handle(CreateWorkOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        Bom? bom = command.BomId is { } bomId
            ? await boms.GetAsync(bomId, cancellationToken).ConfigureAwait(false)
            : command.ItemId is { } itemId
                ? (await boms.ListAsync(command.CompanyId, itemId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(b => b.IsDefault)
                : null;
        if (bom is null || bom.CompanyId != command.CompanyId || bom.Status != BomStatus.Submitted)
        {
            return Error.Validation(command.BomId is null
                ? "The item has no default BOM; submit one first."
                : "Choose a submitted BOM of this company.");
        }

        var cost = await bomCosts.Handle(new GetBomQuery(bom.Id), cancellationToken).ConfigureAwait(false);
        if (cost.IsFailure)
        {
            return cost.Error!;
        }

        var stations = (await workstations.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        WorkOrder order;
        try
        {
            order = WorkOrder.Create(command.CompanyId, command.PlannedStart, bom.ItemId, bom.ItemCode, bom.ItemName, bom.Uom, bom.Id, bom.Name, bom.Quantity, command.Quantity,
                cost.Value.UnitCost,
                cost.Value.Materials.Select(m => (m.ItemId, m.ItemCode, m.ItemName, m.Uom, m.Qty, m.Rate)).ToList(),
                bom.Operations.Select(o => (o.Sequence, o.Name, o.WorkstationId, stations.GetValueOrDefault(o.WorkstationId)?.Code ?? "?",
                    stations.GetValueOrDefault(o.WorkstationId)?.Machines ?? 1, o.Minutes)).ToList(),
                command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        order.AssignName(await numbers.NextAsync(command.CompanyId, order.DocumentType, WorkOrderPattern, command.PlannedStart, cancellationToken).ConfigureAwait(false));
        order.CreatedAt = clock.GetUtcNow();
        order.CreatedBy = currentUser.Username;
        orders.Add(order);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(UpdateWorkOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, o => o.SetQuantity(command.Quantity, command.PlannedStart, command.Remark), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(WorkOrderActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Work order", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case WorkOrderAction.Submit:
                    order.Submit();
                    await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
                    {
                        // One job card per operation and machine; each card's time is the time per unit × its own quantity.
                        foreach (var group in order.PlanJobCards().GroupBy(p => p.Operation.Sequence))
                        {
                            var machine = 0;
                            foreach (var (operation, qty, minutes) in group)
                            {
                                var name = await numbers.NextAsync(order.CompanyId, JobCardType, JobCardPattern, order.PostingDate, cancellationToken).ConfigureAwait(false);
                                var card = JobCard.Create(order.CompanyId, name, order.Id, order.Name!, operation, ++machine, qty, minutes);
                                card.CreatedAt = clock.GetUtcNow();
                                card.CreatedBy = currentUser.Username;
                                orders.Add(card);
                            }
                        }

                        Touch(order);
                        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                    }

                    return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
                case WorkOrderAction.Stop: order.Stop(); break;
                case WorkOrderAction.Resume: order.Resume(); break;
                case WorkOrderAction.Close: order.Close(); break;
                default:
                    order.Cancel();
                    foreach (var card in await orders.JobCardsAsync(order.Id, cancellationToken).ConfigureAwait(false))
                    {
                        card.Cancel();
                    }

                    break;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(RecordProductionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, o => o.RecordProduction(command.Qty), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(RecordMaterialsUsedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, o => o.RecordMaterialsUsed((command.Lines ?? []).GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Last().UsedQty)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(GetWorkOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return order is null ? Error.NotFound("Work order", query.Id) : await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<WorkOrderDto>>> Handle(ListWorkOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var stations = (await workstations.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var list = new List<WorkOrderDto>();
        foreach (var order in (await orders.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false))
                     .OrderByDescending(o => o.PostingDate).ThenByDescending(o => o.Name, StringComparer.Ordinal))
        {
            list.Add(ToDto(order, await orders.JobCardsAsync(order.Id, cancellationToken).ConfigureAwait(false), stations));
        }

        return list;
    }

    public async Task<Result<JobCardDto>> Handle(LogTimeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var card = await AccessibleCardAsync(command.JobCardId, cancellationToken).ConfigureAwait(false);
        if (card is null)
        {
            return Error.NotFound("Job card", command.JobCardId);
        }

        var name = command.Operator?.Trim();
        if (command.EmployeeId is { } employeeId)
        {
            var employee = await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false);
            if (employee is null || employee.CompanyId != card.CompanyId)
            {
                return Error.Validation("The operator must be an employee of this company.");
            }

            name = employee.FullName;
        }

        var order = (await orders.GetAsync(card.WorkOrderId, cancellationToken).ConfigureAwait(false))!;
        try
        {
            order.MarkStarted(); // also refuses time on a stopped, closed or finished order
            card.Log(new JobCardTimeLog(command.EmployeeId, name ?? string.Empty, command.From, command.To, command.CompletedQty));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(order);
        card.ModifiedAt = clock.GetUtcNow();
        card.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToCardDto(card);
    }

    public async Task<Result<JobCardDto>> Handle(CompleteJobCardCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var card = await AccessibleCardAsync(command.JobCardId, cancellationToken).ConfigureAwait(false);
        if (card is null)
        {
            return Error.NotFound("Job card", command.JobCardId);
        }

        try
        {
            card.Complete();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        card.ModifiedAt = clock.GetUtcNow();
        card.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToCardDto(card);
    }

    public async Task<Result<JobCardDto>> Handle(GetJobCardQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var card = await AccessibleCardAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return card is null ? Error.NotFound("Job card", query.Id) : ToCardDto(card);
    }

    public async Task<Result<IReadOnlyList<JobCardDto>>> Handle(ListOpenJobCardsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return Result.Success<IReadOnlyList<JobCardDto>>((await orders.OpenJobCardsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToCardDto).ToList());
    }

    private async Task<Result<WorkOrderDto>> ChangeAsync(Guid id, Action<WorkOrder> change, CancellationToken cancellationToken)
    {
        var order = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Work order", id);
        }

        try
        {
            change(order);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(order, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<WorkOrderDto>> SaveAsync(WorkOrder order, CancellationToken cancellationToken)
    {
        Touch(order);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    private void Touch(WorkOrder order)
    {
        order.ModifiedAt = clock.GetUtcNow();
        order.ModifiedBy = currentUser.Username;
    }

    private async Task<WorkOrder?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return order is not null && await access.CanAccessAsync(order.CompanyId, cancellationToken).ConfigureAwait(false) ? order : null;
    }

    private async Task<JobCard?> AccessibleCardAsync(Guid id, CancellationToken cancellationToken)
    {
        var card = await orders.GetJobCardAsync(id, cancellationToken).ConfigureAwait(false);
        return card is not null && await access.CanAccessAsync(card.CompanyId, cancellationToken).ConfigureAwait(false) ? card : null;
    }

    private async Task<WorkOrderDto> ToDtoAsync(WorkOrder order, CancellationToken cancellationToken) =>
        ToDto(order, await orders.JobCardsAsync(order.Id, cancellationToken).ConfigureAwait(false),
            (await workstations.ListAsync(order.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id));

    private static WorkOrderDto ToDto(WorkOrder o, IReadOnlyList<JobCard> cards, Dictionary<Guid, Workstation> stations)
    {
        var live = cards.Where(c => c.Status != JobCardStatus.Cancelled).ToList();
        var operations = o.Operations.Select(op =>
        {
            var rate = stations.GetValueOrDefault(op.WorkstationId)?.HourRate ?? 0m;
            var planned = op.PlannedMinutes(o.Quantity);
            var actual = live.Where(c => c.Sequence == op.Sequence).Sum(c => c.ActualMinutes);
            return new WorkOrderOperationDto(op.Sequence, op.Name, op.WorkstationId, op.WorkstationCode, op.Machines, planned, actual, rate,
                Rounding.ToCurrency(planned / 60m * rate), Rounding.ToCurrency(actual / 60m * rate));
        }).ToList();
        var materials = o.Materials.Select(m => new WorkOrderMaterialDto(m.ItemId, m.ItemCode, m.ItemName, m.Uom, m.RequiredQty, m.UsedQty, m.Rate,
            Rounding.ToCurrency(m.RequiredQty * m.Rate), Rounding.ToCurrency(m.UsedQty * m.Rate))).ToList();
        return new WorkOrderDto(o.Id, o.Name, o.CompanyId, o.ItemId, o.ItemCode, o.ItemName, o.Uom, o.BomId, o.BomName, o.Quantity, o.ProducedQty, o.PostingDate,
            o.DocStatus.ToString(), o.State.ToString(), o.Remark, materials, operations,
            cards.OrderBy(c => c.Sequence).ThenBy(c => c.Machine).Select(ToCardDto).ToList(),
            Rounding.ToCurrency(o.PlannedUnitCost * o.Quantity), materials.Sum(m => m.PlannedAmount), materials.Sum(m => m.UsedAmount),
            operations.Sum(x => x.PlannedCost), operations.Sum(x => x.ActualCost));
    }

    private static JobCardDto ToCardDto(JobCard c) => new(c.Id, c.Name, c.WorkOrderId, c.WorkOrderName, c.Sequence, c.OperationName, c.WorkstationId, c.WorkstationCode,
        c.Machine, c.ForQty, c.PlannedMinutes, c.ActualMinutes, c.CompletedQty, c.Status.ToString(),
        c.TimeLogs.Select(l => new JobCardTimeLogDto(l.EmployeeId, l.Operator, l.From, l.To, l.Minutes, l.CompletedQty)).ToList());
}
