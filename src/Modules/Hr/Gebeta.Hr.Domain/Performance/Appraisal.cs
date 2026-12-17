using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Performance;

/// <summary>A thing an employee is appraised on and its weight in percent of the whole.</summary>
public sealed record AppraisalCriterion(string Name, decimal Weight);

/// <summary>One criterion on an appraisal: its weight, the employee's own score and the reviewer's (each at most the weight).</summary>
public sealed record CriterionScore(string Name, decimal Weight, decimal? Self, decimal? Reviewer);

/// <summary>What to appraise employees on (replaces ERPNext's Appraisal Template as used with the custom self appraisal): weighted criteria adding up to 100%.</summary>
public sealed class AppraisalTemplate : Entity, IAudited
{
    private List<AppraisalCriterion> _criteria = [];

    private AppraisalTemplate()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public IReadOnlyList<AppraisalCriterion> Criteria => _criteria;
    public bool IsActive { get; private set; } = true;

    public static AppraisalTemplate Create(Guid companyId, string name, IReadOnlyList<AppraisalCriterion> criteria)
    {
        var template = new AppraisalTemplate { CompanyId = companyId };
        template.Update(name, criteria, true);
        return template;
    }

    public void Update(string name, IReadOnlyList<AppraisalCriterion> criteria, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("hr.appraisal_template", "Name the template (at most 140 characters).");
        }

        var list = criteria.Select(c => new AppraisalCriterion(c.Name?.Trim() ?? string.Empty, c.Weight)).ToList();
        if (list.Count == 0 || list.Any(c => c.Name.Length is 0 or > 200 || c.Weight <= 0m || decimal.Round(c.Weight, 2) != c.Weight))
        {
            throw new DomainException("hr.appraisal_criteria", "Each criterion needs a name (at most 200 characters) and a positive weight.");
        }

        if (list.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
        {
            throw new DomainException("hr.appraisal_criteria", "Each criterion appears once.");
        }

        if (list.Sum(c => c.Weight) != 100m)
        {
            throw new DomainException("hr.appraisal_weights", $"The weights must add up to 100%; they add up to {list.Sum(c => c.Weight)}%.");
        }

        (Name, _criteria, IsActive) = (name.Trim(), list, isActive);
    }
}

/// <summary>An area an employee may be asked to improve in (replaces <c>area_of_improvement</c>): the company's own list.</summary>
public sealed class ImprovementArea : Entity, IAudited
{
    private ImprovementArea()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }

    public static ImprovementArea Create(Guid companyId, string name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140
            ? throw new DomainException("hr.improvement_area", "Name the area (at most 140 characters).")
            : new ImprovementArea { CompanyId = companyId, Name = name.Trim() };
}

/// <summary>
/// An employee's appraisal for a period (replaces <c>self_appraisal</c> and the appraisal it fed): the template's criteria, the employee's own scores and
/// reflection, then the reviewer's scores, areas of improvement and comment. Draft while open; the reviewer's review submits it and its total is the result.
/// </summary>
public sealed class Appraisal : DocumentBase
{
    private List<CriterionScore> _scores = [];
    private List<string> _improvementAreas = [];

    private Appraisal()
    {
        EmployeeName = string.Empty;
        TemplateName = string.Empty;
    }

    private Appraisal(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        EmployeeName = string.Empty;
        TemplateName = string.Empty;
    }

