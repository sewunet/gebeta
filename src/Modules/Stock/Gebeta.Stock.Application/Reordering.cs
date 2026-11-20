using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Application;

public sealed record GetReorderLevelsQuery(Guid ItemId) : IQuery<IReadOnlyList<ReorderLevelDto>>;

public sealed record ReorderLevelInput(Guid WarehouseId, decimal Level, decimal ReorderQty);

/// <summary>Replaces an item's reorder levels with these (one per warehouse; an empty list removes them all).</summary>
public sealed record SetReorderLevelsCommand(Guid ItemId, IReadOnlyList<ReorderLevelInput> Levels) : ICommand<IReadOnlyList<ReorderLevelDto>>;

/// <summary>Items at or below their reorder level on <paramref name="AsOf"/> (today when not given), in every warehouse or one.</summary>
public sealed record ReorderReportQuery(Guid CompanyId, DateOnly? AsOf, Guid? WarehouseId) : IQuery<ReorderReportDto>;

/// <summary>Reorder levels per item and warehouse, and the "below reorder level" list (docs/requirements/competitive-features.md #6).</summary>
public sealed class ReorderHandler(
    IStockRepository stock,
    IItemDirectory items,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IStockUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<GetReorderLevelsQuery, IReadOnlyList<ReorderLevelDto>>,
      ICommandHandler<SetReorderLevelsCommand, IReadOnlyList<ReorderLevelDto>>,
      IQueryHandler<ReorderReportQuery, ReorderReportDto>
{
    public async Task<Result<IReadOnlyList<ReorderLevelDto>>> Handle(GetReorderLevelsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var item = await AccessibleItemAsync(query.ItemId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return Error.NotFound("Item", query.ItemId);
        }

        var warehouses = (await stock.ListWarehousesAsync(item.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        return Result.Success<IReadOnlyList<ReorderLevelDto>>(ToDtos(await stock.ReorderLevelsAsync(item.CompanyId, item.Id, cancellationToken).ConfigureAwait(false), warehouses));
    }

    public async Task<Result<IReadOnlyList<ReorderLevelDto>>> Handle(SetReorderLevelsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var item = await AccessibleItemAsync(command.ItemId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return Error.NotFound("Item", command.ItemId);
        }

        var wanted = command.Levels ?? [];
        if (wanted.Count > 0 && !item.IsStockItem)
        {
            return Error.Validation($"{item.Code} is not a stock item.");
        }

        var warehouses = (await stock.ListWarehousesAsync(item.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        if (wanted.Any(l => !warehouses.ContainsKey(l.WarehouseId)))
        {
            return Error.Validation("Every reorder level needs one of this company's warehouses.");
        }

        if (wanted.GroupBy(l => l.WarehouseId).Any(g => g.Count() > 1))
        {
            return Error.Validation("An item has one reorder level per warehouse.");
        }

        var existing = (await stock.ReorderLevelsAsync(item.CompanyId, item.Id, cancellationToken).ConfigureAwait(false)).ToDictionary(l => l.WarehouseId);
        var now = clock.GetUtcNow();
        try
        {
            foreach (var input in wanted)
            {
                if (existing.Remove(input.WarehouseId, out var level))
                {
                    if (level.Level != input.Level || level.ReorderQty != input.ReorderQty)
                    {
                        level.Change(input.Level, input.ReorderQty);
                        level.ModifiedAt = now;
                        level.ModifiedBy = currentUser.Username;
                    }
                }
                else
                {
                    var created = ReorderLevel.Create(item.CompanyId, item.Id, input.WarehouseId, input.Level, input.ReorderQty);
                    created.CreatedAt = now;
                    created.CreatedBy = currentUser.Username;
                    stock.Add(created);
                }
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        foreach (var gone in existing.Values)
        {
            stock.Remove(gone);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<ReorderLevelDto>>(ToDtos(await stock.ReorderLevelsAsync(item.CompanyId, item.Id, cancellationToken).ConfigureAwait(false), warehouses));
    }

    public async Task<Result<ReorderReportDto>> Handle(ReorderReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var asOf = query.AsOf ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var rows = await BelowReorderLevelAsync(stock, items, query.CompanyId, asOf, cancellationToken).ConfigureAwait(false);
        return new ReorderReportDto(query.CompanyId, asOf, query.WarehouseId is { } w ? rows.Where(r => r.WarehouseId == w).ToList() : rows);
    }

    /// <summary>
    /// The company's active stock items at or below their reorder level on a date, by item code then warehouse. Shared by the report and the alert
    /// condition so the two always agree.
    /// </summary>
    public static async Task<IReadOnlyList<ReorderRow>> BelowReorderLevelAsync(IStockRepository stock, IItemDirectory items, Guid companyId, DateOnly asOf,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(items);
        var levels = await stock.ReorderLevelsAsync(companyId, null, cancellationToken).ConfigureAwait(false);
        if (levels.Count == 0)
        {
            return [];
        }

        var catalogue = (await items.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(i => i.IsActive && i.IsStockItem).ToDictionary(i => i.Id);
        var warehouses = (await stock.ListWarehousesAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var onHand = (await stock.BalancesAsync(companyId, asOf, cancellationToken).ConfigureAwait(false)).ToDictionary(r => (r.ItemId, r.WarehouseId), r => r.QtyAfter);

        return Reorder.Needs(levels.Where(l => catalogue.ContainsKey(l.ItemId) && warehouses.ContainsKey(l.WarehouseId)), onHand)
            .Select(n =>
            {
                var item = catalogue[n.ItemId];
                return new ReorderRow(item.Id, item.Code, item.Name, item.Uom, n.WarehouseId, warehouses[n.WarehouseId].Code, n.OnHand, n.Level, n.ReorderQty, n.Shortfall,
                    n.SuggestedQty);
            })
            .OrderBy(r => r.ItemCode, StringComparer.Ordinal).ThenBy(r => r.Warehouse, StringComparer.Ordinal).ToList();
    }

    private static List<ReorderLevelDto> ToDtos(IEnumerable<ReorderLevel> levels, Dictionary<Guid, Warehouse> warehouses) =>
        levels.Where(l => warehouses.ContainsKey(l.WarehouseId))
            .Select(l => new ReorderLevelDto(l.WarehouseId, warehouses[l.WarehouseId].Code, l.Level, l.ReorderQty))
            .OrderBy(l => l.Warehouse, StringComparer.Ordinal).ToList();

    private async Task<ItemInfo?> AccessibleItemAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await items.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return item is not null && await access.CanAccessAsync(item.CompanyId, cancellationToken).ConfigureAwait(false) ? item : null;
    }
}
