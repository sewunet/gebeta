using Gebeta.SharedKernel;

namespace Gebeta.Stock.Domain.Ledger;

/// <summary>So much of a line in one batch. On a receipt it names the batch (and its dates when new); on an issue or transfer, the batch taken from.</summary>
/// <param name="Expiry">The last day the goods may be sold or used.</param>
public sealed record BatchQty(string Number, decimal Qty, DateOnly? Expiry = null, DateOnly? MadeOn = null);

/// <summary>
/// A batch of one item: received or made together, with one number and one expiry date. Its quantity in each warehouse comes from its
/// movements; stock of the item that no batch holds is "no batch" (stock there before batches were turned on, until someone assigns it).
/// </summary>
public sealed class Batch : Entity
{
    private Batch()
    {
        Number = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public string Number { get; private set; }
    public DateOnly? ExpiryDate { get; private set; }
    public DateOnly? MadeOn { get; private set; }

    /// <summary>The day it first came into stock (or was assigned stock that was there before).</summary>
    public DateOnly ReceivedOn { get; private set; }

    /// <summary>The supplier it came from, when it was received from one.</summary>
    public Guid? PartyId { get; private set; }

    public string? PartyName { get; private set; }

    /// <summary>The receipt, production or assignment that made it.</summary>
    public string? Source { get; private set; }

    public bool IsExpired(DateOnly on) => ExpiryDate is { } e && e < on;

    public static string? CheckNumber(string? number) =>
        (number ?? string.Empty).Trim() is { Length: >= 1 and <= 40 } n && !n.Any(char.IsControl) ? null : "A batch number is 1 to 40 characters.";

    public static Batch Create(Guid companyId, Guid itemId, string number, DateOnly? expiry, DateOnly? madeOn, DateOnly receivedOn, (Guid Id, string Name)? party, string? source)
    {
        if (CheckNumber(number) is { } wrong)
        {
            throw new DomainException("stock.batch_number", wrong);
        }

        var batch = new Batch { CompanyId = companyId, ItemId = itemId, Number = number.Trim(), ReceivedOn = receivedOn, PartyId = party?.Id, PartyName = party?.Name, Source = source };
        batch.SetDates(expiry, madeOn);
        return batch;
    }

    /// <summary>Corrects the dates (a wrong expiry typed at the receipt). Documents already made keep the dates they show.</summary>
    public void SetDates(DateOnly? expiry, DateOnly? madeOn)
    {
        if (expiry is { } e && madeOn is { } m && e < m)
        {
            throw new DomainException("stock.batch_dates", $"Batch {Number}: it cannot expire before it was made.");
        }

        (ExpiryDate, MadeOn) = (expiry, madeOn);
    }

    /// <summary>An earlier receipt: the batch was in stock from that day.</summary>
    public void ReceivedEarlier(DateOnly date)
    {
        if (date < ReceivedOn)
        {
            ReceivedOn = date;
        }
    }
}

/// <summary>One movement of one batch in one warehouse: written with the stock entry that moved it (or by an assignment of "no batch" stock), cancelled with it.</summary>
public sealed class BatchMovement : Entity
{
    private BatchMovement()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid BatchId { get; private set; }

    /// <summary>The stock entry; null for stock assigned to a batch after batches were turned on.</summary>
    public Guid? VoucherId { get; private set; }

    public int LineIndex { get; private set; }
    public DateOnly PostingDate { get; private set; }

    /// <summary>In the stock unit: positive in, negative out.</summary>
    public decimal Qty { get; private set; }

    public bool IsCancelled { get; private set; }

    public static BatchMovement Create(Guid companyId, Guid itemId, Guid warehouseId, Guid batchId, Guid? voucherId, int lineIndex, DateOnly date, decimal qty) =>
        new() { CompanyId = companyId, ItemId = itemId, WarehouseId = warehouseId, BatchId = batchId, VoucherId = voucherId, LineIndex = lineIndex, PostingDate = date, Qty = qty };

    public void MarkCancelled() => IsCancelled = true;
}

/// <summary>A batch's stock in one warehouse.</summary>
public sealed record BatchStock(Batch Batch, decimal Qty);

/// <summary>An item's stock in one warehouse as batches see it: the batches, and what no batch holds.</summary>
public sealed record BatchPosition(decimal NoBatch, IReadOnlyList<BatchStock> Batches);

/// <summary>Why goods leave a warehouse, which decides whether expired batches may go and in what order batches are taken.</summary>
public enum BatchUse
{
    /// <summary>Sold, used in production or the kitchen, or issued to a department: never an expired batch. "No batch" stock first, then the batch that expires first.</summary>
    Use,

