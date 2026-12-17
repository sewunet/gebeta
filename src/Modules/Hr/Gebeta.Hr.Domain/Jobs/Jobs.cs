using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Jobs;

public enum JobChangeReason
{
    Hire,
    Promotion,
    Transfer,
    Demotion,

    /// <summary>A record put right (a wrong designation, the job as it was when Gebeta started).</summary>
    Correction,
}

/// <summary>
/// An employee's job from a date: designation (the job title), department and work location (branch, site, depot). A change is a new record, so the
/// employee's history stays; the job in force on a day is the latest record from before it. Replaces the job fields the old app kept on the employee.
/// </summary>
public sealed class EmployeeJob : Entity, IAudited
{
    private EmployeeJob()
    {
        Designation = string.Empty;
        Department = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }

    /// <summary>The employee's history shows these changes.</summary>
    Guid? IAudited.HistoryOwnerId => EmployeeId;

    public DateOnly FromDate { get; private set; }
    public string Designation { get; private set; }
    public string Department { get; private set; }
    public string? Location { get; private set; }
    public JobChangeReason Reason { get; private set; }

    /// <summary>The promotion or transfer that made the change.</summary>
    public string? SourceNumber { get; private set; }

    public string? Remark { get; private set; }

    public static EmployeeJob Record(Guid companyId, Guid employeeId, DateOnly fromDate, string designation, string department, string? location, JobChangeReason reason,
        string? sourceNumber, string? remark)
    {
        if (string.IsNullOrWhiteSpace(designation) || designation.Trim().Length > 140)
        {
            throw new DomainException("hr.job_designation", "Give the designation (job title), at most 140 characters.");
        }

        if (string.IsNullOrWhiteSpace(department) || department.Trim().Length > 140)
        {
            throw new DomainException("hr.job_department", "Give the department, at most 140 characters.");
        }

        if (location?.Trim().Length > 140 || remark?.Trim().Length > 500)
        {
            throw new DomainException("hr.job_text", "The location is at most 140 characters and the remark 500.");
        }

        return new EmployeeJob
        {
            CompanyId = companyId, EmployeeId = employeeId, FromDate = fromDate, Designation = designation.Trim(), Department = department.Trim(),
            Location = string.IsNullOrWhiteSpace(location) ? null : location.Trim(), Reason = reason, SourceNumber = sourceNumber,
            Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(),
        };
    }
}

public enum JobChangeKind
{
    /// <summary>To a higher designation, and onto a higher grade of the salary scale when one is chosen (bulk_employee_promotion).</summary>
    Promotion,

    /// <summary>To another department or work location, the designation kept unless changed (bulk_employee_transfer).</summary>
    Transfer,
}

/// <summary>One employee on a promotion or transfer: the job before and after, and for a promotion the grade before and after.</summary>
public sealed record JobChangeLine(Guid EmployeeId, string EmployeeName, string? FromDesignation, string? FromDepartment, string? FromLocation, string ToDesignation,
    string ToDepartment, string? ToLocation, string? FromGradeCode, int? FromStep, decimal? FromBase, Guid? ToGradeId, string? ToGradeCode, int? ToStep, decimal? ToBase);

/// <summary>
/// A promotion or transfer of one or many employees from a date (replaces <c>bulk_employee_promotion</c>, <c>bulk_promotion_employee</c> and
/// <c>bulk_employee_transfer</c>). Draft → approved (submit), which records each employee's new job and, for a promotion onto the salary scale, asks Payroll for
/// the new pay. An approved change is not cancelled: a mistake is put right by another change, so the history shows both.
/// </summary>
public sealed class JobChange : DocumentBase
{
    private List<JobChangeLine> _lines = [];

    private JobChange()
    {
        Reason = string.Empty;
    }

    private JobChange(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        Reason = string.Empty;
    }

    public override string DocumentType => Kind == JobChangeKind.Promotion ? "Promotion" : "Transfer";

    public JobChangeKind Kind { get; private set; }
    public string Reason { get; private set; }

    /// <summary>A transfer may move the employees' salary costs to another cost centre (their payroll profile).</summary>
    public Guid? CostCenterId { get; private set; }

    public IReadOnlyList<JobChangeLine> Lines => _lines;

    public static JobChange Create(Guid companyId, JobChangeKind kind, DateOnly effectiveDate, string reason, IReadOnlyList<JobChangeLine> lines, Guid? costCenterId)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            throw new DomainException("hr.job_change_lines", "Choose at least one employee.");
        }

        if (lines.Select(l => l.EmployeeId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("hr.job_change_lines", "Each employee appears once.");
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new DomainException("hr.job_change_reason", "Say why (at most 500 characters): the vacancy filled, the board decision, the reorganisation.");
        }

        foreach (var l in lines)
        {
            if (kind == JobChangeKind.Transfer && l.ToGradeId is not null)
            {
                throw new DomainException("hr.job_change_grade", "A transfer keeps the grade; a change of grade is a promotion.");
            }

            if (kind == JobChangeKind.Transfer && l.ToDepartment == l.FromDepartment && l.ToLocation == l.FromLocation && l.ToDesignation == l.FromDesignation)
            {
                throw new DomainException("hr.job_change_same", $"{l.EmployeeName} would stay in the same department and location.");
            }

            if (kind == JobChangeKind.Promotion && l.ToGradeId is null && l.ToDesignation == l.FromDesignation)
            {
                throw new DomainException("hr.job_change_same", $"A promotion of {l.EmployeeName} changes the designation, the grade, or both.");
            }
        }

        if (kind == JobChangeKind.Promotion && costCenterId is not null)
        {
            throw new DomainException("hr.job_change_cost_center", "Only a transfer moves the salary costs to another cost centre.");
        }

        return new JobChange(companyId, effectiveDate) { Kind = kind, Reason = reason.Trim(), _lines = [.. lines], CostCenterId = costCenterId };
    }

    /// <summary>The new job of each employee, from the effective date.</summary>
    public IReadOnlyList<EmployeeJob> NewJobs() => _lines.Select(l => EmployeeJob.Record(CompanyId, l.EmployeeId, PostingDate, l.ToDesignation, l.ToDepartment, l.ToLocation,
        Kind == JobChangeKind.Promotion ? JobChangeReason.Promotion : JobChangeReason.Transfer, Name, Reason)).ToList();

    protected override void OnCancel() =>
        throw new DomainException("hr.job_change_cancel", "An approved promotion or transfer stays on record; put a mistake right with another change.");
}

public interface IJobRepository
{
    Task<IReadOnlyList<EmployeeJob>> HistoryAsync(Guid employeeId, CancellationToken cancellationToken);

    /// <summary>Each employee's job in force on <paramref name="date"/>.</summary>
    Task<IReadOnlyList<EmployeeJob>> InForceAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken);

    void Add(EmployeeJob job);
    void Remove(EmployeeJob job);

    Task<JobChange?> GetChangeAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<JobChange>> ListChangesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(JobChange change);
    void Remove(JobChange change);

    Task<IReadOnlyList<BranchOffice>> BranchesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<BranchOffice?> GetBranchAsync(Guid id, CancellationToken cancellationToken);
    void Add(BranchOffice branch);
}
