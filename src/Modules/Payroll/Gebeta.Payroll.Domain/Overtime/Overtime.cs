using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Domain.Overtime;

/// <summary>When overtime was worked, which sets its rate (Labour Proclamation 1156/2019, Art. 68).</summary>
public enum OvertimeKind
{
    /// <summary>Between 6:00 and 22:00 on a working day: × 1.5.</summary>
    Day,

    /// <summary>Between 22:00 and 6:00: × 1.75.</summary>
    Night,

    /// <summary>On the weekly rest day (Sunday): × 2.</summary>
    RestDay,

    /// <summary>On a public holiday: × 2.5.</summary>
    Holiday,
}

/// <summary>
/// The overtime rules of the Labour Proclamation 1156/2019: rates (Art. 68), normal hours (Art. 61: 8 a day) and limits (Art. 67). The limits are the values
/// known when this was written; **VERIFY** with a labour expert (docs/ethiopia.md) before relying on the warnings.
/// </summary>
public static class OvertimeRules
{
    public const decimal NormalHoursPerDay = 8m;
    public const decimal MaxHoursPerDay = 4m;
    public const decimal MaxHoursPerWeek = 12m;

    public static decimal Multiplier(OvertimeKind kind) => kind switch
    {
        OvertimeKind.Day => 1.5m,
        OvertimeKind.Night => 1.75m,
        OvertimeKind.RestDay => 2m,
        _ => 2.5m,
    };

    /// <summary>
    /// The hours over the limits, for warnings: per employee and day above <see cref="MaxHoursPerDay"/>, and per employee and week (Monday to Sunday) above
    /// <see cref="MaxHoursPerWeek"/>. Work on a rest day or holiday counts too.
    /// </summary>
    public static IReadOnlyList<(Guid EmployeeId, DateOnly Date, decimal Hours, bool Weekly)> OverLimits(IEnumerable<(Guid EmployeeId, DateOnly Date, decimal Hours)> lines)
    {
        var list = lines.ToList();
        var daily = list.GroupBy(l => (l.EmployeeId, l.Date)).Select(g => (g.Key.EmployeeId, g.Key.Date, Hours: g.Sum(l => l.Hours), Weekly: false))
            .Where(x => x.Hours > MaxHoursPerDay);
        var weekly = list.GroupBy(l => (l.EmployeeId, Monday: l.Date.AddDays(-(((int)l.Date.DayOfWeek + 6) % 7))))
            .Select(g => (g.Key.EmployeeId, Date: g.Key.Monday, Hours: g.Sum(l => l.Hours), Weekly: true)).Where(x => x.Hours > MaxHoursPerWeek);
        return daily.Concat(weekly).OrderBy(x => x.Date).ToList();
    }
}

/// <summary>A period someone worked (from job-card time logs), in the factory's local time (Addis Ababa).</summary>
public sealed record WorkPeriod(Guid EmployeeId, DateTime From, DateTime To);

/// <summary>Overtime hours of one employee on one day, of one kind.</summary>
public sealed record OvertimeHours(Guid EmployeeId, DateOnly Date, OvertimeKind Kind, decimal Hours);

/// <summary>
/// Overtime from the time people actually worked. On a public holiday every hour is holiday overtime, on Sunday (the weekly rest day) every hour is rest-day
/// overtime; on a working day the hours after the first <see cref="OvertimeRules.NormalHoursPerDay"/> are overtime, at the night rate for the part between
/// 22:00 and 6:00. A night shift is normal work: only its hours beyond eight are overtime.
/// </summary>
public static class OvertimeCalculator
{
    public static IReadOnlyList<OvertimeHours> FromWork(IEnumerable<WorkPeriod> periods, Func<DateOnly, bool> isHoliday)
    {
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentNullException.ThrowIfNull(isHoliday);
        var result = new List<OvertimeHours>();
        foreach (var byDay in periods.Where(p => p.To > p.From).SelectMany(SplitAtMidnight).GroupBy(p => (p.EmployeeId, Date: DateOnly.FromDateTime(p.From))))
        {
            var (employee, date) = byDay.Key;
            var minutes = new Dictionary<OvertimeKind, double>();
            void Add(OvertimeKind k, double m) => minutes[k] = minutes.GetValueOrDefault(k) + m;
            var ordered = byDay.OrderBy(p => p.From).ToList();
            if (isHoliday(date) || date.DayOfWeek == DayOfWeek.Sunday)
            {
                Add(isHoliday(date) ? OvertimeKind.Holiday : OvertimeKind.RestDay, ordered.Sum(p => (p.To - p.From).TotalMinutes));
            }
            else
            {
                var normalLeft = (double)OvertimeRules.NormalHoursPerDay * 60;
                foreach (var p in ordered)
                {
                    var start = p.From;
                    var length = (p.To - p.From).TotalMinutes;
                    var normal = Math.Min(normalLeft, length);
                    normalLeft -= normal;
                    start = start.AddMinutes(normal);
                    if (start >= p.To)
                    {
                        continue;
                    }

                    var night = NightMinutes(start, p.To);
                    Add(OvertimeKind.Night, night);
                    Add(OvertimeKind.Day, (p.To - start).TotalMinutes - night);
                }
            }

            result.AddRange(minutes.Where(kv => kv.Value > 0).Select(kv => new OvertimeHours(employee, date, kv.Key, Math.Round((decimal)kv.Value / 60m, 2))).Where(h => h.Hours > 0m));
        }

        return result.OrderBy(h => h.EmployeeId).ThenBy(h => h.Date).ThenBy(h => h.Kind).ToList();
    }

