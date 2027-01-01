using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Guarantees;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record CollateralTypeInput(string Name, bool IsActive = true);

public sealed record CreateCollateralTypeCommand(Guid CompanyId, CollateralTypeInput Type) : ICommand<CollateralTypeDto>;

public sealed record UpdateCollateralTypeCommand(Guid Id, CollateralTypeInput Type) : ICommand<CollateralTypeDto>;

public sealed record ListCollateralTypesQuery(Guid CompanyId) : IQuery<IReadOnlyList<CollateralTypeDto>>;

public sealed record GuarantorInput(string FullName, DateOnly DateOfBirth, string? SubCity, string? Woreda, string? Kebele, string? HouseNumber, string? Phone,
    string? PlaceOfWork, decimal? MonthlyIncome);

/// <param name="Date">The day of the guarantee; today when left out.</param>
public sealed record GuaranteeWitnessInput(Guid EmployeeId, DateOnly? Date);

/// <summary>
/// Records a guarantee as a draft. <paramref name="Kind"/> ForOthers needs <paramref name="Beneficiary"/> and <paramref name="GuaranteedPerson"/>;
/// OfEmployee needs <paramref name="Guarantor"/>, and may have collateral and witnesses.
/// </summary>
/// <param name="Date">The day of the guarantee; today when left out.</param>
public sealed record RecordGuaranteeCommand(Guid EmployeeId, GuaranteeKind Kind, DateOnly? Date, string? Beneficiary, string? BeneficiaryAddress,
    string? GuaranteedPerson, decimal? Amount, GuarantorInput? Guarantor, Guid? CollateralTypeId, decimal? CollateralValue, string? CollateralDescription,
    IReadOnlyList<GuaranteeWitnessInput>? Witnesses, string? Remark, Guid? AmendedFromId = null) : ICommand<EmployeeGuaranteeDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateGuaranteeCommand(Guid Id, RecordGuaranteeCommand Body) : ICommand<EmployeeGuaranteeDto>;

public sealed record DeleteGuaranteeCommand(Guid Id) : ICommand<EmployeeGuaranteeDto>;

public sealed record ListGuaranteesQuery(Guid CompanyId, Guid? EmployeeId = null) : IQuery<IReadOnlyList<EmployeeGuaranteeDto>>;

/// <param name="Action">submit or cancel.</param>
public sealed record GuaranteeActionCommand(Guid Id, string Action) : ICommand<EmployeeGuaranteeDto>;

/// <param name="Date">The day it ends; today when left out.</param>
public sealed record ReleaseGuaranteeCommand(Guid Id, DateOnly? Date, string Reason) : ICommand<EmployeeGuaranteeDto>;

