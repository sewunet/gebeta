using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Training;

public enum TrainingKind
{
    Internal,
    External,
}

public enum TrainingPriority
{
    Low,
    Medium,
    High,
}

public enum TrainingPlanStatus
{
    Draft,
    Approved,
    Cancelled,
}

/// <summary>
/// One line of the annual training plan (replaces <c>training_plan</c>, <c>department_for_training_plan</c>, <c>employee_for_training_plan</c>): a subject
/// for a fiscal year, the skill gap it closes, the Ethiopian months it runs in, the departments and trainees by sex (as public reports ask), and the cost.
/// </summary>
public sealed class TrainingPlan : Entity, IAudited
{
    private List<int> _months = [];
    private List<string> _departments = [];

    private TrainingPlan()
    {
        Subject = string.Empty;
        SkillGap = string.Empty;
        ExpectedOutcome = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public int FiscalYear { get; private set; }
    public string Subject { get; private set; }
    public TrainingKind Kind { get; private set; }
    public string? Provider { get; private set; }
    public string? Location { get; private set; }
    public TrainingPriority Priority { get; private set; }
    public string SkillGap { get; private set; }
    public string ExpectedOutcome { get; private set; }
    public decimal PlannedCost { get; private set; }
    public int FemaleTrainees { get; private set; }
    public int MaleTrainees { get; private set; }
    public TrainingPlanStatus Status { get; private set; }
    public string? ApprovedBy { get; private set; }

    /// <summary>Ethiopian months (1 Meskerem … 13 Pagume) the training is planned in.</summary>
    public IReadOnlyList<int> Months => _months;

    public IReadOnlyList<string> Departments => _departments;

    public static TrainingPlan Create(Guid companyId, int fiscalYear, string subject, TrainingKind kind, string? provider, string? location, TrainingPriority priority,
        string skillGap, string expectedOutcome, decimal plannedCost, int female, int male, IReadOnlyList<int> months, IReadOnlyList<string> departments)
    {
        var plan = new TrainingPlan { CompanyId = companyId, FiscalYear = fiscalYear, Status = TrainingPlanStatus.Draft };
        plan.Change(subject, kind, provider, location, priority, skillGap, expectedOutcome, plannedCost, female, male, months, departments);
        return plan;
    }

    public void Change(string subject, TrainingKind kind, string? provider, string? location, TrainingPriority priority, string skillGap, string expectedOutcome,
        decimal plannedCost, int female, int male, IReadOnlyList<int> months, IReadOnlyList<string> departments)
    {
        ArgumentNullException.ThrowIfNull(months);
        ArgumentNullException.ThrowIfNull(departments);
        if (Status != TrainingPlanStatus.Draft)
        {
            throw new DomainException("hr.training_plan_state", "Only a draft plan line is changed.");
        }

        if (string.IsNullOrWhiteSpace(subject) || subject.Trim().Length > 200 || string.IsNullOrWhiteSpace(skillGap) || string.IsNullOrWhiteSpace(expectedOutcome))
        {
            throw new DomainException("hr.training_plan_text", "Give the subject (at most 200 characters), the skill gap it closes and the expected outcome.");
        }

        if (months.Count == 0 || months.Any(m => m is < 1 or > 13))
        {
            throw new DomainException("hr.training_plan_months", "Choose the Ethiopian months the training runs in.");
        }

        if (female < 0 || male < 0 || female + male == 0 || plannedCost < 0)
        {
            throw new DomainException("hr.training_plan_numbers", "Plan at least one trainee (women and men counted apart) and a cost of zero or more.");
        }

        (Subject, Kind, Provider, Location, Priority, SkillGap, ExpectedOutcome, PlannedCost, FemaleTrainees, MaleTrainees) =
            (subject.Trim(), kind, Clean(provider, 200), Clean(location, 200), priority, skillGap.Trim()[..Math.Min(skillGap.Trim().Length, 1000)],
             expectedOutcome.Trim()[..Math.Min(expectedOutcome.Trim().Length, 1000)], plannedCost, female, male);
        _months = months.Distinct().ToList();
        _departments = departments.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct().ToList();
    }

    public void Approve(string by)
    {
        if (Status != TrainingPlanStatus.Draft)
        {
            throw new DomainException("hr.training_plan_state", "Only a draft plan line is approved.");
        }

        (Status, ApprovedBy) = (TrainingPlanStatus.Approved, by);
    }

    public void Cancel() => Status = Status == TrainingPlanStatus.Cancelled
        ? throw new DomainException("hr.training_plan_state", "Already cancelled.")
        : TrainingPlanStatus.Cancelled;

    internal static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}

public enum TrainingResult
{
    Pending,
    Passed,
    Failed,
    Absent,
}

/// <summary>
/// An employee on a training: days attended, the result, their evaluation of the training (1–5) and, some months later, the manager's assessment of the
/// training's effect on their work (1–5).
/// </summary>
public sealed record TrainingParticipant(Guid EmployeeId, string EmployeeName, string? Department, int DaysPresent, TrainingResult Result, decimal? Score,
    string? Certificate, int? Feedback, string? FeedbackComment, int? Impact, string? ImpactNote, string? ImpactBy);

/// <summary>
/// A training delivered (replaces <c>training_event_attendance</c>, <c>training_event_total_present_days</c>, <c>training_report</c>,
/// <c>training_evaluation</c>, <c>training_assessment_*</c> and <c>training_impact_assessment*</c>): scheduled with its participants, days attended and results
/// recorded, completed (it then shows in each employee's training history), evaluated by the trainees and assessed for impact by the managers.
/// </summary>
public sealed class TrainingEvent : DocumentBase
{
    private List<TrainingParticipant> _participants = [];

