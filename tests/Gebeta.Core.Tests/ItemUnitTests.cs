using Gebeta.Application;
using Gebeta.Core.Domain.Items;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Tests;

public class ItemUnitTests
{
    private static Item Water()
    {
        var item = Item.Create(Guid.NewGuid(), "WATER", "Water 0.5 l", "pcs", null, true).Value;
        Assert.True(item.SetUnits([new ItemUnit(" ctn ", 24m), new ItemUnit("pallet", 1_440m)], "CTN", null).IsSuccess);
        return item;
    }

    [Fact]
    public void Units_hold_so_much_of_the_stock_unit_and_one_is_chosen_for_buying()
    {
        var item = Water();
        Assert.Equal(("ctn", 24m, "ctn", null), (item.Units[0].Name, item.Units[0].Size, item.BuyingUnit, item.SellingUnit));
    }

    [Fact]
    public void Wrong_units_are_refused()
    {
        var item = Water();
        Assert.True(item.SetUnits([new ItemUnit("ctn", 0m)], null, null).IsFailure);
        Assert.True(item.SetUnits([new ItemUnit("ctn", 1m)], null, null).IsFailure);
        Assert.True(item.SetUnits([new ItemUnit("PCS", 12m)], null, null).IsFailure); // the stock unit again
        Assert.True(item.SetUnits([new ItemUnit("ctn", 12m), new ItemUnit("CTN", 24m)], null, null).IsFailure);
        Assert.True(item.SetUnits([new ItemUnit("ctn", 24m)], "box", null).IsFailure);
        Assert.Equal(2, item.Units.Count); // nothing changed
    }

    [Fact]
    public void The_stock_unit_stays_while_other_units_count_in_it()
    {
        var item = Water();
        Assert.True(item.Update("Water", "bottle", null, true, true).IsFailure);
        Assert.True(item.SetUnits([], null, null).IsSuccess);
        Assert.True(item.Update("Water", "bottle", null, true, true).IsSuccess);
    }

    [Fact]
    public void A_line_is_brought_to_the_stock_unit_and_keeps_how_it_was_written()
    {
        var info = new ItemInfo(Guid.NewGuid(), Guid.NewGuid(), "WATER", "Water", "pcs", true, true, null, [new ItemUnit("ctn", 24m), new ItemUnit("third", 0.333333m)]);

        var written = info.Read("CTN", 10m, 100m).Value;
        Assert.Equal((240m, 4.1666666667m), (written.Qty, written.Rate));
        Assert.Equal(1_000m, written.Pack!.Net());          // never 240 × a rounded rate
        Assert.Equal(950m, written.Pack.Net(5m));

        Assert.Null(info.Read("pcs", 3m, 7m).Value.Pack);
        Assert.Null(info.Read(null, 3m, 7m).Value.Pack);
        Assert.True(info.Read("box", 1m).IsFailure);
        Assert.True(info.Read("third", 1m).IsFailure);      // stock is kept to three decimals
    }
}
