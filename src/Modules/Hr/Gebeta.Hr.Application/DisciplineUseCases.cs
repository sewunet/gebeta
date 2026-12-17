using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Discipline;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record DisciplinaryTypeInput(string Name, DisciplinaryKind Kind, int? ValidityMonths, bool IsActive = true);

public sealed record CreateDisciplinaryTypeCommand(Guid CompanyId, DisciplinaryTypeInput Type) : ICommand<DisciplinaryActionTypeDto>;

public sealed record UpdateDisciplinaryTypeCommand(Guid Id, DisciplinaryTypeInput Type) : ICommand<DisciplinaryActionTypeDto>;

public sealed record ListDisciplinaryTypesQuery(Guid CompanyId) : IQuery<IReadOnlyList<DisciplinaryActionTypeDto>>;

/// <param name="Date">The day the measure is decided; today when left out.</param>
public sealed record TakeDisciplinaryActionCommand(Guid EmployeeId, Guid TypeId, DateOnly? Date, DateOnly IncidentDate, DateOnly KnownOn, string Description,
    DateOnly? SuspensionFrom, DateOnly? SuspensionTo) : ICommand<DisciplinaryActionDto>;

public sealed record ListDisciplinaryActionsQuery(Guid CompanyId) : IQuery<IReadOnlyList<DisciplinaryActionDto>>;

/// <param name="Action">submit or cancel.</param>
public sealed record DisciplinaryActionCommand(Guid Id, string Action) : ICommand<DisciplinaryActionDto>;

/// <summary>Disciplinary actions (docs/modules/hr.md): the work rules' measures, and the measures taken, with the time limit on dismissal.</summary>
public sealed class DisciplineHandler(
    IDisciplineRepository discipline,
    IEmployeeDirectory employees,
    IHolidayCalendar holidays,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateDisciplinaryTypeCommand, DisciplinaryActionTypeDto>,
      ICommandHandler<UpdateDisciplinaryTypeCommand, DisciplinaryActionTypeDto>,
      IQueryHandler<ListDisciplinaryTypesQuery, IReadOnlyList<DisciplinaryActionTypeDto>>,
      ICommandHandler<TakeDisciplinaryActionCommand, DisciplinaryActionDto>,
      IQueryHandler<ListDisciplinaryActionsQuery, IReadOnlyList<DisciplinaryActionDto>>,
      ICommandHandler<DisciplinaryActionCommand, DisciplinaryActionDto>
{
    public const string Pattern = "DIS-.FY.-.#####";

    public async Task<Result<DisciplinaryActionTypeDto>> Handle(CreateDisciplinaryTypeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        DisciplinaryActionType type;
        try
        {
            type = DisciplinaryActionType.Create(command.CompanyId, command.Type.Name, command.Type.Kind, command.Type.ValidityMonths);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await discipline.ListTypesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(t => string.Equals(t.Name, type.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"{type.Name} already exists.");
        }

        type.CreatedAt = clock.GetUtcNow();
        type.CreatedBy = currentUser.Username;
        discipline.Add(type);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(type);
    }

    public async Task<Result<DisciplinaryActionTypeDto>> Handle(UpdateDisciplinaryTypeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var type = await discipline.GetTypeAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (type is null || !await access.CanAccessAsync(type.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Disciplinary measure", command.Id);
        }

        try
        {
            type.Update(command.Type.Name, command.Type.Kind, command.Type.ValidityMonths, command.Type.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        type.ModifiedAt = clock.GetUtcNow();
        type.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(type);
    }

    public async Task<Result<IReadOnlyList<DisciplinaryActionTypeDto>>> Handle(ListDisciplinaryTypesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await discipline.ListTypesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<DisciplinaryActionDto>> Handle(TakeDisciplinaryActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var type = await discipline.GetTypeAsync(command.TypeId, cancellationToken).ConfigureAwait(false);
        if (type is null)
        {
            return Error.Validation("Choose a measure of the company's work rules.");
        }

        var date = command.Date ?? Today();
        DisciplinaryAction action;
        try
        {
            // The company's own days off are not working days either when counting the 30 days for a dismissal.
            IReadOnlySet<DateOnly> daysOff = date > command.KnownOn
                ? await holidays.HolidaysAsync(employee.CompanyId, command.KnownOn, date, cancellationToken).ConfigureAwait(false)
                : new HashSet<DateOnly>();
            action = DisciplinaryAction.Take(employee.CompanyId, employee.Id, employee.FullName, type, date, command.IncidentDate, command.KnownOn, command.Description,
                command.SuspensionFrom, command.SuspensionTo, daysOff);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        action.AssignName(await numbers.NextAsync(action.CompanyId, action.DocumentType, Pattern, date, cancellationToken).ConfigureAwait(false));
        action.CreatedAt = clock.GetUtcNow();
        action.CreatedBy = currentUser.Username;
        discipline.Add(action);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(action);
    }

    public async Task<Result<IReadOnlyList<DisciplinaryActionDto>>> Handle(ListDisciplinaryActionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await discipline.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<DisciplinaryActionDto>> Handle(DisciplinaryActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var action = await discipline.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (action is null || !await access.CanAccessAsync(action.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Disciplinary action", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case "submit": action.Submit(); break;
                case "cancel": action.Cancel(); break;
                default: return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        action.ModifiedAt = clock.GetUtcNow();
        action.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(action);
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static DisciplinaryActionTypeDto ToDto(DisciplinaryActionType t) => new(t.Id, t.CompanyId, t.Name, t.Kind.ToString(), t.ValidityMonths, t.IsActive);

    private DisciplinaryActionDto ToDto(DisciplinaryAction a) => new(a.Id, a.Name, a.CompanyId, a.EmployeeId, a.EmployeeName, a.TypeId, a.TypeName, a.Kind.ToString(),
        a.PostingDate, a.IncidentDate, a.KnownOn, a.Description, a.ExpiresOn, a.SuspensionFrom, a.SuspensionTo, a.DocStatus.ToString(),
        a.DocStatus switch
        {
            DocStatus.Draft => "Draft",
            DocStatus.Cancelled => "Cancelled",
            _ => a.IsInForce(Today()) ? "InForce" : "Expired",
        });
}
