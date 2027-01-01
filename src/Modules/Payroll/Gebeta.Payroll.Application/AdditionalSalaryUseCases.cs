using Gebeta.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Payroll.Domain.BackPay;
using Gebeta.Payroll.Domain.Salary;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Application;

public sealed record AdditionalSalaryLineInput(Guid EmployeeId, decimal Amount, string? Note);

/// <param name="PayrollDate">A day in the payroll month the amounts belong to (the month's slip takes them).</param>
/// <param name="Type">Earning or Deduction.</param>
public sealed record CreateAdditionalSalaryCommand(Guid CompanyId, DateOnly PayrollDate, string Component, string Abbreviation, string Type, bool IsTaxable,
    IReadOnlyList<AdditionalSalaryLineInput> Lines, string? Remark, Guid? AmendedFromId = null) : ICommand<AdditionalSalaryDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateAdditionalSalaryCommand(Guid Id, CreateAdditionalSalaryCommand Body) : ICommand<AdditionalSalaryDto>;

public sealed record DeleteAdditionalSalaryCommand(Guid Id) : ICommand<AdditionalSalaryDto>;

public sealed record SubmitAdditionalSalaryCommand(Guid Id) : ICommand<AdditionalSalaryDto>;

public sealed record CancelAdditionalSalaryCommand(Guid Id) : ICommand<AdditionalSalaryDto>;

public sealed record GetAdditionalSalaryQuery(Guid Id) : IQuery<AdditionalSalaryDto>;

public sealed record ListAdditionalSalariesQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<AdditionalSalaryDto>>;

