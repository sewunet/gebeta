using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Domain.Budgets;

public enum BudgetStatus
{
    Draft,
    Approved,
}

/// <summary>
/// The budget of one account for a fiscal year, by month (<see cref="Months"/>: 12 amounts, the first the fiscal year's first month, Hamle for an
/// Ethiopian year). Without a cost centre it is for the whole company.
/// </summary>
public sealed record BudgetLine(string AccountCode, Guid? CostCenterId, IReadOnlyList<decimal> Months)
{
    public decimal Annual => Months.Sum();
}

/// <summary>
/// An annual budget per account and cost centre, split by month, to compare with what was actually posted (docs/requirements/competitive-features.md
/// #11). A public enterprise runs on a budget approved by its board and reports how much of it was used; a company may keep more than one per year
/// (the approved budget and a revised one), each compared on its own.
/// </summary>
public sealed class Budget : Entity, IAudited
{
    public const int Periods = 12;

    private List<BudgetLine> _lines = [];

    private Budget()
    {
        Name = string.Empty;
        FiscalYear = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }

    /// <summary>The fiscal year's label, e.g. "FY 2019" (Ethiopian, named after the year it ends in).</summary>
    public string FiscalYear { get; private set; }

    public DateOnly YearStart { get; private set; }
    public DateOnly YearEnd { get; private set; }
    public BudgetStatus Status { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public IReadOnlyList<BudgetLine> Lines => _lines;

    public static Budget Create(Guid companyId, string name, string fiscalYear, DateOnly yearStart, DateOnly yearEnd)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("accounting.budget_name", "A name is required (at most 140 characters).");
        }

        return new Budget { CompanyId = companyId, Name = name.Trim(), FiscalYear = fiscalYear, YearStart = yearStart, YearEnd = yearEnd, Status = BudgetStatus.Draft };
    }

    /// <summary>
    /// Replaces the lines. Each has 12 amounts of at most two decimals, none below zero; an account and cost centre appear once; and an account is budgeted
    /// either for the whole company or by cost centre, never both, so nothing is counted twice.
    /// </summary>
    public void SetLines(IReadOnlyList<BudgetLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        EnsureDraft();
        foreach (var line in lines)
        {
            if (line.Months.Count != Periods)
            {
                throw new DomainException("accounting.budget_months", $"{line.AccountCode}: a budget line has 12 monthly amounts.");
            }

            if (line.Months.Any(m => m < 0m || decimal.Round(m, 2) != m))
            {
                throw new DomainException("accounting.budget_amount", $"{line.AccountCode}: amounts cannot be below zero and take at most two decimals.");
            }
        }

        if (lines.GroupBy(l => (l.AccountCode, l.CostCenterId)).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new DomainException("accounting.budget_twice", $"{twice.Key.AccountCode} is on the budget twice for the same cost centre.");
        }

        if (lines.GroupBy(l => l.AccountCode).FirstOrDefault(g => g.Any(l => l.CostCenterId is null) && g.Any(l => l.CostCenterId is not null)) is { } mixed)
        {
            throw new DomainException("accounting.budget_mixed", $"{mixed.Key} is budgeted both for the whole company and by cost centre; choose one.");
        }

        _lines = lines.Select(l => l with { Months = l.Months.ToList() }).ToList();
    }

    public void Approve(string? user, DateTimeOffset at)
    {
        EnsureDraft();
        if (_lines.Count == 0)
        {
            throw new DomainException("accounting.budget_empty", "A budget needs lines before it is approved.");
        }

        Status = BudgetStatus.Approved;
        ApprovedBy = string.IsNullOrWhiteSpace(user) ? "unknown" : user;
        ApprovedAt = at;
    }

    /// <summary>Back to draft to change it; the approval is cleared (the change history keeps who approved it and when).</summary>
    public void Reopen()
    {
        if (Status != BudgetStatus.Approved)
        {
            throw new DomainException("accounting.budget_reopen", "Only an approved budget can be reopened.");
        }

        Status = BudgetStatus.Draft;
        ApprovedBy = null;
        ApprovedAt = null;
    }

    public void EnsureDraft()
    {
        if (Status != BudgetStatus.Draft)
        {
            throw new DomainException("accounting.budget_approved", $"{Name} is approved; reopen it to change it.");
        }
    }

    /// <summary>An annual amount in 12 equal months to the santim; what rounding leaves over goes to the last month (Sene for an Ethiopian year).</summary>
    public static IReadOnlyList<decimal> SplitAnnual(decimal annual)
    {
        var month = Math.Floor(annual * 100m / Periods) / 100m;
        var months = Enumerable.Repeat(month, Periods).ToList();
        months[^1] = annual - month * (Periods - 1);
        return months;
    }
}

/// <summary>A budget line beside what was posted: the month asked for, the year to date up to it, and the whole year.</summary>
public sealed record BudgetComparison(decimal BudgetMonth, decimal ActualMonth, decimal BudgetToDate, decimal ActualToDate, decimal Annual)
{
    /// <summary>Of the whole year's budget, the share used so far, in percent; null without a budget.</summary>
    public decimal? PercentUsed => Annual == 0m ? null : Math.Round(ActualToDate / Annual * 100m, 1);

    public decimal Remaining => Annual - ActualToDate;

    /// <summary>Over budget to date: more spent than budgeted so far (for income: less earned).</summary>
    public bool OverToDate(bool income) => income ? ActualToDate < BudgetToDate : ActualToDate > BudgetToDate;
}

public interface IBudgetRepository
{
    Task<Budget?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Budget>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<bool> NameTakenAsync(Guid companyId, DateOnly yearStart, string name, CancellationToken cancellationToken);
    void Add(Budget budget);
    void Remove(Budget budget);
}
