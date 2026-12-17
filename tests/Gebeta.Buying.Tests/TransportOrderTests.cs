using Gebeta.Buying.Domain.Transport;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Tests;

/// <summary>Transport orders: freight per quintal per kilometre, destination changes on the road, the weight found on arrival, the bill.</summary>
public class TransportOrderTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly (Guid, string) Trucker = (Guid.CreateVersion7(), "Selam Transport PLC");
    private static readonly Guid Adama = Guid.CreateVersion7();
    private static readonly Guid Addis = Guid.CreateVersion7();
    private static readonly Guid Hawassa = Guid.CreateVersion7();
    private static readonly DateOnly Day = new(2026, 11, 20);

    private static TransportOrder Order(decimal? quintals = 112m) =>
        TransportOrder.Create(Company, Day, Trucker, Adama, null, Addis, 99m, 2.5m, quintals, [], null, "STE-2019-00040", "3-a24517", "Kebede", null, null);

    [Fact]
    public void The_freight_is_quintals_times_kilometres_times_the_rate()
    {
        var o = Order();
        Assert.Equal((27_720m, "3-A24517"), (o.Amount, o.PlateNumber)); // 112 qt × 99 km × 2.50
        Assert.Equal(TransportStage.Draft, o.Stage);
        Assert.Throws<DomainException>(() => TransportOrder.Create(Company, Day, Trucker, null, null, Addis, 99m, 2.5m, 1m, [], null, null, null, null, null, null)); // from where?
        Assert.Throws<DomainException>(() => TransportOrder.Create(Company, Day, Trucker, Adama, "Asella", Addis, 99m, 2.5m, 1m, [], null, null, null, null, null, null)); // both
        Assert.Throws<DomainException>(() => TransportOrder.Create(Company, Day, Trucker, Addis, null, Addis, 99m, 2.5m, 1m, [], null, null, null, null, null, null)); // same place
        Assert.Throws<DomainException>(() => TransportOrder.Create(Company, Day, Trucker, Adama, null, Addis, 0m, 2.5m, 1m, [], null, null, null, null, null, null)); // no distance
    }

    [Fact]
    public void A_new_destination_on_the_road_reprices_the_freight_and_is_logged_with_its_reason()
    {
        var o = Order();
        o.AssignName("TO-1");
        Assert.Throws<DomainException>(() => o.ChangeDestination(Hawassa, 125m, "Depot full", "almaz", DateTimeOffset.UtcNow)); // still a draft
        o.Submit();
        Assert.Throws<DomainException>(() => o.ChangeDestination(Hawassa, 125m, " ", "almaz", DateTimeOffset.UtcNow)); // no reason
        var change = o.ChangeDestination(Hawassa, 125m, "Addis depot full; Hawassa bakeries short of flour", "almaz", DateTimeOffset.UtcNow);
        Assert.Equal((27_720m, 35_000m, Hawassa, 125m), (change.OldAmount, change.NewAmount, o.ToWarehouseId, o.DistanceKm));
        Assert.Single(o.Changes);
    }

    [Fact]
    public void When_the_weight_is_unknown_at_loading_it_is_given_on_arrival_and_a_billed_order_is_not_cancelled()
    {
        var o = Order(quintals: null);
        o.AssignName("TO-2");
        o.Submit();
        Assert.Equal(0m, o.Amount);
        Assert.Throws<DomainException>(() => o.Deliver(Day.AddDays(1), null, null)); // weight needed
        Assert.Throws<DomainException>(() => o.Deliver(Day.AddDays(-1), 100m, null)); // before loading
        Assert.Throws<DomainException>(() => o.RecordBill(Guid.CreateVersion7(), "PINV-1")); // not delivered yet
        o.Deliver(Day.AddDays(1), 108.5m, null);
        Assert.Equal((TransportStage.Delivered, 26_853.75m), (o.Stage, o.Amount)); // 108.5 × 99 × 2.5
        o.RecordBill(Guid.CreateVersion7(), "PINV-1");
        Assert.Equal(TransportStage.Billed, o.Stage);
        Assert.Throws<DomainException>(() => o.Cancel());
        o.ClearBill();
        o.Cancel();
        Assert.Equal(TransportStage.Cancelled, o.Stage);
    }
}
