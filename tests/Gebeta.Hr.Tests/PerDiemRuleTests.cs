using Gebeta.Hr.Domain.Travel;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Tests;

/// <summary>Per diem by component, trip rules, a percentage of salary, expense categories and paying with salary.</summary>
public class PerDiemRuleTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly Guid Employee = Guid.CreateVersion7();
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private static readonly PerDiemComponent[] Meals =
    [
        new("Breakfast", 20m, TripRule.Breakfast), new("Lunch", 35m, TripRule.None), new("Dinner", 35m, TripRule.Dinner), new("Incidentals", 10m, TripRule.None),
    ];

    private static PerDiemGrade Grade(PerDiemRules? rules = null, decimal daily = 500m) =>
        PerDiemGrade.Create(Company, "G1", "Officers", daily, 800m, 3_000m, rules);

    private static PerDiemRules WithMeals(PerDiemBasis basis = PerDiemBasis.FixedRate, decimal? percent = null) =>
        new(basis, percent, Meals, new TimeOnly(12, 0), new TimeOnly(18, 0), []);

    [Fact]
    public void Component_shares_add_up_to_100()
    {
        var ex = Assert.Throws<DomainException>(() => Grade(new PerDiemRules(PerDiemBasis.FixedRate, null,
            [new PerDiemComponent("Breakfast", 20m, TripRule.Breakfast), new PerDiemComponent("Lunch", 30m, TripRule.None)], null, null, [])));
        Assert.Contains("100%", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_component_is_paid_for_the_days_less_days_provided_free_and_trip_rules()
    {
        // Three days, left at 14:00 (after noon: no breakfast on day one), back at 16:00 (before 18:00: no dinner on the last day); lunch provided twice.
        var claim = PerDiemClaim.ForTrip(Company, Employee, "Abebe", Grade(WithMeals()), Monday, "Audit", "Hawassa", Monday, Monday.AddDays(2), 0m,
            departureTime: new TimeOnly(14, 0), returnTime: new TimeOnly(16, 0), providedFree: new Dictionary<string, int> { ["lunch"] = 2 });
        Assert.Equal(
            [("Breakfast", 100m, 0, 1, 200m), ("Lunch", 175m, 2, 0, 175m), ("Dinner", 175m, 0, 1, 350m), ("Incidentals", 50m, 0, 0, 150m)],
            claim.Lines.Select(l => (l.Name, l.Rate, l.ProvidedFree, l.TripRuleOff, l.Amount)));
        Assert.Equal(875m, claim.PerDiemAmount);
        Assert.Equal(875m, claim.Total); // no hotel receipts
    }

    [Fact]
    public void Without_components_the_daily_amount_is_paid_whole() =>
        Assert.Equal(1_500m, PerDiemClaim.ForTrip(Company, Employee, "Abebe", Grade(), Monday, "Audit", null, Monday, Monday.AddDays(2), 0m).PerDiemAmount);

    [Fact]
    public void Days_provided_free_are_at_most_the_days_and_name_a_component()
    {
        Assert.Throws<DomainException>(() => PerDiemClaim.ForTrip(Company, Employee, "Abebe", Grade(WithMeals()), Monday, "Audit", null, Monday, Monday, 0m,
            providedFree: new Dictionary<string, int> { ["Lunch"] = 2 }));
        Assert.Throws<DomainException>(() => PerDiemClaim.ForTrip(Company, Employee, "Abebe", Grade(WithMeals()), Monday, "Audit", null, Monday, Monday, 0m,
            providedFree: new Dictionary<string, int> { ["Snacks"] = 1 }));
    }

    [Fact]
    public void A_salary_percentage_grade_pays_that_share_of_a_days_salary()
    {
        var grade = Grade(WithMeals(PerDiemBasis.SalaryPercent, 40m), daily: 0m);
        var claim = PerDiemClaim.ForTrip(Company, Employee, "Abebe", grade, Monday, "Audit", null, Monday, Monday.AddDays(1), 0m, monthlySalary: 15_000m);
        Assert.Equal(200m, claim.DailyRate); // 15,000 ÷ 30 × 40%
        Assert.Equal((15_000m, 40m), (claim.SalaryBase, claim.SalaryPercent));
        Assert.Equal(400m, claim.PerDiemAmount);
        Assert.Throws<DomainException>(() => PerDiemClaim.ForTrip(Company, Employee, "Abebe", grade, Monday, "Audit", null, Monday, Monday, 0m));
    }

    [Fact]
    public void An_expense_books_to_its_categorys_account_within_the_category_limit()
    {
        var fuel = ExpenseCategory.Create(Company, "Fuel", "6610");
        var grade = Grade(new PerDiemRules(PerDiemBasis.FixedRate, null, [], null, null, [new CategoryLimit(fuel.Id, 1_000m)]));
        var claim = PerDiemClaim.ForExpense(Company, Employee, "Abebe", grade, Monday, "Fuel to the farm", 400m, null, fuel);
        Assert.Equal(("6610", "Fuel", 1_000m), (claim.AccountCode, claim.CategoryName, claim.CategoryLimit));
        claim.CheckMonthlyLimit(500m, 600m);
        var ex = Assert.Throws<DomainException>(() => claim.CheckMonthlyLimit(500m, 700m));
        Assert.Contains("Fuel", ex.Message, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => claim.CheckMonthlyLimit(2_700m, 0m)); // the grade's overall 3,000 too
    }

    [Fact]
    public void A_claim_paid_with_salary_cannot_be_cancelled_here()
    {
        var claim = PerDiemClaim.ForTrip(Company, Employee, "Abebe", Grade(), Monday, "Audit", null, Monday, Monday, 0m);
        claim.Submit();
        claim.Approve("boss", DateTimeOffset.UtcNow, 0m);
        Assert.Throws<DomainException>(() => claim.PayWithSalary(Monday.AddDays(-1)));
        claim.PayWithSalary(new DateOnly(2026, 11, 30));
        Assert.True(claim.IsPaid && claim.PaidWithSalary);
        Assert.Throws<DomainException>(claim.Cancel);
    }
}
