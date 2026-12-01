using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Domain.Salary;

/// <summary>
/// A job grade of the company's salary scale (replaces <c>level</c>, <c>employee_step</c> and the grade's default salary): its steps (እርከን), each a monthly
/// salary, step 1 the starting salary. An employee is placed on a grade and step by their salary assignment, whose base salary then comes from the scale.
/// </summary>
public sealed class SalaryGrade : Entity, IAudited
{
    public const int MaxSteps = 30;

    private List<decimal> _steps = [];

    private SalaryGrade()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }

    /// <summary>Seniority: a promotion goes to a grade of a higher rank.</summary>
    public int Rank { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>The monthly salary of each step, step 1 first.</summary>
    public IReadOnlyList<decimal> Steps => _steps;

    public static SalaryGrade Create(Guid companyId, string code, string name, int rank, IReadOnlyList<decimal> steps)
    {
        var grade = new SalaryGrade { CompanyId = companyId };
        grade.Define(code, name, rank, steps, true);
        return grade;
    }

    public void Define(string code, string name, int rank, IReadOnlyList<decimal> steps, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 20 || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("payroll.grade_name", "A grade needs a code (at most 20 characters) and a name (at most 140).");
        }

        if (rank is < 1 or > 1000)
        {
            throw new DomainException("payroll.grade_rank", "The rank is 1 to 1,000 (higher is more senior).");
        }

        if (steps.Count is 0 or > MaxSteps || steps.Any(s => s <= 0m || decimal.Round(s, 2) != s))
        {
            throw new DomainException("payroll.grade_steps", $"A grade has 1 to {MaxSteps} steps, each a salary above zero with at most 2 decimals.");
        }

        if (steps.Zip(steps.Skip(1)).Any(p => p.Second < p.First))
        {
            throw new DomainException("payroll.grade_steps", "Each step pays at least as much as the one before.");
        }

        (Code, Name, Rank, IsActive, _steps) = (code.Trim().ToUpperInvariant(), name.Trim(), rank, isActive, [.. steps]);
    }

    public decimal SalaryAt(int step) => step >= 1 && step <= _steps.Count
        ? _steps[step - 1]
        : throw new DomainException("payroll.grade_step", $"Grade {Code} has steps 1 to {_steps.Count}; there is no step {step}.");

    /// <summary>
    /// The step to place someone on when they are promoted into this grade from <paramref name="currentSalary"/>: the lowest step paying at least that much,
    /// so a promotion never lowers pay (the top step if none does).
    /// </summary>
    public int StepPayingAtLeast(decimal currentSalary)
    {
        var index = _steps.FindIndex(s => s >= currentSalary);
        return index < 0 ? _steps.Count : index + 1;
    }
}

/// <summary>Where an assignment places the employee on the salary scale.</summary>
public sealed record ScalePlacement(Guid GradeId, string GradeCode, int Step);

public interface ISalaryGradeRepository
{
    Task<SalaryGrade?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SalaryGrade>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(SalaryGrade grade);
}
