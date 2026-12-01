using Gebeta.SharedKernel;
using Gebeta.Stock.Domain.Requests;

namespace Gebeta.Stock.Tests;

public class SupplyPlanTests
{
    private static readonly (string, DateOnly, DateOnly) Fy2019 = ("FY 2019 E.C.", new DateOnly(2026, 7, 8), new DateOnly(2027, 7, 7));

    private static SupplyPlanLine Line(Guid item, decimal qty, decimal rate = 100m) => new(item, "X", "X", "pcs", qty, rate);

    [Fact]
    public void A_plan_covers_its_department_whatever_the_case_within_its_year_and_totals_its_estimates()
    {
        var plan = SupplyPlan.Create(Guid.CreateVersion7(), new DateOnly(2026, 6, 20), " Maintenance ", Fy2019,
            [Line(Guid.CreateVersion7(), 3m, 33.33m), Line(Guid.CreateVersion7(), 1.5m, 0m)], null);
        Assert.Equal(("Maintenance", "MAINTENANCE", 99.99m), (plan.Department, plan.DepartmentKey, plan.EstimatedTotal));
        Assert.True(plan.Covers("maintenance", new DateOnly(2027, 7, 7)));
        Assert.False(plan.Covers("maintenance", new DateOnly(2027, 7, 8)));
        Assert.False(plan.Covers("Production", new DateOnly(2026, 9, 1)));
    }

    [Fact]
    public void A_plan_lists_each_item_once_with_a_positive_quantity_and_is_not_made_after_its_year()
    {
        var item = Guid.CreateVersion7();
        SupplyPlan Make(DateOnly date, string department, params SupplyPlanLine[] lines) => SupplyPlan.Create(Guid.CreateVersion7(), date, department, Fy2019, lines, null);
        var d = new DateOnly(2026, 6, 20);
        Assert.Throws<DomainException>(() => Make(d, "Maintenance"));
        Assert.Throws<DomainException>(() => Make(d, "Maintenance", Line(item, 1m), Line(item, 2m)));
        Assert.Throws<DomainException>(() => Make(d, "Maintenance", Line(item, 0m)));
        Assert.Throws<DomainException>(() => Make(d, "Maintenance", Line(item, 1m, -1m)));
        Assert.Throws<DomainException>(() => Make(d, " ", Line(item, 1m)));
        Assert.Throws<DomainException>(() => Make(new DateOnly(2027, 7, 8), "Maintenance", Line(item, 1m)));
    }
}
