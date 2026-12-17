using Gebeta.Accounting.Contracts;
using Gebeta.Accounting.Domain.Budgets;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Accounting.Application;

/// <summary>A budget for the fiscal year that contains <paramref name="InYear"/> (by the company's calendar).</summary>
public sealed record CreateBudgetCommand(Guid CompanyId, string Name, DateOnly InYear) : ICommand<BudgetDto>;

/// <summary>A line as entered or pasted: 12 monthly amounts, or an annual amount split evenly.</summary>
public sealed record BudgetLineInput(string AccountCode, Guid? CostCenterId, IReadOnlyList<decimal>? Months, decimal? Annual);

public sealed record SetBudgetLinesCommand(Guid BudgetId, IReadOnlyList<BudgetLineInput> Lines) : ICommand<BudgetDto>;

public sealed record ApproveBudgetCommand(Guid BudgetId) : ICommand<BudgetDto>;

public sealed record ReopenBudgetCommand(Guid BudgetId) : ICommand<BudgetDto>;

public sealed record DeleteBudgetCommand(Guid BudgetId) : ICommand<BudgetDto>;

public sealed record GetBudgetQuery(Guid BudgetId) : IQuery<BudgetDto>;

public sealed record ListBudgetsQuery(Guid CompanyId) : IQuery<IReadOnlyList<BudgetDto>>;

/// <param name="Period">1–12; when not given, the month containing today, or the year's last month once it has ended.</param>
public sealed record BudgetReportQuery(Guid BudgetId, int? Period, Guid? CostCenterId) : IQuery<BudgetReportDto>;

