using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Jobs;
using Gebeta.Hr.Domain.Training;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record TrainingPlanInput(string Subject, TrainingKind Kind, string? Provider, string? Location, TrainingPriority Priority, string SkillGap,
    string ExpectedOutcome, decimal PlannedCost, int FemaleTrainees, int MaleTrainees, IReadOnlyList<int> Months, IReadOnlyList<string>? Departments);

public sealed record CreateTrainingPlanCommand(Guid CompanyId, int FiscalYear, TrainingPlanInput Plan) : ICommand<TrainingPlanDto>;

public sealed record ChangeTrainingPlanCommand(Guid Id, TrainingPlanInput Plan) : ICommand<TrainingPlanDto>;

/// <param name="Action">approve or cancel.</param>
public sealed record TrainingPlanActionCommand(Guid Id, string Action) : ICommand<TrainingPlanDto>;

public sealed record ListTrainingPlansQuery(Guid CompanyId, int FiscalYear) : IQuery<IReadOnlyList<TrainingPlanDto>>;

/// <param name="Departments">Everyone currently in these departments joins, besides <paramref name="EmployeeIds"/>.</param>
public sealed record ScheduleTrainingCommand(Guid CompanyId, string Title, TrainingKind Kind, Guid? PlanId, string? Provider, string? Location, DateOnly StartDate,
    DateOnly EndDate, decimal Cost, IReadOnlyList<Guid>? EmployeeIds, IReadOnlyList<string>? Departments, Guid? AmendedFromId = null) : ICommand<TrainingEventDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateTrainingCommand(Guid Id, ScheduleTrainingCommand Body) : ICommand<TrainingEventDto>;

public sealed record DeleteTrainingCommand(Guid Id) : ICommand<TrainingEventDto>;

public sealed record AddTraineesCommand(Guid Id, IReadOnlyList<Guid> EmployeeIds) : ICommand<TrainingEventDto>;

public sealed record RemoveTraineeCommand(Guid Id, Guid EmployeeId) : ICommand<TrainingEventDto>;

public sealed record RecordTrainingResultCommand(Guid Id, Guid EmployeeId, int DaysPresent, TrainingResult Result, decimal? Score, string? Certificate)
    : ICommand<TrainingEventDto>;

/// <param name="Action">complete or cancel.</param>
public sealed record TrainingEventActionCommand(Guid Id, string Action) : ICommand<TrainingEventDto>;

public sealed record EvaluateTrainingCommand(Guid Id, Guid EmployeeId, int Rating, string? Comment) : ICommand<TrainingEventDto>;

public sealed record EvaluateMyTrainingCommand(Guid Id, int Rating, string? Comment) : ICommand<TrainingEventDto>;

public sealed record AssessTrainingImpactCommand(Guid Id, Guid EmployeeId, int Rating, string? Note) : ICommand<TrainingEventDto>;

public sealed record ListTrainingEventsQuery(Guid CompanyId) : IQuery<IReadOnlyList<TrainingEventDto>>;

public sealed record GetTrainingEventQuery(Guid Id) : IQuery<TrainingEventDto>;

public sealed record ProposeCommitmentCommand(Guid EmployeeId, string Program, string Institution, string Level, DateOnly StartDate, DateOnly EndDate, decimal Cost,
    int ServiceMonths, CommitmentGuarantorDto Guarantor, IReadOnlyList<string> Witnesses, string? EmployeeObligation, string? CompanyObligation) : ICommand<TrainingCommitmentDto>;

/// <param name="Action">approve or reject (with a reason).</param>
public sealed record CommitmentActionCommand(Guid Id, string Action, string? Reason) : ICommand<TrainingCommitmentDto>;

public sealed record ListCommitmentsQuery(Guid CompanyId) : IQuery<IReadOnlyList<TrainingCommitmentDto>>;

public sealed record GetCommitmentQuery(Guid Id) : IQuery<TrainingCommitmentDto>;

/// <summary>An employee's trainings and commitments, with what they would repay leaving today.</summary>
public sealed record EmployeeTrainingQuery(Guid EmployeeId) : IQuery<EmployeeTrainingDto>;

public sealed record MyTrainingQuery : IQuery<EmployeeTrainingDto>;