/// <summary>Employee guarantees (docs/modules/hr.md): guarantees employees give for others, and guarantors standing for employees who handle cash or goods.</summary>
public sealed class GuaranteeHandler(
    IGuaranteeRepository guarantees,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateCollateralTypeCommand, CollateralTypeDto>,
      ICommandHandler<UpdateCollateralTypeCommand, CollateralTypeDto>,
      IQueryHandler<ListCollateralTypesQuery, IReadOnlyList<CollateralTypeDto>>,
      ICommandHandler<RecordGuaranteeCommand, EmployeeGuaranteeDto>,
      ICommandHandler<UpdateGuaranteeCommand, EmployeeGuaranteeDto>,
      ICommandHandler<DeleteGuaranteeCommand, EmployeeGuaranteeDto>,
      IQueryHandler<ListGuaranteesQuery, IReadOnlyList<EmployeeGuaranteeDto>>,
      ICommandHandler<GuaranteeActionCommand, EmployeeGuaranteeDto>,
      ICommandHandler<ReleaseGuaranteeCommand, EmployeeGuaranteeDto>
{
    public const string Pattern = "GUA-.FY.-.#####";

    public async Task<Result<CollateralTypeDto>> Handle(CreateCollateralTypeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        CollateralType type;
        try
        {
            type = CollateralType.Create(command.CompanyId, command.Type.Name);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await guarantees.ListCollateralTypesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
            .Any(t => string.Equals(t.Name, type.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"{type.Name} already exists.");
        }

        type.CreatedAt = clock.GetUtcNow();
        type.CreatedBy = currentUser.Username;
        guarantees.Add(type);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(type);
    }

    public async Task<Result<CollateralTypeDto>> Handle(UpdateCollateralTypeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var type = await guarantees.GetCollateralTypeAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (type is null || !await access.CanAccessAsync(type.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Collateral type", command.Id);
        }

        try
        {
            type.Update(command.Type.Name, command.Type.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await guarantees.ListCollateralTypesAsync(type.CompanyId, cancellationToken).ConfigureAwait(false))
            .Any(t => t.Id != type.Id && string.Equals(t.Name, type.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"{type.Name} already exists.");
        }

        type.ModifiedAt = clock.GetUtcNow();
        type.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(type);
    }

    public async Task<Result<IReadOnlyList<CollateralTypeDto>>> Handle(ListCollateralTypesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await guarantees.ListCollateralTypesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<EmployeeGuaranteeDto>> Handle(RecordGuaranteeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var guarantee = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, guarantee, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        guarantee.AssignName(await numbers.NextAsync(guarantee.CompanyId, guarantee.DocumentType, Pattern, guarantee.PostingDate, cancellationToken).ConfigureAwait(false));
        guarantee.CreatedAt = clock.GetUtcNow();
        guarantee.CreatedBy = currentUser.Username;
        guarantees.Add(guarantee);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(guarantee, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeGuaranteeDto>> Handle(UpdateGuaranteeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Guarantee", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, draft.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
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

    public async Task<Result<EmployeeGuaranteeDto>> Handle(DeleteGuaranteeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Guarantee", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The guarantee the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<EmployeeGuarantee>> BuildAsync(RecordGuaranteeCommand command, CancellationToken cancellationToken)
    {
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var date = command.Date ?? Today();
        EmployeeGuarantee guarantee;
        try
        {
            if (command.Kind == GuaranteeKind.ForOthers)
            {
                if (command.Guarantor is not null || command.CollateralTypeId is not null || command.Witnesses is { Count: > 0 })
                {
                    return Error.Validation("A guarantee the employee gives for someone else has no guarantor, collateral or witnesses.");
                }

                guarantee = EmployeeGuarantee.ForOthers(employee.CompanyId, employee.Id, employee.FullName, date, command.Beneficiary ?? string.Empty,
                    command.BeneficiaryAddress, command.GuaranteedPerson ?? string.Empty, command.Amount, command.Remark);
            }
            else
            {
                if (command.Guarantor is not { } g)
                {
                    return Error.Validation("Give the guarantor who stands for the employee.");
                }

                if (!string.IsNullOrWhiteSpace(command.Beneficiary) || !string.IsNullOrWhiteSpace(command.GuaranteedPerson) || command.Amount is not null)
                {
                    return Error.Validation("A guarantor standing for the employee has no beneficiary, guaranteed person or amount.");
                }

                CollateralType? collateral = null;
                if (command.CollateralTypeId is { } collateralId)
                {
                    collateral = await guarantees.GetCollateralTypeAsync(collateralId, cancellationToken).ConfigureAwait(false);
                    if (collateral is null)
                    {
                        return Error.Validation("Choose one of the company's collateral types.");
                    }
                }

                var witnesses = new List<GuaranteeWitness>();
                foreach (var w in command.Witnesses ?? [])
                {
                    var witness = await employees.GetAsync(w.EmployeeId, cancellationToken).ConfigureAwait(false);
                    if (witness is null || witness.CompanyId != employee.CompanyId)
                    {
                        return Error.Validation("Each witness is an employee of the same company.");
                    }

                    witnesses.Add(new GuaranteeWitness(witness.Id, witness.FullName, w.Date ?? date));
                }

                guarantee = EmployeeGuarantee.OfEmployee(employee.CompanyId, employee.Id, employee.FullName, date,
                    new Guarantor(g.FullName, g.DateOfBirth, g.SubCity, g.Woreda, g.Kebele, g.HouseNumber, g.Phone, g.PlaceOfWork, g.MonthlyIncome),
                    collateral, command.CollateralValue, command.CollateralDescription, witnesses, command.Remark);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return guarantee;
    }

    public async Task<Result<IReadOnlyList<EmployeeGuaranteeDto>>> Handle(ListGuaranteesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = (await guarantees.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(g => query.EmployeeId is null || g.EmployeeId == query.EmployeeId).ToList();
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(g => ToDto(g, links.GetValueOrDefault(g.Id))).ToList();
    }

    public async Task<Result<EmployeeGuaranteeDto>> Handle(GuaranteeActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var guarantee = await guarantees.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (guarantee is null || !await access.CanAccessAsync(guarantee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee guarantee", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case "submit":
                    if (guarantee.Kind == GuaranteeKind.ForOthers)
                    {
                        var active = (await guarantees.ActiveOfEmployeeAsync(guarantee.EmployeeId, cancellationToken).ConfigureAwait(false))
                            .Where(g => g.Kind == GuaranteeKind.ForOthers).ToList();
                        if (active.Count >= EmployeeGuarantee.MaxActiveForOthers)
                        {
                            return Error.Validation($"{guarantee.EmployeeName} already stands as guarantor {active.Count} times ({string.Join(", ", active.Select(g => g.Name))}); "
                                + $"at most {EmployeeGuarantee.MaxActiveForOthers} at a time. Release one first.");
                        }
                    }

                    guarantee.Submit();
                    break;
                case "cancel":
                    guarantee.Cancel();
                    break;
                default:
                    return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        guarantee.ModifiedAt = clock.GetUtcNow();
        guarantee.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(guarantee, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeGuaranteeDto>> Handle(ReleaseGuaranteeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var guarantee = await guarantees.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (guarantee is null || !await access.CanAccessAsync(guarantee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee guarantee", command.Id);
        }

        try
        {
            guarantee.Release(command.Date ?? Today(), command.Reason ?? string.Empty, currentUser.Username ?? "unknown");
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        guarantee.ModifiedAt = clock.GetUtcNow();
        guarantee.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(guarantee, cancellationToken).ConfigureAwait(false);
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static CollateralTypeDto ToDto(CollateralType t) => new(t.Id, t.CompanyId, t.Name, t.IsActive);

    private async Task<EmployeeGuarantee?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var guarantee = await guarantees.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return guarantee is not null && await access.CanAccessAsync(guarantee.CompanyId, cancellationToken).ConfigureAwait(false) ? guarantee : null;
    }

    private async Task<EmployeeGuaranteeDto> ToDtoAsync(EmployeeGuarantee guarantee, CancellationToken cancellationToken) =>
        ToDto(guarantee, await DocumentLifecycle.LinksAsync(unitOfWork, guarantee, cancellationToken).ConfigureAwait(false));

    internal static EmployeeGuaranteeDto ToDto(EmployeeGuarantee g) => ToDto(g, default);

    internal static EmployeeGuaranteeDto ToDto(EmployeeGuarantee g, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links) => new(g.Id, g.Name, g.CompanyId, g.Kind.ToString(), g.EmployeeId, g.EmployeeName, g.PostingDate,
        g.Beneficiary, g.BeneficiaryAddress, g.GuaranteedPerson, g.Amount,
        g.Guarantor is { } p ? new GuarantorDto(p.FullName, p.DateOfBirth, p.SubCity, p.Woreda, p.Kebele, p.HouseNumber, p.Phone, p.PlaceOfWork, p.MonthlyIncome) : null,
        g.CollateralTypeId, g.CollateralTypeName, g.CollateralValue, g.CollateralDescription,
        g.Witnesses.Select(w => new GuaranteeWitnessDto(w.EmployeeId, w.EmployeeName, w.Date)).ToList(), g.Remark, g.DocStatus.ToString(),
        g.DocStatus switch
        {
            DocStatus.Draft => "Draft",
            DocStatus.Cancelled => "Cancelled",
            _ => g.ReleasedOn is null ? "Active" : "Released",
        },
        g.ReleasedOn, g.ReleaseReason, g.ReleasedBy, g.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
}
