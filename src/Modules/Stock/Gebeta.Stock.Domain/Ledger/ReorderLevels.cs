using Gebeta.SharedKernel;

namespace Gebeta.Stock.Domain.Ledger;

/// <summary>
/// When to buy more of an item for one warehouse: once the stock there is at or below <see cref="Level"/>, about <see cref="ReorderQty"/> should be ordered
/// (docs/requirements/competitive-features.md #6). A level of zero means "when it runs out".
/// </summary>
public sealed class ReorderLevel : Entity
{
    private ReorderLevel()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public decimal Level { get; private set; }
    public decimal ReorderQty { get; private set; }

    public static ReorderLevel Create(Guid companyId, Guid itemId, Guid warehouseId, decimal level, decimal reorderQty)
    {
        Validate(level, reorderQty);
        return new ReorderLevel { CompanyId = companyId, ItemId = itemId, WarehouseId = warehouseId, Level = level, ReorderQty = reorderQty };
    }

    public void Change(decimal level, decimal reorderQty)
    {
        Validate(level, reorderQty);
        Level = level;
        ReorderQty = reorderQty;
    }

    private static void Validate(decimal level, decimal reorderQty)
    {
        if (level < 0m || reorderQty <= 0m)
        {
            throw new DomainException("stock.reorder_invalid", "A reorder level cannot be below zero and the quantity to order must be above zero.");
        }

        if (decimal.Round(level, 3) != level || decimal.Round(reorderQty, 3) != reorderQty)
        {
            throw new DomainException("stock.reorder_precision", "Reorder quantities take at most three decimals.");
        }
    }
}

/// <summary>An item and warehouse at or below its reorder level, and what to order: the reorder quantity, or the shortfall if that is more.</summary>
public sealed record ReorderNeed(Guid ItemId, Guid WarehouseId, decimal OnHand, decimal Level, decimal ReorderQty)
{
    public decimal Shortfall => Math.Max(0m, Level - OnHand);

    public decimal SuggestedQty => Math.Max(ReorderQty, Shortfall);
}

public static class Reorder
{
    /// <summary>
    /// The levels whose stock is at or below them. <paramref name="onHand"/> is the quantity per item and warehouse; a pair missing from it has none
    /// (never received, or everything issued). Below zero counts as below.
    /// </summary>
    public static IReadOnlyList<ReorderNeed> Needs(IEnumerable<ReorderLevel> levels, IReadOnlyDictionary<(Guid Item, Guid Warehouse), decimal> onHand)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(onHand);
        return levels
            .Select(l => new ReorderNeed(l.ItemId, l.WarehouseId, onHand.GetValueOrDefault((l.ItemId, l.WarehouseId)), l.Level, l.ReorderQty))
            .Where(n => n.OnHand <= n.Level)
            .ToList();
    }
}
