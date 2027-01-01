using Gebeta.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.Manufacturing.Domain.WorkOrders;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Application;

/// <summary>A work order by a BOM (<paramref name="BomId"/>), or by the item's default BOM (<paramref name="ItemId"/>).</summary>
public sealed record CreateWorkOrderCommand(Guid CompanyId, Guid? BomId, Guid? ItemId, decimal Quantity, DateOnly PlannedStart, string? Remark, Guid? AmendedFromId = null)
    : ICommand<WorkOrderDto>;

/// <summary>Deletes a draft work order: never released, it has no job cards and nothing was issued.</summary>
public sealed record DeleteWorkOrderCommand(Guid Id) : ICommand<WorkOrderDto>;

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

/// <summary>Stock movements for work orders (Stock's capability), or none without Stock.</summary>
public interface IProductionStockAccess
{
    bool Available { get; }

    Task<(ProductionStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken);

    Task<(ProductionStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken);

    Task<ProductionStockValues> ValuesAsync(Guid companyId, string workOrderNumber, CancellationToken cancellationToken);

    Task<(ProductionStockMovement? Movement, string? Problem)> IssueToExpenseAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<ProductionStockLine> lines, CancellationToken cancellationToken);
}

public sealed record IssueLineInput(Guid ItemId, decimal Qty, Guid WarehouseId);

/// <summary>With Stock: issues materials from warehouses into the order's work in progress.</summary>
public sealed record IssueMaterialsCommand(Guid Id, DateOnly Date, IReadOnlyList<IssueLineInput> Lines) : ICommand<WorkOrderDto>;

