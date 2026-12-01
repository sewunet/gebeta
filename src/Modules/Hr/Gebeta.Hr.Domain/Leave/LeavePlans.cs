using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Hr.Domain.Leave;

/// <summary>
/// Annual leave postponed too long lapses. Annual leave may be postponed at the employee's request, but not for more than two years (Labour Proclamation
/// 1156/2019, Art. 79; VERIFY): the days given for fiscal year N can be taken until the end of N + 2. Days taken are counted against the oldest days first.
/// </summary>
public static class LeaveExpiry
{
    /// <summary>Years after its own that a year's annual leave can still be taken.</summary>
    public const int PostponeYears = 2;

    /// <summary>The first fiscal year whose annual leave may be expired in <paramref name="currentFiscalYear"/>.</summary>
    public static int LatestExpirable(int currentFiscalYear) => currentFiscalYear - PostponeYears - 1;

    /// <summary>
    /// The unused days of fiscal years up to <paramref name="throughFiscalYear"/> in one employee's annual-leave ledger, after the days taken and expired are
    /// counted against the oldest days first. An opening balance brought over without a year counts as the year before the cut-over (the latest it can
    /// be, so no day is lapsed early).
    /// </summary>
    public static decimal UnusedThrough(IEnumerable<LeaveLedgerEntry> annualLedger, int throughFiscalYear)
    {
        ArgumentNullException.ThrowIfNull(annualLedger);
        var entries = annualLedger.ToList();
        var buckets = entries.Where(e => e.Source is LeaveLedgerSource.Allocation or LeaveLedgerSource.Opening)
            .GroupBy(e => e.FiscalYear ?? EthiopianFiscalYear.Containing(e.Date).Year - 1).OrderBy(g => g.Key).Select(g => (Year: g.Key, Days: g.Sum(e => e.Days))).ToList();
        // Leave taken and days already expired use days; a cancelled leave gives its days back.
        var used = -entries.Where(e => e.Source is LeaveLedgerSource.Application or LeaveLedgerSource.Expiry or LeaveLedgerSource.Cancellation).Sum(e => e.Days);
        decimal unused = 0m;
        foreach (var (year, days) in buckets)
        {
            var take = Math.Min(days, used);
            used -= take;
            if (year <= throughFiscalYear)
            {
                unused += days - take;
            }
        }

        return unused;
    }
}

public enum LeavePlanStatus
{
    Proposed,
    Approved,
    Rejected,
    Cancelled,
}

/// <summary>One part of a leave plan, and the leave application made from it.</summary>
public sealed record LeavePlanPart(DateOnly From, DateOnly To, decimal Days, Guid? ApplicationId);

/// <summary>
/// An employee's annual leave plan for a fiscal year (replaces <c>leave_plan</c>): when they mean to take their annual leave, in at most two parts (annual
/// leave may be divided by agreement, Labour Proclamation 1156/2019, Art. 79; VERIFY), so the employer can schedule it. Proposed by the employee or HR,
/// approved or rejected; an approved part becomes a leave application with one click.
/// </summary>
public sealed class LeavePlan : Entity, IAudited
{
    public const int MaxParts = 2;

    private List<LeavePlanPart> _parts = [];

    private LeavePlan()
    {
        EmployeeName = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }

    /// <summary>The employee's history shows the plan.</summary>
    Guid? IAudited.HistoryOwnerId => EmployeeId;

    public string EmployeeName { get; private set; }
    public int FiscalYear { get; private set; }
    public LeavePlanStatus Status { get; private set; }
    public string? DecidedBy { get; private set; }
    public string? RejectReason { get; private set; }
    public IReadOnlyList<LeavePlanPart> Parts => _parts;
    public decimal TotalDays => _parts.Sum(p => p.Days);

    /// <param name="workingDays">Counts the working days of a part (no Sundays, public or company holidays).</param>
    /// <param name="available">The annual leave the employee will have for the year.</param>
    public static LeavePlan Propose(Guid companyId, Guid employeeId, string employeeName, EthiopianFiscalYear fiscalYear, IReadOnlyList<(DateOnly From, DateOnly To)> parts,
        Func<DateOnly, DateOnly, decimal> workingDays, decimal available)
    {
        var plan = new LeavePlan { CompanyId = companyId, EmployeeId = employeeId, EmployeeName = employeeName, FiscalYear = fiscalYear.Year, Status = LeavePlanStatus.Proposed };
        plan.Change(fiscalYear, parts, workingDays, available);
        return plan;
    }

