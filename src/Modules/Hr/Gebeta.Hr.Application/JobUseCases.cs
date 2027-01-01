using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Jobs;
using Gebeta.Payroll.Contracts;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

/// <summary>Payroll's salary scale as HR reads it (the IPayScale capability; without Payroll, no scale).</summary>
public interface IHrPayScale
{
    Task<IReadOnlyList<PayGradeInfo>> GradesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<PayPlacementInfo?> PlacementAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken);
}

/// <param name="Reason">Hire or Correction; promotions and transfers are made by their own documents.</param>
public sealed record RecordJobCommand(Guid EmployeeId, DateOnly FromDate, string Designation, string Department, string? Location, JobChangeReason Reason, string? Remark)
    : ICommand<EmployeeJobDto>;

public sealed record JobHistoryQuery(Guid EmployeeId) : IQuery<IReadOnlyList<EmployeeJobDto>>;

public sealed record CurrentJobsQuery(Guid CompanyId, DateOnly? AsOf) : IQuery<IReadOnlyList<EmployeeJobDto>>;

/// <summary>
/// A promotion or transfer of the chosen employees to the same new job: what is left out stays as it is (a transfer keeps the designation, a promotion the
/// department). <paramref name="ToStep"/> with a grade places them on that step; without, Payroll picks the lowest step that does not lower their pay.
/// </summary>
public sealed record CreateJobChangeCommand(Guid CompanyId, JobChangeKind Kind, DateOnly EffectiveDate, string Reason, IReadOnlyList<Guid> EmployeeIds,
    string? ToDesignation, string? ToDepartment, string? ToLocation, Guid? ToGradeId, int? ToStep, Guid? CostCenterId) : ICommand<JobChangeDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateJobChangeCommand(Guid Id, CreateJobChangeCommand Body) : ICommand<JobChangeDto>;

public sealed record DeleteJobChangeCommand(Guid Id) : ICommand<JobChangeDto>;

// An approved promotion or transfer is written into each employee's job history and stays on record: it is not cancelled; a later change corrects it.

public sealed record ListJobChangesQuery(Guid CompanyId) : IQuery<IReadOnlyList<JobChangeDto>>;

public sealed record GetJobChangeQuery(Guid Id) : IQuery<JobChangeDto>;

/// <param name="Action">approve or discard (a draft).</param>
public sealed record JobChangeActionCommand(Guid Id, string Action) : ICommand<JobChangeDto>;

public sealed record BranchOfficeInput(string Name, string? Address, string? Phone, bool IsActive = true);

public sealed record CreateBranchOfficeCommand(Guid CompanyId, BranchOfficeInput Branch) : ICommand<BranchOfficeDto>;

public sealed record UpdateBranchOfficeCommand(Guid Id, BranchOfficeInput Branch) : ICommand<BranchOfficeDto>;

/// <summary>The company's branch offices, with how many employees work at each today.</summary>
public sealed record ListBranchOfficesQuery(Guid CompanyId) : IQuery<IReadOnlyList<BranchOfficeDto>>;

