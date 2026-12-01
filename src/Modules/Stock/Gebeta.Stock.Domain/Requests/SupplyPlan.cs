using Gebeta.SharedKernel;

namespace Gebeta.Stock.Domain.Requests;

/// <param name="EstimatedRate">The expected unit price in birr, for the plan's value (zero when not known).</param>
public sealed record SupplyPlanLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal EstimatedRate);

/// <summary>
/// A department's annual supply plan (replaces <c>item_supply</c> and <c>supply_items</c>; docs/modules/stock.md, "Supply plans"): the items and
/// quantities it expects to need over a fiscal year, with an estimated price. Submitting approves it. Its material requests are measured against it.
/// A plan is revised by cancelling it and making a new one; one live plan per department and fiscal year.
/// </summary>
public sealed class SupplyPlan : DocumentBase
{
    private List<SupplyPlanLine> _lines = [];

    private SupplyPlan()
    {
        Department = DepartmentKey = FiscalYear = string.Empty;
    }

    private SupplyPlan(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        Department = DepartmentKey = FiscalYear = string.Empty;
    }

    public override string DocumentType => "Supply Plan";

    public string Department { get; private set; }

    /// <summary>The department matched without case or surrounding spaces, as material requests name it.</summary>
    public string DepartmentKey { get; private set; }

    /// <summary>The fiscal year's label ("FY 2019 E.C." or "FY 2027").</summary>
    public string FiscalYear { get; private set; }

    public DateOnly YearStart { get; private set; }
    public DateOnly YearEnd { get; private set; }
    public string? Remark { get; private set; }

    public IReadOnlyList<SupplyPlanLine> Lines => _lines;

    public decimal EstimatedTotal => _lines.Sum(l => Rounding.ToCurrency(l.Qty * l.EstimatedRate));

    public static string KeyOf(string department) => department.Trim().ToUpperInvariant();

    public static SupplyPlan Create(Guid companyId, DateOnly date, string department, (string Label, DateOnly Start, DateOnly End) year, IReadOnlyList<SupplyPlanLine> lines,
        string? remark)
    {
        ArgumentNullException.ThrowIfNull(lines);
        department = department?.Trim() ?? string.Empty;
        if (department.Length is 0 or > 140)
        {
            throw new DomainException("supply_plan.department", "Name the department the plan is for (at most 140 characters).");
        }

        if (year.End < year.Start || date > year.End)
        {
            throw new DomainException("supply_plan.year", "A plan is prepared before or during the year it covers, not after it.");
        }

        if (lines.Count == 0 || lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("supply_plan.lines", "List the items the department needs, each once.");
        }

        if (lines.Any(l => l.Qty <= 0m || decimal.Round(l.Qty, 3) != l.Qty || l.EstimatedRate < 0m || decimal.Round(l.EstimatedRate, 2) != l.EstimatedRate))
        {
            throw new DomainException("supply_plan.lines", "Each item has a positive quantity and an estimated price of zero or more in birr and cents.");
        }

        return new SupplyPlan(companyId, date)
        {
            Department = department, DepartmentKey = KeyOf(department), FiscalYear = year.Label, YearStart = year.Start, YearEnd = year.End,
            _lines = lines.ToList(), Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(),
        };
    }

    /// <summary>Whether a request of this department on this date falls under the plan.</summary>
    public bool Covers(string department, DateOnly date) => KeyOf(department) == DepartmentKey && date >= YearStart && date <= YearEnd;
}

public interface ISupplyPlanRepository
{
    Task<SupplyPlan?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupplyPlan>> ListAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>The draft or submitted plan of a department for the year starting then, if any.</summary>
    Task<SupplyPlan?> LiveAsync(Guid companyId, string departmentKey, DateOnly yearStart, CancellationToken cancellationToken);

    void Add(SupplyPlan plan);
}
