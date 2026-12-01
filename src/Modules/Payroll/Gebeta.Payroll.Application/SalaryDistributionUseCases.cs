using Gebeta.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Payroll.Domain.Salary;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Application;

/// <param name="EffectiveTo">The last day it applies; none: until cancelled.</param>
public sealed record RequestSalaryDistributionCommand(Guid EmployeeId, DateOnly EffectiveFrom, DateOnly? EffectiveTo, decimal CashAmount, string? Reason)
    : ICommand<SalaryPaymentDistributionDto>;

/// <param name="Action">approve, reject or cancel.</param>
public sealed record DecideSalaryDistributionCommand(Guid Id, string Action, string? Reason = null) : ICommand<SalaryPaymentDistributionDto>;

public sealed record ListSalaryDistributionsQuery(Guid CompanyId) : IQuery<IReadOnlyList<SalaryPaymentDistributionDto>>;

/// <summary>
/// Salary payment distribution (docs/modules/payroll.md): part of an employee's net pay in cash, the rest by bank transfer, for an approved period. The bank
/// transfer list splits the employee's net pay accordingly.
/// </summary>
public sealed class SalaryDistributionHandler(
    ISalaryPaymentDistributionRepository distributions,
    IPayrollProfileRepository profiles,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IPayrollNumbers numbers,
    IPayrollUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<RequestSalaryDistributionCommand, SalaryPaymentDistributionDto>,
      ICommandHandler<DecideSalaryDistributionCommand, SalaryPaymentDistributionDto>,
      IQueryHandler<ListSalaryDistributionsQuery, IReadOnlyList<SalaryPaymentDistributionDto>>
{
    public const string Pattern = "SPD-.FY.-.#####";

    public async Task<Result<SalaryPaymentDistributionDto>> Handle(RequestSalaryDistributionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var profile = await profiles.GetAsync(employee.Id, cancellationToken).ConfigureAwait(false);
        if (profile is null || profile.PaymentMethod != PaymentMethod.BankTransfer || string.IsNullOrWhiteSpace(profile.BankAccountNumber))
        {
            return Error.Validation($"{employee.FullName} is not paid by bank transfer to an account; all of the pay is already in cash.");
        }

        var overlapping = (await distributions.OfEmployeeAsync(employee.Id, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(d => d.IsLive && d.Overlaps(command.EffectiveFrom, command.EffectiveTo));
        if (overlapping is not null)
        {
            return Error.Conflict($"{employee.FullName} already has {overlapping.Number} for part of this period; cancel it first.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        SalaryPaymentDistribution distribution;
        try
        {
            var number = await numbers.NextAsync(employee.CompanyId, SalaryPaymentDistribution.DocumentType, Pattern, command.EffectiveFrom, cancellationToken).ConfigureAwait(false);
            distribution = SalaryPaymentDistribution.Create(employee.CompanyId, number, employee.Id, employee.FullName, command.EffectiveFrom, command.EffectiveTo,
                command.CashAmount, command.Reason);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        distribution.CreatedAt = clock.GetUtcNow();
        distribution.CreatedBy = currentUser.Username;
        distributions.Add(distribution);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(distribution);
    }

    public async Task<Result<SalaryPaymentDistributionDto>> Handle(DecideSalaryDistributionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var distribution = await distributions.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (distribution is null || !await access.CanAccessAsync(distribution.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Salary payment distribution", command.Id);
        }

        var by = currentUser.Username ?? "unknown";
        try
        {
            switch (command.Action)
            {
                case "approve": distribution.Approve(by, clock.GetUtcNow()); break;
                case "reject": distribution.Reject(by, clock.GetUtcNow(), command.Reason ?? string.Empty); break;
                case "cancel": distribution.Cancel(); break;
                default: return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        distribution.ModifiedAt = clock.GetUtcNow();
        distribution.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(distribution);
    }

    public async Task<Result<IReadOnlyList<SalaryPaymentDistributionDto>>> Handle(ListSalaryDistributionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await distributions.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private static SalaryPaymentDistributionDto ToDto(SalaryPaymentDistribution d) => new(d.Id, d.Number, d.CompanyId, d.EmployeeId, d.EmployeeName, d.EffectiveFrom,
        d.EffectiveTo, d.CashAmount, d.Reason, d.Status.ToString(), d.DecidedBy, d.DecidedAt, d.RejectionReason, d.CreatedBy);
}