/// <summary>Budgets and the budget against actual report (docs/requirements/competitive-features.md #11).</summary>
public sealed class BudgetHandler(
    IBudgetRepository budgets,
    IAccountRepository accounts,
    IJournalRepository journals,
    ICompanyDirectory companies,
    ICostCenterDirectory costCenters,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IAccountingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateBudgetCommand, BudgetDto>,
      ICommandHandler<SetBudgetLinesCommand, BudgetDto>,
      ICommandHandler<ApproveBudgetCommand, BudgetDto>,
      ICommandHandler<ReopenBudgetCommand, BudgetDto>,
      ICommandHandler<DeleteBudgetCommand, BudgetDto>,
      IQueryHandler<GetBudgetQuery, BudgetDto>,
      IQueryHandler<ListBudgetsQuery, IReadOnlyList<BudgetDto>>,
      IQueryHandler<BudgetReportQuery, BudgetReportDto>
{
    public async Task<Result<BudgetDto>> Handle(CreateBudgetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)
            || await companies.GetAsync(command.CompanyId, cancellationToken).ConfigureAwait(false) is not { } company)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var year = FiscalYearSpan.Containing(command.InYear, company.UsesEthiopianFiscalYear);
        if (await budgets.NameTakenAsync(command.CompanyId, year.Start, command.Name?.Trim() ?? string.Empty, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation($"{year.Label} already has a budget called {command.Name?.Trim()}.");
        }

        Budget budget;
        try
        {
            budget = Budget.Create(command.CompanyId, command.Name ?? string.Empty, year.Label, year.Start, year.End);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        budget.CreatedAt = clock.GetUtcNow();
        budget.CreatedBy = currentUser.Username;
        budgets.Add(budget);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(budget, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BudgetDto>> Handle(SetBudgetLinesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var budget = await AccessibleAsync(command.BudgetId, cancellationToken).ConfigureAwait(false);
        if (budget is null)
        {
            return Error.NotFound("Budget", command.BudgetId);
        }

        var postable = (await accounts.ListAsync(budget.CompanyId, cancellationToken).ConfigureAwait(false)).Where(a => !a.IsGroup).Select(a => a.Code).ToHashSet();
        var centers = (await costCenters.ListAsync(budget.CompanyId, cancellationToken).ConfigureAwait(false)).Select(c => c.Id).ToHashSet();
        var lines = new List<BudgetLine>();
        foreach (var input in command.Lines ?? [])
        {
            var code = input.AccountCode?.Trim() ?? string.Empty;
            if (!postable.Contains(code))
            {
                return Error.Validation($"Account {code} is not a postable account of this company.");
            }

            if (input.CostCenterId is { } center && !centers.Contains(center))
            {
                return Error.Validation($"{code}: the cost centre is not one of this company's.");
            }

            if (input.Months is null && input.Annual is null)
            {
                return Error.Validation($"{code}: give 12 monthly amounts or an annual amount.");
            }

            lines.Add(new BudgetLine(code, input.CostCenterId, input.Months ?? Budget.SplitAnnual(input.Annual!.Value)));
        }

        try
        {
            budget.SetLines(lines);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(budget, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BudgetDto>> Handle(ApproveBudgetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.BudgetId, b => b.Approve(currentUser.Username, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BudgetDto>> Handle(ReopenBudgetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.BudgetId, b => b.Reopen(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<BudgetDto>> Handle(DeleteBudgetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var budget = await AccessibleAsync(command.BudgetId, cancellationToken).ConfigureAwait(false);
        if (budget is null)
        {
            return Error.NotFound("Budget", command.BudgetId);
        }

        try
        {
            budget.EnsureDraft();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var dto = await ToDtoAsync(budget, cancellationToken).ConfigureAwait(false);
        budgets.Remove(budget);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return dto;
    }

    public async Task<Result<BudgetDto>> Handle(GetBudgetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var budget = await AccessibleAsync(query.BudgetId, cancellationToken).ConfigureAwait(false);
        return budget is null ? Error.NotFound("Budget", query.BudgetId) : await ToDtoAsync(budget, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<BudgetDto>>> Handle(ListBudgetsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = new List<BudgetDto>();
        foreach (var budget in (await budgets.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
                     .OrderByDescending(b => b.YearStart).ThenBy(b => b.Name, StringComparer.Ordinal))
        {
            list.Add(await ToDtoAsync(budget, cancellationToken).ConfigureAwait(false));
        }

        return list;
    }

    public async Task<Result<BudgetReportDto>> Handle(BudgetReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var budget = await AccessibleAsync(query.BudgetId, cancellationToken).ConfigureAwait(false);
        if (budget is null)
        {
            return Error.NotFound("Budget", query.BudgetId);
        }

        var periods = PeriodsOf(budget);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime);
        var index = query.Period ?? (today > budget.YearEnd ? Budget.Periods : periods.FirstOrDefault(p => today >= p.From && today <= p.To)?.Index ?? 1);
        if (index is < 1 or > Budget.Periods)
        {
            return Error.Validation("The month is 1 to 12 (1 is the fiscal year's first month).");
        }

        var centers = (await costCenters.ListAsync(budget.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id);
        if (query.CostCenterId is { } wanted && !centers.ContainsKey(wanted))
        {
            return Error.Validation("The cost centre is not one of this company's.");
        }

        var period = periods[index - 1];
        var chart = (await accounts.ListAsync(budget.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var byCode = chart.Values.ToDictionary(a => a.Code);

        // Actual movement per account code for a scope (the whole company, or one cost centre; the Main one also takes rows that name none).
        var cache = new Dictionary<(Guid?, bool), Dictionary<string, decimal>>();
        async Task<Dictionary<string, decimal>> Actual(Guid? center, bool toDate)
        {
            if (cache.TryGetValue((center, toDate), out var known))
            {
                return known;
            }

            var scope = center is { } c ? (c, centers[c].IsMain) : ((Guid, bool)?)null;
            var totals = await journals.TotalsBetweenAsync(budget.CompanyId, toDate ? budget.YearStart : period.From, period.To, cancellationToken, excludeYearEnd: true, costCenter: scope)
                .ConfigureAwait(false);
            var result = totals.Where(t => chart.ContainsKey(t.AccountId)).ToDictionary(t => chart[t.AccountId].Code,
                t => chart[t.AccountId].RootType is RootType.Asset or RootType.Expense ? t.Debit - t.Credit : t.Credit - t.Debit);
            cache[(center, toDate)] = result;
            return result;
        }

        var lines = budget.Lines.Where(l => query.CostCenterId is null || l.CostCenterId == query.CostCenterId).ToList();
        var rows = new List<(RootType Root, BudgetReportRowDto Row)>();
        foreach (var line in lines)
        {
            var account = byCode.GetValueOrDefault(line.AccountCode);
            var compare = new BudgetComparison(line.Months[index - 1], (await Actual(line.CostCenterId, false).ConfigureAwait(false)).GetValueOrDefault(line.AccountCode),
                line.Months.Take(index).Sum(), (await Actual(line.CostCenterId, true).ConfigureAwait(false)).GetValueOrDefault(line.AccountCode), line.Annual);
            var root = account?.RootType ?? RootType.Expense;
            rows.Add((root, Row(line.AccountCode, account?.Name ?? line.AccountCode, line.CostCenterId is { } c ? centers.GetValueOrDefault(c)?.Code : null, compare,
                root == RootType.Income, false)));
        }

        // Spending the budget does not have, in the report's scope: expense accounts with no line at all, and, for an account budgeted only for some cost
        // centres, what was posted in the others (shown without a cost centre when the report is for the whole company).
        var scopeMonth = await Actual(query.CostCenterId, false).ConfigureAwait(false);
        var scopeToDate = await Actual(query.CostCenterId, true).ConfigureAwait(false);
        foreach (var code in scopeToDate.Keys.Union(scopeMonth.Keys).Where(c => byCode.TryGetValue(c, out var a) && a.RootType == RootType.Expense).ToList())
        {
            var accountLines = budget.Lines.Where(l => l.AccountCode == code).ToList();
            if (accountLines.Any(l => l.CostCenterId is null) || (query.CostCenterId is { } only && accountLines.Any(l => l.CostCenterId == only)))
            {
                continue; // budgeted for this scope
            }

            decimal month = scopeMonth.GetValueOrDefault(code), toDate = scopeToDate.GetValueOrDefault(code);
            if (query.CostCenterId is null)
            {
                foreach (var line in accountLines)
                {
                    month -= (await Actual(line.CostCenterId, false).ConfigureAwait(false)).GetValueOrDefault(code);
                    toDate -= (await Actual(line.CostCenterId, true).ConfigureAwait(false)).GetValueOrDefault(code);
                }
            }

            if (month != 0m || toDate != 0m)
            {
                rows.Add((RootType.Expense, Row(code, byCode[code].Name, query.CostCenterId is { } c ? centers[c].Code : null,
                    new BudgetComparison(0m, month, 0m, toDate, 0m), false, true)));
            }
        }

        var sections = rows.GroupBy(r => r.Root switch { RootType.Income => "Income", RootType.Expense => "Expenses", RootType.Asset => "Capital", _ => "Other" })
            .OrderBy(g => g.Key switch { "Income" => 0, "Expenses" => 1, "Capital" => 2, _ => 3 })
            .Select(g =>
            {
                var r = g.Select(x => x.Row).OrderBy(x => x.Unbudgeted).ThenBy(x => x.AccountCode, StringComparer.Ordinal).ThenBy(x => x.CostCenterCode, StringComparer.Ordinal).ToList();
                var annual = r.Sum(x => x.Annual);
                var toDate = r.Sum(x => x.ActualToDate);
                return new BudgetReportSectionDto(g.Key, r, r.Sum(x => x.BudgetMonth), r.Sum(x => x.ActualMonth), r.Sum(x => x.BudgetToDate), toDate, annual,
                    annual == 0m ? null : Math.Round(toDate / annual * 100m, 1));
            }).ToList();
        return new BudgetReportDto(budget.Id, budget.Name, budget.FiscalYear, period, query.CostCenterId, sections);
    }

    private static BudgetReportRowDto Row(string code, string name, string? center, BudgetComparison c, bool income, bool unbudgeted) =>
        new(code, name, center, c.BudgetMonth, c.ActualMonth, c.BudgetToDate, c.ActualToDate, c.ActualToDate - c.BudgetToDate, c.Annual, c.Remaining, c.PercentUsed,
            unbudgeted || c.OverToDate(income), unbudgeted);

    /// <summary>The budget's 12 months: Ethiopian (Hamle … Sene, Pagume in Nehase) or Gregorian (January … December), as its fiscal year is.</summary>
    public static IReadOnlyList<BudgetPeriodDto> PeriodsOf(Budget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var ethiopian = budget.YearStart.Month != 1 || budget.YearStart.Day != 1;
        if (ethiopian)
        {
            return EthiopianFiscalYear.Containing(budget.YearStart).MonthlyPeriods()
                .Select((p, i) => new BudgetPeriodDto(i + 1, $"{EthiopianMonthNames.English(p.Month)} {EthiopianDate.FromGregorian(p.From).Year}", p.From, p.To)).ToList();
        }

        return Enumerable.Range(0, Budget.Periods).Select(i =>
        {
            var from = budget.YearStart.AddMonths(i);
            return new BudgetPeriodDto(i + 1, from.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture), from, from.AddMonths(1).AddDays(-1));
        }).ToList();
    }

    private async Task<Result<BudgetDto>> ChangeAsync(Guid id, Action<Budget> change, CancellationToken cancellationToken)
    {
        var budget = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (budget is null)
        {
            return Error.NotFound("Budget", id);
        }

        try
        {
            change(budget);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(budget, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<BudgetDto>> SaveAsync(Budget budget, CancellationToken cancellationToken)
    {
        budget.ModifiedAt = clock.GetUtcNow();
        budget.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(budget, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Budget?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var budget = await budgets.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return budget is not null && await access.CanAccessAsync(budget.CompanyId, cancellationToken).ConfigureAwait(false) ? budget : null;
    }

    private async Task<BudgetDto> ToDtoAsync(Budget b, CancellationToken cancellationToken)
    {
        var byCode = (await accounts.ListAsync(b.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Code);
        var centers = b.Lines.Any(l => l.CostCenterId is not null)
            ? (await costCenters.ListAsync(b.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Code)
            : [];
        return new BudgetDto(b.Id, b.CompanyId, b.Name, b.FiscalYear, b.YearStart, b.YearEnd, b.Status.ToString(), b.ApprovedBy, b.ApprovedAt,
            b.Lines.Select(l => new BudgetLineDto(l.AccountCode, byCode.GetValueOrDefault(l.AccountCode)?.Name ?? l.AccountCode,
                (byCode.GetValueOrDefault(l.AccountCode)?.RootType ?? RootType.Expense).ToString(), l.CostCenterId,
                l.CostCenterId is { } c ? centers.GetValueOrDefault(c) : null, l.Months, l.Annual)).ToList(),
            b.Lines.Sum(l => l.Annual), PeriodsOf(b));
    }
}
