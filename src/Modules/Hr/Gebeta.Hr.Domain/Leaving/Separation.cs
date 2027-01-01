using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Leaving;

/// <summary>Why the employment ends (Labour Proclamation 1156/2019, Part Two, Chapter Three).</summary>
public enum SeparationReason
{
    /// <summary>The employee resigns with notice (Art. 31).</summary>
    Resignation,

    /// <summary>The employee leaves without notice because of the employer's conduct (Art. 32).</summary>
    ResignationEmployerFault,

    /// <summary>A contract for a definite period or piece of work ends.</summary>
    EndOfContract,

    /// <summary>Reduction of the workforce or closure (Arts. 28–29).</summary>
    Redundancy,

    /// <summary>Terminated by the employer with notice, not for misconduct (Art. 28).</summary>
    DismissalWithNotice,

    /// <summary>Terminated without notice for a serious fault (Art. 27).</summary>
    DismissalForMisconduct,

    Retirement,
    Death,

    /// <summary>Permanent incapacity to work.</summary>
    Incapacity,
}

/// <summary>
/// Severance pay under Labour Proclamation 1156/2019, Arts. 39–40, as data. VERIFY against the proclamation before relying on it for payment:
/// which reasons give severance, the additional 30 days, and the wage a day is counted from.
/// </summary>
public static class EthiopianSeverance
{
    /// <summary>30 days' wages for the first year of service.</summary>
    public const decimal FirstYearDays = 30m;

    /// <summary>A third of that for each further year.</summary>
    public const decimal FurtherYearDays = 10m;

    /// <summary>At most 12 months' wages.</summary>
    public const decimal MaximumDays = 360m;

    /// <summary>A month is counted as 30 days for the daily wage, as is usual in Ethiopia.</summary>
    public const decimal DaysPerMonth = 30m;

    /// <summary>Resignation gives severance after this many years of service (Art. 39(1)(e)). VERIFY.</summary>
    public const decimal ResignationYears = 5m;

    /// <summary>Whether the law gives severance for the reason after <paramref name="serviceYears"/> of service (the default; HR may override with a note).</summary>
    public static bool IsPayable(SeparationReason reason, decimal serviceYears) => reason switch
    {
        SeparationReason.Redundancy or SeparationReason.DismissalWithNotice or SeparationReason.ResignationEmployerFault
            or SeparationReason.Death or SeparationReason.Incapacity => true,
        SeparationReason.Resignation => serviceYears >= ResignationYears,
        _ => false,
    };

    /// <summary>The additional 30 days' wages on top of severance for redundancy and for leaving because of the employer (Art. 40(3)). VERIFY.</summary>
    public static decimal AdditionalDays(SeparationReason reason) =>
        reason is SeparationReason.Redundancy or SeparationReason.ResignationEmployerFault ? 30m : 0m;

    /// <summary>Severance days for <paramref name="serviceYears"/>: in proportion under a year, 30 + 10 a year after, at most 360.</summary>
    public static decimal Days(decimal serviceYears)
    {
        if (serviceYears <= 0m)
        {
            return 0m;
        }

        var days = serviceYears < 1m ? FirstYearDays * serviceYears : FirstYearDays + FurtherYearDays * (serviceYears - 1m);
        return Math.Round(Math.Min(days, MaximumDays), 2);
    }

    /// <summary>Years of service from joining to the last working day, both counted, in years of 365.25 days, to two decimals.</summary>
    public static decimal ServiceYears(DateOnly joined, DateOnly lastDay) =>
        lastDay < joined ? 0m : Math.Round((lastDay.DayNumber - joined.DayNumber + 1) / 365.25m, 2);
}

/// <summary>A department that must clear a leaving employee (returned tools, no money owed, accounts closed).</summary>
public sealed record ClearanceItem(string Department, bool Cleared, string? ClearedBy, DateTimeOffset? ClearedAt, string? Remark);

/// <summary>The departments that clear a leaving employee, in order (replaces <c>clearance_template</c>).</summary>
public sealed class ClearanceTemplate : Entity, IAudited
{
    private List<string> _departments = [];

    private ClearanceTemplate()
    {
        Name = string.Empty;
    }

    public static IReadOnlyList<string> Default { get; } = ["Immediate supervisor", "Store", "Finance", "IT", "Human resources"];

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public IReadOnlyList<string> Departments => _departments;

    public static ClearanceTemplate Create(Guid companyId, string name, IReadOnlyList<string> departments)
    {
        var template = new ClearanceTemplate { CompanyId = companyId };
        template.Update(name, departments);
        return template;
    }

