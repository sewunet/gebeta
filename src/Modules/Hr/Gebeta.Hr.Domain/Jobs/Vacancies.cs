using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Jobs;

public enum VacancyState
{
    Draft,
    Open,
    Closed,
    Awarded,
    Cancelled,
}

public enum ApplicantStatus
{
    Applied,
    Rejected,
    Selected,
}

/// <summary>A criterion of the promotion competition and its weight (the points it carries out of 100).</summary>
public sealed record VacancyCriterion(string Name, decimal Weight);

/// <summary>An employee competing for the vacancy: the job and grade they come from, their scores and their place.</summary>
public sealed record VacancyApplicant(Guid EmployeeId, string EmployeeName, DateOnly DateOfJoining, string? CurrentDesignation, string? CurrentDepartment,
    string? CurrentGradeCode, DateOnly AppliedOn, Dictionary<string, decimal> Scores, ApplicantStatus Status, string? RejectReason, bool SelfApplied)
{
    public bool Scored(IReadOnlyList<VacancyCriterion> criteria) => criteria.All(c => Scores.ContainsKey(c.Name));

    public decimal Total => Scores.Values.Sum();
}

/// <summary>
/// An internal vacancy filled by promotion competition (replaces <c>internal_vacancy_applicant</c>, <c>promotion_applicant</c>, <c>promotion_test</c>,
/// <c>promotion_test_criteria</c>, <c>promotion_test_employees</c> and <c>promotion_test_rank</c>): announced for a designation and grade, open for
/// applications until its closing date, then each applicant is scored on criteria weighing 100 in all and ranked (higher total first, longer service on a
/// tie). Award picks the best of those who reached the pass mark, as many as there are positions, and prepares their promotion.
/// </summary>
public sealed class InternalVacancy : DocumentBase
{
    private List<VacancyCriterion> _criteria = [];
    private List<VacancyApplicant> _applicants = [];

    private InternalVacancy()
    {
        Designation = string.Empty;
        Department = string.Empty;
    }

    private InternalVacancy(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        Designation = string.Empty;
        Department = string.Empty;
    }

    public override string DocumentType => "Internal Vacancy";

    public string Designation { get; private set; }
    public string Department { get; private set; }
    public string? Location { get; private set; }
    public Guid? GradeId { get; private set; }
    public string? GradeCode { get; private set; }
    public int GradeRank { get; private set; }
    public int Positions { get; private set; }
    public DateOnly ClosingDate { get; private set; }
    public decimal PassMark { get; private set; }
    public string? Requirements { get; private set; }
    public VacancyState State { get; private set; } = VacancyState.Draft;
    public string? PromotionNumber { get; private set; }
    public Guid? PromotionId { get; private set; }

    public IReadOnlyList<VacancyCriterion> Criteria => _criteria;
    public IReadOnlyList<VacancyApplicant> Applicants => _applicants;

    public static InternalVacancy Announce(Guid companyId, DateOnly date, string designation, string department, string? location, Guid? gradeId, string? gradeCode,
        int gradeRank, int positions, DateOnly closingDate, decimal passMark, string? requirements, IReadOnlyList<VacancyCriterion> criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (string.IsNullOrWhiteSpace(designation) || designation.Trim().Length > 140 || string.IsNullOrWhiteSpace(department) || department.Trim().Length > 140)
        {
            throw new DomainException("hr.vacancy_job", "Give the designation and the department (at most 140 characters each).");
        }

        if (positions is < 1 or > 100)
        {
            throw new DomainException("hr.vacancy_positions", "A vacancy has 1 to 100 positions.");
        }

        if (closingDate < date)
        {
            throw new DomainException("hr.vacancy_closing", "Applications close on or after the day the vacancy is announced.");
        }

        if (passMark is < 0 or > 100)
        {
            throw new DomainException("hr.vacancy_pass", "The pass mark is 0 to 100.");
        }

        var list = criteria.Select(c => new VacancyCriterion(c.Name?.Trim() ?? string.Empty, c.Weight)).ToList();
        if (list.Count == 0 || list.Any(c => c.Name.Length is 0 or > 140 || c.Weight <= 0) || list.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
        {
            throw new DomainException("hr.vacancy_criteria", "Each criterion appears once, with a name and a weight above zero.");
        }

        if (list.Sum(c => c.Weight) != 100m)
        {
            throw new DomainException("hr.vacancy_criteria", $"The criteria weigh {list.Sum(c => c.Weight)} in all; they must weigh exactly 100.");
        }

        return new InternalVacancy(companyId, date)
        {
            Designation = designation.Trim(), Department = department.Trim(), Location = string.IsNullOrWhiteSpace(location) ? null : location.Trim(), GradeId = gradeId,
            GradeCode = gradeCode, GradeRank = gradeRank, Positions = positions, ClosingDate = closingDate, PassMark = passMark,
            Requirements = string.IsNullOrWhiteSpace(requirements) ? null : requirements.Trim()[..Math.Min(requirements.Trim().Length, 2000)], _criteria = list,
        };
    }

    /// <summary>Opens the vacancy for applications (it is announced on the notice board).</summary>
    public void Open()
    {
        if (State != VacancyState.Draft)
        {
            throw new DomainException("hr.vacancy_state", $"{Name} is {State}; only a draft is opened.");
        }

        Submit();
        State = VacancyState.Open;
    }

    /// <param name="currentGradeRank">The rank of the applicant's grade now, when they are on the salary scale.</param>
    public void Apply(Guid employeeId, string employeeName, DateOnly dateOfJoining, string? designation, string? department, string? gradeCode, int? currentGradeRank,
        DateOnly on, bool self)
    {
        if (State != VacancyState.Open)
        {
            throw new DomainException("hr.vacancy_state", $"{Name} is not open for applications.");
        }

        if (on > ClosingDate)
        {
            throw new DomainException("hr.vacancy_closed", $"Applications for {Name} closed on {ClosingDate:yyyy-MM-dd}.");
        }

        if (_applicants.Any(a => a.EmployeeId == employeeId))
        {
            throw new DomainException("hr.vacancy_twice", $"{employeeName} has already applied.");
        }

        if (GradeId is not null && currentGradeRank is { } rank && rank >= GradeRank)
        {
            throw new DomainException("hr.vacancy_grade", $"{employeeName} is already on grade {gradeCode}, not below the vacancy's grade {GradeCode}: this is a promotion.");
        }

        _applicants = [.. _applicants, new VacancyApplicant(employeeId, employeeName, dateOfJoining, designation, department, gradeCode, on, [], ApplicantStatus.Applied, null, self)];
    }

    /// <summary>No more applications; the competition is scored.</summary>
    public void Close()
    {
        if (State != VacancyState.Open)
        {
            throw new DomainException("hr.vacancy_state", $"{Name} is {State}; only an open vacancy is closed.");
        }

        State = VacancyState.Closed;
    }

    public void Score(Guid employeeId, IReadOnlyDictionary<string, decimal> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        EnsureClosed();
        var applicant = Applicant(employeeId);
        foreach (var c in _criteria)
        {
            if (!scores.TryGetValue(c.Name, out var score) || score < 0 || score > c.Weight)
            {
                throw new DomainException("hr.vacancy_score", $"Score {c.Name} between 0 and {c.Weight}.");
            }
        }

        if (scores.Keys.Any(k => _criteria.All(c => c.Name != k)))
        {
            throw new DomainException("hr.vacancy_score", "Score only the vacancy's criteria.");
        }

        Replace(applicant with { Scores = _criteria.ToDictionary(c => c.Name, c => scores[c.Name]) });
    }

    public void Reject(Guid employeeId, string reason)
    {
        EnsureClosed();
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new DomainException("hr.vacancy_reject", "Say why the applicant is not considered (at most 500 characters).");
        }

        Replace(Applicant(employeeId) with { Status = ApplicantStatus.Rejected, RejectReason = reason.Trim() });
    }

