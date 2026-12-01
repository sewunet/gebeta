using Gebeta.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Payroll.Domain.Salary;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Application;

public sealed record SalaryGradeInput(string Code, string Name, int Rank, IReadOnlyList<decimal> Steps, bool IsActive = true);

public sealed record CreateSalaryGradeCommand(Guid CompanyId, SalaryGradeInput Grade) : ICommand<SalaryGradeDto>;

public sealed record UpdateSalaryGradeCommand(Guid Id, SalaryGradeInput Grade) : ICommand<SalaryGradeDto>;

public sealed record ListSalaryGradesQuery(Guid CompanyId) : IQuery<IReadOnlyList<SalaryGradeDto>>;

/// <summary>
/// Brings everyone placed on the scale (or on <paramref name="GradeId"/> only) to the scale's salaries from <paramref name="FromDate"/>: a revision of the scale
/// reaches pay by new assignments, never by changing past ones. A date already paid is then settled by a salary back payment.
/// </summary>
public sealed record ApplySalaryScaleCommand(Guid CompanyId, DateOnly FromDate, Guid? GradeId = null) : ICommand<ScaleChangeDto>;

/// <summary>Moves the employees up one step of their grade from <paramref name="FromDate"/> (the annual step increase, usually after a satisfactory appraisal).</summary>
public sealed record StepIncreaseCommand(Guid CompanyId, DateOnly FromDate, IReadOnlyList<Guid> EmployeeIds) : ICommand<ScaleChangeDto>;

/// <summary>Everyone still employed who is placed on the scale on <paramref name="AsOf"/>, by grade and step.</summary>
public sealed record ListScalePlacementsQuery(Guid CompanyId, DateOnly AsOf) : IQuery<IReadOnlyList<ScalePlacementDto>>;

