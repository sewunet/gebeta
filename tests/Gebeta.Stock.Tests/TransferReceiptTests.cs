using Gebeta.SharedKernel;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Tests;

/// <summary>Transfers through transit: a dispatch names each line's destination, and the receipt accounts for every unit sent.</summary>
public class TransferReceiptTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly Guid Flour = Guid.CreateVersion7();
    private static readonly Guid Pasta = Guid.CreateVersion7();
    private static readonly Warehouse Factory = Warehouse.Create(Company, "FACT", "Factory store", null).Value;
    private static readonly Warehouse Shop = Warehouse.Create(Company, "SHOP", "Merkato shop", null).Value;
    private static readonly Warehouse Rejects = Warehouse.Create(Company, "REJ", "Rejects", null).Value;
    private static readonly Warehouse Road = Warehouse.Create(Company, "TRANSIT", "Goods in transit", null, isTransit: true).Value;
    private static readonly HashSet<Guid> Transit = [Road.Id];
    private static readonly DateOnly Day = new(2026, 11, 20);

    private static StockEntry Dispatch()
    {
        var d = StockEntry.Create(Company, StockEntryPurpose.Transfer, Day,
            [
                new StockEntryLine(Flour, "FLOUR", "Flour", "bag", 100m, null, Factory.Id, Road.Id, 0m, Shop.Id),
                new StockEntryLine(Pasta, "PASTA", "Pasta", "carton", 50m, null, Factory.Id, Road.Id, 0m, Shop.Id),
            ], null, null, transitWarehouses: Transit);
        d.AssignName("STE-1");
        d.Submit();
        return d;
    }

    [Fact]
    public void A_dispatch_names_where_each_line_is_going_and_sends_every_line_through_transit()
    {
        Assert.True(Dispatch().ViaTransit);
        Assert.Throws<DomainException>(() => StockEntry.Create(Company, StockEntryPurpose.Transfer, Day,
            [new StockEntryLine(Flour, "FLOUR", "Flour", "bag", 1m, null, Factory.Id, Road.Id)], null, null, transitWarehouses: Transit)); // no destination
        Assert.Throws<DomainException>(() => StockEntry.Create(Company, StockEntryPurpose.Transfer, Day,
            [
                new StockEntryLine(Flour, "FLOUR", "Flour", "bag", 1m, null, Factory.Id, Road.Id, 0m, Shop.Id),
                new StockEntryLine(Pasta, "PASTA", "Pasta", "carton", 1m, null, Factory.Id, Shop.Id),
            ], null, null, transitWarehouses: Transit)); // mixed
        Assert.Throws<DomainException>(() => StockEntry.Create(Company, StockEntryPurpose.Transfer, Day,
            [new StockEntryLine(Flour, "FLOUR", "Flour", "bag", 1m, null, Factory.Id, Shop.Id, 0m, Rejects.Id)], null, null, transitWarehouses: Transit)); // not via transit
    }

    [Fact]
    public void Received_and_rejected_must_make_what_was_sent_and_a_rejection_needs_a_reason()
    {
        var d = Dispatch();
        TransferReceipt Receive(params TransferReceiptCount[] counts) => TransferReceipt.Create(d, Day, counts, Rejects.Id, null, null, Transit);
        Assert.Throws<DomainException>(() => Receive(new TransferReceiptCount(0, 100m, 0m, null, null))); // pasta not counted
        Assert.Throws<DomainException>(() => Receive(new TransferReceiptCount(0, 97m, 0m, null, null), new TransferReceiptCount(1, 50m, 0m, null, null))); // 97 ≠ 100
        Assert.Throws<DomainException>(() => Receive(new TransferReceiptCount(0, 97m, 3m, null, null), new TransferReceiptCount(1, 50m, 0m, null, null))); // no reason
        Assert.Throws<DomainException>(() => TransferReceipt.Create(d, Day.AddDays(-1), [new(0, 100m, 0m, null, null), new(1, 50m, 0m, null, null)], null, null, null, Transit));
        Assert.Throws<DomainException>(() => TransferReceipt.Create(d, Day, [new(0, 100m, 0m, null, null), new(1, 50m, 0m, null, null)], Road.Id, null, null, Transit));
        Receive(new TransferReceiptCount(0, 97m, 3m, RejectionReason.Damaged, "Torn bags"), new TransferReceiptCount(1, 50m, 0m, null, null));
    }

    [Fact]
    public void Damaged_goods_go_to_the_rejects_store_and_missing_goods_are_written_off()
    {
        var r = TransferReceipt.Create(Dispatch(), Day,
            [new(0, 97m, 3m, RejectionReason.Damaged, "Torn"), new(1, 48m, 2m, RejectionReason.Missing, "Not on the truck")], Rejects.Id, "1290", null, Transit);
        Assert.Throws<DomainException>(() => TransferReceipt.Create(Dispatch(), Day,
            [new(0, 95m, 5m, RejectionReason.Damaged, null), new(1, 50m, 0m, null, null)], Shop.Id, null, null, Transit)); // rejects store is the destination
        var (transfers, writeOffs) = r.Movements();
        Assert.Equal([(Flour, 97m, Shop.Id), (Flour, 3m, Rejects.Id), (Pasta, 48m, Shop.Id)],
            transfers.Select(t => (t.ItemId, t.Qty, t.TargetWarehouseId!.Value)));
        Assert.All(transfers, t => Assert.Equal(Road.Id, t.SourceWarehouseId));
        var lost = Assert.Single(writeOffs);
        Assert.Equal((Pasta, 2m, Road.Id, (Guid?)null), (lost.ItemId, lost.Qty, lost.SourceWarehouseId!.Value, lost.TargetWarehouseId));
        Assert.Equal(("1290", 5m), (r.WriteOffAccountCode, r.TotalRejected));

        // Without a rejects store everything rejected is written off.
        var all = TransferReceipt.Create(Dispatch(), Day, [new(0, 97m, 3m, RejectionReason.Damaged, null), new(1, 50m, 0m, null, null)], null, null, null, Transit);
        Assert.Equal((2, 1, "5100"), (all.Movements().Transfers.Count, all.Movements().WriteOffs.Count, all.WriteOffAccountCode));
    }
}