    /// <summary>The applicants in their order: scored and not rejected first, by total, then longer service; the rest after.</summary>
    public IReadOnlyList<(VacancyApplicant Applicant, int? Rank)> Ranking()
    {
        var ranked = _applicants.Where(a => a.Status != ApplicantStatus.Rejected && a.Scored(_criteria))
            .OrderByDescending(a => a.Total).ThenBy(a => a.DateOfJoining).ThenBy(a => a.EmployeeName, StringComparer.Ordinal).ToList();
        return [.. ranked.Select((a, i) => (a, (int?)(i + 1))), .. _applicants.Except(ranked).Select(a => (a, (int?)null))];
    }

    /// <summary>Picks the best of those who reached the pass mark, up to the positions; every remaining applicant must be scored or rejected first.</summary>
    public IReadOnlyList<VacancyApplicant> Award()
    {
        EnsureClosed();
        var waiting = _applicants.Where(a => a.Status != ApplicantStatus.Rejected && !a.Scored(_criteria)).Select(a => a.EmployeeName).ToList();
        if (waiting.Count > 0)
        {
            throw new DomainException("hr.vacancy_unscored", $"Score or reject every applicant first: {string.Join(", ", waiting)}.");
        }

        var winners = Ranking().Where(r => r.Rank is not null && r.Applicant.Total >= PassMark).Take(Positions).Select(r => r.Applicant).ToList();
        if (winners.Count == 0)
        {
            throw new DomainException("hr.vacancy_none", $"Nobody reached the pass mark of {PassMark}; cancel the vacancy or announce it again.");
        }

        foreach (var w in winners)
        {
            Replace(w with { Status = ApplicantStatus.Selected });
        }

        State = VacancyState.Awarded;
        return winners;
    }

    public void LinkPromotion(Guid id, string number) => (PromotionId, PromotionNumber) = (id, number);

    /// <summary>Withdraws an announced vacancy (cancels it); one never announced is a draft, and is deleted.</summary>
    public void Withdraw()
    {
        if (State is VacancyState.Awarded or VacancyState.Cancelled)
        {
            throw new DomainException("hr.vacancy_state", $"{Name} is {State}.");
        }

        if (DocStatus == DocStatus.Draft)
        {
            throw new DomainException("hr.vacancy_state", $"{Name} was never announced: delete it instead.");
        }

        Cancel();
        State = VacancyState.Cancelled;
    }

    private void EnsureClosed()
    {
        if (State != VacancyState.Closed)
        {
            throw new DomainException("hr.vacancy_state", State == VacancyState.Open
                ? $"Close {Name} for applications before scoring."
                : $"{Name} is {State}.");
        }
    }

    private VacancyApplicant Applicant(Guid employeeId) =>
        _applicants.FirstOrDefault(a => a.EmployeeId == employeeId) ?? throw new DomainException("hr.vacancy_applicant", "This employee has not applied.");

    private void Replace(VacancyApplicant applicant) => _applicants = _applicants.Select(a => a.EmployeeId == applicant.EmployeeId ? applicant : a).ToList();
}

public interface IVacancyRepository
{
    Task<InternalVacancy?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The vacancy, locked until the transaction ends (call inside one, before it is read any other way): two employees applying at the same moment
    /// wait for each other, and each application is kept.
    /// </summary>
    Task<InternalVacancy?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<InternalVacancy>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(InternalVacancy vacancy);
}
