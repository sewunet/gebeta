using Gebeta.Manufacturing.Domain.WorkOrders;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Tests;

public class WorkOrderTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly Guid Juice = Guid.CreateVersion7();
    private static readonly Guid Lime = Guid.CreateVersion7();
    private static readonly Guid Centrifugal = Guid.CreateVersion7();
    private static readonly Guid Pan = Guid.CreateVersion7();
    private static readonly DateOnly Day = new(2026, 11, 20);

    // The BOM: 10 quintals of sugar from 10 m3 of juice and 20 kg of lime; boiling 60 minutes on one pan, curing 6 minutes on 2 centrifugals.
    private static WorkOrder Order(decimal quantity) => WorkOrder.Create(Company, Day, Guid.CreateVersion7(), "SUGAR", "White sugar", "qt", Guid.CreateVersion7(),
        "BOM-SUGAR-001", 10m, quantity, 740.625m,
        [(Juice, "JUICE", "Mixed juice", "m3", 10m, 764.625m), (Lime, "LIME", "Lime", "kg", 20m, 18m)],
        [(10, "Boiling", Pan, "PAN", 1, 60m), (20, "Curing", Centrifugal, "CENT", 2, 6m)], null);

    [Fact]
    public void Parallel_machines_share_the_quantity_and_each_card_keeps_the_full_time_per_unit()
    {
        // Regression: the system this replaces divided the time by the number of machines a second time when it made the job cards.
        var plan = Order(100m).PlanJobCards();
        var curing = plan.Where(p => p.Operation.Name == "Curing").ToList();
        Assert.Equal([(50m, 30m), (50m, 30m)], curing.Select(p => (p.ForQty, p.PlannedMinutes))); // 0.6 min a quintal × 50, not 15
        Assert.Equal(60m, curing.Sum(p => p.PlannedMinutes)); // the operation's machine time is all there
        Assert.Equal([(100m, 600m)], plan.Where(p => p.Operation.Name == "Boiling").Select(p => (p.ForQty, p.PlannedMinutes)));
    }

    [Fact]
    public void A_quantity_that_does_not_divide_gives_the_last_machine_the_rest()
    {
        Assert.Equal([33.333m, 33.333m, 33.334m], JobCardPlan.Split(100m, 3));
        Assert.Equal([1m, 1m], JobCardPlan.Split(2m, 5)); // never more cards than whole units
        Assert.Equal([0.5m], JobCardPlan.Split(0.5m, 4));
    }

    [Fact]
    public void Materials_follow_the_quantity_and_the_bom_version_is_kept()
    {
        var order = Order(25m);
        Assert.Equal([25m, 50m], order.Materials.Select(m => m.RequiredQty));
        order.SetQuantity(40m, Day, "season start");
        Assert.Equal([40m, 80m], order.Materials.Select(m => m.RequiredQty));
        Assert.Equal(("BOM-SUGAR-001", WorkOrderState.Draft), (order.BomName, order.State));
    }

    [Fact]
    public void Production_is_recorded_up_to_the_order_and_a_started_order_is_closed_not_cancelled()
    {
        var order = Order(10m);
        order.AssignName("WO-1");
        Assert.Throws<DomainException>(() => order.RecordProduction(1m)); // a draft
        order.Submit();
        Assert.Equal(WorkOrderState.NotStarted, order.State);
        order.RecordProduction(4m);
        Assert.Equal(WorkOrderState.InProcess, order.State);
        Assert.Throws<DomainException>(() => order.RecordProduction(7m));
        order.Stop();
        Assert.Throws<DomainException>(() => order.RecordProduction(1m));
        order.Resume();
        order.RecordMaterialsUsed(new Dictionary<Guid, decimal> { [Lime] = 9m });
        Assert.Throws<DomainException>(() => order.Cancel());
        order.Close();
        Assert.Equal(WorkOrderState.Completed, order.State);
    }

    [Fact]
    public void Time_is_logged_per_operator_without_overlaps_and_completes_the_card()
    {
        var order = Order(100m);
        var (operation, qty, minutes) = order.PlanJobCards()[1];
        var card = JobCard.Create(Company, "JC-1", order.Id, "WO-1", operation, 1, qty, minutes);
        var shift = new DateTimeOffset(2026, 11, 20, 6, 0, 0, TimeSpan.FromHours(3)); // 12 o'clock in Ethiopian time
        var abebe = Guid.CreateVersion7();
        card.Log(new JobCardTimeLog(abebe, "Abebe Kebede", shift, shift.AddMinutes(20), 30m));
        Assert.Equal((JobCardStatus.InProgress, 20m), (card.Status, card.ActualMinutes));
        Assert.Throws<DomainException>(() => card.Log(new JobCardTimeLog(abebe, "Abebe Kebede", shift.AddMinutes(10), shift.AddMinutes(30), 1m)));
        Assert.Throws<DomainException>(() => card.Log(new JobCardTimeLog(null, "Almaz", shift, shift.AddMinutes(10), 21m))); // beyond 50
        card.Log(new JobCardTimeLog(null, "Almaz", shift, shift.AddMinutes(15), 20m));
        Assert.Equal((JobCardStatus.Completed, 50m), (card.Status, card.CompletedQty));
        Assert.Throws<DomainException>(() => card.Log(new JobCardTimeLog(null, "Almaz", shift.AddHours(1), shift.AddHours(2), 0m)));
    }
}