/// <summary>With Stock: receives <paramref name="Qty"/> made into <paramref name="WarehouseId"/>, with its by-products (into <paramref name="OutputWarehouseId"/>, or the same).</summary>
public sealed record ReceiveProductionCommand(Guid Id, DateOnly Date, decimal Qty, Guid WarehouseId, Guid? OutputWarehouseId) : ICommand<WorkOrderDto>;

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
    IProductionStockAccess production,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IManufacturingNumbers numbers,
    IManufacturingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateWorkOrderCommand, WorkOrderDto>, ICommandHandler<UpdateWorkOrderCommand, WorkOrderDto>, ICommandHandler<WorkOrderActionCommand, WorkOrderDto>,
      ICommandHandler<DeleteWorkOrderCommand, WorkOrderDto>,
      ICommandHandler<RecordProductionCommand, WorkOrderDto>, ICommandHandler<RecordMaterialsUsedCommand, WorkOrderDto>, IQueryHandler<GetWorkOrderQuery, WorkOrderDto>,
      IQueryHandler<ListWorkOrdersQuery, IReadOnlyList<WorkOrderDto>>, ICommandHandler<LogTimeCommand, JobCardDto>, ICommandHandler<CompleteJobCardCommand, JobCardDto>,
      IQueryHandler<GetJobCardQuery, JobCardDto>, IQueryHandler<ListOpenJobCardsQuery, IReadOnlyList<JobCardDto>>,
      ICommandHandler<IssueMaterialsCommand, WorkOrderDto>, ICommandHandler<ReceiveProductionCommand, WorkOrderDto>
{
    private const string StockInstead = "With Stock installed, issue materials and receive what was made instead; Stock values them.";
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
                command.Remark,
                bom.Outputs.Select(o => (o.ItemId, o.ItemCode, o.ItemName, o.Uom, o.Qty, o.Kind.ToString(), o.Rate)).ToList());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DocumentLifecycle.AmendAsync(unitOfWork, order, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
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

    public async Task<Result<WorkOrderDto>> Handle(DeleteWorkOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Work order", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    public async Task<Result<WorkOrderDto>> Handle(UpdateWorkOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, o => o.SetQuantity(command.Quantity, command.PlannedStart, command.Remark), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(WorkOrderActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var order = await LockedAsync(command.Id, cancellationToken).ConfigureAwait(false);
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
                case WorkOrderAction.Close:
                    order.Close();
                    if (production.Available)
                    {
                        await AbsorbOperatingCostAsync(order, DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime), cancellationToken).ConfigureAwait(false);
                        await SettleAsync(order, DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime), cancellationToken).ConfigureAwait(false);
                    }

                    break;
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

        return await SaveAsync(order, transaction, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(RecordProductionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (production.Available)
        {
            return Error.Validation(StockInstead);
        }

        return await ChangeAsync(command.Id, o => o.RecordProduction(command.Qty), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(RecordMaterialsUsedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (production.Available)
        {
            return Error.Validation(StockInstead);
        }

        return await ChangeAsync(command.Id, o => o.RecordMaterialsUsed((command.Lines ?? []).GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Last().UsedQty)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(IssueMaterialsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!production.Available)
        {
            return Error.Validation("Stock is not installed: record the materials used on the order.");
        }

        // Locked before Stock is asked, so a second issue or receipt at the same moment waits and is checked against what this one did.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var order = await LockedAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Work order", command.Id);
        }

        var lines = (command.Lines ?? []).Where(l => l.Qty > 0m).ToList();
        if (order.State is not (WorkOrderState.NotStarted or WorkOrderState.InProcess) || lines.Count == 0
            || lines.Any(l => order.Materials.All(m => m.ItemId != l.ItemId)))
        {
            return Error.Validation("Issue the order's own materials, with quantities, while it is open.");
        }

        var (movement, problem) = await production.IssueAsync(order.CompanyId, order.Name!, command.Date,
            lines.Select(l => new ProductionStockLine(l.ItemId, l.Qty, null, l.WarehouseId)).ToList(), cancellationToken).ConfigureAwait(false);
        if (movement is null)
        {
            return Error.Validation(problem ?? "Stock refused the issue.");
        }

        order.RecordIssue(lines.GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Sum(l => l.Qty)),
            new WorkOrderMovement("Issue", movement.Number, command.Date, movement.Value, movement.EntryId));
        return await SaveAsync(order, transaction, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WorkOrderDto>> Handle(ReceiveProductionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!production.Available)
        {
            return Error.Validation("Stock is not installed: record what was made on the order.");
        }

        // Locked before Stock is asked, so a second issue or receipt at the same moment waits and is checked against what this one did.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var order = await LockedAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Work order", command.Id);
        }

        decimal mainValue;
        IReadOnlyList<(WorkOrderOutput Output, decimal Qty, decimal Value)> outputs;
        try
        {
            // Operating cost logged on the job cards so far goes into work in progress before what was made takes its share out.
            await AbsorbOperatingCostAsync(order, command.Date, cancellationToken).ConfigureAwait(false);
            (mainValue, outputs) = order.ProductionValue(command.Qty);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var lines = new List<ProductionStockLine> { new(order.ItemId, command.Qty, Math.Round(mainValue / command.Qty, 6), command.WarehouseId) };
        lines.AddRange(outputs.Select(o => new ProductionStockLine(o.Output.ItemId, o.Qty, o.Output.Rate, command.OutputWarehouseId ?? command.WarehouseId)));
        var (movement, problem) = await production.ReceiveAsync(order.CompanyId, order.Name!, command.Date, lines, cancellationToken).ConfigureAwait(false);
        if (movement is null)
        {
            return Error.Validation(problem ?? "Stock refused the receipt.");
        }

        order.RecordReceipt(command.Qty, new WorkOrderMovement("Receipt", movement.Number, command.Date, movement.Value, movement.EntryId));
        if (order.State == WorkOrderState.Completed)
        {
            await SettleAsync(order, command.Date, cancellationToken).ConfigureAwait(false); // the last of it: what rounding or repricing left goes to variance
        }

        return await SaveAsync(order, transaction, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Takes the job cards' operating cost not yet absorbed into work in progress: Dr 1350 / Cr each cost component's account and cost centre (5200 when it
    /// names none). What each account has already absorbed for the order is kept on its movements, so only the difference is journalled.
    /// </summary>
    private async Task AbsorbOperatingCostAsync(WorkOrder order, DateOnly date, CancellationToken cancellationToken)
    {
        var stations = (await workstations.ListAsync(order.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var actual = new Dictionary<AbsorptionAccount, decimal>();
        foreach (var card in (await orders.JobCardsAsync(order.Id, cancellationToken).ConfigureAwait(false)).Where(c => c.Status != JobCardStatus.Cancelled))
        {
            if (stations.GetValueOrDefault(card.WorkstationId) is not { } station)
            {
                continue;
            }

            foreach (var (account, amount) in OperatingCostSplit.Split(station, card.ActualMinutes))
            {
                actual[account] = actual.GetValueOrDefault(account) + amount;
            }
        }

        foreach (var m in order.Movements.Where(m => m.Kind == "Overhead"))
        {
            var account = new AbsorptionAccount(m.AccountCode, m.CostCenterId);
            actual[account] = actual.GetValueOrDefault(account) - m.Value;
        }

        var due = actual.Where(x => x.Value != 0m).OrderBy(x => x.Key.AccountCode ?? ProductionAccounts.OverheadAbsorbed, StringComparer.Ordinal).ToList();
        if (due.Count == 0)
        {
            return;
        }

        var number = $"{order.Name}-OH{order.Movements.Where(m => m.Kind == "Overhead").Select(m => m.Number).Distinct().Count() + 1}";
        foreach (var (account, amount) in due)
        {
            order.AbsorbOperatingCost(new WorkOrderMovement("Overhead", number, date, amount, null, account.AccountCode, account.CostCenterId));
        }

        // Dr work in progress for the total; each account is credited its share (debited back if its time was corrected down).
        var total = due.Sum(x => x.Value);
        var lines = new List<ManufacturingJournalLine> { total > 0m ? new(ProductionAccounts.WorkInProgress, total, 0m) : new(ProductionAccounts.WorkInProgress, 0m, -total) };
        lines.AddRange(due.Select(x => x.Value > 0m
            ? new ManufacturingJournalLine(x.Key.AccountCode ?? ProductionAccounts.OverheadAbsorbed, 0m, x.Value, x.Key.CostCenterId)
            : new ManufacturingJournalLine(x.Key.AccountCode ?? ProductionAccounts.OverheadAbsorbed, -x.Value, 0m, x.Key.CostCenterId)));
        if (total == 0m)
        {
            lines.RemoveAt(0);
        }

        unitOfWork.Publish(new ManufacturingJournalRequested(Guid.CreateVersion7(), number, order.CompanyId, date, $"Operating cost of {order.Name} ({order.ItemCode})",
            lines, clock.GetUtcNow()));
    }

    /// <summary>Writes off what is left in work in progress for the order, at the values Stock gives its entries now: Dr 5300 / Cr 1350 (or the reverse).</summary>
    private async Task SettleAsync(WorkOrder order, DateOnly date, CancellationToken cancellationToken)
    {
        var values = await production.ValuesAsync(order.CompanyId, order.Name!, cancellationToken).ConfigureAwait(false);
        var number = $"{order.Name}-VAR";
        var variance = order.SettleVariance(values.Issued, values.Received, number, date);
        if (variance != 0m)
        {
            Journal(order, number, date, $"Production variance of {order.Name} ({order.ItemCode})", ProductionAccounts.Variance, ProductionAccounts.WorkInProgress, variance);
        }
    }

    private void Journal(WorkOrder order, string number, DateOnly date, string remark, string debit, string credit, decimal amount)
    {
        var (dr, cr) = amount > 0m ? (debit, credit) : (credit, debit);
        var value = Math.Abs(amount);
        unitOfWork.Publish(new ManufacturingJournalRequested(Guid.CreateVersion7(), number, order.CompanyId, date, remark,
            [new ManufacturingJournalLine(dr, value, 0m), new ManufacturingJournalLine(cr, 0m, value)], clock.GetUtcNow()));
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
        var found = await orders.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, found, cancellationToken).ConfigureAwait(false);
        foreach (var order in found.OrderByDescending(o => o.PostingDate).ThenByDescending(o => o.Name, StringComparer.Ordinal))
        {
            list.Add(ToDto(order, await orders.JobCardsAsync(order.Id, cancellationToken).ConfigureAwait(false), stations, links.GetValueOrDefault(order.Id)));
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

        // The order locked: time logged on its cards at the same moment as a receipt or another log waits, and no log is lost.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var order = (await orders.GetForUpdateAsync(card.WorkOrderId, cancellationToken).ConfigureAwait(false))!;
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
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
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
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var order = await LockedAsync(id, cancellationToken).ConfigureAwait(false);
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

        return await SaveAsync(order, transaction, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<WorkOrderDto>> SaveAsync(WorkOrder order, ITransactionScope transaction, CancellationToken cancellationToken)
    {
        Touch(order);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The order under a row lock until the transaction ends, if the user may work in its company.</summary>
    private async Task<WorkOrder?> LockedAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await orders.GetForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
        return order is not null && await access.CanAccessAsync(order.CompanyId, cancellationToken).ConfigureAwait(false) ? order : null;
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
            (await workstations.ListAsync(order.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id),
            await DocumentLifecycle.LinksAsync(unitOfWork, order, cancellationToken).ConfigureAwait(false));

    private WorkOrderDto ToDto(WorkOrder o, IReadOnlyList<JobCard> cards, Dictionary<Guid, Workstation> stations, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links)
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
            operations.Sum(x => x.PlannedCost), operations.Sum(x => x.ActualCost), production.Available, o.IssuedValue, o.AbsorbedOperatingCost, o.ReceivedValue,
            o.VarianceValue, o.WipBalance,
            o.Outputs.Select(x => new WorkOrderOutputDto(x.ItemId, x.ItemCode, x.ItemName, x.Uom, Math.Round(x.QtyPerUnit * o.Quantity, 3), x.Kind, x.Rate)).ToList(),
            o.Movements.Select(m => new WorkOrderMovementDto(m.Kind, m.Number, m.Date, m.Value, m.EntryId)).ToList(),
            o.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
    }

    private static JobCardDto ToCardDto(JobCard c) => new(c.Id, c.Name, c.WorkOrderId, c.WorkOrderName, c.Sequence, c.OperationName, c.WorkstationId, c.WorkstationCode,
        c.Machine, c.ForQty, c.PlannedMinutes, c.ActualMinutes, c.CompletedQty, c.Status.ToString(),
        c.TimeLogs.Select(l => new JobCardTimeLogDto(l.EmployeeId, l.Operator, l.From, l.To, l.Minutes, l.CompletedQty)).ToList());
}