    private TrainingEvent()
    {
        Title = string.Empty;
    }

    private TrainingEvent(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        Title = string.Empty;
    }

    public override string DocumentType => "Training Event";

    public string Title { get; private set; }
    public TrainingKind Kind { get; private set; }
    public Guid? PlanId { get; private set; }
    public string? Provider { get; private set; }
    public string? Location { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public decimal Cost { get; private set; }
    public IReadOnlyList<TrainingParticipant> Participants => _participants;

    /// <summary>Training days: the days from start to end, Sundays not counted.</summary>
    public int Days => Enumerable.Range(0, EndDate.DayNumber - StartDate.DayNumber + 1).Count(i => StartDate.AddDays(i).DayOfWeek != DayOfWeek.Sunday);

    public static TrainingEvent Schedule(Guid companyId, string title, TrainingKind kind, Guid? planId, string? provider, string? location, DateOnly start, DateOnly end,
        decimal cost)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200)
        {
            throw new DomainException("hr.training_title", "Give the training a title (at most 200 characters).");
        }

        if (end < start || end.DayNumber - start.DayNumber > 366)
        {
            throw new DomainException("hr.training_dates", "The training ends on or after it starts, within a year.");
        }

        if (cost < 0)
        {
            throw new DomainException("hr.training_cost", "The cost is zero or more.");
        }

        return new TrainingEvent(companyId, start)
        {
            Title = title.Trim(), Kind = kind, PlanId = planId, Provider = TrainingPlan.Clean(provider, 200), Location = TrainingPlan.Clean(location, 200),
            StartDate = start, EndDate = end, Cost = cost,
        };
    }

    public void AddParticipant(Guid employeeId, string name, string? department)
    {
        EnsureScheduled();
        if (_participants.Any(p => p.EmployeeId == employeeId))
        {
            return;
        }

        if (_participants.Count >= 500)
        {
            throw new DomainException("hr.training_size", "A training has at most 500 participants.");
        }

        _participants = [.. _participants, new TrainingParticipant(employeeId, name, department, 0, TrainingResult.Pending, null, null, null, null, null, null, null)];
    }

    public void RemoveParticipant(Guid employeeId)
    {
        EnsureScheduled();
        _participants = _participants.Where(p => p.EmployeeId != employeeId).ToList();
    }

    /// <summary>Records what came of the training for one participant: days present, result, score out of 100, certificate number.</summary>
    public void Record(Guid employeeId, int daysPresent, TrainingResult result, decimal? score, string? certificate)
    {
        EnsureScheduled();
        if (daysPresent < 0 || daysPresent > Days)
        {
            throw new DomainException("hr.training_days", $"Days present are 0 to {Days}, the days of the training.");
        }

        if (score is < 0 or > 100)
        {
            throw new DomainException("hr.training_score", "A score is out of 100.");
        }

        if (result == TrainingResult.Absent && daysPresent > 0)
        {
            throw new DomainException("hr.training_days", "Someone present on some days is not absent; record passed or failed.");
        }

        Replace(Participant(employeeId) with { DaysPresent = daysPresent, Result = result, Score = score, Certificate = TrainingPlan.Clean(certificate, 60) });
    }