public class WorkInProgressTests
{
    private static readonly Guid Cane = Guid.CreateVersion7();
    private static readonly Guid Molasses = Guid.CreateVersion7();
    private static readonly DateOnly Day = new(2026, 11, 20);

    private static WorkOrder Submitted(decimal quantity)
    {
        var order = WorkOrder.Create(Guid.CreateVersion7(), Day, Guid.CreateVersion7(), "SUGAR", "White sugar", "qt", Guid.CreateVersion7(), "BOM-SUGAR-001", 10m, quantity,
            0m, [(Cane, "CANE", "Cane", "t", 12m, 600m)], [], null, [(Molasses, "MOL", "Molasses", "qt", 3m, "ByProduct", 500m)]);
        order.AssignName("WO-1");
        order.Submit();
        return order;
    }

    [Fact]
    public void Each_receipt_takes_its_share_of_work_in_progress_and_the_by_products_come_out_at_their_rate()
    {
        var order = Submitted(100m);
        order.RecordIssue(new Dictionary<Guid, decimal> { [Cane] = 120m }, new WorkOrderMovement("Issue", "STE-1", Day, 75_600m, null));
        order.AbsorbOperatingCost(new WorkOrderMovement("Overhead", "WO-1-OH1", Day, 9_000m, null));
        Assert.Equal(84_600m, order.WipBalance);

        var (sugar, outputs) = order.ProductionValue(60m);
        Assert.Equal((41_760m, 18m, 9_000m), (sugar, outputs.Single().Qty, outputs.Single().Value)); // 60% of 84,600 = 50,760, less 18 qt of molasses at 500
        order.RecordReceipt(60m, new WorkOrderMovement("Receipt", "STE-2", Day, 50_760m, null));

        var (rest, _) = order.ProductionValue(40m);
        Assert.Equal(27_840m, rest); // the last takes all that is left: 33,840 less 6,000 of molasses
        order.RecordReceipt(40m, new WorkOrderMovement("Receipt", "STE-3", Day, 33_840m, null));
        Assert.Equal((WorkOrderState.Completed, 0m), (order.State, order.WipBalance));
    }

    [Fact]
    public void Closing_writes_off_what_is_left_at_the_values_stock_gives_now()
    {
        var order = Submitted(10m);
        order.RecordIssue(new Dictionary<Guid, decimal> { [Cane] = 12m }, new WorkOrderMovement("Issue", "STE-1", Day, 7_200m, null));
        order.RecordReceipt(5m, new WorkOrderMovement("Receipt", "STE-2", Day, 3_600m, null));
        order.Close();
        // Meanwhile a backdated cane receipt repriced the issue to 7,500.
        Assert.Equal(3_900m, order.SettleVariance(7_500m, 3_600m, "WO-1-VAR", Day));
        Assert.Equal((0m, 3_900m, "Variance"), (order.WipBalance, order.VarianceValue, order.Movements[^1].Kind));
    }
}
