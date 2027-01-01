using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;
using Gebeta.Stock.Domain.Requests;

namespace Gebeta.Stock.Application;

public interface IStockUnitOfWork : IUnitOfWork;

public interface IStockNumbers : IDocumentNumbers;

public sealed record ListWarehousesQuery(Guid CompanyId) : IQuery<IReadOnlyList<WarehouseDto>>;

/// <param name="IsTransit">Goods on the road between our warehouses (see <see cref="Warehouse.IsTransit"/>).</param>
public sealed record CreateWarehouseCommand(Guid CompanyId, string Code, string Name, string? StockAccountCode, bool IsTransit = false) : ICommand<WarehouseDto>;

public sealed record GetItemStockSettingQuery(Guid ItemId) : IQuery<ItemStockSettingDto>;

public sealed record SetItemValuationCommand(Guid ItemId, ValuationMethod Method) : ICommand<ItemStockSettingDto>;

/// <param name="FinalWarehouseId">A dispatch (a transfer into a transit warehouse): where the goods are going.</param>
/// <param name="Unit">One of the item's other units when the quantity and rate are in it; null for the stock unit.</param>
/// <param name="Batches">For an item kept in batches: on a receipt, the batches received (with their expiry); on an issue or transfer, the batches chosen (the rest
/// is taken automatically, the one that expires first first). Quantities in the stock unit.</param>
/// <param name="Serials">For an item kept by serial number: on a receipt, every unit's serial number; on a delivery or return, those that go; on a count, those found.</param>
public sealed record StockEntryLineInput(Guid ItemId, decimal Qty, decimal? Rate, Guid? SourceWarehouseId, Guid? TargetWarehouseId, Guid? FinalWarehouseId = null, string? Unit = null,
    IReadOnlyList<BatchQtyDto>? Batches = null, IReadOnlyList<string>? Serials = null);

/// <param name="PartyId">Supplier (goods received) or customer (goods delivered); sets the counter account default to 2150 or 5000.</param>
public sealed record CreateStockEntryCommand(Guid CompanyId, StockEntryPurpose Purpose, DateOnly PostingDate, IReadOnlyList<StockEntryLineInput> Lines,
    string? CounterAccountCode, string? Remark, Guid? PartyId = null, string? Reference = null, Guid? MaterialRequestId = null, bool IsReturn = false, bool WriteOff = false,
    bool BatchFromReference = false, Guid? AmendedFromId = null) : ICommand<StockEntryDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateStockEntryCommand(Guid Id, CreateStockEntryCommand Body) : ICommand<StockEntryDto>;

public sealed record DeleteStockEntryCommand(Guid Id) : ICommand<StockEntryDto>;

public sealed record SubmitStockEntryCommand(Guid Id) : ICommand<StockEntryDto>;

public sealed record CancelStockEntryCommand(Guid Id) : ICommand<StockEntryDto>;

public sealed record GetStockEntryQuery(Guid Id) : IQuery<StockEntryDto>;

public sealed record ListStockEntriesQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<StockEntryDto>>;

public sealed record StockBalanceQuery(Guid CompanyId, DateOnly AsOf) : IQuery<StockBalanceDto>;

public sealed record StockLedgerQuery(Guid CompanyId, Guid ItemId, Guid? WarehouseId, DateOnly From, DateOnly To) : IQuery<StockLedgerDto>;

/// <summary>Stock held for open sales orders (from Selling; none without it).</summary>
public interface IStockReservations
{
    Task<IReadOnlyList<(Guid ItemId, Guid? WarehouseId, decimal Qty)>> ReservedAsync(Guid companyId, CancellationToken cancellationToken);
}

