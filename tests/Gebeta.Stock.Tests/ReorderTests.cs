using Gebeta.SharedKernel;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Tests;

public class ReorderTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Bolt = Guid.NewGuid();
    private static readonly Guid Oil = Guid.NewGuid();
    private static readonly Guid Store = Guid.NewGuid();
    private static readonly Guid Workshop = Guid.NewGuid();

    [Fact]
    public void A_level_cannot_be_negative_and_the_quantity_to_order_must_be_positive()
    {
        Assert.Throws<DomainException>(() => ReorderLevel.Create(Company, Bolt, Store, -1m, 10m));
        Assert.Throws<DomainException>(() => ReorderLevel.Create(Company, Bolt, Store, 5m, 0m));
        Assert.Throws<DomainException>(() => ReorderLevel.Create(Company, Bolt, Store, 5m, 1.0001m));
        var level = ReorderLevel.Create(Company, Bolt, Store, 0m, 10m); // zero: when it runs out
        Assert.Throws<DomainException>(() => level.Change(3m, -2m));
        Assert.Equal((0m, 10m), (level.Level, level.ReorderQty));
    }

    [Fact]
    public void At_or_below_the_level_is_a_need_and_the_suggestion_covers_the_shortfall()
    {
        var levels = new[]
        {
            ReorderLevel.Create(Company, Bolt, Store, 10m, 50m),     // 10 on hand: at the level
            ReorderLevel.Create(Company, Bolt, Workshop, 10m, 50m),  // 11 on hand: above
            ReorderLevel.Create(Company, Oil, Store, 100m, 20m),     // 30 on hand: 70 short, more than the 20 to order
            ReorderLevel.Create(Company, Oil, Workshop, 0m, 5m),     // never received: none on hand, at a level of zero
        };
        var onHand = new Dictionary<(Guid, Guid), decimal> { [(Bolt, Store)] = 10m, [(Bolt, Workshop)] = 11m, [(Oil, Store)] = 30m };

        var needs = Reorder.Needs(levels, onHand);

        Assert.Equal(3, needs.Count);
        var bolt = needs.Single(n => n.ItemId == Bolt);
        Assert.Equal((Store, 10m, 0m, 50m), (bolt.WarehouseId, bolt.OnHand, bolt.Shortfall, bolt.SuggestedQty));
        var oil = needs.Single(n => n.ItemId == Oil && n.WarehouseId == Store);
        Assert.Equal((70m, 70m), (oil.Shortfall, oil.SuggestedQty));
        var empty = needs.Single(n => n.ItemId == Oil && n.WarehouseId == Workshop);
        Assert.Equal((0m, 5m), (empty.OnHand, empty.SuggestedQty));
    }
}
