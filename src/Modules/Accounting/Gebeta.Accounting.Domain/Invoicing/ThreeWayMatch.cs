namespace Gebeta.Accounting.Domain.Invoicing;

/// <summary>A line of the purchase order an invoice bills, with what was received against it.</summary>
public sealed record MatchOrderLine(Guid ItemId, string ItemCode, decimal OrderedQty, decimal OrderRate, decimal ReceivedQty, bool IsStockItem);

public enum MatchIssue
{
    /// <summary>The item is not on the order.</summary>
    NotOnOrder,

    /// <summary>Goods: billed (before and on this invoice) more than the goods received note shows.</summary>
    MoreThanReceived,

    /// <summary>Services, or goods when receipts are not tracked: billed more than ordered.</summary>
    MoreThanOrdered,

    /// <summary>A rate on the invoice above the order's.</summary>
    RateAboveOrder,
}

/// <param name="Limit">What may be billed in all: the quantity received for goods, ordered for services.</param>
public sealed record MatchLineResult(Guid ItemId, string ItemCode, decimal OrderedQty, decimal OrderRate, decimal ReceivedQty, decimal BilledBefore, decimal InvoiceQty,
    decimal InvoiceRate, bool AgainstReceipts, decimal Limit, IReadOnlyList<MatchIssue> Issues);

/// <summary>
/// The check of a supplier invoice against its purchase order and the goods received (docs/requirements/competitive-features.md #10): pay only for what
/// arrived, at the price agreed. An audit of an Ethiopian public enterprise looks for exactly this: payments without a goods received note (GRN), or above
/// the order price.
/// </summary>
public static class ThreeWayMatch
{
    /// <summary>
    /// Per item on the invoice: goods are limited to what was received (when receipts are tracked), services to what was ordered; each invoice rate must
    /// not exceed the order rate. <paramref name="billedBefore"/> is what other submitted invoices of the order billed (debit notes negative). Invoice lines
    /// without an item (freight, charges) are not matched.
    /// </summary>
    public static IReadOnlyList<MatchLineResult> Check(IReadOnlyList<MatchOrderLine> order, IReadOnlyDictionary<Guid, decimal> billedBefore,
        IEnumerable<(Guid ItemId, string? ItemCode, decimal Qty, decimal Rate)> invoiceLines, bool receiptsTracked)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(billedBefore);
        ArgumentNullException.ThrowIfNull(invoiceLines);
        var byItem = order.GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.First());
        return invoiceLines.GroupBy(l => l.ItemId).Select(g =>
        {
            var qty = g.Sum(l => l.Qty);
            var rate = g.Max(l => l.Rate);
            var before = billedBefore.GetValueOrDefault(g.Key);
            if (!byItem.TryGetValue(g.Key, out var line))
            {
                return new MatchLineResult(g.Key, g.First().ItemCode ?? string.Empty, 0m, 0m, 0m, before, qty, rate, false, 0m, [MatchIssue.NotOnOrder]);
            }

            var againstReceipts = line.IsStockItem && receiptsTracked;
            var limit = againstReceipts ? line.ReceivedQty : line.OrderedQty;
            var issues = new List<MatchIssue>();
            if (before + qty > limit)
            {
                issues.Add(againstReceipts ? MatchIssue.MoreThanReceived : MatchIssue.MoreThanOrdered);
            }

            if (g.Any(l => l.Rate > line.OrderRate))
            {
                issues.Add(MatchIssue.RateAboveOrder);
            }

            return new MatchLineResult(g.Key, line.ItemCode, line.OrderedQty, line.OrderRate, line.ReceivedQty, before, qty, rate, againstReceipts, limit, issues);
        }).ToList();
    }
}
