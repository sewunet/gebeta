using Gebeta.Core.Domain.Items;

namespace Gebeta.Core.Tests;

/// <summary>An item kept by serial number: only a stock item, not in batches as well, with a warranty in days.</summary>
public class ItemSerialTests
{
    private static Item Pump(bool stock = true) => Item.Create(Guid.NewGuid(), "PUMP", "Water pump", "pcs", null, stock).Value;

    [Fact]
    public void A_stock_item_takes_serial_numbers_and_a_warranty()
    {
        var item = Pump();
        Assert.True(item.SetSerials(true, 365).IsSuccess);
        Assert.Equal((true, (int?)365), (item.TracksSerials, item.WarrantyDays));
    }

    [Fact]
    public void A_service_or_a_batch_item_takes_no_serial_numbers()
    {
        Assert.True(Pump(stock: false).SetSerials(true, null).IsFailure);
        var batched = Pump();
        Assert.True(batched.SetBatches(true, 30).IsSuccess);
        Assert.True(batched.SetSerials(true, null).IsFailure);
        Assert.True(batched.SetBatches(false, null).IsSuccess);
        Assert.True(batched.SetSerials(true, null).IsSuccess);
        Assert.True(batched.SetBatches(true, null).IsFailure);
    }

    [Fact]
    public void A_warranty_is_a_positive_number_of_days()
    {
        Assert.True(Pump().SetSerials(true, 0).IsFailure);
        Assert.True(Pump().SetSerials(true, 40_000).IsFailure);
    }

    [Fact]
    public void An_item_no_longer_in_stock_loses_its_serial_numbers()
    {
        var item = Pump();
        item.SetSerials(true, null);
        Assert.True(item.Update("Water pump", "pcs", null, false, true).IsSuccess);
        Assert.False(item.TracksSerials);
    }
}