    /// <summary>Moved to another warehouse: any batch, the one that expires first.</summary>
    Move,

    /// <summary>Written off or returned to the supplier: expired batches first.</summary>
    Remove,
}

/// <summary>The batches of a stock entry and their movements, decided when it is submitted.</summary>
public sealed record BatchPostingResult(IReadOnlyList<Batch> NewBatches, IReadOnlyList<BatchMovement> Movements);

/// <summary>Item settings batches need.</summary>
public sealed record BatchItem(bool TracksBatches, int? ShelfLifeDays);

/// <summary>
/// Decides the batches of each line of a stock entry of items kept in batches: receipts name theirs (production makes one named after the work order), issues and
/// transfers take the batches the storekeeper chose or, for the rest, "no batch" stock first and then the batch that expires first. Expired batches are only moved,
/// written off or returned. Values are not touched: valuation stays per item and warehouse.
/// </summary>
public static class BatchPosting
{
    public static BatchPostingResult Post(StockEntry entry, IReadOnlyDictionary<Guid, BatchItem> items, IReadOnlyDictionary<(Guid Item, Guid Warehouse), BatchPosition> positions,
        IReadOnlyDictionary<(Guid Item, string Number), Batch> known, bool batchFromReference)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(known);
        var date = entry.PostingDate;
        var batches = new Dictionary<(Guid, string), Batch>(known.Count, new NumberComparer());
        foreach (var (key, batch) in known)
        {
            batches[key] = batch;
        }

        var fresh = new List<Batch>();
        var moves = new List<BatchMovement>();
        var state = new Dictionary<(Guid, Guid), (decimal NoBatch, Dictionary<Guid, decimal> Qty)>();
        (decimal NoBatch, Dictionary<Guid, decimal> Qty) At(Guid item, Guid warehouse)
        {
            if (!state.TryGetValue((item, warehouse), out var s))
            {
                var p = positions.GetValueOrDefault((item, warehouse)) ?? new BatchPosition(0m, []);
                s = (p.NoBatch, p.Batches.ToDictionary(b => b.Batch.Id, b => b.Qty));
                state[(item, warehouse)] = s;
            }

            return s;
        }

        void Move(Guid item, Guid warehouse, Batch batch, int line, decimal qty)
        {
            var s = At(item, warehouse);
            s.Qty[batch.Id] = s.Qty.GetValueOrDefault(batch.Id) + qty;
            moves.Add(BatchMovement.Create(entry.CompanyId, item, warehouse, batch.Id, entry.Id, line, date, qty));
        }

        void NoBatch(Guid item, Guid warehouse, decimal qty)
        {
            var s = At(item, warehouse);
            state[(item, warehouse)] = (s.NoBatch + qty, s.Qty);
        }

        Batch Named(StockEntryLine l, BatchQty b, BatchItem settings)
        {
            if (Batch.CheckNumber(b.Number) is { } wrong)
            {
                throw new DomainException("stock.batch_number", $"{l.ItemCode}: {wrong}");
            }

            var number = b.Number.Trim();
            var expiry = b.Expiry ?? (settings.ShelfLifeDays is { } days ? (b.MadeOn ?? date).AddDays(days) : null);
            if (batches.TryGetValue((l.ItemId, number), out var batch))
            {
                if (b.Expiry is { } given && batch.ExpiryDate != given)
                {
                    throw new DomainException("stock.batch_expiry", $"{l.ItemCode}: batch {number} already expires on {batch.ExpiryDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "no date"}; give it another number, or correct the batch first.");
                }

                batch.ReceivedEarlier(date);
                return batch;
            }

            batch = Batch.Create(entry.CompanyId, l.ItemId, number, expiry, b.MadeOn, date, entry.Purpose == StockEntryPurpose.Receipt && !entry.IsReturn && entry.PartyId is { } p ? (p, entry.PartyName ?? string.Empty) : null,
                entry.Name);
            batches[(l.ItemId, number)] = batch;
            fresh.Add(batch);
            return batch;
        }

        var lines = entry.Lines.ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (!items.TryGetValue(l.ItemId, out var settings) || !settings.TracksBatches)
            {
                if (l.Batches is { Count: > 0 })
                {
                    throw new DomainException("stock.batch_item", $"{l.ItemCode} is not kept in batches.");
                }

                continue;
            }

