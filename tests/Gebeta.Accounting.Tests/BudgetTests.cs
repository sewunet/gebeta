using Gebeta.Accounting.Domain.Budgets;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Tests;

public class BudgetTests
{
    private static Budget NewBudget() => Budget.Create(Guid.CreateVersion7(), "Approved budget", "FY 2019", new DateOnly(2026, 7, 8), new DateOnly(2027, 7, 7));

    private static List<decimal> Flat(decimal month) => Enumerable.Repeat(month, 12).ToList();

    [Fact]
    public void An_annual_amount_splits_into_equal_months_with_what_is_left_in_the_last()
    {
        var months = Budget.SplitAnnual(100_000m);
        Assert.Equal(8_333.33m, months[0]);
        Assert.Equal(8_333.37m, months[11]); // Sene takes the santims rounding leaves
        Assert.Equal(100_000m, months.Sum());
        Assert.All(Budget.SplitAnnual(540_000m), m => Assert.Equal(45_000m, m));
    }

    [Fact]
    public void Lines_are_checked_so_nothing_is_counted_twice()
    {
        var budget = NewBudget();
        var plant = Guid.CreateVersion7();
        Assert.Throws<DomainException>(() => budget.SetLines([new BudgetLine("6200", null, [1m, 2m])])); // not 12 months
        Assert.Throws<DomainException>(() => budget.SetLines([new BudgetLine("6200", null, Flat(-1m))]));
        Assert.Throws<DomainException>(() => budget.SetLines([new BudgetLine("6200", null, Flat(1m)), new BudgetLine("6200", null, Flat(2m))]));
        Assert.Throws<DomainException>(() => budget.SetLines([new BudgetLine("6200", null, Flat(1m)), new BudgetLine("6200", plant, Flat(2m))])); // company and cost centre
        budget.SetLines([new BudgetLine("6200", plant, Flat(1_000m)), new BudgetLine("6200", Guid.CreateVersion7(), Flat(500m))]);
        Assert.Equal(18_000m, budget.Lines.Sum(l => l.Annual));
    }

    [Fact]
    public void An_approved_budget_is_reopened_to_change_it()
    {
        var budget = NewBudget();
        Assert.Throws<DomainException>(() => budget.Approve("abebe", DateTimeOffset.UnixEpoch)); // no lines yet
        budget.SetLines([new BudgetLine("6200", null, Flat(45_000m))]);
        budget.Approve("abebe", DateTimeOffset.UnixEpoch);
        Assert.Equal((BudgetStatus.Approved, "abebe"), (budget.Status, budget.ApprovedBy));
        Assert.Throws<DomainException>(() => budget.SetLines([]));
        budget.Reopen();
        Assert.Null(budget.ApprovedBy);
        budget.SetLines([new BudgetLine("6200", null, Flat(50_000m))]);
    }

    [Fact]
    public void Use_is_measured_against_the_whole_year_and_over_against_the_year_to_date()
    {
        var spending = new BudgetComparison(45_000m, 60_000m, 180_000m, 200_000m, 540_000m);
        Assert.Equal((37.0m, 340_000m, true), (spending.PercentUsed!.Value, spending.Remaining, spending.OverToDate(income: false)));
        var sales = new BudgetComparison(100m, 90m, 400m, 380m, 1_200m);
        Assert.True(sales.OverToDate(income: true)); // income behind budget
        Assert.Null(new BudgetComparison(0m, 10m, 0m, 10m, 0m).PercentUsed);
    }
}
