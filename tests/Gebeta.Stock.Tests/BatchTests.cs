using Gebeta.SharedKernel;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Tests;

/// <summary>Which batches a line goes into or comes from: earliest expiry first, expired batches only moved, written off or returned.</summary>
public class BatchTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Milk = Guid.NewGuid();
    private static readonly Guid Store = Guid.NewGuid();
    private static readonly Guid Shop = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 10);
    private static readonly Dictionary<Guid, BatchItem> Kept = new() { [Milk] = new BatchItem(true, 10) };

    private static Batch B(string number, DateOnly? expiry) => Batch.Create(Company, Milk, number, expiry, null, Day.AddDays(-20), null, "STE-0");

    private static StockEntry Entry(StockEntryPurpose purpose, decimal qty, IReadOnlyList<BatchQty>? batches = null, Action<StockEntry>? also = null, string? reference = null,
        (Guid, string)? party = null)
    {
        var line = purpose switch
        {
            StockEntryPurpose.Receipt => new StockEntryLine(Milk, "MILK", "Milk", "l", qty, 40m, null, Store, Batches: batches),
            StockEntryPurpose.Issue => new StockEntryLine(Milk, "MILK", "Milk", "l", qty, null, Store, null, Batches: batches),
            StockEntryPurpose.Reconciliation => new StockEntryLine(Milk, "MILK", "Milk", "l", qty, 40m, null, Store, Batches: batches),
            _ => new StockEntryLine(Milk, "MILK", "Milk", "l", qty, null, Store, Shop, Batches: batches),
        };
        var entry = StockEntry.Create(Company, purpose, Day, [line], null, null, party, reference);
        entry.AssignName("STE-1");
        also?.Invoke(entry);
        return entry;
    }

    private static (BatchPostingResult Result, StockEntry Entry) Post(StockEntry entry, decimal noBatch, params (Batch Batch, decimal Qty)[] held)
    {
        var position = new BatchPosition(noBatch, held.Select(h => new BatchStock(h.Batch, h.Qty)).ToList());
        var result = BatchPosting.Post(entry, Kept, new Dictionary<(Guid, Guid), BatchPosition> { [(Milk, Store)] = position },
            held.ToDictionary(h => (Milk, h.Batch.Number), h => h.Batch), entry.BatchFromReference);
        return (result, entry);
    }

    private static string Taken(StockEntry e) => string.Join(", ", e.Lines[0].Batches?.Select(b => $"{b.Number} {b.Qty}") ?? []);

    [Fact]
    public void A_receipt_names_its_batches_and_the_shelf_life_gives_an_expiry()
    {
        var (result, entry) = Post(Entry(StockEntryPurpose.Receipt, 30m, [new BatchQty("L-7", 20m, new DateOnly(2027, 1, 5)), new BatchQty("L-8", 10m, MadeOn: Day)]), 0m);
        Assert.Equal(2, result.NewBatches.Count);
        Assert.Equal((new DateOnly(2027, 1, 5), Day.AddDays(10)), (result.NewBatches[0].ExpiryDate, result.NewBatches[1].ExpiryDate));
        Assert.Equal("L-7 20, L-8 10", Taken(entry));
        Assert.All(result.Movements, m => Assert.True(m.Qty > 0m));
    }

    [Fact]
    public void A_receipt_without_batches_or_with_too_few_is_refused()
    {
        Assert.Equal("stock.batch_receipt", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Receipt, 30m), 0m)).Code);
        Assert.Equal("stock.batch_receipt", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Receipt, 30m, [new BatchQty("L-7", 20m)]), 0m)).Code);
    }

    [Fact]
    public void Production_names_the_batch_after_the_work_order()
    {
        var (result, entry) = Post(Entry(StockEntryPurpose.Receipt, 12m, reference: "WO-2019-00004", also: e => e.NameBatchesAfterReference()), 0m);
        Assert.Equal(("WO-2019-00004", Day.AddDays(10)), (result.NewBatches.Single().Number, result.NewBatches.Single().ExpiryDate));
        Assert.Equal("WO-2019-00004 12", Taken(entry));
    }

    [Fact]
    public void A_known_batch_number_keeps_its_expiry()
    {
        var old = B("L-1", Day.AddDays(5));
        Assert.Empty(Post(Entry(StockEntryPurpose.Receipt, 5m, [new BatchQty("l-1 ", 5m)]), 0m, (old, 3m)).Result.NewBatches);
        Assert.Equal("stock.batch_expiry", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Receipt, 5m, [new BatchQty("L-1", 5m, Day.AddDays(9))]), 0m, (old, 3m))).Code);
    }

    [Fact]
    public void An_issue_takes_stock_without_a_batch_first_then_the_earliest_expiry_and_never_an_expired_batch()
    {
        var late = B("LATE", Day.AddDays(30));
        var soon = B("SOON", Day.AddDays(2));
        var gone = B("GONE", Day.AddDays(-1));
        var (result, entry) = Post(Entry(StockEntryPurpose.Issue, 14m), 4m, (late, 10m), (gone, 5m), (soon, 6m));
        Assert.Equal("SOON 6, LATE 4", Taken(entry));
        Assert.Equal(-10m, result.Movements.Sum(m => m.Qty)); // 4 came from no batch

        var refused = Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Issue, 20m), 0m, (late, 10m), (gone, 5m), (soon, 6m)));
        Assert.Contains("5 more have expired", refused.Message, StringComparison.Ordinal);
        Assert.Equal("stock.batch_expired",
            Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Issue, 2m, [new BatchQty("GONE", 2m)]), 0m, (gone, 5m))).Code);
    }

    [Fact]
    public void The_storekeeper_may_choose_another_batch_and_the_rest_is_taken_as_usual()
    {
        var late = B("LATE", Day.AddDays(30));
        var soon = B("SOON", Day.AddDays(2));
        var (_, entry) = Post(Entry(StockEntryPurpose.Issue, 8m, [new BatchQty("LATE", 5m)]), 0m, (late, 10m), (soon, 6m));
        Assert.Equal("LATE 5, SOON 3", Taken(entry));
        Assert.Equal("stock.batch_short", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Issue, 12m, [new BatchQty("SOON", 7m)]), 0m, (soon, 6m))).Code);
    }

    [Fact]
    public void Expired_stock_is_written_off_first_and_moves_with_its_batch()
    {
        var late = B("LATE", Day.AddDays(30));
        var gone = B("GONE", Day.AddDays(-1));
        var (_, writeOff) = Post(Entry(StockEntryPurpose.Issue, 6m, also: e => e.MarkWriteOff()), 3m, (late, 10m), (gone, 5m));
        Assert.Equal("GONE 5", Taken(writeOff)); // and one without a batch

        var (moved, transfer) = Post(Entry(StockEntryPurpose.Transfer, 7m), 0m, (late, 10m), (gone, 5m));
        Assert.Equal("GONE 5, LATE 2", Taken(transfer));
        Assert.Equal(7m, moved.Movements.Where(m => m.WarehouseId == Shop).Sum(m => m.Qty));
    }

    [Fact]
    public void A_count_sets_each_batch_and_leaves_nothing_without_one()
    {
        var late = B("LATE", Day.AddDays(30));
        var soon = B("SOON", Day.AddDays(2));
        Assert.Equal("stock.batch_count", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Reconciliation, 9m), 2m, (late, 10m))).Code);
        var (result, _) = Post(Entry(StockEntryPurpose.Reconciliation, 9m, [new BatchQty("LATE", 9m)]), 2m, (late, 10m), (soon, 6m));
        Assert.Equal([("LATE", -1m), ("SOON", -6m)], result.Movements.Select(m => (m.BatchId == late.Id ? "LATE" : "SOON", m.Qty)).ToList());
    }

    [Fact]
    public void An_item_not_kept_in_batches_names_none()
    {
        var entry = StockEntry.Create(Company, StockEntryPurpose.Issue, Day, [new StockEntryLine(Guid.NewGuid(), "SALT", "Salt", "kg", 1m, null, Store, null, Batches: [new BatchQty("X", 1m)])], null, null);
        Assert.Equal("stock.batch_item", Assert.Throws<DomainException>(() => BatchPosting.Post(entry, Kept, new Dictionary<(Guid, Guid), BatchPosition>(),
            new Dictionary<(Guid, string), Batch>(), false)).Code);
    }
}