    public override string DocumentType => "Appraisal";

    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; }
    public string TemplateName { get; private set; }
    public DateOnly PeriodFrom { get; private set; }
    public DateOnly PeriodTo { get; private set; }

    /// <summary>The user who reviews (the employee's manager); none: anyone allowed to review appraisals.</summary>
    public string? Reviewer { get; private set; }

    public IReadOnlyList<CriterionScore> Scores => _scores;
    public string? Reflection { get; private set; }
    public DateTimeOffset? SelfAssessedAt { get; private set; }
    public IReadOnlyList<string> ImprovementAreas => _improvementAreas;
    public string? ReviewerComment { get; private set; }
    public string? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    public decimal? SelfTotal => _scores.All(s => s.Self is not null) ? _scores.Sum(s => s.Self!.Value) : null;
    public decimal? Total => _scores.All(s => s.Reviewer is not null) ? _scores.Sum(s => s.Reviewer!.Value) : null;

    /// <summary>The result band of a total out of 100.</summary>
    public static string RatingOf(decimal total) => total switch
    {
        >= 90m => "Excellent",
        >= 75m => "VeryGood",
        >= 60m => "Good",
        >= 50m => "Satisfactory",
        _ => "Unsatisfactory",
    };

    public static Appraisal Open(Guid companyId, Guid employeeId, string employeeName, AppraisalTemplate template, DateOnly date, DateOnly periodFrom, DateOnly periodTo,
        string? reviewer)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (!template.IsActive || template.CompanyId != companyId)
        {
            throw new DomainException("hr.appraisal_template", $"{template.Name} is not an active template of this company.");
        }

        if (periodTo < periodFrom)
        {
            throw new DomainException("hr.appraisal_period", "The period cannot end before it starts.");
        }

        return new Appraisal(companyId, date)
        {
            EmployeeId = employeeId, EmployeeName = employeeName, TemplateName = template.Name, PeriodFrom = periodFrom, PeriodTo = periodTo,
            Reviewer = string.IsNullOrWhiteSpace(reviewer) ? null : reviewer.Trim().ToLowerInvariant(),
            _scores = template.Criteria.Select(c => new CriterionScore(c.Name, c.Weight, null, null)).ToList(),
        };
    }

    /// <summary>The employee's own scores (every criterion, each at most its weight) and reflection; may be changed until the review.</summary>
    public void AssessSelf(IReadOnlyDictionary<string, decimal> scores, string? reflection, DateTimeOffset at)
    {
        EnsureDraft();
        _scores = Score(scores, (s, v) => s with { Self = v });
        Reflection = Trim(reflection, 2000);
        SelfAssessedAt = at;
    }

    /// <summary>The reviewer's scores, areas of improvement and comment; this completes the appraisal.</summary>
    public void Review(IReadOnlyDictionary<string, decimal> scores, IReadOnlyList<string> improvementAreas, string? comment, string by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(improvementAreas);
        EnsureDraft();
        if (Reviewer is not null && !string.Equals(Reviewer, by, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("hr.appraisal_reviewer", $"{Name} is reviewed by {Reviewer}.");
        }

        _scores = Score(scores, (s, v) => s with { Reviewer = v });
        _improvementAreas = improvementAreas.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        ReviewerComment = Trim(comment, 2000);
        (ReviewedBy, ReviewedAt) = (by, at);
        Submit();
    }

    private List<CriterionScore> Score(IReadOnlyDictionary<string, decimal> scores, Func<CriterionScore, decimal, CriterionScore> set)
    {
        ArgumentNullException.ThrowIfNull(scores);
        var byName = scores.ToDictionary(p => p.Key.Trim(), p => p.Value, StringComparer.OrdinalIgnoreCase);
        var unknown = byName.Keys.FirstOrDefault(k => !_scores.Any(s => string.Equals(s.Name, k, StringComparison.OrdinalIgnoreCase)));
        if (unknown is not null)
        {
            throw new DomainException("hr.appraisal_criterion", $"{unknown} is not a criterion of this appraisal.");
        }

        return _scores.Select(s =>
        {
            if (!byName.TryGetValue(s.Name, out var value))
            {
                throw new DomainException("hr.appraisal_missing", $"Score every criterion: {s.Name} has no score.");
            }

            if (value < 0m || value > s.Weight || decimal.Round(value, 2) != value)
            {
                throw new DomainException("hr.appraisal_score", $"The score of {s.Name} is between 0 and its weight, {s.Weight}.");
            }

            return set(s, value);
        }).ToList();
    }

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var v = value.Trim();
        return v.Length <= max ? v : throw new DomainException("hr.appraisal_length", $"At most {max} characters.");
    }
}

public interface IAppraisalRepository
{
    Task<AppraisalTemplate?> GetTemplateAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<AppraisalTemplate>> ListTemplatesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(AppraisalTemplate template);

    Task<IReadOnlyList<ImprovementArea>> ListAreasAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(ImprovementArea area);

    Task<Appraisal?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Appraisal>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Appraisal>> ForEmployeeAsync(Guid employeeId, CancellationToken cancellationToken);
    void Add(Appraisal appraisal);
}