    private static IEnumerable<WorkPeriod> SplitAtMidnight(WorkPeriod p)
    {
        var from = p.From;
        while (from.Date < p.To.Date)
        {
            var midnight = from.Date.AddDays(1);
            yield return p with { From = from, To = midnight };
            from = midnight;
        }

        if (p.To > from)
        {
            yield return p with { From = from };
        }
    }

    /// <summary>Minutes of [from, to) (within one day) between 22:00 and 6:00.</summary>
    private static double NightMinutes(DateTime from, DateTime to)
    {
        var day = from.Date;
        double Overlap(DateTime a, DateTime b) => Math.Max(0, (Min(to, b) - Max(from, a)).TotalMinutes);
        return Overlap(day, day.AddHours(6)) + Overlap(day.AddHours(22), day.AddDays(1));
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}

/// <summary>A line of an overtime sheet: hours of one kind on one day, at the employee's hourly rate then.</summary>
public sealed record OvertimeLine(Guid EmployeeId, string EmployeeNumber, string EmployeeName, DateOnly Date, OvertimeKind Kind, decimal Hours, decimal HourlyRate, string? Source)
{
    public decimal Amount => Rounding.ToCurrency(Hours * HourlyRate * OvertimeRules.Multiplier(Kind));
}

/// <summary>
/// The overtime of a payroll month (OT-&lt;FY&gt;-#####): hours per employee, day and kind, priced at the hourly rate × the legal multiplier. Submitting it
/// pays each employee's total as a taxable "Overtime" additional salary with that month's slip.
/// </summary>
public sealed class OvertimeSheet : DocumentBase
{
    public const string Type = "Overtime Sheet";

    private List<OvertimeLine> _lines = [];

    private OvertimeSheet()
    {
    }

    private OvertimeSheet(Guid companyId, DateOnly payrollDate) : base(companyId, payrollDate)
    {
    }

    public override string DocumentType => Type;

    public string? Remark { get; private set; }
    public IReadOnlyList<OvertimeLine> Lines => _lines;
    public decimal Total => _lines.Sum(l => l.Amount);

    /// <summary>The additional salary that pays it, once submitted.</summary>
    public Guid? AdditionalSalaryId { get; private set; }

    public string? AdditionalSalaryNumber { get; private set; }

    public static OvertimeSheet Create(Guid companyId, DateOnly payrollDate, IReadOnlyList<OvertimeLine> lines, string? remark)
    {
        var sheet = new OvertimeSheet(companyId, payrollDate);
        sheet.SetLines(lines, payrollDate, remark);
        return sheet;
    }

    public void SetLines(IReadOnlyList<OvertimeLine> lines, DateOnly payrollDate, string? remark)
    {
        ArgumentNullException.ThrowIfNull(lines);
        EnsureDraft();
        if (lines.Count == 0)
        {
            throw new DomainException("payroll.ot_lines", "An overtime sheet needs at least one line.");
        }

        if (lines.Any(l => l.Hours <= 0m || l.Hours > 24m || decimal.Round(l.Hours, 2) != l.Hours || l.HourlyRate < 0m))
        {
            throw new DomainException("payroll.ot_hours", "Hours are above zero and at most 24, with two decimals.");
        }

        if (lines.GroupBy(l => (l.EmployeeId, l.Date, l.Kind)).Any(g => g.Count() > 1))
        {
            throw new DomainException("payroll.ot_twice", "Each employee has one line per day and kind of overtime.");
        }

        if (lines.Any(l => l.Kind == OvertimeKind.RestDay && l.Date.DayOfWeek != DayOfWeek.Sunday))
        {
            throw new DomainException("payroll.ot_rest_day", "Rest-day overtime is on a Sunday, the weekly rest day.");
        }

        _lines = lines.OrderBy(l => l.EmployeeNumber, StringComparer.Ordinal).ThenBy(l => l.Date).ThenBy(l => l.Kind).ToList();
        ChangePostingDate(payrollDate);
        Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
    }

    /// <summary>Per employee, the amount to pay.</summary>
    public IReadOnlyList<(Guid EmployeeId, decimal Amount, decimal Hours)> Totals() =>
        _lines.GroupBy(l => l.EmployeeId).Select(g => (g.Key, g.Sum(l => l.Amount), g.Sum(l => l.Hours))).ToList();

    public void PaidBy(Guid additionalSalaryId, string number) => (AdditionalSalaryId, AdditionalSalaryNumber) = (additionalSalaryId, number);
}

public interface IOvertimeRepository
{
    Task<OvertimeSheet?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<OvertimeSheet>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    void Add(OvertimeSheet sheet);

    /// <summary>Sheets, not cancelled, with a line dated in the period (to keep hours from being paid twice).</summary>
    Task<IReadOnlyList<OvertimeSheet>> WithLinesBetweenAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