    /// <summary>Completes the training once it is over and every participant has a result.</summary>
    public void Complete(DateOnly today)
    {
        EnsureScheduled();
        if (EndDate > today)
        {
            throw new DomainException("hr.training_not_over", $"{Title} ends on {EndDate:yyyy-MM-dd}; complete it after.");
        }

        if (_participants.Count == 0 || _participants.Any(p => p.Result == TrainingResult.Pending))
        {
            throw new DomainException("hr.training_results", "Record a result for every participant first.");
        }

        Submit();
    }

    /// <summary>The trainee's evaluation of the training (1 poor … 5 excellent).</summary>
    public void Evaluate(Guid employeeId, int rating, string? comment)
    {
        EnsureCompleted();
        if (rating is < 1 or > 5)
        {
            throw new DomainException("hr.training_rating", "Rate 1 (poor) to 5 (excellent).");
        }

        var p = Participant(employeeId);
        if (p.Result == TrainingResult.Absent)
        {
            throw new DomainException("hr.training_absent", "Only someone who attended evaluates the training.");
        }

        Replace(p with { Feedback = rating, FeedbackComment = TrainingPlan.Clean(comment, 500) });
    }

    /// <summary>The manager's assessment of how the training changed the employee's work (1 none … 5 large), usually three months on.</summary>
    public void AssessImpact(Guid employeeId, int rating, string? note, string by)
    {
        EnsureCompleted();
        if (rating is < 1 or > 5)
        {
            throw new DomainException("hr.training_rating", "Rate 1 (no change) to 5 (a large improvement).");
        }

        var p = Participant(employeeId);
        if (p.Result is TrainingResult.Absent)
        {
            throw new DomainException("hr.training_absent", "There is no impact to assess for someone absent.");
        }

        Replace(p with { Impact = rating, ImpactNote = TrainingPlan.Clean(note, 500), ImpactBy = by });
    }

    private void EnsureScheduled()
    {
        if (DocStatus != DocStatus.Draft)
        {
            throw new DomainException("hr.training_state", $"{Title} is {(DocStatus == DocStatus.Submitted ? "completed" : "cancelled")}.");
        }
    }

    private void EnsureCompleted()
    {
        if (DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("hr.training_state", "Evaluation and impact come after the training is completed.");
        }
    }

    private TrainingParticipant Participant(Guid employeeId) =>
        _participants.FirstOrDefault(p => p.EmployeeId == employeeId) ?? throw new DomainException("hr.training_participant", "This employee is not on the training.");

    private void Replace(TrainingParticipant p) => _participants = _participants.Select(x => x.EmployeeId == p.EmployeeId ? p : x).ToList();
}

public enum CommitmentStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>The person who answers for the employee's commitment: who they are, where they live and work, what they earn.</summary>
public sealed record Guarantor(string FullName, string? Phone, string? SubCity, string? Woreda, string? Kebele, string? HouseNumber, string? Workplace, decimal? MonthlySalary);

/// <summary>
/// An education or long training paid by the company in return for the employee's service afterwards (replaces <c>training_commitment</c>): the program,
/// institution and level, the dates, the cost, and the months to serve from the end of study. Leaving earlier, the employee repays the cost of the months
/// not served, in proportion; a guarantor answers for it and witnesses sign the agreement. An agreement under the Civil Code; VERIFY the clauses with a lawyer.
/// </summary>
public sealed class TrainingCommitment : Entity, IAudited
{
    private List<string> _witnesses = [];