            var given = (l.Batches ?? []).Where(b => b.Qty != 0m || entry.Purpose == StockEntryPurpose.Reconciliation).ToList();
            if (given.Any(b => b.Qty < 0m || decimal.Round(b.Qty, 3) != b.Qty) || given.GroupBy(b => b.Number.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            {
                throw new DomainException("stock.batch_qty", $"{l.ItemCode}: each batch once, with a quantity of at most three decimals.");
            }

            if (entry.Purpose == StockEntryPurpose.Receipt)
            {
                if (given.Count == 0 && batchFromReference && entry.Reference is { } reference)
                {
                    given = [new BatchQty(reference, l.Qty)];
                }

                if (given.Count == 0 || given.Sum(b => b.Qty) != l.Qty)
                {
                    throw new DomainException("stock.batch_receipt", $"{l.ItemCode} is kept in batches: say which batch the {Q(l.Qty)} {l.Uom} received are, with its expiry date.");
                }

                var into = l.TargetWarehouseId!.Value;
                lines[i] = l with { Batches = given.Select(b => { var batch = Named(l, b, settings); Move(l.ItemId, into, batch, i, b.Qty); return Shown(batch, b.Qty); }).ToList() };
            }
            else if (entry.Purpose == StockEntryPurpose.Reconciliation)
            {
                var at = l.TargetWarehouseId!.Value;
                var s = At(l.ItemId, at);
                if (given.Count == 0)
                {
                    if (s.Qty.Values.Any(q => q != 0m))
                    {
                        throw new DomainException("stock.batch_count", $"{l.ItemCode} is kept in batches: count it batch by batch.");
                    }

                    continue;
                }

                if (given.Sum(b => b.Qty) != l.Qty)
                {
                    throw new DomainException("stock.batch_count", $"{l.ItemCode}: the batches counted come to {Q(given.Sum(b => b.Qty))}, not {Q(l.Qty)}.");
                }

                // What is counted is what there is: each batch is brought to its count, those not counted to nothing, and nothing is left without a batch.
                var counted = given.Select(b => (Batch: Named(l, b, settings), b.Qty)).ToList();
                foreach (var (batch, qty) in counted)
                {
                    if (qty - s.Qty.GetValueOrDefault(batch.Id) is var change && change != 0m)
                    {
                        Move(l.ItemId, at, batch, i, change);
                    }
                }

                foreach (var (id, qty) in s.Qty.Where(kv => kv.Value != 0m && counted.All(c => c.Batch.Id != kv.Key)).ToList())
                {
                    Move(l.ItemId, at, batches.Values.First(b => b.Id == id), i, -qty);
                }

                state[(l.ItemId, at)] = (0m, At(l.ItemId, at).Qty);
                lines[i] = l with { Batches = counted.Select(c => Shown(c.Batch, c.Qty)).ToList() };
            }
            else
            {
                var from = l.SourceWarehouseId!.Value;
                var use = entry.Purpose == StockEntryPurpose.Transfer ? BatchUse.Move : entry.IsWriteOff || entry.IsReturn ? BatchUse.Remove : BatchUse.Use;
                var taken = Take(l, given, At(l.ItemId, from), batches, use, date);
                var fromNoBatch = l.Qty - taken.Sum(t => t.Qty);
                NoBatch(l.ItemId, from, -fromNoBatch);
                foreach (var (batch, qty) in taken)
                {
                    Move(l.ItemId, from, batch, i, -qty);
                    if (l.TargetWarehouseId is { } to)
                    {
                        Move(l.ItemId, to, batch, i, qty); // the same batch arrives
                    }
                }

                if (l.TargetWarehouseId is { } target)
                {
                    NoBatch(l.ItemId, target, fromNoBatch);
                }

                lines[i] = l with { Batches = taken.Select(t => Shown(t.Batch, t.Qty)).ToList() };
            }
        }

        entry.SetLineBatches(lines.Select(l => l.Batches).ToList());
        return new BatchPostingResult(fresh, moves);
    }

    /// <summary>A quantity as people write it: 13, not 13.000.</summary>
    internal static string Q(decimal qty) => qty.ToString("#,0.###", System.Globalization.CultureInfo.InvariantCulture);

    private static BatchQty Shown(Batch batch, decimal qty) => new(batch.Number, qty, batch.ExpiryDate, batch.MadeOn);