/// <summary>Additional salary: overtime, allowances and one-off deductions for many employees in one payroll month.</summary>
public sealed class AdditionalSalaryHandler(
    IAdditionalSalaryRepository documents,
    IAdditionalPayRepository entries,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    IPayrollNumbers numbers,
    IPayrollUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateAdditionalSalaryCommand, AdditionalSalaryDto>,
      ICommandHandler<SubmitAdditionalSalaryCommand, AdditionalSalaryDto>,
      ICommandHandler<CancelAdditionalSalaryCommand, AdditionalSalaryDto>,
      ICommandHandler<UpdateAdditionalSalaryCommand, AdditionalSalaryDto>,
      ICommandHandler<DeleteAdditionalSalaryCommand, AdditionalSalaryDto>,
      IQueryHandler<GetAdditionalSalaryQuery, AdditionalSalaryDto>,
      IQueryHandler<ListAdditionalSalariesQuery, IReadOnlyList<AdditionalSalaryDto>>
{
    public const string DefaultPattern = "ADS-.FY.-.#####";

    public async Task<Result<AdditionalSalaryDto>> Handle(CreateAdditionalSalaryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var document = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, document, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        document.AssignName(await numbers.NextAsync(command.CompanyId, AdditionalSalary.Source, DefaultPattern, command.PayrollDate, cancellationToken).ConfigureAwait(false));
        document.CreatedAt = clock.GetUtcNow();
        documents.Add(document);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(document, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AdditionalSalaryDto>> Handle(UpdateAdditionalSalaryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Additional salary", command.Id);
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

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), null, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AdditionalSalaryDto>> Handle(DeleteAdditionalSalaryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Additional salary", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The document the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<AdditionalSalary>> BuildAsync(CreateAdditionalSalaryCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (!Enum.TryParse<ComponentType>(command.Type, ignoreCase: true, out var type))
        {
            return Error.Validation("The type is Earning or Deduction.");
        }

        var lines = new List<AdditionalSalaryLine>();
        foreach (var line in command.Lines ?? [])
        {
            var employee = await employees.GetAsync(line.EmployeeId, cancellationToken).ConfigureAwait(false);
            if (employee is null || employee.CompanyId != command.CompanyId)
            {
                return Error.Validation($"Employee {line.EmployeeId} is not an employee of this company.");
            }

            lines.Add(new AdditionalSalaryLine(employee.Id, employee.Number, employee.FullName, line.Amount, string.IsNullOrWhiteSpace(line.Note) ? null : line.Note.Trim()));
        }

        AdditionalSalary document;
        try
        {
            document = AdditionalSalary.Create(command.CompanyId, command.PayrollDate, command.Component ?? string.Empty, command.Abbreviation ?? string.Empty, type,
                command.IsTaxable, lines, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
        return document;
    }

    public async Task<Result<AdditionalSalaryDto>> Handle(SubmitAdditionalSalaryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } document)
        {
            return Error.NotFound("Additional salary", command.Id);
        }

        IReadOnlyList<AdditionalPayEntry> created;
        try
        {
            created = document.SubmitWithEntries();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        document.ModifiedAt = clock.GetUtcNow();
        entries.Add(created);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(document, created);
    }

    public async Task<Result<AdditionalSalaryDto>> Handle(CancelAdditionalSalaryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } document)
        {
            return Error.NotFound("Additional salary", command.Id);
        }

        var given = await entries.FromSourceAsync(document.Id, cancellationToken).ConfigureAwait(false);
        try
        {
            document.CancelWithEntries(given);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        document.ModifiedAt = clock.GetUtcNow();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(document, given);
    }

    public async Task<Result<AdditionalSalaryDto>> Handle(GetAdditionalSalaryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } document
            ? await ToDtoAsync(document, cancellationToken).ConfigureAwait(false)
            : Error.NotFound("Additional salary", query.Id);
    }

    public async Task<Result<IReadOnlyList<AdditionalSalaryDto>>> Handle(ListAdditionalSalariesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await documents.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<AdditionalSalaryDto>>(list.Select(d => ToDto(d, null, links.GetValueOrDefault(d.Id))).ToList());
    }

    private async Task<AdditionalSalary?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = await documents.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return document is not null && await access.CanAccessAsync(document.CompanyId, cancellationToken).ConfigureAwait(false) ? document : null;
    }

    private async Task<AdditionalSalaryDto> ToDtoAsync(AdditionalSalary d, CancellationToken cancellationToken) =>
        ToDto(d, await entries.FromSourceAsync(d.Id, cancellationToken).ConfigureAwait(false), await DocumentLifecycle.LinksAsync(unitOfWork, d, cancellationToken).ConfigureAwait(false));

    /// <param name="given">The document's entries, to count those already in slips (not loaded for lists).</param>
    private static AdditionalSalaryDto ToDto(AdditionalSalary d, IReadOnlyList<AdditionalPayEntry>? given, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links = default) =>
        new(d.Id, d.Name, d.CompanyId, d.PayrollDate, d.Component, d.Abbreviation, d.Type.ToString(), d.IsTaxable, d.DocStatus.ToString(), d.Remark,
            d.Lines.Select(l => new AdditionalSalaryLineDto(l.EmployeeId, l.EmployeeNumber, l.EmployeeName, l.Amount, l.Note)).ToList(), d.Total,
            given?.Count(e => e.SalarySlipId is not null) ?? 0, d.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
}

/// <summary>
/// Final pay asked for by another module (<see cref="FinalPayRequested"/>): one submitted additional salary per amount, for the employee's slip of that month.
/// A request that cannot be recorded fails the message, which is retried and then dead-lettered for a person to see.
/// </summary>
/// <summary>An amount another module pays with salary (<see cref="SalaryEarningRequested"/>) as a submitted additional salary of the month.</summary>
public sealed class SalaryEarningRequestedConsumer(IAdditionalSalaryRepository documents, IAdditionalPayRepository entries, IEmployeeDirectory employees,
    IPayrollNumbers numbers, IPayrollUnitOfWork unitOfWork, TimeProvider clock) : IIntegrationEventConsumer<SalaryEarningRequested>
{
    public async Task HandleAsync(SalaryEarningRequested request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var employee = await employees.GetAsync(request.EmployeeId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainException("payroll.earning_employee", $"Employee {request.EmployeeId} of {request.SourceNumber} was not found.");
        if (request.Amount <= 0m)
        {
            return;
        }

        var document = AdditionalSalary.Create(request.CompanyId, request.PayrollDate, request.Component, request.Abbreviation, ComponentType.Earning, request.IsTaxable,
            [new AdditionalSalaryLine(employee.Id, employee.Number, employee.FullName, request.Amount, request.SourceNumber)], request.Remark ?? request.SourceNumber);
        document.AssignName(await numbers.NextAsync(request.CompanyId, AdditionalSalary.Source, AdditionalSalaryHandler.DefaultPattern, request.PayrollDate, cancellationToken)
            .ConfigureAwait(false));
        document.CreatedAt = clock.GetUtcNow();
        document.CreatedBy = "hr";
        documents.Add(document);
        entries.Add(document.SubmitWithEntries());
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class FinalPayRequestedConsumer(IAdditionalSalaryRepository documents, IAdditionalPayRepository entries, IEmployeeDirectory employees,
    IPayrollNumbers numbers, IPayrollUnitOfWork unitOfWork, TimeProvider clock) : IIntegrationEventConsumer<FinalPayRequested>
{
    public async Task HandleAsync(FinalPayRequested request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var employee = await employees.GetAsync(request.EmployeeId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainException("payroll.final_pay_employee", $"Employee {request.EmployeeId} of {request.SourceNumber} was not found.");
        foreach (var item in request.Items.Where(i => i.Amount > 0m))
        {
            var document = AdditionalSalary.Create(request.CompanyId, request.PayrollDate, item.Component, item.Abbreviation, ComponentType.Earning, item.IsTaxable,
                [new AdditionalSalaryLine(employee.Id, employee.Number, employee.FullName, item.Amount, request.SourceNumber)], $"Final pay {request.SourceNumber}");
            document.AssignName(await numbers.NextAsync(request.CompanyId, AdditionalSalary.Source, AdditionalSalaryHandler.DefaultPattern, request.PayrollDate,
                cancellationToken).ConfigureAwait(false));
            document.CreatedAt = clock.GetUtcNow();
            documents.Add(document);
            entries.Add(document.SubmitWithEntries());
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