    public void Change(EthiopianFiscalYear fiscalYear, IReadOnlyList<(DateOnly From, DateOnly To)> parts, Func<DateOnly, DateOnly, decimal> workingDays, decimal available)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(workingDays);
        if (Status is not (LeavePlanStatus.Proposed or LeavePlanStatus.Rejected))
        {
            throw new DomainException("hr.leave_plan_state", "Only a proposed or rejected plan is changed; cancel an approved one and plan again.");
        }

        if (parts.Count is 0 or > MaxParts)
        {
            throw new DomainException("hr.leave_plan_parts", $"Plan the annual leave in one or {MaxParts} parts.");
        }

        var sorted = parts.OrderBy(p => p.From).ToList();
        if (sorted.Any(p => p.To < p.From || p.From < fiscalYear.StartDate || p.To > fiscalYear.EndDate))
        {
            throw new DomainException("hr.leave_plan_dates", $"Each part starts on or before it ends, within fiscal year {fiscalYear.Year} ({fiscalYear.StartDate:yyyy-MM-dd} – {fiscalYear.EndDate:yyyy-MM-dd}).");
        }

        if (sorted.Zip(sorted.Skip(1)).Any(p => p.Second.From <= p.First.To))
        {
            throw new DomainException("hr.leave_plan_dates", "The parts do not overlap.");
        }

        var list = sorted.Select(p => new LeavePlanPart(p.From, p.To, workingDays(p.From, p.To), null)).ToList();
        if (list.Any(p => p.Days <= 0))
        {
            throw new DomainException("hr.leave_plan_dates", "Each part has at least one working day.");
        }

        if (list.Sum(p => p.Days) > available)
        {
            throw new DomainException("hr.leave_plan_days", $"The plan takes {list.Sum(p => p.Days)} working days; {available} are available for the year.");
        }

        (_parts, Status, RejectReason, DecidedBy) = (list, LeavePlanStatus.Proposed, null, null);
    }

    public void Approve(string by)
    {
        EnsureProposed();
        (Status, DecidedBy) = (LeavePlanStatus.Approved, by);
    }

    public void Reject(string by, string reason)
    {
        EnsureProposed();
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new DomainException("hr.leave_plan_reason", "Say why (at most 500 characters), for example the department is short of staff then.");
        }

        (Status, DecidedBy, RejectReason) = (LeavePlanStatus.Rejected, by, reason.Trim());
    }

    public void Cancel()
    {
        if (Status == LeavePlanStatus.Cancelled || _parts.Any(p => p.ApplicationId is not null))
        {
            throw new DomainException("hr.leave_plan_state", "A plan already taken as leave, or cancelled, cannot be cancelled.");
        }

        Status = LeavePlanStatus.Cancelled;
    }

    /// <summary>Records the leave application made from part <paramref name="index"/>.</summary>
    public LeavePlanPart Take(int index, Guid applicationId)
    {
        if (Status != LeavePlanStatus.Approved)
        {
            throw new DomainException("hr.leave_plan_state", "Leave is applied for from an approved plan.");
        }

        if (index < 0 || index >= _parts.Count || _parts[index].ApplicationId is not null)
        {
            throw new DomainException("hr.leave_plan_part", "That part is not in the plan or was already applied for.");
        }

        var part = _parts[index] with { ApplicationId = applicationId };
        _parts = _parts.Select((p, i) => i == index ? part : p).ToList();
        return part;
    }

    private void EnsureProposed()
    {
        if (Status != LeavePlanStatus.Proposed)
        {
            throw new DomainException("hr.leave_plan_state", $"The plan is {Status}; only a proposed plan is approved or rejected.");
        }
    }
}

public interface ILeavePlanRepository
{
    Task<LeavePlan?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<LeavePlan>> ListAsync(Guid companyId, int fiscalYear, CancellationToken cancellationToken);
    Task<LeavePlan?> LiveForAsync(Guid employeeId, int fiscalYear, CancellationToken cancellationToken);
    void Add(LeavePlan plan);
}
