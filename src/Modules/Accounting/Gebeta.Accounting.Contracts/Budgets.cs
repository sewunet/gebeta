namespace Gebeta.Accounting.Contracts;

/// <summary>Budgets and the budget against actual report (docs/requirements/competitive-features.md #11).</summary>
public static class BudgetPermissions
{
    public const string Read = "accounting.budgets.read";
    public const string Create = "accounting.budgets.create";
    public const string Edit = "accounting.budgets.edit";
    public const string Delete = "accounting.budgets.delete";

    /// <summary>Approve a budget, or reopen an approved one to change it.</summary>
    public const string Approve = "accounting.budgets.approve";
}

/// <summary>One month of the fiscal year: <c>Index</c> 1 is its first (Hamle for an Ethiopian year; Nehase takes the Pagume days).</summary>
public sealed record BudgetPeriodDto(int Index, string Label, DateOnly From, DateOnly To);

public sealed record BudgetLineDto(string AccountCode, string AccountName, string RootType, Guid? CostCenterId, string? CostCenterCode, IReadOnlyList<decimal> Months, decimal Annual);

/// <param name="Status">Draft or Approved.</param>
public sealed record BudgetDto(Guid Id, Guid CompanyId, string Name, string FiscalYear, DateOnly YearStart, DateOnly YearEnd, string Status, string? ApprovedBy,
    DateTimeOffset? ApprovedAt, IReadOnlyList<BudgetLineDto> Lines, decimal Total, IReadOnlyList<BudgetPeriodDto> Periods);

/// <param name="Variance">Actual to date less budget to date.</param>
/// <param name="PercentUsed">Actual to date as a share of the whole year's budget; null without a budget.</param>
/// <param name="Over">Over budget to date (income: under).</param>
/// <param name="Unbudgeted">Posted to an expense account the budget does not have.</param>
public sealed record BudgetReportRowDto(string AccountCode, string AccountName, string? CostCenterCode, decimal BudgetMonth, decimal ActualMonth, decimal BudgetToDate,
    decimal ActualToDate, decimal Variance, decimal Annual, decimal Remaining, decimal? PercentUsed, bool Over, bool Unbudgeted);

/// <param name="Name">Income, Expenses (recurrent), Capital (assets) or Other.</param>
public sealed record BudgetReportSectionDto(string Name, IReadOnlyList<BudgetReportRowDto> Rows, decimal BudgetMonth, decimal ActualMonth, decimal BudgetToDate,
    decimal ActualToDate, decimal Annual, decimal? PercentUsed);

public sealed record BudgetReportDto(Guid BudgetId, string Name, string FiscalYear, BudgetPeriodDto Period, Guid? CostCenterId, IReadOnlyList<BudgetReportSectionDto> Sections);