/// <summary>Employees' jobs, promotions and transfers (docs/modules/hr.md).</summary>
public sealed class JobHandler(
    IJobRepository jobs,
    IHrPayScale scale,
    IEmployeeDirectory employees,
    ICostCenterDirectory costCenters,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<RecordJobCommand, EmployeeJobDto>,
      IQueryHandler<JobHistoryQuery, IReadOnlyList<EmployeeJobDto>>,
      IQueryHandler<CurrentJobsQuery, IReadOnlyList<EmployeeJobDto>>,
      ICommandHandler<CreateJobChangeCommand, JobChangeDto>,
      ICommandHandler<UpdateJobChangeCommand, JobChangeDto>,
      ICommandHandler<DeleteJobChangeCommand, JobChangeDto>,
      IQueryHandler<ListJobChangesQuery, IReadOnlyList<JobChangeDto>>,
      IQueryHandler<GetJobChangeQuery, JobChangeDto>,
      ICommandHandler<JobChangeActionCommand, JobChangeDto>,
      ICommandHandler<CreateBranchOfficeCommand, BranchOfficeDto>,
      ICommandHandler<UpdateBranchOfficeCommand, BranchOfficeDto>,
      IQueryHandler<ListBranchOfficesQuery, IReadOnlyList<BranchOfficeDto>>
{
    public const string PromotionPattern = "PRM-.FY.-.#####";
    public const string TransferPattern = "TRF-.FY.-.#####";

    public async Task<Result<BranchOfficeDto>> Handle(CreateBranchOfficeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        BranchOffice branch;
        try
        {
            branch = BranchOffice.Create(command.CompanyId, command.Branch.Name, command.Branch.Address, command.Branch.Phone);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await jobs.BranchesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(b => string.Equals(b.Name, branch.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"Branch {branch.Name} already exists.");
        }

        branch.CreatedAt = clock.GetUtcNow();
        branch.CreatedBy = currentUser.Username;
        jobs.Add(branch);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new BranchOfficeDto(branch.Id, branch.CompanyId, branch.Name, branch.Address, branch.Phone, branch.IsActive, 0);
    }

    public async Task<Result<BranchOfficeDto>> Handle(UpdateBranchOfficeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var branch = await jobs.GetBranchAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (branch is null || !await access.CanAccessAsync(branch.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Branch office", command.Id);
        }

        if (!string.Equals(branch.Name, command.Branch.Name?.Trim(), StringComparison.Ordinal))
        {
            // Jobs keep the location as text: a renamed branch would leave them pointing at the old name.
            var staffed = (await jobs.InForceAsync(branch.CompanyId, Today(), cancellationToken).ConfigureAwait(false))
                .Any(j => string.Equals(j.Location, branch.Name, StringComparison.OrdinalIgnoreCase));
            if (staffed && !string.Equals(branch.Name, command.Branch.Name?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Error.Conflict($"Employees work at {branch.Name}; transfer them before renaming it, or add the new branch and make this one inactive.");
            }
        }

        try
        {
            branch.Update(command.Branch.Name ?? string.Empty, command.Branch.Address, command.Branch.Phone, command.Branch.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await jobs.BranchesAsync(branch.CompanyId, cancellationToken).ConfigureAwait(false))
            .Any(b => b.Id != branch.Id && string.Equals(b.Name, branch.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"Branch {branch.Name} already exists.");
        }

        branch.ModifiedAt = clock.GetUtcNow();
        branch.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await Handle(new ListBranchOfficesQuery(branch.CompanyId), cancellationToken).ConfigureAwait(false)).Value!.First(b => b.Id == branch.Id);
    }

    public async Task<Result<IReadOnlyList<BranchOfficeDto>>> Handle(ListBranchOfficesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var staff = (await jobs.InForceAsync(query.CompanyId, Today(), cancellationToken).ConfigureAwait(false))
            .Where(j => j.Location is not null).GroupBy(j => j.Location!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        return (await jobs.BranchesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Select(b => new BranchOfficeDto(b.Id, b.CompanyId, b.Name, b.Address, b.Phone, b.IsActive, staff.GetValueOrDefault(b.Name))).ToList();
    }

    /// <summary>The work location as one of the company's branch offices (any text while it lists none).</summary>
    public async Task<Result<string?>> LocationAsync(Guid companyId, string? location, CancellationToken cancellationToken)
    {
        try
        {
            return BranchOffice.Location(await jobs.BranchesAsync(companyId, cancellationToken).ConfigureAwait(false), location);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public async Task<Result<EmployeeJobDto>> Handle(RecordJobCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var location = await LocationAsync(employee.CompanyId, command.Location, cancellationToken).ConfigureAwait(false);
        if (location.IsFailure)
        {
            return location.Error!;
        }

        if (command.Reason is not (JobChangeReason.Hire or JobChangeReason.Correction))
        {
            return Error.Validation("A promotion or transfer is recorded by its own document; here only the job on hiring or a correction.");
        }

        EmployeeJob job;
        try
        {
            job = EmployeeJob.Record(employee.CompanyId, employee.Id, command.FromDate, command.Designation ?? string.Empty, command.Department ?? string.Empty,
                location.Value, command.Reason, null, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        // A record for the same day is put right in place.
        var sameDay = (await jobs.HistoryAsync(employee.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(j => j.FromDate == command.FromDate);
        if (sameDay is not null)
        {
            if (sameDay.SourceNumber is not null)
            {
                return Error.Conflict($"{sameDay.SourceNumber} changed the job on that day; put it right with another promotion or transfer.");
            }

            jobs.Remove(sameDay);
        }

        job.CreatedAt = clock.GetUtcNow();
        job.CreatedBy = currentUser.Username;
        jobs.Add(job);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(job);
    }

    public async Task<Result<IReadOnlyList<EmployeeJobDto>>> Handle(JobHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var employee = await employees.GetAsync(query.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", query.EmployeeId);
        }

        return (await jobs.HistoryAsync(employee.Id, cancellationToken).ConfigureAwait(false)).OrderByDescending(j => j.FromDate).Select(ToDto).ToList();
    }

    public async Task<Result<IReadOnlyList<EmployeeJobDto>>> Handle(CurrentJobsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await jobs.InForceAsync(query.CompanyId, query.AsOf ?? Today(), cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<JobChangeDto>> Handle(CreateJobChangeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var change = built.Value;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        change.AssignName(await numbers.NextAsync(change.CompanyId, change.DocumentType, change.Kind == JobChangeKind.Promotion ? PromotionPattern : TransferPattern, change.PostingDate, cancellationToken).ConfigureAwait(false));
        change.CreatedAt = clock.GetUtcNow();
        change.CreatedBy = currentUser.Username;
        jobs.Add(change);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(change, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<JobChangeDto>> Handle(UpdateJobChangeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleChangeAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Promotion or transfer", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<JobChangeDto>> Handle(DeleteJobChangeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleChangeAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Promotion or transfer", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The document the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<JobChange>> BuildAsync(CreateJobChangeCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var toLocation = await LocationAsync(command.CompanyId, command.ToLocation, cancellationToken).ConfigureAwait(false);
        if (toLocation.IsFailure)
        {
            return toLocation.Error!;
        }

        if (command.CostCenterId is { } centreId)
        {
            var centre = await costCenters.GetAsync(centreId, cancellationToken).ConfigureAwait(false);
            if (centre is null || !centre.IsActive || centre.CompanyId != command.CompanyId)
            {
                return Error.Validation("Choose an active cost centre of the company.");
            }
        }

        PayGradeInfo? grade = null;
        if (command.ToGradeId is { } gradeId)
        {
            grade = (await scale.GradesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(g => g.Id == gradeId);
            if (grade is null)
            {
                return Error.Validation("Choose an active grade of the salary scale.");
            }

            if (command.ToStep is { } s && (s < 1 || s > grade.Steps.Count))
            {
                return Error.Validation($"Grade {grade.Code} has steps 1 to {grade.Steps.Count}.");
            }
        }
        else if (command.ToStep is not null)
        {
            return Error.Validation("A step belongs to a grade; choose the grade too.");
        }

        var grades = (await scale.GradesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id);
        var current = (await jobs.InForceAsync(command.CompanyId, command.EffectiveDate.AddDays(-1), cancellationToken).ConfigureAwait(false)).ToDictionary(j => j.EmployeeId);
        var lines = new List<JobChangeLine>();
        foreach (var id in (command.EmployeeIds ?? []).Distinct())
        {
            var employee = await employees.GetAsync(id, cancellationToken).ConfigureAwait(false);
            if (employee is null || employee.CompanyId != command.CompanyId)
            {
                return Error.Validation($"Employee {id} is not an employee of this company.");
            }

            if (employee.Status == "Left")
            {
                return Error.Validation($"{employee.FullName} has left.");
            }

            current.TryGetValue(id, out var job);
            var toDesignation = Clean(command.ToDesignation) ?? job?.Designation;
            var toDepartment = Clean(command.ToDepartment) ?? job?.Department;
            if (toDesignation is null || toDepartment is null)
            {
                return Error.Validation($"{employee.FullName} has no job on record yet: give the designation and department, or record their job first.");
            }

            var pay = await scale.PlacementAsync(id, command.EffectiveDate.AddDays(-1), cancellationToken).ConfigureAwait(false);
            int? toStep = null;
            decimal? toBase = null;
            if (grade is not null)
            {
                if (pay?.GradeId is { } fromGrade && grades.TryGetValue(fromGrade, out var was) && was.Rank >= grade.Rank)
                {
                    return Error.Validation($"{employee.FullName} is on grade {was.Code}; a promotion goes to a higher grade than {grade.Code}.");
                }

                toStep = command.ToStep ?? StepPayingAtLeast(grade, pay?.Base ?? 0m);
                toBase = grade.Steps[toStep.Value - 1];
            }

            lines.Add(new JobChangeLine(id, employee.FullName, job?.Designation, job?.Department, job?.Location, toDesignation, toDepartment,
                toLocation.Value ?? job?.Location, pay?.GradeCode, pay?.Step, pay?.Base, grade?.Id, grade?.Code, toStep, toBase));
        }

        JobChange change;
        try
        {
            change = JobChange.Create(command.CompanyId, command.Kind, command.EffectiveDate, command.Reason ?? string.Empty, lines, command.CostCenterId);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return change;
    }

    public async Task<Result<IReadOnlyList<JobChangeDto>>> Handle(ListJobChangesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await jobs.ListChangesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<JobChangeDto>> Handle(GetJobChangeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var change = await jobs.GetChangeAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return change is null || !await access.CanAccessAsync(change.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Error.NotFound("Promotion or transfer", query.Id)
            : ToDto(change);
    }

    public async Task<Result<JobChangeDto>> Handle(JobChangeActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var change = await jobs.GetChangeAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (change is null || !await access.CanAccessAsync(change.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Promotion or transfer", command.Id);
        }

        if (command.Action == "discard")
        {
            if (change.DocStatus != DocStatus.Draft)
            {
                return Error.Validation("Only a draft is discarded; an approved change stays on record.");
            }

            jobs.Remove(change);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return ToDto(change);
        }

        if (command.Action != "approve")
        {
            return Error.Validation($"Unknown action {command.Action}.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            change.Submit();
            foreach (var job in change.NewJobs())
            {
                if ((await jobs.HistoryAsync(job.EmployeeId, cancellationToken).ConfigureAwait(false)).Any(j => j.FromDate == job.FromDate))
                {
                    var line = change.Lines.First(l => l.EmployeeId == job.EmployeeId);
                    return Error.Conflict($"{line.EmployeeName} already has a job change on {job.FromDate:yyyy-MM-dd}.");
                }

                job.CreatedAt = clock.GetUtcNow();
                job.CreatedBy = currentUser.Username;
                jobs.Add(job);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        foreach (var line in change.Lines)
        {
            if (line.ToGradeId is { } gradeId)
            {
                unitOfWork.Publish(new PromotionApproved(change.Id, change.Name!, change.CompanyId, line.EmployeeId, gradeId, line.ToStep, change.PostingDate, clock.GetUtcNow()));
            }

            if (change.CostCenterId is { } centre)
            {
                unitOfWork.Publish(new EmployeeCostCenterChanged(change.Id, change.Name!, change.CompanyId, line.EmployeeId, centre, clock.GetUtcNow()));
            }
        }

        change.ModifiedAt = clock.GetUtcNow();
        change.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(change);
    }

    /// <summary>The lowest step paying at least <paramref name="current"/>, so a promotion never lowers pay (the top step if none does).</summary>
    public static int StepPayingAtLeast(PayGradeInfo grade, decimal current)
    {
        ArgumentNullException.ThrowIfNull(grade);
        for (var i = 0; i < grade.Steps.Count; i++)
        {
            if (grade.Steps[i] >= current)
            {
                return i + 1;
            }
        }

        return grade.Steps.Count;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static EmployeeJobDto ToDto(EmployeeJob j) => new(j.Id, j.EmployeeId, j.FromDate, j.Designation, j.Department, j.Location, j.Reason.ToString(), j.SourceNumber, j.Remark);

    private async Task<JobChange?> AccessibleChangeAsync(Guid id, CancellationToken cancellationToken)
    {
        var change = await jobs.GetChangeAsync(id, cancellationToken).ConfigureAwait(false);
        return change is not null && await access.CanAccessAsync(change.CompanyId, cancellationToken).ConfigureAwait(false) ? change : null;
    }

    private static Task<JobChangeDto> ToDtoAsync(JobChange change, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ToDto(change));
    }

    private static JobChangeDto ToDto(JobChange c) => new(c.Id, c.Name, c.CompanyId, c.Kind.ToString(), c.PostingDate, c.Reason, c.CostCenterId, c.DocStatus.ToString(),
        c.Lines.Select(l => new JobChangeLineDto(l.EmployeeId, l.EmployeeName, l.FromDesignation, l.FromDepartment, l.FromLocation, l.ToDesignation, l.ToDepartment,
            l.ToLocation, l.FromGradeCode, l.FromStep, l.FromBase, l.ToGradeId, l.ToGradeCode, l.ToStep, l.ToBase)).ToList(), c.CreatedBy);
}
