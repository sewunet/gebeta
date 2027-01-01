using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Jobs;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record VacancyCriterionInput(string Name, decimal Weight);

/// <param name="Date">The day it is announced; today when left out.</param>
public sealed record AnnounceVacancyCommand(Guid CompanyId, DateOnly? Date, string Designation, string Department, string? Location, Guid? GradeId, int Positions,
    DateOnly ClosingDate, decimal PassMark, string? Requirements, IReadOnlyList<VacancyCriterionInput> Criteria, Guid? AmendedFromId = null) : ICommand<VacancyDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateVacancyCommand(Guid Id, AnnounceVacancyCommand Body) : ICommand<VacancyDto>;

public sealed record DeleteVacancyCommand(Guid Id) : ICommand<VacancyDto>;

public sealed record ListVacanciesQuery(Guid CompanyId) : IQuery<IReadOnlyList<VacancyDto>>;

public sealed record GetVacancyQuery(Guid Id) : IQuery<VacancyDto>;

/// <param name="Action">open, close or cancel.</param>
public sealed record VacancyActionCommand(Guid Id, string Action) : ICommand<VacancyDto>;

public sealed record ApplyForVacancyCommand(Guid Id, Guid EmployeeId) : ICommand<VacancyDto>;

public sealed record ScoreApplicantCommand(Guid Id, Guid EmployeeId, IReadOnlyDictionary<string, decimal> Scores) : ICommand<VacancyDto>;

public sealed record RejectApplicantCommand(Guid Id, Guid EmployeeId, string Reason) : ICommand<VacancyDto>;

/// <param name="EffectiveDate">When the winners' promotion takes effect; today when left out.</param>
public sealed record AwardVacancyCommand(Guid Id, DateOnly? EffectiveDate) : ICommand<VacancyDto>;

/// <summary>Self-service: the vacancies open now, and whether I applied.</summary>
public sealed record MyVacanciesQuery : IQuery<IReadOnlyList<VacancyDto>>;

public sealed record ApplyMyselfCommand(Guid Id) : ICommand<VacancyDto>;

