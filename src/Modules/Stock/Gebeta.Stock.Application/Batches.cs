using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Application;

public sealed record ItemBatchesQuery(Guid ItemId) : IQuery<ItemBatchesDto>;

/// <summary>Puts stock that no batch holds (there before batches were turned on) into a batch, today.</summary>
public sealed record AssignBatchCommand(Guid ItemId, Guid WarehouseId, string Number, decimal Qty, DateOnly? Expiry, DateOnly? MadeOn) : ICommand<ItemBatchesDto>;

/// <summary>Corrects the dates of a batch. Documents already made keep the dates they show.</summary>
public sealed record SetBatchDatesCommand(Guid BatchId, DateOnly? Expiry, DateOnly? MadeOn) : ICommand<ItemBatchesDto>;

public sealed class BatchHandler(IStockRepository stock, IItemDirectory items, ICompanyAccess access, ICurrentUser currentUser, IStockUnitOfWork unitOfWork, TimeProvider clock)
    : IQueryHandler<ItemBatchesQuery, ItemBatchesDto>, ICommandHandler<AssignBatchCommand, ItemBatchesDto>, ICommandHandler<SetBatchDatesCommand, ItemBatchesDto>
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(3));

    public async Task<Result<ItemBatchesDto>> Handle(ItemBatchesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await AccessibleItemAsync(query.ItemId, cancellationToken).ConfigureAwait(false) is { } item
            ? await ListAsync(item, cancellationToken).ConfigureAwait(false)
            : Error.NotFound("Item", query.ItemId);
    }

    public async Task<Result<ItemBatchesDto>> Handle(AssignBatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await AccessibleItemAsync(command.ItemId, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return Error.NotFound("Item", command.ItemId);
        }

        var warehouse = await stock.GetWarehouseAsync(command.WarehouseId, cancellationToken).ConfigureAwait(false);
        if (warehouse is null || warehouse.CompanyId != item.CompanyId)
        {
            return Error.NotFound("Warehouse", command.WarehouseId);
        }

        if (!item.TracksBatches)
        {
            return Error.Validation($"{item.Code} is not kept in batches; turn batches on for it first.");
        }

        if (command.Qty <= 0m || decimal.Round(command.Qty, 3) != command.Qty || Batch.CheckNumber(command.Number) is not null)
        {
            return Error.Validation("Give a batch number of 1 to 40 characters and a quantity above zero, with at most three decimals.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await stock.LockAsync([(item.Id, warehouse.Id)], cancellationToken).ConfigureAwait(false);
        var total = (await stock.LastAtOrBeforeAsync(item.Id, warehouse.Id, DateOnly.MaxValue, long.MaxValue, cancellationToken).ConfigureAwait(false))?.QtyAfter ?? 0m;
        var known = await stock.BatchesAsync(item.CompanyId, [item.Id], cancellationToken).ConfigureAwait(false);
        var held = (await stock.BatchBalancesAsync(item.CompanyId, [item.Id], cancellationToken).ConfigureAwait(false)).Where(b => b.WarehouseId == warehouse.Id).Sum(b => b.Qty);
        if (command.Qty > total - held)
        {
            return Error.Validation($"{item.Code} in {warehouse.Code}: {Math.Max(total - held, 0m).ToString("#,0.###", System.Globalization.CultureInfo.InvariantCulture)} {item.Uom} are not in a batch; that is the most that can be assigned.");
        }

        var number = command.Number.Trim();
        Batch batch;
        try
        {
            if (known.FirstOrDefault(b => string.Equals(b.Number, number, StringComparison.OrdinalIgnoreCase)) is { } existing)
            {
                if (command.Expiry is { } e && existing.ExpiryDate != e)
                {
                    return Error.Validation($"Batch {existing.Number} already has another expiry date; correct the batch, or give another number.");
                }

                batch = existing;
                batch.ReceivedEarlier(Today);
            }
            else
            {
                var expiry = command.Expiry ?? (item.ShelfLifeDays is { } days && command.MadeOn is { } made ? made.AddDays(days) : null);
                batch = Batch.Create(item.CompanyId, item.Id, number, expiry, command.MadeOn, Today, null, "Assigned");
                batch.CreatedAt = clock.GetUtcNow();
                batch.CreatedBy = currentUser.Username;
                stock.Add([batch]);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var move = BatchMovement.Create(item.CompanyId, item.Id, warehouse.Id, batch.Id, null, 0, Today, command.Qty);
        move.CreatedAt = clock.GetUtcNow();
        move.CreatedBy = currentUser.Username;
        stock.Add([move]);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ListAsync(item, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ItemBatchesDto>> Handle(SetBatchDatesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var batch = await stock.GetBatchAsync(command.BatchId, cancellationToken).ConfigureAwait(false);
        if (batch is null || await AccessibleItemAsync(batch.ItemId, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return Error.NotFound("Batch", command.BatchId);
        }

        try
        {
            batch.SetDates(command.Expiry, command.MadeOn);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        batch.ModifiedAt = clock.GetUtcNow();
        batch.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ListAsync(item, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ItemBatchesDto> ListAsync(ItemInfo item, CancellationToken cancellationToken)
    {
        var warehouses = (await stock.ListWarehousesAsync(item.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var batches = await stock.BatchesAsync(item.CompanyId, [item.Id], cancellationToken).ConfigureAwait(false);
        var balances = await stock.BatchBalancesAsync(item.CompanyId, [item.Id], cancellationToken).ConfigureAwait(false);
        var totals = (await stock.BalancesAsync(item.CompanyId, DateOnly.MaxValue, cancellationToken).ConfigureAwait(false)).Where(r => r.ItemId == item.Id);
        string Code(Guid id) => warehouses.GetValueOrDefault(id)?.Code ?? "?";
        var today = Today;
        var list = batches.Select(b =>
            {
                var at = balances.Where(x => x.BatchId == b.Id && x.Qty != 0m).Select(x => new BatchWarehouseDto(x.WarehouseId, Code(x.WarehouseId), x.Qty)).OrderBy(x => x.Warehouse, StringComparer.Ordinal).ToList();
                return new BatchDto(b.Id, b.Number, b.ExpiryDate, b.MadeOn, b.ReceivedOn, b.PartyName, b.Source, b.IsExpired(today), at.Sum(x => x.Qty), at);
            })
            .OrderBy(b => b.Qty > 0m ? 0 : 1).ThenBy(b => b.Expiry ?? DateOnly.MaxValue).ThenBy(b => b.Number, StringComparer.Ordinal).ToList();
        var noBatch = totals.Select(r => new BatchWarehouseDto(r.WarehouseId, Code(r.WarehouseId), r.QtyAfter - balances.Where(x => x.WarehouseId == r.WarehouseId).Sum(x => x.Qty)))
            .Where(x => x.Qty != 0m).OrderBy(x => x.Warehouse, StringComparer.Ordinal).ToList();
        return new ItemBatchesDto(item.Id, item.TracksBatches, list, noBatch);
    }

    private async Task<ItemInfo?> AccessibleItemAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await items.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return item is not null && await access.CanAccessAsync(item.CompanyId, cancellationToken).ConfigureAwait(false) ? item : null;
    }
}
