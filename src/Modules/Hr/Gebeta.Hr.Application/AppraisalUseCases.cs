using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Performance;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record AppraisalTemplateInput(string Name, IReadOnlyList<AppraisalCriterionDto> Criteria, bool IsActive = true);

public sealed record CreateAppraisalTemplateCommand(Guid CompanyId, AppraisalTemplateInput Template) : ICommand<AppraisalTemplateDto>;

public sealed record UpdateAppraisalTemplateCommand(Guid Id, AppraisalTemplateInput Template) : ICommand<AppraisalTemplateDto>;

public sealed record ListAppraisalTemplatesQuery(Guid CompanyId) : IQuery<IReadOnlyList<AppraisalTemplateDto>>;

public sealed record CreateImprovementAreaCommand(Guid CompanyId, string Name) : ICommand<ImprovementAreaDto>;

public sealed record ListImprovementAreasQuery(Guid CompanyId) : IQuery<IReadOnlyList<ImprovementAreaDto>>;

/// <param name="Reviewer">The username of the employee's manager who reviews; none: anyone allowed to review.</param>
public sealed record OpenAppraisalCommand(Guid EmployeeId, Guid TemplateId, DateOnly PeriodFrom, DateOnly PeriodTo, string? Reviewer, Guid? AmendedFromId = null)
    : ICommand<AppraisalDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateAppraisalCommand(Guid Id, OpenAppraisalCommand Body) : ICommand<AppraisalDto>;

public sealed record DeleteAppraisalCommand(Guid Id) : ICommand<AppraisalDto>;

public sealed record ListAppraisalsQuery(Guid CompanyId) : IQuery<IReadOnlyList<AppraisalDto>>;

public sealed record GetAppraisalQuery(Guid Id) : IQuery<AppraisalDto>;

/// <summary>The self assessment, entered by HR for the employee.</summary>
public sealed record AssessSelfCommand(Guid Id, IReadOnlyDictionary<string, decimal> Scores, string? Reflection) : ICommand<AppraisalDto>;

public sealed record ReviewAppraisalCommand(Guid Id, IReadOnlyDictionary<string, decimal> Scores, IReadOnlyList<string>? ImprovementAreas, string? Comment)
    : ICommand<AppraisalDto>;

public sealed record CancelAppraisalCommand(Guid Id) : ICommand<AppraisalDto>;

/// <summary>Self-service: the signed-in employee's appraisals.</summary>
public sealed record MyAppraisalsQuery : IQuery<IReadOnlyList<AppraisalDto>>;

/// <summary>Self-service: the signed-in employee assesses themselves on one of their open appraisals.</summary>
public sealed record AssessMyselfCommand(Guid Id, IReadOnlyDictionary<string, decimal> Scores, string? Reflection) : ICommand<AppraisalDto>;