/// <summary>The salary scale (docs/modules/payroll.md): grades and steps, and changes of pay that follow from it.</summary>
public sealed class SalaryScaleHandler(
    ISalaryGradeRepository grades,
    ISalaryStructureAssignmentRepository assignments,
    IEmployeeList employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IPayrollUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateSalaryGradeCommand, SalaryGradeDto>,
      ICommandHandler<UpdateSalaryGradeCommand, SalaryGradeDto>,
      IQueryHandler<ListSalaryGradesQuery, IReadOnlyList<SalaryGradeDto>>,
      ICommandHandler<ApplySalaryScaleCommand, ScaleChangeDto>,
      ICommandHandler<StepIncreaseCommand, ScaleChangeDto>,
      IQueryHandler<ListScalePlacementsQuery, IReadOnlyList<ScalePlacementDto>>
{
    public async Task<Result<IReadOnlyList<ScalePlacementDto>>> Handle(ListScalePlacementsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var scale = (await grades.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id);
        var people = (await employees.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Where(e => e.Status != "Left" && (e.DateOfLeaving is null || e.DateOfLeaving >= query.AsOf)).ToDictionary(e => e.Id);
        return (await assignments.InForceForCompanyAsync(query.CompanyId, query.AsOf, cancellationToken).ConfigureAwait(false))
            .Where(a => a.GradeId is { } g && a.Step is not null && scale.ContainsKey(g) && people.ContainsKey(a.EmployeeId))
            .Select(a =>
            {
                var grade = scale[a.GradeId!.Value];
                var person = people[a.EmployeeId];
                var step = a.Step!.Value;
                return new ScalePlacementDto(a.EmployeeId, person.Number, person.FullName, grade.Id, grade.Code, grade.Name, step, grade.Steps.Count, a.Base,
                    step < grade.Steps.Count ? grade.SalaryAt(step + 1) : null, a.FromDate);
            })
            .OrderBy(p => scale[p.GradeId].Rank).ThenBy(p => p.EmployeeNumber, StringComparer.Ordinal).ToList();
    }

    public async Task<Result<SalaryGradeDto>> Handle(CreateSalaryGradeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        SalaryGrade grade;
        try
        {
            grade = SalaryGrade.Create(command.CompanyId, command.Grade.Code ?? string.Empty, command.Grade.Name ?? string.Empty, command.Grade.Rank, command.Grade.Steps ?? []);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await grades.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(g => g.Code == grade.Code))
        {
            return Error.Conflict($"Grade {grade.Code} already exists.");
        }

        grade.CreatedAt = clock.GetUtcNow();
        grade.CreatedBy = currentUser.Username;
        grades.Add(grade);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(grade);
    }

    public async Task<Result<SalaryGradeDto>> Handle(UpdateSalaryGradeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var grade = await grades.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (grade is null || !await access.CanAccessAsync(grade.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Salary grade", command.Id);
        }

        try
        {
            grade.Define(command.Grade.Code ?? string.Empty, command.Grade.Name ?? string.Empty, command.Grade.Rank, command.Grade.Steps ?? [], command.Grade.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await grades.ListAsync(grade.CompanyId, cancellationToken).ConfigureAwait(false)).Any(g => g.Id != grade.Id && g.Code == grade.Code))
        {
            return Error.Conflict($"Grade {grade.Code} already exists.");
        }

        grade.ModifiedAt = clock.GetUtcNow();
        grade.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(grade);
    }

    public async Task<Result<IReadOnlyList<SalaryGradeDto>>> Handle(ListSalaryGradesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await grades.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).OrderBy(g => g.Rank).ThenBy(g => g.Code, StringComparer.Ordinal)
            .Select(ToDto).ToList();
    }

    public async Task<Result<ScaleChangeDto>> Handle(ApplySalaryScaleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.CompanyId, command.FromDate, null,
            a => command.GradeId is null || a.GradeId == command.GradeId,
            (grade, a) => a.Step!.Value, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ScaleChangeDto>> Handle(StepIncreaseCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.EmployeeIds is not { Count: > 0 })
        {
            return Error.Validation("Choose the employees moving up a step.");
        }

        return await ChangeAsync(command.CompanyId, command.FromDate, command.EmployeeIds.ToHashSet(), _ => true, (grade, a) => a.Step!.Value + 1, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>New assignments from <paramref name="fromDate"/> for the employees placed on the scale, at the step <paramref name="target"/> gives.</summary>
    private async Task<Result<ScaleChangeDto>> ChangeAsync(Guid companyId, DateOnly fromDate, HashSet<Guid>? only, Func<SalaryStructureAssignment, bool> include,
        Func<SalaryGrade, SalaryStructureAssignment, int> target, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", companyId);
        }

        var scale = (await grades.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id);
        var people = (await employees.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.Id);
        var inForce = (await assignments.InForceForCompanyAsync(companyId, fromDate, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.EmployeeId);
        var changed = new List<ScaleChangeRowDto>();
        var skipped = new List<string>();
        string Name(Guid id) => people.TryGetValue(id, out var e) ? $"{e.FullName} ({e.Number})" : id.ToString();

        foreach (var id in only ?? inForce.Keys.ToHashSet())
        {
            if (!people.TryGetValue(id, out var employee))
            {
                skipped.Add($"{id}: not an employee of this company.");
                continue;
            }

            if (employee.Status == "Left" || employee.DateOfLeaving is { } left && left < fromDate)
            {
                skipped.Add($"{Name(id)}: has left.");
                continue;
            }

            if (!inForce.TryGetValue(id, out var current) || current.GradeId is not { } gradeId || current.Step is null || !scale.TryGetValue(gradeId, out var grade))
            {
                if (only is not null)
                {
                    skipped.Add($"{Name(id)}: not placed on a grade of the salary scale.");
                }

                continue;
            }

            if (!include(current))
            {
                continue;
            }

            var step = target(grade, current);
            if (step > grade.Steps.Count)
            {
                skipped.Add(only is not null ? $"{Name(id)}: already on the top step of grade {grade.Code}." : $"{Name(id)}: step {step} is no longer in grade {grade.Code}.");
                continue;
            }

            var salary = grade.SalaryAt(step);
            if (salary == current.Base && step == current.Step)
            {
                continue; // already paid by the scale
            }

            if (current.FromDate == fromDate)
            {
                skipped.Add($"{Name(id)}: already has an assignment from {fromDate:yyyy-MM-dd}.");
                continue;
            }

            var next = SalaryStructureAssignment.Create(companyId, id, current.StructureId, salary, fromDate, current.Values, new ScalePlacement(grade.Id, grade.Code, step));
            if (next.IsFailure)
            {
                skipped.Add($"{Name(id)}: {next.Error!.Message}");
                continue;
            }

            next.Value.CreatedAt = clock.GetUtcNow();
            next.Value.CreatedBy = currentUser.Username;
            assignments.Add(next.Value);
            changed.Add(new ScaleChangeRowDto(id, grade.Code, current.Step.Value, step, current.Base, salary));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ScaleChangeDto(fromDate, changed, skipped);
    }

    private static SalaryGradeDto ToDto(SalaryGrade g) => new(g.Id, g.CompanyId, g.Code, g.Name, g.Rank, g.IsActive, g.Steps);
}

/// <summary>The salary scale as the <see cref="IPayScale"/> capability.</summary>
public sealed class PayrollPayScale(ISalaryGradeRepository grades, ISalaryStructureAssignmentRepository assignments) : IPayScale
{
    public async Task<IReadOnlyList<PayGradeInfo>> GradesAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await grades.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(g => g.IsActive).OrderBy(g => g.Rank)
            .Select(g => new PayGradeInfo(g.Id, g.Code, g.Name, g.Rank, g.Steps)).ToList();

    public async Task<PayPlacementInfo?> PlacementAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken) =>
        await assignments.InForceOnAsync(employeeId, date, cancellationToken).ConfigureAwait(false) is { } a
            ? new PayPlacementInfo(a.EmployeeId, a.Base, a.GradeId, a.GradeCode, a.Step)
            : null;
}

/// <summary>
/// A promotion approved in HR (<see cref="PromotionApproved"/>): a new assignment from the effective date on the new grade, at the step given or the lowest
/// step paying at least the current base. The structure and pay values carry over. A message that cannot be applied is retried, then dead-lettered.
/// </summary>
public sealed class PromotionApprovedConsumer(ISalaryGradeRepository grades, ISalaryStructureAssignmentRepository assignments, IPayrollUnitOfWork unitOfWork,
    TimeProvider clock) : IIntegrationEventConsumer<PromotionApproved>
{
    public async Task HandleAsync(PromotionApproved message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var grade = await grades.GetAsync(message.GradeId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainException("payroll.promotion_grade", $"Grade {message.GradeId} of {message.SourceNumber} was not found.");
        var current = await assignments.InForceOnAsync(message.EmployeeId, message.EffectiveDate, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainException("payroll.promotion_assignment", $"The employee of {message.SourceNumber} has no salary assignment on {message.EffectiveDate:yyyy-MM-dd}.");
        if (current.FromDate == message.EffectiveDate && current.GradeId == grade.Id)
        {
            return; // delivered twice
        }

        if (current.FromDate == message.EffectiveDate)
        {
            throw new DomainException("payroll.promotion_date", $"The employee of {message.SourceNumber} already has an assignment from {message.EffectiveDate:yyyy-MM-dd}.");
        }

        var step = message.Step ?? grade.StepPayingAtLeast(current.Base);
        var created = SalaryStructureAssignment.Create(message.CompanyId, message.EmployeeId, current.StructureId, grade.SalaryAt(step), message.EffectiveDate, current.Values,
            new ScalePlacement(grade.Id, grade.Code, step));
        if (created.IsFailure)
        {
            throw new DomainException("payroll.promotion_assignment", created.Error!.Message);
        }

        created.Value.CreatedAt = clock.GetUtcNow();
        created.Value.CreatedBy = "hr";
        assignments.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>An employee moved in HR to a department with another cost centre (<see cref="EmployeeCostCenterChanged"/>): the payroll profile follows.</summary>
public sealed class EmployeeCostCenterChangedConsumer(IPayrollProfileRepository profiles, IPayrollUnitOfWork unitOfWork, TimeProvider clock)
    : IIntegrationEventConsumer<EmployeeCostCenterChanged>
{
    public async Task HandleAsync(EmployeeCostCenterChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var profile = await profiles.GetAsync(message.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            profile = EmployeePayrollProfile.Create(message.CompanyId, message.EmployeeId);
            profile.CreatedAt = clock.GetUtcNow();
            profiles.Add(profile);
        }

        profile.SetCostCenter(message.CostCenterId);
        profile.ModifiedAt = clock.GetUtcNow();
        profile.ModifiedBy = "hr";
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