    public void Update(string name, IReadOnlyList<string> departments)
    {
        ArgumentNullException.ThrowIfNull(departments);
        var list = departments.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140 || list.Count == 0 || list.Any(d => d.Length > 100))
        {
            throw new DomainException("hr.clearance_template", "A template needs a name and at least one department (at most 100 characters each).");
        }

        (Name, _departments) = (name.Trim(), list);
    }
}

/// <summary>
/// An employee leaving (replaces <c>clearance</c>, <c>employee_separation_reason</c> and <c>employee_severance_amount</c>): the reason and last working
/// day, severance under Ethiopian labour law, unused annual leave paid out, advances not yet accounted for taken off, and clearance by each department.
/// Draft while being prepared; submitted, it is cleared department by department; completing it (all cleared) records the leaving date on the employee.
/// </summary>
public sealed class Separation : DocumentBase
{
    private List<ClearanceItem> _clearance = [];

    private Separation()
    {
        EmployeeName = string.Empty;
    }

    private Separation(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        EmployeeName = string.Empty;
    }

    public override string DocumentType => "Separation";

    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; }
    public DateOnly DateOfJoining { get; private set; }
    public SeparationReason Reason { get; private set; }
    public DateOnly LastWorkingDay { get; private set; }
    public decimal MonthlyWage { get; private set; }
    public string? Remark { get; private set; }

    public decimal ServiceYears { get; private set; }

    /// <summary>Whether severance is paid: the law's default for the reason, unless HR decided otherwise (<see cref="SeveranceOverride"/>).</summary>
    public bool SeverancePayable { get; private set; }

    /// <summary>Why HR departed from the default, when it did.</summary>
    public string? SeveranceOverride { get; private set; }

    public decimal SeveranceDays { get; private set; }
    public decimal AdditionalDays { get; private set; }
    public decimal SeveranceAmount { get; private set; }

    /// <summary>Unused annual leave paid out (Art. 77(5)) at the daily wage.</summary>
    public decimal LeaveDays { get; private set; }

    public decimal LeavePay { get; private set; }

    /// <summary>Employee advances not yet accounted for, taken off the final settlement.</summary>
    public decimal AdvancesOutstanding { get; private set; }

    public decimal DailyWage => Rounding.ToCurrency(MonthlyWage / EthiopianSeverance.DaysPerMonth);
    public decimal NetSettlement => SeveranceAmount + LeavePay - AdvancesOutstanding;
    public IReadOnlyList<ClearanceItem> Clearance => _clearance;
    /// <summary>The settlement was sent to Payroll for the final salary slip (severance and leave pay; advances deducted).</summary>
    public bool PaidThroughPayroll { get; private set; }

    /// <summary>Whether the severance was paid as taxable income (the company's decision; VERIFY under the income tax proclamation).</summary>
    public bool SeveranceTaxable { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }
    public string? CompletedBy { get; private set; }
    public bool IsCompleted => CompletedAt is not null;
    public bool IsCleared => _clearance.All(c => c.Cleared);

    /// <param name="severanceOverride">Null to follow the law's default for the reason; otherwise HR's decision and why (<paramref name="overrideNote"/>).</param>
    public static Separation Start(Guid companyId, Guid employeeId, string employeeName, DateOnly dateOfJoining, DateOnly noticeDate, SeparationReason reason,
        DateOnly lastWorkingDay, decimal monthlyWage, IReadOnlyList<string> departments, bool? severanceOverride, string? overrideNote, string? remark)
    {
        ArgumentNullException.ThrowIfNull(departments);
        if (lastWorkingDay < dateOfJoining)
        {
            throw new DomainException("hr.separation_dates", "The last working day cannot be before the employee joined.");
        }

        if (monthlyWage <= 0m || Rounding.ToCurrency(monthlyWage) != monthlyWage)
        {
            throw new DomainException("hr.separation_wage", "Give the monthly wage the settlement is worked out on (birr and cents).");
        }

        if (departments.Count == 0)
        {
            throw new DomainException("hr.separation_clearance", "At least one department must clear the employee.");
        }

        var separation = new Separation(companyId, noticeDate)
        {
            EmployeeId = employeeId, EmployeeName = employeeName, DateOfJoining = dateOfJoining, Reason = reason, LastWorkingDay = lastWorkingDay,
            MonthlyWage = monthlyWage, Remark = Trim(remark, 500),
            _clearance = departments.Select(d => new ClearanceItem(d, false, null, null, null)).ToList(),
        };
        separation.ServiceYears = EthiopianSeverance.ServiceYears(dateOfJoining, lastWorkingDay);
        var byLaw = EthiopianSeverance.IsPayable(reason, separation.ServiceYears);
        if (severanceOverride is { } decided && decided != byLaw)
        {
            separation.SeveranceOverride = Trim(overrideNote, 300)
                ?? throw new DomainException("hr.separation_override", "Say why severance is decided differently from the law's default for this reason.");
        }

        separation.SeverancePayable = severanceOverride ?? byLaw;
        separation.Calculate(0m, 0m);
        return separation;
    }

    /// <summary>Works out the settlement with the employee's annual leave balance and advances outstanding as they are now.</summary>
    public void Calculate(decimal annualLeaveBalance, decimal advancesOutstanding)
    {
        if (IsCompleted)
        {
            throw new DomainException("hr.separation_completed", $"{Name} is completed.");
        }

        SeveranceDays = SeverancePayable ? EthiopianSeverance.Days(ServiceYears) : 0m;
        AdditionalDays = SeverancePayable ? EthiopianSeverance.AdditionalDays(Reason) : 0m;
        SeveranceAmount = Rounding.ToCurrency((SeveranceDays + AdditionalDays) * MonthlyWage / EthiopianSeverance.DaysPerMonth);
        LeaveDays = Math.Max(0m, annualLeaveBalance);
        LeavePay = Rounding.ToCurrency(LeaveDays * MonthlyWage / EthiopianSeverance.DaysPerMonth);
        AdvancesOutstanding = Math.Max(0m, advancesOutstanding);
    }

    /// <summary>A department clears the employee (submitted separations only).</summary>
    public void Clear(string department, string by, DateTimeOffset at, string? remark)
    {
        if (DocStatus != DocStatus.Submitted || IsCompleted)
        {
            throw new DomainException("hr.separation_clear", "Departments clear a submitted separation that is not completed yet.");
        }

        var index = _clearance.FindIndex(c => string.Equals(c.Department, department?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new DomainException("hr.separation_clear", $"{department} is not on the clearance list of {Name}.");
        }

        if (_clearance[index].Cleared)
        {
            throw new DomainException("hr.separation_clear", $"{_clearance[index].Department} has already cleared {EmployeeName}.");
        }

        var list = _clearance.ToList();
        list[index] = list[index] with { Cleared = true, ClearedBy = by, ClearedAt = at, Remark = Trim(remark, 300) };
        _clearance = list;
    }

    /// <summary>Completes the separation once every department has cleared; the caller records the leaving date on the employee.</summary>
    public void Complete(string by, DateTimeOffset at, decimal annualLeaveBalance, decimal advancesOutstanding, bool payThroughPayroll = false,
        bool severanceTaxable = true)
    {
        if (DocStatus != DocStatus.Submitted || IsCompleted)
        {
            throw new DomainException("hr.separation_complete", "Only a submitted separation not yet completed can be completed.");
        }

        var waiting = _clearance.Where(c => !c.Cleared).Select(c => c.Department).ToList();
        if (waiting.Count > 0)
        {
            throw new DomainException("hr.separation_not_cleared", $"Still to clear {EmployeeName}: {string.Join(", ", waiting)}.");
        }

        Calculate(annualLeaveBalance, advancesOutstanding);
        (CompletedAt, CompletedBy, PaidThroughPayroll, SeveranceTaxable) = (at, by, payThroughPayroll, SeverancePayable && severanceTaxable);
    }

    protected override void OnCancel()
    {
        if (IsCompleted)
        {
            throw new DomainException("hr.separation_completed", $"{Name} is completed; rejoin the employee instead.");
        }
    }

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var v = value.Trim();
        return v.Length <= max ? v : throw new DomainException("hr.separation_length", $"At most {max} characters.");
    }
}

public interface ISeparationRepository
{
    Task<ClearanceTemplate?> GetTemplateAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ClearanceTemplate>> ListTemplatesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(ClearanceTemplate template);

    Task<Separation?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Separation>> ListAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>A separation of the employee that is not cancelled (draft, in clearance or completed).</summary>
    /// <param name="except">A draft being edited, which does not count.</param>
    Task<Separation?> OpenForAsync(Guid employeeId, CancellationToken cancellationToken, Guid? except = null);

    void Add(Separation separation);
}