/// <summary>Internal vacancies and promotion competitions (docs/modules/hr.md).</summary>
public sealed class VacancyHandler(
    IVacancyRepository vacancies,
    IJobRepository jobs,
    IHrPayScale scale,
    JobHandler promotions,
    IEmployeeDirectory employees,
    ICurrentEmployee me,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<AnnounceVacancyCommand, VacancyDto>,
      ICommandHandler<UpdateVacancyCommand, VacancyDto>,
      ICommandHandler<DeleteVacancyCommand, VacancyDto>,
      IQueryHandler<ListVacanciesQuery, IReadOnlyList<VacancyDto>>,
      IQueryHandler<GetVacancyQuery, VacancyDto>,
      ICommandHandler<VacancyActionCommand, VacancyDto>,
      ICommandHandler<ApplyForVacancyCommand, VacancyDto>,
      ICommandHandler<ScoreApplicantCommand, VacancyDto>,
      ICommandHandler<RejectApplicantCommand, VacancyDto>,
      ICommandHandler<AwardVacancyCommand, VacancyDto>,
      IQueryHandler<MyVacanciesQuery, IReadOnlyList<VacancyDto>>,
      ICommandHandler<ApplyMyselfCommand, VacancyDto>
{
    public const string Pattern = "VAC-.FY.-.#####";

    public async Task<Result<VacancyDto>> Handle(AnnounceVacancyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var vacancy = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, vacancy, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        vacancy.AssignName(await numbers.NextAsync(vacancy.CompanyId, vacancy.DocumentType, Pattern, vacancy.PostingDate, cancellationToken).ConfigureAwait(false));
        vacancy.CreatedAt = clock.GetUtcNow();
        vacancy.CreatedBy = currentUser.Username;
        vacancies.Add(vacancy);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(vacancy, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VacancyDto>> Handle(UpdateVacancyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Vacancy", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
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

    public async Task<Result<VacancyDto>> Handle(DeleteVacancyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Vacancy", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The document the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<InternalVacancy>> BuildAsync(AnnounceVacancyCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        Payroll.Contracts.PayGradeInfo? grade = null;
        if (command.GradeId is { } gradeId)
        {
            grade = (await scale.GradesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(g => g.Id == gradeId);
            if (grade is null)
            {
                return Error.Validation("Choose an active grade of the salary scale.");
            }
        }

        var location = await promotions.LocationAsync(command.CompanyId, command.Location, cancellationToken).ConfigureAwait(false);
        if (location.IsFailure)
        {
            return location.Error!;
        }

        var date = command.Date ?? Today();
        InternalVacancy vacancy;
        try
        {
            vacancy = InternalVacancy.Announce(command.CompanyId, date, command.Designation ?? string.Empty, command.Department ?? string.Empty, location.Value, grade?.Id,
                grade?.Code, grade?.Rank ?? 0, command.Positions, command.ClosingDate, command.PassMark, command.Requirements,
                (command.Criteria ?? []).Select(c => new VacancyCriterion(c.Name, c.Weight)).ToList());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return vacancy;
    }

    public async Task<Result<IReadOnlyList<VacancyDto>>> Handle(ListVacanciesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await vacancies.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(v => ToDto(v, null, links.GetValueOrDefault(v.Id))).ToList();
    }

    public async Task<Result<VacancyDto>> Handle(GetVacancyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var vacancy = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return vacancy is null ? Error.NotFound("Vacancy", query.Id) : await ToDtoAsync(vacancy, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VacancyDto>> Handle(VacancyActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, v =>
        {
            switch (command.Action)
            {
                case "open": v.Open(); break;
                case "close": v.Close(); break;
                case "cancel": v.Withdraw(); break;
                default: throw new DomainException("hr.vacancy_action", $"Unknown action {command.Action}.");
            }

            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VacancyDto>> Handle(ApplyForVacancyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, v => ApplyAsync(v, command.EmployeeId, false, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<VacancyDto>> Handle(ScoreApplicantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, v => { v.Score(command.EmployeeId, command.Scores ?? new Dictionary<string, decimal>()); return Task.CompletedTask; }, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Result<VacancyDto>> Handle(RejectApplicantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, v => { v.Reject(command.EmployeeId, command.Reason ?? string.Empty); return Task.CompletedTask; }, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Result<VacancyDto>> Handle(AwardVacancyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var vacancy = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (vacancy is null)
        {
            return Error.NotFound("Vacancy", command.Id);
        }

        IReadOnlyList<VacancyApplicant> winners;
        try
        {
            winners = vacancy.Award();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        // The winners' promotion, prepared as a draft for HR to approve (step 105): the vacancy's job and grade, pay never lower.
        var promotion = await promotions.Handle(new CreateJobChangeCommand(vacancy.CompanyId, JobChangeKind.Promotion, command.EffectiveDate ?? Today(),
            $"Selected in internal vacancy {vacancy.Name} for {vacancy.Designation}", winners.Select(w => w.EmployeeId).ToList(), vacancy.Designation, vacancy.Department,
            vacancy.Location, vacancy.GradeId, null, null), cancellationToken).ConfigureAwait(false);
        if (promotion.IsFailure)
        {
            return promotion.Error!;
        }

        vacancy.LinkPromotion(promotion.Value.Id, promotion.Value.Number ?? string.Empty);
        vacancy.ModifiedAt = clock.GetUtcNow();
        vacancy.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(vacancy, null);
    }

    public async Task<Result<IReadOnlyList<VacancyDto>>> Handle(MyVacanciesQuery query, CancellationToken cancellationToken)
    {
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId
            || await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false) is not { } employee)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        return (await vacancies.ListAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
            .Where(v => v.State == VacancyState.Open || v.Applicants.Any(a => a.EmployeeId == employeeId)).Select(v => ToDto(v, employeeId)).ToList();
    }

    public async Task<Result<VacancyDto>> Handle(ApplyMyselfCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        // Locked, so employees applying at the same moment wait for each other and every application is kept.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var vacancy = await vacancies.GetForUpdateAsync(command.Id, cancellationToken).ConfigureAwait(false);
        var employee = await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false);
        if (vacancy is null || employee is null || vacancy.CompanyId != employee.CompanyId)
        {
            return Error.NotFound("Vacancy", command.Id);
        }

        try
        {
            await ApplyAsync(vacancy, employeeId, true, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        vacancy.ModifiedAt = clock.GetUtcNow();
        vacancy.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(vacancy, employeeId);
    }

    private async Task ApplyAsync(InternalVacancy vacancy, Guid employeeId, bool self, CancellationToken cancellationToken)
    {
        var employee = await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || employee.CompanyId != vacancy.CompanyId || employee.Status == "Left")
        {
            throw new DomainException("hr.vacancy_employee", "Only a current employee of the company applies for an internal vacancy.");
        }

        var today = Today();
        var job = (await jobs.InForceAsync(vacancy.CompanyId, today, cancellationToken).ConfigureAwait(false)).FirstOrDefault(j => j.EmployeeId == employeeId);
        var pay = await scale.PlacementAsync(employeeId, today, cancellationToken).ConfigureAwait(false);
        int? rank = pay?.GradeId is { } g
            ? (await scale.GradesAsync(vacancy.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(x => x.Id == g)?.Rank
            : null;
        vacancy.Apply(employee.Id, employee.FullName, employee.DateOfJoining, job?.Designation, job?.Department, pay?.GradeCode, rank, today, self);
    }

    /// <summary>Changes the vacancy under a row lock, so applications, scores and its opening or closing at the same moment never write over each other.</summary>
    private async Task<Result<VacancyDto>> ChangeAsync(Guid id, Func<InternalVacancy, Task> change, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var vacancy = await vacancies.GetForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
        if (vacancy is null || !await access.CanAccessAsync(vacancy.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Vacancy", id);
        }

        try
        {
            await change(vacancy).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        vacancy.ModifiedAt = clock.GetUtcNow();
        vacancy.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(vacancy, null);
    }

    private async Task<InternalVacancy?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var vacancy = await vacancies.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return vacancy is not null && await access.CanAccessAsync(vacancy.CompanyId, cancellationToken).ConfigureAwait(false) ? vacancy : null;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    /// <param name="viewer">In self-service, only the viewer's own application is shown (not the others' scores).</param>
    private async Task<VacancyDto> ToDtoAsync(InternalVacancy vacancy, CancellationToken cancellationToken) =>
        ToDto(vacancy, null, await DocumentLifecycle.LinksAsync(unitOfWork, vacancy, cancellationToken).ConfigureAwait(false));

    private static VacancyDto ToDto(InternalVacancy v, Guid? viewer, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links = default) => new(v.Id, v.Name, v.CompanyId, v.PostingDate, v.Designation, v.Department, v.Location, v.GradeId,
        v.GradeCode, v.Positions, v.ClosingDate, v.PassMark, v.Requirements, v.State.ToString(), v.Criteria.Select(c => new VacancyCriterionDto(c.Name, c.Weight)).ToList(),
        v.Ranking().Where(r => viewer is null || r.Applicant.EmployeeId == viewer).Select(r => new VacancyApplicantDto(r.Applicant.EmployeeId, r.Applicant.EmployeeName,
            r.Applicant.CurrentDesignation, r.Applicant.CurrentDepartment, r.Applicant.CurrentGradeCode, r.Applicant.AppliedOn, viewer is null ? r.Applicant.Scores : new Dictionary<string, decimal>(),
            r.Applicant.Scored(v.Criteria) && viewer is null ? r.Applicant.Total : null, viewer is null ? r.Rank : null, r.Applicant.Status.ToString(),
            viewer is null ? r.Applicant.RejectReason : null, r.Applicant.SelfApplied)).ToList(),
        v.Applicants.Count, v.PromotionId, v.PromotionNumber, v.DocStatus.ToString(), v.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
}
