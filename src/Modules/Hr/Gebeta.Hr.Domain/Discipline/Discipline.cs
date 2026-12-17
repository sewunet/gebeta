using Gebeta.Hr.Domain.Leave;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Discipline;

public enum DisciplinaryKind
{
    OralWarning,
    WrittenWarning,
    FinalWarning,

    /// <summary>Days off work without pay; Payroll pays fewer days for them.</summary>
    SuspensionWithoutPay,

    /// <summary>Termination without notice for a serious fault (Labour Proclamation 1156/2019, Art. 27).</summary>
    Dismissal,

    Other,
}

/// <summary>A kind of disciplinary measure in the company's work rules (replaces <c>disciplinary_action_type</c>), and how long it stays on record.</summary>
public sealed class DisciplinaryActionType : Entity, IAudited
{
    private DisciplinaryActionType()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public DisciplinaryKind Kind { get; private set; }

    /// <summary>Months the measure stays on the employee's record; none: it does not expire.</summary>
    public int? ValidityMonths { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static DisciplinaryActionType Create(Guid companyId, string name, DisciplinaryKind kind, int? validityMonths)
    {
        var type = new DisciplinaryActionType { CompanyId = companyId };
        type.Update(name, kind, validityMonths, true);
        return type;
    }

    public void Update(string name, DisciplinaryKind kind, int? validityMonths, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("hr.discipline_type", "Name the measure (at most 140 characters).");
        }

        if (validityMonths is < 1 or > 120)
        {
            throw new DomainException("hr.discipline_validity", "A measure stays on record 1 to 120 months, or does not expire.");
        }

        (Name, Kind, ValidityMonths, IsActive) = (name.Trim(), kind, validityMonths, isActive);
    }
}

/// <summary>
/// A disciplinary measure taken against an employee (replaces <c>disciplinary_action</c>): what happened and when the employer learned of it, the measure,
/// and how long it stays on record. A suspension without pay reduces the employee's payment days. A dismissal must be decided within 30 working days of the
/// employer learning of the fault (Labour Proclamation 1156/2019, Art. 27(3)); after that the right lapses.
/// </summary>
public sealed class DisciplinaryAction : DocumentBase
{
    /// <summary>Working days within which a dismissal for a fault must be decided (Art. 27(3)). VERIFY.</summary>
    public const int DismissalWithinWorkingDays = 30;

    private DisciplinaryAction()
    {
        EmployeeName = string.Empty;
        TypeName = string.Empty;
        Description = string.Empty;
    }

    private DisciplinaryAction(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        EmployeeName = string.Empty;
        TypeName = string.Empty;
        Description = string.Empty;
    }

    public override string DocumentType => "Disciplinary Action";

    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; }
    public Guid TypeId { get; private set; }
    public string TypeName { get; private set; }
    public DisciplinaryKind Kind { get; private set; }
    public DateOnly IncidentDate { get; private set; }

    /// <summary>The day the employer learned of the fault: the 30 working days for a dismissal run from it.</summary>
    public DateOnly KnownOn { get; private set; }

    public string Description { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public DateOnly? SuspensionFrom { get; private set; }
    public DateOnly? SuspensionTo { get; private set; }

    public bool IsInForce(DateOnly today) => DocStatus == DocStatus.Submitted && (ExpiresOn is null || today <= ExpiresOn);

    /// <summary>Suspension days falling between the two dates (calendar days, as unpaid leave is counted).</summary>
    public int SuspensionDaysBetween(DateOnly from, DateOnly to)
    {
        if (DocStatus != DocStatus.Submitted || SuspensionFrom is not { } start || SuspensionTo is not { } end)
        {
            return 0;
        }

        var first = start > from ? start : from;
        var last = end < to ? end : to;
        return last < first ? 0 : last.DayNumber - first.DayNumber + 1;
    }

    /// <param name="holidays">The company's days off between learning of the fault and the decision (for the working days of a dismissal).</param>
    public static DisciplinaryAction Take(Guid companyId, Guid employeeId, string employeeName, DisciplinaryActionType type, DateOnly date, DateOnly incidentDate,
        DateOnly knownOn, string description, DateOnly? suspensionFrom, DateOnly? suspensionTo, IReadOnlySet<DateOnly>? holidays = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!type.IsActive || type.CompanyId != companyId)
        {
            throw new DomainException("hr.discipline_type", $"{type.Name} is not an active measure of this company.");
        }

        if (knownOn < incidentDate || date < knownOn)
        {
            throw new DomainException("hr.discipline_dates", "The employer learns of a fault on or after it happened, and decides on or after learning of it.");
        }

        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length > 1000)
        {
            throw new DomainException("hr.discipline_description", "Describe what happened (at most 1,000 characters).");
        }

        if (type.Kind == DisciplinaryKind.SuspensionWithoutPay)
        {
            if (suspensionFrom is null || suspensionTo is null || suspensionTo < suspensionFrom || suspensionFrom < date)
            {
                throw new DomainException("hr.discipline_suspension", "Give the first and last day of the suspension, from the decision on.");
            }
        }
        else if (suspensionFrom is not null || suspensionTo is not null)
        {
            throw new DomainException("hr.discipline_suspension", "Only a suspension has suspension days.");
        }

        if (type.Kind == DisciplinaryKind.Dismissal)
        {
            var elapsed = EthiopianLeaveRules.WorkingDays(knownOn.AddDays(1), date, holidays);
            if (elapsed > DismissalWithinWorkingDays)
            {
                throw new DomainException("hr.discipline_lapsed",
                    $"The right to dismiss lapsed: {elapsed} working days passed since the employer learned of the fault on {knownOn:yyyy-MM-dd}, more than the {DismissalWithinWorkingDays} the law allows (Art. 27(3)).");
            }
        }

        return new DisciplinaryAction(companyId, date)
        {
            EmployeeId = employeeId, EmployeeName = employeeName, TypeId = type.Id, TypeName = type.Name, Kind = type.Kind, IncidentDate = incidentDate, KnownOn = knownOn,
            Description = description.Trim(), ExpiresOn = type.ValidityMonths is { } months ? date.AddMonths(months) : null,
            SuspensionFrom = suspensionFrom, SuspensionTo = suspensionTo,
        };
    }
}

public interface IDisciplineRepository
{
    Task<DisciplinaryActionType?> GetTypeAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<DisciplinaryActionType>> ListTypesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(DisciplinaryActionType type);

    Task<DisciplinaryAction?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<DisciplinaryAction>> ListAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>The employee's submitted suspensions overlapping the period, for payment days.</summary>
    Task<IReadOnlyList<DisciplinaryAction>> SuspensionsAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void Add(DisciplinaryAction action);
}
