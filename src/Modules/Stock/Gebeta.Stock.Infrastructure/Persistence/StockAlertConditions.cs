using System.Globalization;
using Gebeta.Application;
using Gebeta.Stock.Application;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Infrastructure.Persistence;

/// <summary>
/// Items at or below their reorder level in a warehouse (the same list as <c>/api/stock/reports/reorder</c>), one alert per item and warehouse.
/// An item is told again only after its stock has risen above the level and fallen back.
/// </summary>
internal sealed class BelowReorderLevelCondition(IStockRepository stock, IItemDirectory items) : IAlertCondition
{
    public string Id => "stock.below-reorder-level";
    public string Name => "Stock below reorder level";
    public string Description => "Items whose stock in a warehouse is at or below the reorder level set on the item.";
    public string RequiredPermission => StockPermissions.ReportsRead;
    public AlertThreshold? Threshold => null;

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rows = await ReorderHandler.BelowReorderLevelAsync(stock, items, context.CompanyId, context.Today, cancellationToken).ConfigureAwait(false);
        return rows.Take(AlertLimits.MaxItems).Select(r => new AlertItem($"{r.ItemId:N}:{r.WarehouseId:N}",
            string.Create(CultureInfo.InvariantCulture, $"{r.ItemCode} {r.ItemName} in {r.Warehouse}: {r.OnHand:0.###} {r.Uom} left, reorder level {r.Level:0.###}"),
            string.Create(CultureInfo.InvariantCulture, $"Suggested order: {r.SuggestedQty:0.###} {r.Uom}."), "Item", r.ItemId)).ToList();
    }
}