/// <summary>The training plan, trainings delivered and education commitments (docs/modules/hr.md).</summary>
public sealed class TrainingHandler(
    ITrainingRepository training,
    IJobRepository jobs,
    IEmployeeDirectory employees,
    IEmployeeList employeeList,
    ICurrentEmployee me,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateTrainingPlanCommand, TrainingPlanDto>,
      ICommandHandler<ChangeTrainingPlanCommand, TrainingPlanDto>,
      ICommandHandler<TrainingPlanActionCommand, TrainingPlanDto>,
      IQueryHandler<ListTrainingPlansQuery, IReadOnlyList<TrainingPlanDto>>,
      ICommandHandler<ScheduleTrainingCommand, TrainingEventDto>,
      ICommandHandler<UpdateTrainingCommand, TrainingEventDto>,
      ICommandHandler<DeleteTrainingCommand, TrainingEventDto>,
      ICommandHandler<AddTraineesCommand, TrainingEventDto>,
      ICommandHandler<RemoveTraineeCommand, TrainingEventDto>,
      ICommandHandler<RecordTrainingResultCommand, TrainingEventDto>,
      ICommandHandler<TrainingEventActionCommand, TrainingEventDto>,
      ICommandHandler<EvaluateTrainingCommand, TrainingEventDto>,
      ICommandHandler<EvaluateMyTrainingCommand, TrainingEventDto>,
      ICommandHandler<AssessTrainingImpactCommand, TrainingEventDto>,
      IQueryHandler<ListTrainingEventsQuery, IReadOnlyList<TrainingEventDto>>,
      IQueryHandler<GetTrainingEventQuery, TrainingEventDto>,
      ICommandHandler<ProposeCommitmentCommand, TrainingCommitmentDto>,
      ICommandHandler<CommitmentActionCommand, TrainingCommitmentDto>,
      IQueryHandler<ListCommitmentsQuery, IReadOnlyList<TrainingCommitmentDto>>,
      IQueryHandler<GetCommitmentQuery, TrainingCommitmentDto>,
      IQueryHandler<EmployeeTrainingQuery, EmployeeTrainingDto>,
      IQueryHandler<MyTrainingQuery, EmployeeTrainingDto>
{
    private const string Pattern = "TRN-.FY.-.#####";

    // ------------------------------------------------------------------ plan

    public async Task<Result<TrainingPlanDto>> Handle(CreateTrainingPlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var p = command.Plan;
        if (p is null)
        {
            return Error.Validation("Give the plan line.");
        }

        TrainingPlan plan;
        try
        {
            plan = TrainingPlan.Create(command.CompanyId, command.FiscalYear, p.Subject, p.Kind, p.Provider, p.Location, p.Priority, p.SkillGap, p.ExpectedOutcome,
                p.PlannedCost, p.FemaleTrainees, p.MaleTrainees, p.Months ?? [], p.Departments ?? []);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Stamp(plan, created: true);
        training.Add(plan);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(plan);
    }

    public async Task<Result<TrainingPlanDto>> Handle(ChangeTrainingPlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await training.GetPlanAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (plan is null || !await access.CanAccessAsync(plan.CompanyId, cancellationToken).ConfigureAwait(false) || command.Plan is not { } p)
        {
            return Error.NotFound("Training plan", command.Id);
        }

        try
        {
            plan.Change(p.Subject, p.Kind, p.Provider, p.Location, p.Priority, p.SkillGap, p.ExpectedOutcome, p.PlannedCost, p.FemaleTrainees, p.MaleTrainees,
                p.Months ?? [], p.Departments ?? []);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Stamp(plan, created: false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(plan);
    }

    public async Task<Result<TrainingPlanDto>> Handle(TrainingPlanActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await training.GetPlanAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (plan is null || !await access.CanAccessAsync(plan.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Training plan", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case "approve": plan.Approve(currentUser.Username ?? "unknown"); break;
                case "cancel": plan.Cancel(); break;
                default: return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Stamp(plan, created: false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(plan);
    }

    public async Task<Result<IReadOnlyList<TrainingPlanDto>>> Handle(ListTrainingPlansQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var plans = await training.PlansAsync(query.CompanyId, query.FiscalYear, cancellationToken).ConfigureAwait(false);
        var delivered = (await training.EventsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(e => e.PlanId is not null && e.DocStatus != DocStatus.Cancelled)
            .GroupBy(e => e.PlanId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        return plans.Select(p => ToDto(p, delivered.GetValueOrDefault(p.Id))).ToList();
    }

    // ------------------------------------------------------------------ events

    public async Task<Result<TrainingEventDto>> Handle(ScheduleTrainingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var ev = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, ev, command.AmendedFromId, AccessibleEventAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        ev.AssignName(await numbers.NextAsync(ev.CompanyId, ev.DocumentType, Pattern, ev.PostingDate, cancellationToken).ConfigureAwait(false));
        ev.CreatedAt = clock.GetUtcNow();
        ev.CreatedBy = currentUser.Username;
        training.Add(ev);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(ev, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TrainingEventDto>> Handle(UpdateTrainingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleEventAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Training", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        if (draft.Participants.Any(p => p.Result != TrainingResult.Pending || p.DaysPresent > 0))
        {
            return Error.Validation($"{draft.Name} already has attendance or results; change its trainees one by one instead.");
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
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

    public async Task<Result<TrainingEventDto>> Handle(DeleteTrainingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleEventAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Training", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The document the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<TrainingEvent>> BuildAsync(ScheduleTrainingCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (command.PlanId is { } planId
            && (await training.GetPlanAsync(planId, cancellationToken).ConfigureAwait(false) is not { } plan || plan.CompanyId != command.CompanyId || plan.Status != TrainingPlanStatus.Approved))
        {
            return Error.Validation("A training is delivered against an approved line of the plan.");
        }

        TrainingEvent ev;
        try
        {
            ev = TrainingEvent.Schedule(command.CompanyId, command.Title, command.Kind, command.PlanId, command.Provider, command.Location, command.StartDate, command.EndDate,
                command.Cost);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var added = await AddAsync(ev, command.EmployeeIds ?? [], command.Departments ?? [], cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        return ev;
    }

    public Task<Result<TrainingEventDto>> Handle(AddTraineesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeEventAsync(command.Id, async ev =>
        {
            var r = await AddAsync(ev, command.EmployeeIds ?? [], [], cancellationToken).ConfigureAwait(false);
            if (r.IsFailure)
            {
                throw new DomainException("hr.training_trainee", r.Error!.Message);
            }
        }, cancellationToken);
    }

    public Task<Result<TrainingEventDto>> Handle(RemoveTraineeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeEventAsync(command.Id, ev => { ev.RemoveParticipant(command.EmployeeId); return Task.CompletedTask; }, cancellationToken);
    }

    public Task<Result<TrainingEventDto>> Handle(RecordTrainingResultCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeEventAsync(command.Id, ev =>
        {
            ev.Record(command.EmployeeId, command.DaysPresent, command.Result, command.Score, command.Certificate);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<Result<TrainingEventDto>> Handle(TrainingEventActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeEventAsync(command.Id, ev =>
        {
            switch (command.Action)
            {
                case "complete": ev.Complete(Today()); break;
                case "cancel":
                    // A training not yet held is still a draft: it is deleted. A completed one recorded in error is cancelled, and amended if need be.
                    if (ev.DocStatus == DocStatus.Draft)
                    {
                        throw new DomainException("hr.training_state", $"{ev.Name} has not been held: delete it instead.");
                    }

                    ev.Cancel();
                    break;
                default: throw new DomainException("hr.training_action", $"Unknown action {command.Action}.");
            }

            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<Result<TrainingEventDto>> Handle(EvaluateTrainingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeEventAsync(command.Id, ev => { ev.Evaluate(command.EmployeeId, command.Rating, command.Comment); return Task.CompletedTask; }, cancellationToken);
    }

    public async Task<Result<TrainingEventDto>> Handle(EvaluateMyTrainingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        var ev = await training.GetEventAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (ev is null || ev.Participants.All(p => p.EmployeeId != employeeId))
        {
            return Error.NotFound("Training", command.Id);
        }

        try
        {
            ev.Evaluate(employeeId, command.Rating, command.Comment);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Stamp(ev, created: false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(ev, employeeId);
    }

    public Task<Result<TrainingEventDto>> Handle(AssessTrainingImpactCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeEventAsync(command.Id, ev =>
        {
            ev.AssessImpact(command.EmployeeId, command.Rating, command.Note, currentUser.Username ?? "unknown");
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<TrainingEventDto>>> Handle(ListTrainingEventsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await training.EventsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(e => ToDto(e, links: links.GetValueOrDefault(e.Id))).ToList();
    }

    public async Task<Result<TrainingEventDto>> Handle(GetTrainingEventQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ev = await training.GetEventAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return ev is null || !await access.CanAccessAsync(ev.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Error.NotFound("Training", query.Id)
            : await ToDtoAsync(ev, cancellationToken).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ commitments

    public async Task<Result<TrainingCommitmentDto>> Handle(ProposeCommitmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var g = command.Guarantor ?? new CommitmentGuarantorDto(string.Empty, null, null, null, null, null, null, null);
        TrainingCommitment commitment;
        try
        {
            commitment = TrainingCommitment.Propose(employee.CompanyId, employee.Id, employee.FullName, command.Program, command.Institution, command.Level, command.StartDate,
                command.EndDate, command.Cost, command.ServiceMonths, new Guarantor(g.FullName ?? string.Empty, Clean(g.Phone, 30), Clean(g.SubCity, 100), Clean(g.Woreda, 30),
                    Clean(g.Kebele, 30), Clean(g.HouseNumber, 30), Clean(g.Workplace, 200), g.MonthlySalary),
                command.Witnesses ?? [], command.EmployeeObligation, command.CompanyObligation);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Stamp(commitment, created: true);
        training.Add(commitment);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(commitment, Today());
    }

    public async Task<Result<TrainingCommitmentDto>> Handle(CommitmentActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var commitment = await training.GetCommitmentAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (commitment is null || !await access.CanAccessAsync(commitment.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Training commitment", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case "approve": commitment.Approve(currentUser.Username ?? "unknown"); break;
                case "reject": commitment.Reject(currentUser.Username ?? "unknown", command.Reason ?? string.Empty); break;
                default: return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Stamp(commitment, created: false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(commitment, Today());
    }

    public async Task<Result<IReadOnlyList<TrainingCommitmentDto>>> Handle(ListCommitmentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = Today();
        return (await training.CommitmentsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(c => ToDto(c, today)).ToList();
    }

    public async Task<Result<TrainingCommitmentDto>> Handle(GetCommitmentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var c = await training.GetCommitmentAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return c is null || !await access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false) ? Error.NotFound("Training commitment", query.Id) : ToDto(c, Today());
    }

    public async Task<Result<EmployeeTrainingDto>> Handle(EmployeeTrainingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var employee = await employees.GetAsync(query.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", query.EmployeeId);
        }

        return await HistoryAsync(employee.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeTrainingDto>> Handle(MyTrainingQuery query, CancellationToken cancellationToken)
    {
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        return await HistoryAsync(employeeId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<EmployeeTrainingDto> HistoryAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        var today = Today();
        var events = (await training.EventsOfEmployeeAsync(employeeId, cancellationToken).ConfigureAwait(false)).Where(e => e.DocStatus != DocStatus.Cancelled)
            .OrderByDescending(e => e.StartDate).Select(e => ToDto(e, employeeId)).ToList();
        var commitments = (await training.CommitmentsOfEmployeeAsync(employeeId, cancellationToken).ConfigureAwait(false)).Select(c => ToDto(c, today)).ToList();
        return new EmployeeTrainingDto(events, commitments, commitments.Sum(c => c.OutstandingToday));
    }

    private async Task<Result> AddAsync(TrainingEvent ev, IReadOnlyList<Guid> employeeIds, IReadOnlyList<string> departments, CancellationToken cancellationToken)
    {
        var inForce = (await jobs.InForceAsync(ev.CompanyId, Today(), cancellationToken).ConfigureAwait(false)).ToDictionary(j => j.EmployeeId, j => j.Department);
        var staff = (await employeeList.ListAsync(ev.CompanyId, cancellationToken).ConfigureAwait(false)).Where(e => e.Status == "Active").ToDictionary(e => e.Id);
        var ids = employeeIds.Concat(inForce.Where(j => departments.Contains(j.Value, StringComparer.OrdinalIgnoreCase)).Select(j => j.Key)).Distinct();
        try
        {
            foreach (var id in ids)
            {
                if (!staff.TryGetValue(id, out var e))
                {
                    return Result.Failure(Error.Validation("Only active employees of the company are trained."));
                }

                ev.AddParticipant(e.Id, e.FullName, inForce.GetValueOrDefault(e.Id));
            }
        }
        catch (DomainException ex)
        {
            return Result.Failure(Error.Validation(ex.Message));
        }

        return Result.Success();
    }

    private async Task<Result<TrainingEventDto>> ChangeEventAsync(Guid id, Func<TrainingEvent, Task> change, CancellationToken cancellationToken)
    {
        var ev = await training.GetEventAsync(id, cancellationToken).ConfigureAwait(false);
        if (ev is null || !await access.CanAccessAsync(ev.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Training", id);
        }

        try
        {
            await change(ev).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Stamp(ev, created: false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(ev);
    }

    private void Stamp(Entity entity, bool created)
    {
        if (created)
        {
            entity.CreatedAt = clock.GetUtcNow();
            entity.CreatedBy = currentUser.Username;
        }
        else
        {
            entity.ModifiedAt = clock.GetUtcNow();
            entity.ModifiedBy = currentUser.Username;
        }
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    private static TrainingPlanDto ToDto(TrainingPlan p, List<TrainingEvent>? delivered = null) => new(p.Id, p.CompanyId, p.FiscalYear, p.Subject, p.Kind.ToString(),
        p.Provider, p.Location, p.Priority.ToString(), p.SkillGap, p.ExpectedOutcome, p.PlannedCost, p.FemaleTrainees, p.MaleTrainees, p.Months, p.Departments, p.Status.ToString(),
        p.ApprovedBy, delivered?.Count ?? 0, delivered?.Sum(e => e.Participants.Count(x => x.Result != TrainingResult.Absent)) ?? 0, delivered?.Sum(e => e.Cost) ?? 0m);

    /// <param name="only">Show just this participant (an employee's own history).</param>
    private async Task<TrainingEvent?> AccessibleEventAsync(Guid id, CancellationToken cancellationToken)
    {
        var ev = await training.GetEventAsync(id, cancellationToken).ConfigureAwait(false);
        return ev is not null && await access.CanAccessAsync(ev.CompanyId, cancellationToken).ConfigureAwait(false) ? ev : null;
    }

    private async Task<TrainingEventDto> ToDtoAsync(TrainingEvent ev, CancellationToken cancellationToken) =>
        ToDto(ev, links: await DocumentLifecycle.LinksAsync(unitOfWork, ev, cancellationToken).ConfigureAwait(false));

    private static TrainingEventDto ToDto(TrainingEvent e, Guid? only = null, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links = default)
    {
        var people = e.Participants.Where(p => only is null || p.EmployeeId == only).Select(p => new TrainingParticipantDto(p.EmployeeId, p.EmployeeName, p.Department,
            p.DaysPresent, p.Result.ToString(), p.Score, p.Certificate, p.Feedback, p.FeedbackComment, p.Impact, p.ImpactNote, p.ImpactBy)).ToList();
        var rated = e.Participants.Where(p => p.Feedback is not null).ToList();
        var assessed = e.Participants.Where(p => p.Impact is not null).ToList();
        var state = e.DocStatus switch { DocStatus.Submitted => "Completed", DocStatus.Cancelled => "Cancelled", _ => "Scheduled" };
        return new TrainingEventDto(e.Id, e.Name, e.CompanyId, e.Title, e.Kind.ToString(), e.PlanId, e.Provider, e.Location, e.StartDate, e.EndDate, e.Days, e.Cost, state,
            people, e.Participants.Count, e.Participants.Count(p => p.Result == TrainingResult.Passed),
            rated.Count == 0 ? null : Math.Round((decimal)rated.Average(p => p.Feedback!.Value), 1),
            assessed.Count == 0 ? null : Math.Round((decimal)assessed.Average(p => p.Impact!.Value), 1), e.DocStatus.ToString(),
            e.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
    }

    private static TrainingCommitmentDto ToDto(TrainingCommitment c, DateOnly today) => new(c.Id, c.CompanyId, c.EmployeeId, c.EmployeeName, c.Program, c.Institution, c.Level,
        c.StartDate, c.EndDate, c.Cost, c.ServiceMonths, c.ServiceEnds, c.MonthsServed(today), c.Outstanding(today),
        new CommitmentGuarantorDto(c.Guarantor.FullName, c.Guarantor.Phone, c.Guarantor.SubCity, c.Guarantor.Woreda, c.Guarantor.Kebele, c.Guarantor.HouseNumber, c.Guarantor.Workplace,
            c.Guarantor.MonthlySalary),
        c.Witnesses, c.EmployeeObligation, c.CompanyObligation, c.Status.ToString(), c.DecidedBy, c.RejectReason);
}
