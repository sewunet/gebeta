using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Orders;
using Gebeta.SharedKernel;

namespace Gebeta.Selling.Application;

/// <summary>On-hand stock from Stock (or nothing tracked without it).</summary>
public interface IStockAvailability
{
    bool Tracked { get; }

    Task<IReadOnlyList<StockOnHand>> OnHandAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

/// <summary>
/// Stock held for open sales orders (replaces reserving by hand in a spreadsheet when goods are short): each submitted, not closed order holds what it
/// still has to deliver, in the warehouse its line names. An order is submitted only if each stock line fits what is available there, on hand less what
/// other open orders hold; selling beyond it (a back order) needs <see cref="SellingPermissions.OrdersOvercommit"/>.
/// </summary>
public sealed class SalesReservations(ISalesOrderRepository orders, IOrderFulfilment fulfilment, IStockAvailability stock, IItemDirectory items, IPermissionChecker permissions)
    : ISalesReservations
{
    public async Task<IReadOnlyList<ReservedStock>> ReservedAsync(Guid companyId, Guid? exceptOrderId, CancellationToken cancellationToken)
    {
        var open = (await orders.OpenAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(o => o.Id != exceptOrderId && o.Name is not null).ToList();
        if (open.Count == 0)
        {
            return [];
        }

        var delivered = await fulfilment.DeliveredAsync(companyId, open.Select(o => o.Name!).ToList(), cancellationToken).ConfigureAwait(false);
        return open.SelectMany(o => o.Lines.Select(l => (l.ItemId, l.WarehouseId,
                Left: l.Qty - Math.Max(0m, delivered.GetValueOrDefault(o.Name!)?.Where(q => q.ItemId == l.ItemId).Sum(q => q.Qty) ?? 0m))))
            .Where(x => x.Left > 0m).GroupBy(x => (x.ItemId, x.WarehouseId)).Select(g => new ReservedStock(g.Key.ItemId, g.Key.WarehouseId, g.Sum(x => x.Left))).ToList();
    }

    /// <summary>Why the order cannot be submitted against stock, or null when it fits (or stock is not tracked, or the user may overcommit).</summary>
    public async Task<string?> RefusalAsync(SalesOrder order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (!stock.Tracked)
        {
            return null;
        }

        var stocked = (await items.ListAsync(order.CompanyId, cancellationToken).ConfigureAwait(false)).Where(i => i.IsStockItem).Select(i => i.Id).ToHashSet();
        var lines = order.Lines.Where(l => stocked.Contains(l.ItemId)).ToList();
        if (lines.Count == 0)
        {
            return null;
        }

        var onHand = await stock.OnHandAsync(order.CompanyId, lines.Select(l => l.ItemId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var held = await ReservedAsync(order.CompanyId, order.Id, cancellationToken).ConfigureAwait(false);
        var shortages = new List<string>();
        foreach (var l in lines)
        {
            // A line naming a warehouse is checked there; one naming none against the whole company. Orders naming no warehouse hold against every store.
            var have = onHand.Where(h => h.ItemId == l.ItemId && (l.WarehouseId is null || h.WarehouseId == l.WarehouseId)).Sum(h => h.Qty);
            var others = held.Where(r => r.ItemId == l.ItemId && (l.WarehouseId is null || r.WarehouseId == l.WarehouseId || r.WarehouseId is null)).Sum(r => r.Qty);
            var available = Math.Max(0m, have - others);
            if (l.Qty > available)
            {
                shortages.Add($"{l.ItemCode}: {available:0.###} available ({have:0.###} on hand, {others:0.###} held for other orders), {l.Qty:0.###} ordered");
            }
        }

        if (shortages.Count == 0 || await permissions.HasPermissionAsync(SellingPermissions.OrdersOvercommit, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return $"Not enough stock: {string.Join("; ", shortages)}. Order less, deliver from another store, or ask someone allowed to take back orders.";
    }
}