public sealed class StockHandler(
    IStockRepository stock,
    IItemDirectory items,
    IPartyDirectory parties,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IStockNumbers numbers,
    IStockUnitOfWork unitOfWork,
    StockReposter reposter,
    TimeProvider clock,
    IMaterialRequestRepository requests,
    IStockReservations reservations)
    : IQueryHandler<ListWarehousesQuery, IReadOnlyList<WarehouseDto>>,
      ICommandHandler<CreateWarehouseCommand, WarehouseDto>,
      IQueryHandler<GetItemStockSettingQuery, ItemStockSettingDto>,
      ICommandHandler<SetItemValuationCommand, ItemStockSettingDto>,
      ICommandHandler<CreateStockEntryCommand, StockEntryDto>,
      ICommandHandler<UpdateStockEntryCommand, StockEntryDto>,
      ICommandHandler<DeleteStockEntryCommand, StockEntryDto>,
      ICommandHandler<SubmitStockEntryCommand, StockEntryDto>,
      ICommandHandler<CancelStockEntryCommand, StockEntryDto>,
      IQueryHandler<GetStockEntryQuery, StockEntryDto>,
      IQueryHandler<ListStockEntriesQuery, IReadOnlyList<StockEntryDto>>,
      IQueryHandler<StockBalanceQuery, StockBalanceDto>,
      IQueryHandler<StockLedgerQuery, StockLedgerDto>
{
    public const string DefaultPattern = "STE-.FY.-.#####";

    public async Task<Result<IReadOnlyList<WarehouseDto>>> Handle(ListWarehousesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return Result.Success<IReadOnlyList<WarehouseDto>>((await stock.ListWarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList());
    }

    public async Task<Result<WarehouseDto>> Handle(CreateWarehouseCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var created = Warehouse.Create(command.CompanyId, command.Code, command.Name, command.StockAccountCode, command.IsTransit);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        if ((await stock.ListWarehousesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(w => w.Code == created.Value.Code))
        {
            return Error.Conflict($"Warehouse {created.Value.Code} already exists.");
        }

        created.Value.CreatedAt = clock.GetUtcNow();
        created.Value.CreatedBy = currentUser.Username;
        stock.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(created.Value);
    }

    public async Task<Result<ItemStockSettingDto>> Handle(GetItemStockSettingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var item = await AccessibleItemAsync(query.ItemId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return Error.NotFound("Item", query.ItemId);
        }

        var setting = (await stock.SettingsAsync(item.CompanyId, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(item.Id);
        return new ItemStockSettingDto(item.Id, (setting?.Method ?? ValuationMethod.MovingAverage).ToString(),
            await stock.HasMovementsAsync(item.Id, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<ItemStockSettingDto>> Handle(SetItemValuationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var item = await AccessibleItemAsync(command.ItemId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return Error.NotFound("Item", command.ItemId);
        }

        var hasMovements = await stock.HasMovementsAsync(item.Id, cancellationToken).ConfigureAwait(false);
        var setting = (await stock.SettingsAsync(item.CompanyId, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(item.Id);
        try
        {
            if (setting is null)
            {
                if (hasMovements && command.Method != ValuationMethod.MovingAverage)
                {
                    throw new DomainException("stock.method_fixed", "The valuation method cannot change once the item has stock movements.");
                }

                setting = StockItemSetting.Create(item.CompanyId, item.Id, command.Method);
                setting.CreatedAt = clock.GetUtcNow();
                stock.Add(setting);
            }
            else
            {
                setting.Change(command.Method, hasMovements);
                setting.ModifiedAt = clock.GetUtcNow();
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ItemStockSettingDto(item.Id, setting.Method.ToString(), hasMovements);
    }

    public async Task<Result<StockEntryDto>> Handle(CreateStockEntryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildEntryAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var entry = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, entry, command.AmendedFromId, AccessibleEntryAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        entry.AssignName(await numbers.NextAsync(command.CompanyId, entry.DocumentType, DefaultPattern, command.PostingDate, cancellationToken).ConfigureAwait(false));
        entry.CreatedAt = clock.GetUtcNow();
        entry.CreatedBy = currentUser.Username;
        stock.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await EntryDtoAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<StockEntryDto>> Handle(UpdateStockEntryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleEntryAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Stock entry", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildEntryAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await EntryDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<StockEntryDto>> Handle(DeleteStockEntryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleEntryAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Stock entry", command.Id);
        }

        var shown = await EntryDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The entry the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<StockEntry>> BuildEntryAsync(CreateStockEntryCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var warehouses = (await stock.ListWarehousesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var lines = new List<StockEntryLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            if (!item.IsStockItem)
            {
                return Error.Validation($"{item.Code} is not a stock item.");
            }

            if (l.SourceWarehouseId is { } s && !warehouses.ContainsKey(s) || l.TargetWarehouseId is { } t && !warehouses.ContainsKey(t)
                || l.FinalWarehouseId is { } f && !warehouses.ContainsKey(f))
            {
                return Error.Validation($"{item.Code}: the warehouse is not one of this company's warehouses.");
            }

            // Goods leave a transit warehouse only through a transfer receipt; nothing is received, issued or counted there directly.
            if (l.SourceWarehouseId is { } from && warehouses[from].IsTransit
                || l.TargetWarehouseId is { } to && warehouses[to].IsTransit && command.Purpose != StockEntryPurpose.Transfer)
            {
                return Error.Validation($"{item.Code}: goods in transit are taken in by a transfer receipt against their dispatch.");
            }

            var written = item.Read(l.Unit, l.Qty, l.Rate ?? 0m);
            if (written.IsFailure)
            {
                return written.Error!;
            }

            lines.Add(new StockEntryLine(item.Id, item.Code, item.Name, item.Uom, written.Value.Qty, l.Rate is null ? null : written.Value.Rate, l.SourceWarehouseId, l.TargetWarehouseId,
                0m, l.FinalWarehouseId, written.Value.Pack, Batches(l), l.Serials is { Count: > 0 } serials ? serials.Select(n => n.Trim()).Where(n => n.Length > 0).ToList() : null));
        }

        (Guid, string)? party = null;
        if (command.PartyId is { } partyId)
        {
            if (await parties.GetAsync(partyId, cancellationToken).ConfigureAwait(false) is not { } info || info.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Party", partyId);
            }

            party = (info.Id, info.Name);
        }

        var counter = command.CounterAccountCode;
        if (command.IsReturn)
        {
            if (party is null || string.IsNullOrWhiteSpace(command.Reference) || command.Purpose is not (StockEntryPurpose.Receipt or StockEntryPurpose.Issue))
            {
                return Error.Validation("A return is a receipt from a customer or an issue to a supplier, naming the customer or supplier and the order number.");
            }

            // Within what the order delivered (a customer's return) or received (a return to the supplier), less what was already returned.
            var previous = await stock.SubmittedByReferenceAsync(command.CompanyId, command.Reference.Trim(), cancellationToken).ConfigureAwait(false);
            var outward = command.Purpose == StockEntryPurpose.Receipt ? StockEntryPurpose.Issue : StockEntryPurpose.Receipt;
            var done = previous.Where(e => e.Purpose == outward && !e.IsReturn).SelectMany(e => e.Lines).GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => (Qty: g.Sum(l => l.Qty), Value: g.Sum(l => l.Value)));
            var returned = previous.Where(e => e.Purpose == command.Purpose && e.IsReturn).SelectMany(e => e.Lines).GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Sum(l => l.Qty));
            foreach (var group in lines.GroupBy(l => l.ItemId))
            {
                var left = done.GetValueOrDefault(group.Key).Qty - returned.GetValueOrDefault(group.Key);
                if (group.Sum(l => l.Qty) > left)
                {
                    return Error.Validation($"{group.First().ItemCode}: {left} can be returned against {command.Reference} ({(command.Purpose == StockEntryPurpose.Receipt ? "delivered" : "received")} less already returned).");
                }
            }

            // A customer's return comes back at the cost it went out at, reversing the cost of sales; a return to the supplier clears Stock Received But Not Billed.
            if (command.Purpose == StockEntryPurpose.Receipt)
            {
                lines = lines.Select(l => l.Rate is null && done.TryGetValue(l.ItemId, out var d) && d.Qty > 0 ? l with { Rate = Math.Round(d.Value / d.Qty, 4) } : l).ToList();
            }

            counter ??= command.Purpose == StockEntryPurpose.Receipt ? StockEntry.CostOfSales : StockEntry.StockReceivedNotBilled;
        }

        StockEntry entry;
        try
        {
            entry = StockEntry.Create(command.CompanyId, command.Purpose, command.PostingDate, lines, counter, command.Remark, party, command.Reference,
                warehouses.Values.Where(w => w.IsTransit).Select(w => w.Id).ToHashSet());
            if (command.IsReturn)
            {
                entry.MarkReturn();
            }

            if (command.WriteOff)
            {
                entry.MarkWriteOff();
            }

            if (command.BatchFromReference)
            {
                entry.NameBatchesAfterReference();
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (command.MaterialRequestId is { } requestId)
        {
            // An early answer; submitting checks the quantities again under a lock on the request.
            var request = await requests.GetAsync(requestId, cancellationToken).ConfigureAwait(false);
            if (request is null || request.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Material request", requestId);
            }

            var fulfilled = (await requests.FulfilledByEntriesAsync([requestId], null, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(requestId)
                ?? new Dictionary<Guid, decimal>();
            if ((RequestRefusal(request, entry) ?? request.CheckFulfilment(entry.Lines.Select(l => (l.ItemId, l.ItemCode, l.Qty)).ToList(), fulfilled)) is { } refusal)
            {
                return Error.Validation(refusal);
            }

            entry.FulfilRequest(request.Id);
        }

        return entry;
    }

    /// <summary>
    /// Writes the stock ledger through the valuation engine from the stock on the posting date, requests the value journal,
    /// then reposts every later movement (a backdated entry), all in one transaction.
    /// </summary>
    public async Task<Result<StockEntryDto>> Handle(SubmitStockEntryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await AccessibleEntryAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Error.NotFound("Stock entry", command.Id);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var submitted = await SubmitInTransactionAsync(entry, cancellationToken).ConfigureAwait(false);
        if (submitted.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return submitted;
    }

    /// <summary>Submits inside the caller's transaction (a transfer receipt posts its entries this way); on failure the caller rolls back.</summary>
    public async Task<Result<StockEntryDto>> SubmitInTransactionAsync(StockEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var warehouses = (await stock.ListWarehousesAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var pairs = Pairs(entry);
        if (entry.MaterialRequestId is { } requestId)
        {
            // Under the request's row lock: two issues against one request cannot together hand out more than was asked.
            var request = await requests.LockAsync(requestId, cancellationToken).ConfigureAwait(false);
            var before = (await requests.FulfilledByEntriesAsync([requestId], entry.Id, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(requestId)
                ?? new Dictionary<Guid, decimal>();
            if (request is null)
            {
                return Error.NotFound("Material request", requestId);
            }

            if ((RequestRefusal(request, entry) ?? request.CheckFulfilment(entry.Lines.Select(l => (l.ItemId, l.ItemCode, l.Qty)).ToList(), before)) is { } refusal)
            {
                return Error.Validation(refusal);
            }
        }

        await stock.LockAsync(pairs, cancellationToken).ConfigureAwait(false);
        var settings = await stock.SettingsAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false);
        var positions = new Dictionary<(Guid, Guid), StockPosition>();
        foreach (var pair in pairs)
        {
            var before = await stock.LastAtOrBeforeAsync(pair.Item, pair.Warehouse, entry.PostingDate, long.MaxValue, cancellationToken).ConfigureAwait(false);
            positions[pair] = new StockPosition(before?.State ?? ValuationState.Empty, before?.Method);
        }

        var methods = entry.Lines.Select(l => l.ItemId).Distinct()
            .ToDictionary(id => id, id => settings.GetValueOrDefault(id)?.Method ?? ValuationMethod.MovingAverage);

        BatchPostingResult? batched;
        SerialPostingResult? serialised;
        StockPostingResult posted;
        try
        {
            batched = await BatchesAsync(entry, pairs, cancellationToken).ConfigureAwait(false);
            serialised = await SerialsAsync(entry, pairs, cancellationToken).ConfigureAwait(false);
            posted = StockPosting.Post(entry, positions, methods, warehouses, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
            entry.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        foreach (var itemId in methods.Keys.Where(id => !settings.ContainsKey(id)))
        {
            stock.Add(StockItemSetting.Create(entry.CompanyId, itemId, methods[itemId])); // the method is fixed from the first movement on
        }

        stock.Add(posted.Rows);
        if (batched is not null)
        {
            foreach (var made in batched.NewBatches.Cast<Entity>().Concat(batched.Movements))
            {
                (made.CreatedAt, made.CreatedBy) = (clock.GetUtcNow(), currentUser.Username);
            }

            stock.Add(batched.NewBatches);
            stock.Add(batched.Movements);
        }

        if (serialised is not null)
        {
            foreach (var made in serialised.NewSerials.Cast<Entity>().Concat(serialised.Movements))
            {
                (made.CreatedAt, made.CreatedBy) = (clock.GetUtcNow(), currentUser.Username);
            }

            stock.Add(serialised.NewSerials);
            stock.Add(serialised.Movements);
        }

        entry.ModifiedAt = clock.GetUtcNow();
        entry.ModifiedBy = currentUser.Username;
        if (posted.JournalLines.Count > 0)
        {
            unitOfWork.Publish(new StockJournalRequested(entry.Id, entry.Name!, entry.CompanyId, entry.PostingDate,
                $"Stock {entry.Purpose.ToString().ToLowerInvariant()} {entry.Name}{(entry.Remark is null ? "" : ": " + entry.Remark)}",
                posted.JournalLines.Select(j => new StockJournalLine(j.AccountCode, j.Debit, j.Credit)).ToList(), entry.ModifiedAt.Value));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false); // gives the new rows their sequence
        try
        {
            // Every later movement of each item and warehouse is repriced from the new rows on.
            var seeds = posted.Rows.GroupBy(r => (r.ItemId, r.WarehouseId)).Select(g => ((g.Key.ItemId, g.Key.WarehouseId), Key(g.Max(r => r.Sequence), g.First().PostingDate)));
            await RepostAsync(entry, seeds, warehouses, settings, methods, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message); // the transaction is rolled back
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(entry, warehouses, await RequestNumberAsync(entry, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Cancels an entry at any point in history: its rows leave the ledger, its value is taken back out of the general
    /// ledger, and later movements are repriced. Refused if that would take stock below zero at any point.
    /// </summary>
    public async Task<Result<StockEntryDto>> Handle(CancelStockEntryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await AccessibleEntryAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Error.NotFound("Stock entry", command.Id);
        }

        if (entry.TransferReceiptId is not null)
        {
            return Error.Validation($"{entry.Name} was made by a transfer receipt; cancel the receipt instead.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var cancelled = await CancelInTransactionAsync(entry, cancellationToken).ConfigureAwait(false);
        if (cancelled.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return cancelled;
    }

    /// <summary>Cancels inside the caller's transaction (a transfer receipt cancels its entries this way); on failure the caller rolls back.</summary>
    public async Task<Result<StockEntryDto>> CancelInTransactionAsync(StockEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Purpose == StockEntryPurpose.Receipt && await stock.HasLiveLandedCostAsync(entry.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation($"{entry.Name} has landed costs; cancel them first.");
        }

        if (entry.ViaTransit)
        {
            await stock.LockDispatchAsync(entry.Id, cancellationToken).ConfigureAwait(false);
            if (await stock.HasLiveTransferReceiptAsync(entry.Id, cancellationToken).ConfigureAwait(false))
            {
                return Error.Validation($"{entry.Name} has been received; cancel its transfer receipt first.");
            }
        }

        var warehouses = (await stock.ListWarehousesAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var pairs = Pairs(entry);
        await stock.LockAsync(pairs, cancellationToken).ConfigureAwait(false);
        try
        {
            entry.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var rows = await stock.RowsForVoucherAsync(entry.Id, cancellationToken).ConfigureAwait(false);
        var signed = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            row.MarkCancelled();
            Add(signed, warehouses[row.WarehouseId].StockAccountCode, -row.ValueChange);
        }

        var batchMoves = await stock.BatchMovementsForVoucherAsync(entry.Id, cancellationToken).ConfigureAwait(false);
        foreach (var move in batchMoves)
        {
            move.MarkCancelled();
        }

        // Serial numbers go back where they were, unless one has moved since (then that movement is cancelled first).
        var serialMoves = await stock.SerialMovementsForVoucherAsync(entry.Id, cancellationToken).ConfigureAwait(false);
        if (serialMoves.Count > 0)
        {
            var moved = (await stock.SerialsByIdAsync(serialMoves.Select(m => m.SerialId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(x => x.Id);
            foreach (var move in serialMoves.Where(m => !m.IsCancelled).Reverse())
            {
                if (!moved.TryGetValue(move.SerialId, out var serial) || !move.StillHolds(serial))
                {
                    return Error.Validation($"Serial number {serial?.Number} has moved since {entry.Name}; cancel that first.");
                }

                move.Undo(serial);
                serial.ModifiedAt = clock.GetUtcNow();
                if (move.IsNew)
                {
                    stock.Remove(serial);
                }
            }
        }

        if (entry.Purpose != StockEntryPurpose.Transfer)
        {
            Add(signed, entry.CounterAccountCode, rows.Sum(r => r.ValueChange));
        }

        entry.ModifiedAt = clock.GetUtcNow();
        entry.ModifiedBy = currentUser.Username;
        PublishAdjustment(entry, signed, $"Cancelled {entry.Name}");
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (batchMoves.Count > 0)
        {
            // A batch that came in with this entry and has gone out since cannot be taken back.
            var balances = await stock.BatchBalancesAsync(entry.CompanyId, batchMoves.Select(m => m.ItemId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
            if (balances.FirstOrDefault(b => b.Qty < 0m && batchMoves.Any(m => m.BatchId == b.BatchId && m.WarehouseId == b.WarehouseId)) is { BatchId: var short_ } bad)
            {
                var batch = await stock.GetBatchAsync(short_, cancellationToken).ConfigureAwait(false);
                return Error.Validation($"Batch {batch?.Number} in {warehouses[bad.WarehouseId].Code} has gone out since {entry.Name}; cancel that first.");
            }
        }
        try
        {
            var settings = await stock.SettingsAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false);
            var seeds = rows.GroupBy(r => (r.ItemId, r.WarehouseId)).Select(g => ((g.Key.ItemId, g.Key.WarehouseId), Key(g.Min(r => r.Sequence) - 1, g.First().PostingDate)));
            await RepostAsync(entry, seeds, warehouses, settings, null, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(entry, warehouses, await RequestNumberAsync(entry, cancellationToken).ConfigureAwait(false));
    }

    private static (DateOnly Date, long Sequence) Key(long sequence, DateOnly date) => (date, sequence);

    private static void Add(Dictionary<string, decimal> signed, string account, decimal amount) => signed[account] = signed.GetValueOrDefault(account) + amount;

    private void PublishAdjustment(StockEntry voucher, Dictionary<string, decimal> signed, string remark) =>
        reposter.PublishAdjustment(voucher.Id, voucher.Name!, voucher.CompanyId, voucher.PostingDate, signed, remark);

    private Task RepostAsync(StockEntry trigger, IEnumerable<((Guid Item, Guid Warehouse) Pair, (DateOnly Date, long Sequence) After)> seeds,
        Dictionary<Guid, Warehouse> warehouses, IReadOnlyDictionary<Guid, StockItemSetting> settings, IReadOnlyDictionary<Guid, ValuationMethod>? methods,
        CancellationToken cancellationToken) =>
        reposter.RepostAsync(Pairs(trigger), trigger.Name!, seeds, warehouses, settings, methods, cancellationToken);

    public async Task<Result<StockEntryDto>> Handle(GetStockEntryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var entry = await AccessibleEntryAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Error.NotFound("Stock entry", query.Id);
        }

        return await EntryDtoAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<StockEntryDto>>> Handle(ListStockEntriesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var warehouses = (await stock.ListWarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var entries = await stock.ListEntriesAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, entries, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<StockEntryDto>>(entries.Select(e => ToDto(e, warehouses, links: links.GetValueOrDefault(e.Id))).ToList());
    }

    public async Task<Result<StockBalanceDto>> Handle(StockBalanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var catalogue = (await items.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var warehouses = (await stock.ListWarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var rows = (await stock.BalancesAsync(query.CompanyId, query.AsOf, cancellationToken).ConfigureAwait(false))
            .Where(r => r.QtyAfter != 0m && catalogue.ContainsKey(r.ItemId) && warehouses.ContainsKey(r.WarehouseId))
            .Select(r =>
            {
                var item = catalogue[r.ItemId];
                return new StockBalanceRow(item.Id, item.Code, item.Name, item.Uom, r.WarehouseId, warehouses[r.WarehouseId].Code, r.QtyAfter,
                    decimal.Round(r.State.Rate, 4), r.ValueAfter, r.Method.ToString());
            })
            .OrderBy(r => r.ItemCode, StringComparer.Ordinal).ThenBy(r => r.Warehouse, StringComparer.Ordinal).ToList();
        // What open sales orders hold: by warehouse where the order names one; otherwise against the item as a whole.
        var held = await reservations.ReservedAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        rows = rows.Select(r => r with { Reserved = held.Where(h => h.ItemId == r.ItemId && h.WarehouseId == r.WarehouseId).Sum(h => h.Qty) }).ToList();
        var unplaced = held.Where(h => h.WarehouseId is null && catalogue.ContainsKey(h.ItemId)).GroupBy(h => h.ItemId)
            .Select(g => new ReservedWithoutWarehouse(g.Key, catalogue[g.Key].Code, g.Sum(h => h.Qty))).ToList();
        return new StockBalanceDto(query.CompanyId, query.AsOf, rows, rows.Sum(r => r.Value), unplaced);
    }

    public async Task<Result<StockLedgerDto>> Handle(StockLedgerQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var item = await AccessibleItemAsync(query.ItemId, cancellationToken).ConfigureAwait(false);
        if (item is null || item.CompanyId != query.CompanyId)
        {
            return Error.NotFound("Item", query.ItemId);
        }

        var warehouses = (await stock.ListWarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var rows = (await stock.LedgerAsync(query.CompanyId, item.Id, query.WarehouseId, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Select(r => new StockLedgerRow(r.PostingDate, r.VoucherNumber, warehouses.GetValueOrDefault(r.WarehouseId)?.Code ?? "?", r.ActualQty, decimal.Round(r.Rate, 4),
                r.ValueChange, r.QtyAfter, r.ValueAfter)).ToList();
        return new StockLedgerDto(item.Id, item.Code, item.Name, rows);
    }

    /// <summary>The batches of a new line as given; null when none are (production's are named after the work order when submitted).</summary>
    private static List<BatchQty>? Batches(StockEntryLineInput line) =>
        line.Batches is { Count: > 0 } given ? given.Select(b => new BatchQty(b.Number ?? string.Empty, b.Qty, b.Expiry, b.MadeOn)).ToList() : null;

    /// <summary>Decides the batches of an entry being submitted, under the item and warehouse locks; null when no line is of an item kept in batches.</summary>
    private async Task<BatchPostingResult?> BatchesAsync(StockEntry entry, List<(Guid Item, Guid Warehouse)> pairs, CancellationToken cancellationToken)
    {
        var catalogue = (await items.ListAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var tracked = entry.Lines.Select(l => l.ItemId).Distinct().Where(id => catalogue.TryGetValue(id, out var i) && i.TracksBatches).ToList();
        if (tracked.Count == 0 && entry.Lines.All(l => l.Batches is not { Count: > 0 }))
        {
            return null;
        }

        var known = (await stock.BatchesAsync(entry.CompanyId, tracked, cancellationToken).ConfigureAwait(false));
        var balances = await stock.BatchBalancesAsync(entry.CompanyId, tracked, cancellationToken).ConfigureAwait(false);
        var byId = known.ToDictionary(b => b.Id);
        var positions = new Dictionary<(Guid, Guid), BatchPosition>();
        foreach (var pair in pairs.Where(p => tracked.Contains(p.Item)))
        {
            var held = balances.Where(b => b.WarehouseId == pair.Warehouse && byId.TryGetValue(b.BatchId, out var x) && x.ItemId == pair.Item)
                .Select(b => new BatchStock(byId[b.BatchId], b.Qty)).ToList();
            var total = (await stock.LastAtOrBeforeAsync(pair.Item, pair.Warehouse, DateOnly.MaxValue, long.MaxValue, cancellationToken).ConfigureAwait(false))?.QtyAfter ?? 0m;
            positions[pair] = new BatchPosition(total - held.Sum(b => b.Qty), held);
        }

        var settings = entry.Lines.Select(l => l.ItemId).Distinct().ToDictionary(id => id,
            id => catalogue.TryGetValue(id, out var i) ? new BatchItem(i.TracksBatches, i.ShelfLifeDays) : new BatchItem(false, null));
        return BatchPosting.Post(entry, settings, positions, known.ToDictionary(b => (b.ItemId, b.Number)), entry.BatchFromReference);
    }

    /// <summary>Decides the serial numbers of an entry being submitted, under the item and warehouse locks; null when no line is of an item kept by serial number.</summary>
    private async Task<SerialPostingResult?> SerialsAsync(StockEntry entry, List<(Guid Item, Guid Warehouse)> pairs, CancellationToken cancellationToken)
    {
        var catalogue = (await items.ListAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var tracked = entry.Lines.Select(l => l.ItemId).Distinct().Where(id => catalogue.TryGetValue(id, out var i) && i.TracksSerials).ToList();
        if (tracked.Count == 0 && entry.Lines.All(l => l.Serials is not { Count: > 0 }))
        {
            return null;
        }

        var trackedPairs = pairs.Where(p => tracked.Contains(p.Item)).ToList();
        var known = await stock.SerialsAsync(entry.CompanyId, tracked, entry.Lines.SelectMany(l => l.Serials ?? []).ToList(),
            trackedPairs.Select(p => p.Warehouse).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var quantities = new Dictionary<(Guid, Guid), decimal>();
        foreach (var pair in trackedPairs)
        {
            quantities[pair] = (await stock.LastAtOrBeforeAsync(pair.Item, pair.Warehouse, DateOnly.MaxValue, long.MaxValue, cancellationToken).ConfigureAwait(false))?.QtyAfter ?? 0m;
        }

        var settings = entry.Lines.Select(l => l.ItemId).Distinct().ToDictionary(id => id,
            id => catalogue.TryGetValue(id, out var i) ? new SerialItem(i.TracksSerials, i.WarrantyDays) : new SerialItem(false, null));
        return SerialPosting.Post(entry, settings, known, quantities);
    }

    internal static List<(Guid Item, Guid Warehouse)> Pairs(StockEntry entry) =>
        entry.Lines.SelectMany(l => new[] { l.SourceWarehouseId, l.TargetWarehouseId }.Where(w => w is not null).Select(w => (l.ItemId, w!.Value))).Distinct().ToList();

    private async Task<ItemInfo?> AccessibleItemAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await items.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return item is not null && await access.CanAccessAsync(item.CompanyId, cancellationToken).ConfigureAwait(false) ? item : null;
    }

    private async Task<StockEntry?> AccessibleEntryAsync(Guid id, CancellationToken cancellationToken)
    {
        var entry = await stock.GetEntryAsync(id, cancellationToken).ConfigureAwait(false);
        return entry is not null && await access.CanAccessAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false) ? entry : null;
    }

    private static WarehouseDto ToDto(Warehouse w) => new(w.Id, w.CompanyId, w.Code, w.Name, w.StockAccountCode, w.IsTransit);

    /// <summary>Why the entry cannot fulfil the request: an issue for an issue request, a transfer for a transfer request.</summary>
    private static string? RequestRefusal(MaterialRequest request, StockEntry entry) =>
        (request.Type, entry.Purpose) is (MaterialRequestType.Issue, StockEntryPurpose.Issue) or (MaterialRequestType.Transfer, StockEntryPurpose.Transfer)
            ? null
            : $"{request.Name} is a {request.Type.ToString().ToLowerInvariant()} request; a stock {entry.Purpose.ToString().ToLowerInvariant()} cannot fulfil it.";

    private async Task<StockEntryDto> EntryDtoAsync(StockEntry entry, CancellationToken cancellationToken) =>
        ToDto(entry, (await stock.ListWarehousesAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id),
            await RequestNumberAsync(entry, cancellationToken).ConfigureAwait(false), await DocumentLifecycle.LinksAsync(unitOfWork, entry, cancellationToken).ConfigureAwait(false));

    private async Task<string?> RequestNumberAsync(StockEntry entry, CancellationToken cancellationToken) =>
        entry.MaterialRequestId is { } id ? (await requests.GetAsync(id, cancellationToken).ConfigureAwait(false))?.Name : null;

    internal static StockEntryDto ToDto(StockEntry e, IReadOnlyDictionary<Guid, Warehouse> warehouses, string? requestNumber = null,
        (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links = default) => new(e.Id, e.Name, e.CompanyId, e.Purpose.ToString(), e.PostingDate,
        e.DocStatus.ToString(), e.CounterAccountCode, e.Remark,
        e.Lines.Select(l => new StockEntryLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.Rate, l.SourceWarehouseId,
            l.SourceWarehouseId is { } s ? warehouses.GetValueOrDefault(s)?.Code : null, l.TargetWarehouseId,
            l.TargetWarehouseId is { } t ? warehouses.GetValueOrDefault(t)?.Code : null, l.Value, l.FinalWarehouseId,
            l.FinalWarehouseId is { } f ? warehouses.GetValueOrDefault(f)?.Code : null,
            l.Pack?.Uom, l.Pack?.Size, l.Pack?.Qty, l.Rate is null ? null : l.Pack?.Rate, l.Batches?.Select(b => new BatchQtyDto(b.Number, b.Qty, b.Expiry, b.MadeOn)).ToList(), l.Serials)).ToList(),
        e.TotalValue, e.PartyId, e.PartyName, e.Reference, e.MaterialRequestId, requestNumber, e.ViaTransit, e.TransferReceiptId, e.IsReturn, e.IsWriteOff,
        e.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
}
