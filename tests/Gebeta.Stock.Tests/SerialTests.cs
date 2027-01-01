using Gebeta.SharedKernel;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Tests;

/// <summary>Serial numbers: every unit named on a receipt, named on a delivery, the warranty from the delivery, and a cancellation putting them back.</summary>
public class SerialTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Pump = Guid.NewGuid();
    private static readonly Guid Store = Guid.NewGuid();
    private static readonly Guid Shop = Guid.NewGuid();
    private static readonly Guid Customer = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 10);
    private static readonly Dictionary<Guid, SerialItem> Kept = new() { [Pump] = new SerialItem(true, 365) };

    private static StockEntry Entry(StockEntryPurpose purpose, decimal qty, IReadOnlyList<string>? serials = null, (Guid, string)? party = null, string? reference = null,
        Action<StockEntry>? also = null, DateOnly? on = null)
    {
        var line = purpose switch
        {
            StockEntryPurpose.Receipt => new StockEntryLine(Pump, "PUMP", "Water pump", "pcs", qty, 9000m, null, Store, Serials: serials),
            StockEntryPurpose.Issue => new StockEntryLine(Pump, "PUMP", "Water pump", "pcs", qty, null, Store, null, Serials: serials),
            StockEntryPurpose.Reconciliation => new StockEntryLine(Pump, "PUMP", "Water pump", "pcs", qty, 9000m, null, Store, Serials: serials),
            _ => new StockEntryLine(Pump, "PUMP", "Water pump", "pcs", qty, null, Store, Shop, Serials: serials),
        };
        var entry = StockEntry.Create(Company, purpose, on ?? Day, [line], null, null, party, reference);
        entry.AssignName("STE-" + Guid.NewGuid().ToString("N")[..4]);
        also?.Invoke(entry);
        return entry;
    }

    private static SerialPostingResult Post(StockEntry entry, IReadOnlyCollection<SerialNo> known, decimal inStore) =>
        SerialPosting.Post(entry, Kept, known, new Dictionary<(Guid, Guid), decimal> { [(Pump, Store)] = inStore });

    /// <summary>Serial numbers received into the store.</summary>
    private static List<SerialNo> Received(params string[] numbers) => Post(Entry(StockEntryPurpose.Receipt, numbers.Length, numbers), [], 0m).NewSerials.ToList();

    [Fact]
    public void A_receipt_names_every_unit()
    {
        var result = Post(Entry(StockEntryPurpose.Receipt, 2m, ["P-1", "P-2"], party: (Guid.NewGuid(), "Abay Pumps")), [], 0m);
        Assert.Equal(["P-1", "P-2"], result.NewSerials.Select(s => s.Number));
        Assert.All(result.NewSerials, s => Assert.Equal((SerialState.InStock, Store, "Abay Pumps"), (s.State, s.WarehouseId, s.PartyName)));
        Assert.All(result.Movements, m => Assert.True(m.IsNew));
    }

    [Fact]
    public void A_receipt_short_of_serial_numbers_or_in_part_units_is_refused()
    {
        Assert.Equal("stock.serial_receipt", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Receipt, 3m, ["P-1"]), [], 0m)).Code);
        Assert.Equal("stock.serial_whole", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Receipt, 1.5m, ["P-1"]), [], 0m)).Code);
        Assert.Equal("stock.serial_twice", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Receipt, 2m, ["P-1", "p-1"]), [], 0m)).Code);
    }

    [Fact]
    public void A_serial_number_already_in_stock_cannot_be_received_again()
    {
        var held = Received("P-1");
        Assert.Equal("stock.serial_in_stock", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Receipt, 1m, ["p-1 "]), held, 1m)).Code);
    }

    [Fact]
    public void Production_numbers_the_units_after_the_work_order()
    {
        var result = Post(Entry(StockEntryPurpose.Receipt, 3m, reference: "WO-7", also: e => e.NameBatchesAfterReference()), [], 0m);
        Assert.Equal(["WO-7-001", "WO-7-002", "WO-7-003"], result.NewSerials.Select(s => s.Number));
    }

    [Fact]
    public void A_delivery_names_its_serial_numbers_and_starts_the_warranty()
    {
        var held = Received("P-1", "P-2");
        var entry = Entry(StockEntryPurpose.Issue, 1m, ["P-2"], party: (Customer, "Tana Farm"));
        Post(entry, held, 2m);
        var delivered = held.Single(s => s.Number == "P-2");
        Assert.Equal((SerialState.Delivered, (Guid?)null, "Tana Farm", Day.AddDays(365)), (delivered.State, delivered.WarehouseId, delivered.PartyName, delivered.WarrantyUntil));
        Assert.True(delivered.UnderWarranty(Day.AddDays(100)));
        Assert.False(delivered.UnderWarranty(Day.AddDays(366)));
        Assert.Equal(["P-2"], entry.Lines[0].Serials!);
    }

    [Fact]
    public void A_delivery_must_name_the_serial_numbers_beyond_stock_without_one()
    {
        var held = Received("P-1");
        Assert.Equal("stock.serial_name", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Issue, 1m, party: (Customer, "Tana Farm")), held, 1m)).Code);

        // Two in stock from before serial numbers were turned on: they go first, unnamed.
        var entry = Entry(StockEntryPurpose.Issue, 2m, party: (Customer, "Tana Farm"));
        var result = Post(entry, held, 3m);
        Assert.Empty(result.Movements);
        Assert.Null(entry.Lines[0].Serials);
    }

    [Fact]
    public void A_serial_number_not_in_the_warehouse_cannot_go()
    {
        var held = Received("P-1");
        Assert.Equal("stock.serial_missing", Assert.Throws<DomainException>(() => Post(Entry(StockEntryPurpose.Issue, 1m, ["P-9"], party: (Customer, "Tana Farm")), held, 1m)).Code);
    }

    [Fact]
    public void A_transfer_takes_the_serial_numbers_received_first()
    {
        var older = Post(Entry(StockEntryPurpose.Receipt, 1m, ["OLD"], on: Day.AddDays(-5)), [], 0m).NewSerials;
        var held = older.Concat(Received("NEW")).ToList();
        var entry = Entry(StockEntryPurpose.Transfer, 1m);
        Post(entry, held, 2m);
        Assert.Equal(["OLD"], entry.Lines[0].Serials!);
        Assert.Equal(Shop, held.Single(s => s.Number == "OLD").WarehouseId);
    }

    [Fact]
    public void A_customer_return_brings_back_what_was_delivered_to_that_customer()
    {
        var held = Received("P-1");
        Post(Entry(StockEntryPurpose.Issue, 1m, ["P-1"], party: (Customer, "Tana Farm")), held, 1m);
        Assert.Equal("stock.serial_return", Assert.Throws<DomainException>(() =>
            Post(Entry(StockEntryPurpose.Receipt, 1m, ["P-1"], party: (Guid.NewGuid(), "Other"), reference: "SO-1", also: e => e.MarkReturn()), held, 0m)).Code);

        Post(Entry(StockEntryPurpose.Receipt, 1m, ["P-1"], party: (Customer, "Tana Farm"), reference: "SO-1", also: e => e.MarkReturn()), held, 0m);
        Assert.Equal((SerialState.InStock, (Guid?)Store, (DateOnly?)null), (held[0].State, held[0].WarehouseId, held[0].WarrantyUntil));
    }

    [Fact]
    public void A_count_removes_serial_numbers_not_found()
    {
        var held = Received("P-1", "P-2");
        var result = Post(Entry(StockEntryPurpose.Reconciliation, 1m, ["P-1"]), held, 2m);
        Assert.Equal(SerialState.Removed, held.Single(s => s.Number == "P-2").State);
        Assert.Single(result.Movements);
    }

    [Fact]
    public void Cancelling_puts_a_serial_number_back_unless_it_has_moved_since()
    {
        var held = Received("P-1");
        var delivery = Post(Entry(StockEntryPurpose.Issue, 1m, ["P-1"], party: (Customer, "Tana Farm")), held, 1m).Movements.Single();
        Assert.True(delivery.StillHolds(held[0]));
        delivery.Undo(held[0]);
        Assert.Equal((SerialState.InStock, (Guid?)Store, (string?)null), (held[0].State, held[0].WarehouseId, held[0].PartyName));

        // Moved to the shop and sold from there: the transfer can no longer be undone.
        var transfer = Post(Entry(StockEntryPurpose.Transfer, 1m, ["P-1"]), held, 1m).Movements.Single();
        var sale = StockEntry.Create(Company, StockEntryPurpose.Issue, Day, [new StockEntryLine(Pump, "PUMP", "Water pump", "pcs", 1m, null, Shop, null, Serials: ["P-1"])], null, null,
            (Customer, "Tana Farm"));
        sale.AssignName("STE-9");
        SerialPosting.Post(sale, Kept, held, new Dictionary<(Guid, Guid), decimal> { [(Pump, Shop)] = 1m });
        Assert.False(transfer.StillHolds(held[0]));
    }

    [Fact]
    public void An_item_without_serial_numbers_takes_none()
    {
        var entry = StockEntry.Create(Company, StockEntryPurpose.Receipt, Day, [new StockEntryLine(Guid.NewGuid(), "SALT", "Salt", "kg", 1m, 10m, null, Store, Serials: ["X"])], null, null);
        entry.AssignName("STE-2");
        Assert.Equal("stock.serial_item", Assert.Throws<DomainException>(() => SerialPosting.Post(entry, Kept, [], new Dictionary<(Guid, Guid), decimal>())).Code);
    }
}
