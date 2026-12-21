using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Application;

/// <summary>
/// Ingredients used in Restaurant (docs/modules/restaurant.md) leave the outlet's store as an ordinary stock issue against its cost account. The guests have
/// eaten by now, so nothing is refused: what the store does not show is remembered as a shortage and taken later. The same message twice changes nothing.
/// </summary>
public sealed class RestaurantIngredientsUsedConsumer(IStockRepository stock, IRestaurantUseRepository uses, StockHandler entries, IStockNumbers numbers, IStockUnitOfWork unitOfWork,
    TimeProvider clock, IItemDirectory items) : IIntegrationEventConsumer<RestaurantIngredientsUsed>
{
    public async Task HandleAsync(RestaurantIngredientsUsed used, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(used);
        await stock.LockAsync(used.Lines.Select(l => (l.ItemId, used.WarehouseId)).ToList(), cancellationToken).ConfigureAwait(false);
        if (await uses.ExistsAsync(used.UseId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime); // Stock's own last day: it begins three hours after ours
        var date = used.BusinessDay < today ? used.BusinessDay : today;
        var lines = new List<StockEntryLine>();
        foreach (var l in used.Lines)
        {
            var available = await AvailableAsync(l.ItemId, used.WarehouseId, date, cancellationToken).ConfigureAwait(false);
            var shortage = await uses.ShortageAsync(used.OutletId, used.WarehouseId, l.ItemId, used.IsWaste, cancellationToken).ConfigureAwait(false);
            if (shortage is { Quantity: > 0m } && await uses.CountedSinceAsync(l.ItemId, used.WarehouseId, shortage.LedgerMark, cancellationToken).ConfigureAwait(false))
            {
                shortage.Counted();
            }

            var taken = Math.Min(available, l.Quantity);
            if (taken < l.Quantity)
            {
                if (shortage is null)
                {
                    shortage = RestaurantShortage.Create(used.CompanyId, used.OutletId, used.WarehouseId, l.ItemId, used.IsWaste);
                    uses.Add(shortage);
                }

                shortage.Add(l.Quantity - taken, l.ItemName, l.Uom, used.Reference, await uses.LedgerMarkAsync(l.ItemId, used.WarehouseId, cancellationToken).ConfigureAwait(false));
            }
            else
            {
                taken += shortage?.CatchUp(available - taken) ?? 0m;
            }

            if (taken > 0m)
            {
                lines.Add(new StockEntryLine(l.ItemId, l.ItemCode, l.ItemName, l.Uom, taken, null, used.WarehouseId, null));
            }
        }

        StockEntry? entry = null;
        if (lines.Count > 0)
        {
            entry = StockEntry.Create(used.CompanyId, StockEntryPurpose.Issue, date, lines, used.AccountCode, $"{(used.IsWaste ? "Cooked and cancelled on" : "Ingredients of")} {used.Reference}",
                null, used.Reference);
            entry.AssignName(await numbers.NextAsync(used.CompanyId, entry.DocumentType, StockHandler.DefaultPattern, date, cancellationToken).ConfigureAwait(false));
            entry.CreatedAt = clock.GetUtcNow();
            entry.CreatedBy = "restaurant";
            stock.Add(entry);
        }

        uses.Add(RestaurantUse.Create(used.UseId, used.CompanyId, used.OutletId, used.IsWaste, used.Reference, used.BusinessDay, entry?.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (entry is not null && await entries.SubmitInTransactionAsync(entry, cancellationToken).ConfigureAwait(false) is { IsFailure: true } failed)
        {
            throw new InvalidOperationException($"{used.Reference}: {failed.Error!.Message}"); // tried again, then kept for a person to see
        }
    }

    /// <summary>What can leave on a day without taking any later day below zero; a count later on starts afresh.</summary>
    private async Task<decimal> AvailableAsync(Guid itemId, Guid warehouseId, DateOnly date, CancellationToken cancellationToken)
    {
        var left = (await stock.LastAtOrBeforeAsync(itemId, warehouseId, date, long.MaxValue, cancellationToken).ConfigureAwait(false))?.QtyAfter ?? 0m;
        foreach (var later in (await stock.RowsAfterAsync(itemId, warehouseId, date, long.MaxValue, cancellationToken).ConfigureAwait(false)).TakeWhile(r => r.Kind != MovementKind.Reconciliation))
        {
            left = Math.Min(left, later.QtyAfter);
        }

        // Expired batches are not food: the kitchen never takes them, and what is missing is recorded as a shortage.
        var expired = await ExpiredAsync(itemId, warehouseId, date, cancellationToken).ConfigureAwait(false);
        return Math.Max(0m, left - expired);
    }

    private async Task<decimal> ExpiredAsync(Guid itemId, Guid warehouseId, DateOnly date, CancellationToken cancellationToken)
    {
        var item = await items.GetAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (item is not { TracksBatches: true })
        {
            return 0m;
        }

        var batches = (await stock.BatchesAsync(item.CompanyId, [itemId], cancellationToken).ConfigureAwait(false)).Where(b => b.IsExpired(date)).Select(b => b.Id).ToHashSet();
        return batches.Count == 0 ? 0m
            : (await stock.BatchBalancesAsync(item.CompanyId, [itemId], cancellationToken).ConfigureAwait(false)).Where(b => b.WarehouseId == warehouseId && batches.Contains(b.BatchId)).Sum(b => Math.Max(b.Qty, 0m));
    }
}