    /// <summary>The batches an outgoing line takes: those chosen, then the rest by the order of <paramref name="use"/>; what is not in a batch comes from "no batch".</summary>
    private static List<(Batch Batch, decimal Qty)> Take(StockEntryLine l, List<BatchQty> chosen, (decimal NoBatch, Dictionary<Guid, decimal> Qty) at,
        Dictionary<(Guid, string), Batch> batches, BatchUse use, DateOnly date)
    {
        var left = at.Qty.ToDictionary(kv => kv.Key, kv => kv.Value);
        string Day(DateOnly? d) => d?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        var taken = new List<(Batch, decimal)>();
        foreach (var c in chosen)
        {
            if (!batches.TryGetValue((l.ItemId, c.Number.Trim()), out var batch) || left.GetValueOrDefault(batch.Id) <= 0m)
            {
                throw new DomainException("stock.batch_missing", $"{l.ItemCode}: there is no batch {c.Number.Trim()} in this warehouse.");
            }

            if (use == BatchUse.Use && batch.IsExpired(date))
            {
                throw new DomainException("stock.batch_expired", $"{l.ItemCode}: batch {batch.Number} expired on {Day(batch.ExpiryDate)}. It can only be written off, returned to the supplier or moved.");
            }

            if (left[batch.Id] < c.Qty)
            {
                throw new DomainException("stock.batch_short", $"{l.ItemCode}: batch {batch.Number} has {Q(left[batch.Id])} {l.Uom} here, not {Q(c.Qty)}.");
            }

            left[batch.Id] -= c.Qty;
            taken.Add((batch, c.Qty));
        }

        var need = l.Qty - chosen.Sum(c => c.Qty);
        if (need < 0m)
        {
            throw new DomainException("stock.batch_qty", $"{l.ItemCode}: the batches chosen come to more than the {Q(l.Qty)} {l.Uom} on the line.");
        }

        var open = left.Where(kv => kv.Value > 0m).Select(kv => (Batch: batches.Values.First(b => b.Id == kv.Key), Qty: kv.Value))
            .Where(b => use != BatchUse.Use || !b.Batch.IsExpired(date))
            .OrderBy(b => use == BatchUse.Remove && b.Batch.IsExpired(date) ? 0 : 1)
            .ThenBy(b => b.Batch.ExpiryDate ?? DateOnly.MaxValue).ThenBy(b => b.Batch.ReceivedOn).ThenBy(b => b.Batch.Number, StringComparer.Ordinal).ToList();
        var expiredFirst = use == BatchUse.Remove ? open.TakeWhile(b => b.Batch.IsExpired(date)).ToList() : [];
        var noBatch = Math.Max(at.NoBatch, 0m);
        foreach (var (batch, qty) in expiredFirst)
        {
            if (need <= 0m)
            {
                break;
            }

            var n = Math.Min(need, qty);
            taken.Add((batch, n));
            need -= n;
        }

        // Stock from before batches were turned on is the oldest, so it goes first.
        need -= Math.Min(need, noBatch);
        foreach (var (batch, qty) in open.Skip(expiredFirst.Count))
        {
            if (need <= 0m)
            {
                break;
            }

            var n = Math.Min(need, qty);
            taken.Add((batch, n));
            need -= n;
        }

        if (need > 0m)
        {
            var expired = left.Where(kv => kv.Value > 0m).Select(kv => batches.Values.First(b => b.Id == kv.Key)).Where(b => b.IsExpired(date)).Sum(b => left[b.Id]);
            throw new DomainException("stock.negative", use == BatchUse.Use && expired > 0m
                ? $"{l.ItemCode}: {Q(l.Qty - need)} {l.Uom} can be used; {Q(expired)} more have expired and can only be written off, returned to the supplier or moved."
                : $"{l.ItemCode}: only {Q(l.Qty - need)} {l.Uom} are in stock in batches or without one.");
        }

        return taken.GroupBy(t => t.Item1.Id).Select(g => (g.First().Item1, g.Sum(t => t.Item2))).ToList();
    }

    /// <summary>Batch numbers are compared without regard to case or the spaces around them.</summary>
    private sealed class NumberComparer : IEqualityComparer<(Guid, string)>
    {
        public bool Equals((Guid, string) x, (Guid, string) y) => x.Item1 == y.Item1 && string.Equals(x.Item2.Trim(), y.Item2.Trim(), StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((Guid, string) obj) => HashCode.Combine(obj.Item1, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Item2.Trim()));
    }
}