/// <summary>Performance appraisals (docs/modules/hr.md): weighted templates, the employee's self assessment, the reviewer's review and areas of improvement.</summary>
public sealed class AppraisalHandler(
    IAppraisalRepository appraisals,
    IEmployeeDirectory employees,
    ICurrentEmployee me,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateAppraisalTemplateCommand, AppraisalTemplateDto>,
      ICommandHandler<UpdateAppraisalTemplateCommand, AppraisalTemplateDto>,
      IQueryHandler<ListAppraisalTemplatesQuery, IReadOnlyList<AppraisalTemplateDto>>,
      ICommandHandler<CreateImprovementAreaCommand, ImprovementAreaDto>,
      IQueryHandler<ListImprovementAreasQuery, IReadOnlyList<ImprovementAreaDto>>,
      ICommandHandler<OpenAppraisalCommand, AppraisalDto>,
      IQueryHandler<ListAppraisalsQuery, IReadOnlyList<AppraisalDto>>,
      IQueryHandler<GetAppraisalQuery, AppraisalDto>,
      ICommandHandler<AssessSelfCommand, AppraisalDto>,
      ICommandHandler<ReviewAppraisalCommand, AppraisalDto>,
      ICommandHandler<CancelAppraisalCommand, AppraisalDto>,
      ICommandHandler<UpdateAppraisalCommand, AppraisalDto>,
      ICommandHandler<DeleteAppraisalCommand, AppraisalDto>,
      IQueryHandler<MyAppraisalsQuery, IReadOnlyList<AppraisalDto>>,
      ICommandHandler<AssessMyselfCommand, AppraisalDto>
{
    public const string Pattern = "APR-.FY.-.#####";

    public async Task<Result<AppraisalTemplateDto>> Handle(CreateAppraisalTemplateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        AppraisalTemplate template;
        try
        {
            template = AppraisalTemplate.Create(command.CompanyId, command.Template.Name, Criteria(command.Template));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        template.CreatedAt = clock.GetUtcNow();
        template.CreatedBy = currentUser.Username;
        appraisals.Add(template);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(template);
    }

    public async Task<Result<AppraisalTemplateDto>> Handle(UpdateAppraisalTemplateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var template = await appraisals.GetTemplateAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (template is null || !await access.CanAccessAsync(template.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Appraisal template", command.Id);
        }

        try
        {
            template.Update(command.Template.Name, Criteria(command.Template), command.Template.IsActive); // appraisals already open keep their criteria
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        template.ModifiedAt = clock.GetUtcNow();
        template.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(template);
    }

    public async Task<Result<IReadOnlyList<AppraisalTemplateDto>>> Handle(ListAppraisalTemplatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)
            ? (await appraisals.ListTemplatesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList()
            : Error.NotFound("Company", query.CompanyId);
    }

    public async Task<Result<ImprovementAreaDto>> Handle(CreateImprovementAreaCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        ImprovementArea area;
        try
        {
            area = ImprovementArea.Create(command.CompanyId, command.Name);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await appraisals.ListAreasAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(a => string.Equals(a.Name, area.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"{area.Name} is already on the list.");
        }

        area.CreatedAt = clock.GetUtcNow();
        area.CreatedBy = currentUser.Username;
        appraisals.Add(area);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ImprovementAreaDto(area.Id, area.Name);
    }

    public async Task<Result<IReadOnlyList<ImprovementAreaDto>>> Handle(ListImprovementAreasQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)
            ? (await appraisals.ListAreasAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(a => new ImprovementAreaDto(a.Id, a.Name)).ToList()
            : Error.NotFound("Company", query.CompanyId);
    }

    public async Task<Result<AppraisalDto>> Handle(OpenAppraisalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var appraisal = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, appraisal, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        appraisal.AssignName(await numbers.NextAsync(appraisal.CompanyId, appraisal.DocumentType, Pattern, command.PeriodTo, cancellationToken).ConfigureAwait(false));
        appraisal.CreatedAt = clock.GetUtcNow();
        appraisal.CreatedBy = currentUser.Username;
        appraisals.Add(appraisal);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(appraisal, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AppraisalDto>> Handle(UpdateAppraisalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Appraisal", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, draft.CompanyId) is { } refused)
        {
            return refused;
        }

        if (draft.SelfAssessedAt is not null)
        {
            return Error.Validation($"{draft.Name} already has {draft.EmployeeName}'s self assessment; delete it and open another to change the template or period.");
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken, draft.Id).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (built.Value.CompanyId != draft.CompanyId)
        {
            return Error.Validation($"A {draft.DocumentType} stays with its company.");
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AppraisalDto>> Handle(DeleteAppraisalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Appraisal", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The appraisal the form opens, checked, not yet numbered or saved. <paramref name="replacing"/> is the draft being edited, which does not overlap itself.</summary>
    private async Task<Result<Appraisal>> BuildAsync(OpenAppraisalCommand command, CancellationToken cancellationToken, Guid? replacing = null)
    {
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var template = await appraisals.GetTemplateAsync(command.TemplateId, cancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Error.Validation("Choose an appraisal template of this company.");
        }

        var overlapping = (await appraisals.ForEmployeeAsync(employee.Id, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(a => a.DocStatus != DocStatus.Cancelled && a.Id != replacing && a.PeriodFrom <= command.PeriodTo && a.PeriodTo >= command.PeriodFrom);
        if (overlapping is not null)
        {
            return Error.Conflict($"{employee.FullName} already has {overlapping.Name} for {overlapping.PeriodFrom:yyyy-MM-dd} to {overlapping.PeriodTo:yyyy-MM-dd}.");
        }

        Appraisal appraisal;
        try
        {
            appraisal = Appraisal.Open(employee.CompanyId, employee.Id, employee.FullName, template, Today(), command.PeriodFrom, command.PeriodTo, command.Reviewer);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return appraisal;
    }

    public async Task<Result<IReadOnlyList<AppraisalDto>>> Handle(ListAppraisalsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await appraisals.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(a => ToDto(a, links.GetValueOrDefault(a.Id))).ToList();
    }

    public async Task<Result<AppraisalDto>> Handle(GetAppraisalQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } appraisal
            ? await ToDtoAsync(appraisal, cancellationToken).ConfigureAwait(false)
            : Error.NotFound("Appraisal", query.Id);
    }

    public async Task<Result<AppraisalDto>> Handle(AssessSelfCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false), command.Id,
            a => a.AssessSelf(command.Scores ?? new Dictionary<string, decimal>(), command.Reflection, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AppraisalDto>> Handle(ReviewAppraisalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var appraisal = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (appraisal is not null && await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) == appraisal.EmployeeId)
        {
            return Error.Validation("Nobody reviews their own appraisal.");
        }

        return await ChangeAsync(appraisal, command.Id, a => a.Review(command.Scores ?? new Dictionary<string, decimal>(), command.ImprovementAreas ?? [], command.Comment,
            currentUser.Username ?? "unknown", clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AppraisalDto>> Handle(CancelAppraisalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false), command.Id, a => a.Cancel(), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<AppraisalDto>>> Handle(MyAppraisalsQuery query, CancellationToken cancellationToken)
    {
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId)
        {
            return HrSelfServiceHandler.NotAnEmployee;
        }

        return (await appraisals.ForEmployeeAsync(employeeId, cancellationToken).ConfigureAwait(false))
            .Where(a => a.DocStatus != DocStatus.Cancelled).Select(ToDto).ToList();
    }

    public async Task<Result<AppraisalDto>> Handle(AssessMyselfCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId)
        {
            return HrSelfServiceHandler.NotAnEmployee;
        }

        // Only the employee's own appraisal: someone else's is reported as not found.
        var appraisal = await appraisals.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(appraisal?.EmployeeId == employeeId ? appraisal : null, command.Id,
            a => a.AssessSelf(command.Scores ?? new Dictionary<string, decimal>(), command.Reflection, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<AppraisalDto>> ChangeAsync(Appraisal? appraisal, Guid id, Action<Appraisal> change, CancellationToken cancellationToken)
    {
        if (appraisal is null)
        {
            return Error.NotFound("Appraisal", id);
        }

        try
        {
            change(appraisal);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        appraisal.ModifiedAt = clock.GetUtcNow();
        appraisal.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(appraisal);
    }

    private async Task<Appraisal?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var appraisal = await appraisals.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return appraisal is not null && await access.CanAccessAsync(appraisal.CompanyId, cancellationToken).ConfigureAwait(false) ? appraisal : null;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static List<AppraisalCriterion> Criteria(AppraisalTemplateInput input) =>
        (input.Criteria ?? []).Select(c => new AppraisalCriterion(c.Name, c.Weight)).ToList();

    private static AppraisalTemplateDto ToDto(AppraisalTemplate t) =>
        new(t.Id, t.CompanyId, t.Name, t.Criteria.Select(c => new AppraisalCriterionDto(c.Name, c.Weight)).ToList(), t.IsActive);

    private async Task<AppraisalDto> ToDtoAsync(Appraisal appraisal, CancellationToken cancellationToken) =>
        ToDto(appraisal, await DocumentLifecycle.LinksAsync(unitOfWork, appraisal, cancellationToken).ConfigureAwait(false));

    private static AppraisalDto ToDto(Appraisal a) => ToDto(a, default);

    private static AppraisalDto ToDto(Appraisal a, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links) => new(a.Id, a.Name, a.CompanyId, a.EmployeeId, a.EmployeeName, a.TemplateName, a.PeriodFrom, a.PeriodTo, a.Reviewer,
        a.Scores.Select(s => new CriterionScoreDto(s.Name, s.Weight, s.Self, s.Reviewer)).ToList(), a.SelfTotal, a.Total, a.Total is { } total ? Appraisal.RatingOf(total) : null,
        a.Reflection, a.SelfAssessedAt, a.ImprovementAreas, a.ReviewerComment, a.ReviewedBy, a.ReviewedAt, a.DocStatus.ToString(),
        a.DocStatus switch
        {
            DocStatus.Cancelled => "Cancelled",
            DocStatus.Submitted => "Reviewed",
            _ when a.SelfAssessedAt is not null => "SelfAssessed",
            _ => "Open",
        }, a.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
}