    private TrainingCommitment()
    {
        EmployeeName = string.Empty;
        Program = string.Empty;
        Institution = string.Empty;
        Level = string.Empty;
        Guarantor = new Guarantor(string.Empty, null, null, null, null, null, null, null);
    }

    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    Guid? IAudited.HistoryOwnerId => EmployeeId;
    public string EmployeeName { get; private set; }
    public string Program { get; private set; }
    public string Institution { get; private set; }
    public string Level { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public decimal Cost { get; private set; }
    public int ServiceMonths { get; private set; }
    public Guarantor Guarantor { get; private set; }
    public IReadOnlyList<string> Witnesses => _witnesses;
    public string? EmployeeObligation { get; private set; }
    public string? CompanyObligation { get; private set; }
    public CommitmentStatus Status { get; private set; }
    public string? DecidedBy { get; private set; }
    public string? RejectReason { get; private set; }

    /// <summary>The day the service owed is complete.</summary>
    public DateOnly ServiceEnds => EndDate.AddMonths(ServiceMonths);

    public static TrainingCommitment Propose(Guid companyId, Guid employeeId, string employeeName, string program, string institution, string level, DateOnly start,
        DateOnly end, decimal cost, int serviceMonths, Guarantor guarantor, IReadOnlyList<string> witnesses, string? employeeObligation, string? companyObligation)
    {
        ArgumentNullException.ThrowIfNull(guarantor);
        ArgumentNullException.ThrowIfNull(witnesses);
        if (string.IsNullOrWhiteSpace(program) || string.IsNullOrWhiteSpace(institution) || string.IsNullOrWhiteSpace(level))
        {
            throw new DomainException("hr.commitment_program", "Give the program, the institution and the level.");
        }

        if (end < start)
        {
            throw new DomainException("hr.commitment_dates", "Study ends on or after it starts.");
        }

        if (cost <= 0 || serviceMonths is < 1 or > 120)
        {
            throw new DomainException("hr.commitment_terms", "The cost is above zero and the service owed 1 to 120 months.");
        }

        if (string.IsNullOrWhiteSpace(guarantor.FullName))
        {
            throw new DomainException("hr.commitment_guarantor", "Name the guarantor.");
        }

        var list = witnesses.Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w.Trim()).Distinct().ToList();
        if (list.Count < 2)
        {
            throw new DomainException("hr.commitment_witnesses", "Two witnesses sign the agreement.");
        }

        return new TrainingCommitment
        {
            CompanyId = companyId, EmployeeId = employeeId, EmployeeName = employeeName, Program = program.Trim()[..Math.Min(program.Trim().Length, 200)],
            Institution = institution.Trim()[..Math.Min(institution.Trim().Length, 200)], Level = level.Trim()[..Math.Min(level.Trim().Length, 60)],
            StartDate = start, EndDate = end, Cost = cost, ServiceMonths = serviceMonths, Guarantor = guarantor with { FullName = guarantor.FullName.Trim() },
            _witnesses = list, EmployeeObligation = TrainingPlan.Clean(employeeObligation, 1000), CompanyObligation = TrainingPlan.Clean(companyObligation, 1000),
            Status = CommitmentStatus.Pending,
        };
    }

    public void Approve(string by)
    {
        EnsurePending();
        (Status, DecidedBy) = (CommitmentStatus.Approved, by);
    }

    public void Reject(string by, string reason)
    {
        EnsurePending();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("hr.commitment_reason", "Say why.");
        }

        (Status, DecidedBy, RejectReason) = (CommitmentStatus.Rejected, by, reason.Trim()[..Math.Min(reason.Trim().Length, 500)]);
    }

    /// <summary>Whole months served after study by <paramref name="asOf"/>.</summary>
    public int MonthsServed(DateOnly asOf)
    {
        if (asOf <= EndDate)
        {
            return 0;
        }

        var months = ((asOf.Year - EndDate.Year) * 12) + asOf.Month - EndDate.Month - (asOf.Day < EndDate.Day ? 1 : 0);
        return Math.Clamp(months, 0, ServiceMonths);
    }

    /// <summary>What the employee repays leaving on <paramref name="asOf"/>: the cost of the months not served, in proportion; the whole cost before study ends.</summary>
    public decimal Outstanding(DateOnly asOf) => Status != CommitmentStatus.Approved
        ? 0m
        : Math.Round(Cost * (ServiceMonths - MonthsServed(asOf)) / ServiceMonths, 2, MidpointRounding.AwayFromZero);

    private void EnsurePending()
    {
        if (Status != CommitmentStatus.Pending)
        {
            throw new DomainException("hr.commitment_state", $"The commitment is {Status}.");
        }
    }
}

public interface ITrainingRepository
{
    Task<TrainingPlan?> GetPlanAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrainingPlan>> PlansAsync(Guid companyId, int fiscalYear, CancellationToken cancellationToken);
    void Add(TrainingPlan plan);

    Task<TrainingEvent?> GetEventAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrainingEvent>> EventsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrainingEvent>> EventsOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken);
    void Add(TrainingEvent trainingEvent);

    Task<TrainingCommitment?> GetCommitmentAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrainingCommitment>> CommitmentsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrainingCommitment>> CommitmentsOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken);
    void Add(TrainingCommitment commitment);
}
