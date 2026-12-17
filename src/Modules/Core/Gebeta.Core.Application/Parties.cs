using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Parties;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Application.Parties;

/// <param name="TransactionType">B2B, B2G, B2C or G2C; withholding applies to B2B and B2G only. None: B2B with a TIN, B2C without.</param>
public sealed record CreatePartyCommand(Guid CompanyId, string Name, PartyType Type, string? Tin, string? VatRegistrationNumber, string? Phone,
    decimal? CreditLimit = null, TransactionType? TransactionType = null) : ICommand<PartyDto>;

public sealed record ListPartiesQuery(Guid CompanyId) : IQuery<IReadOnlyList<PartyDto>>;

public sealed record GetPartyQuery(Guid Id) : IQuery<PartyDto>;

public sealed record UpdatePartyCommand(Guid Id, string Name, PartyType Type, string? Tin, string? VatRegistrationNumber, string? Phone,
    decimal? CreditLimit = null, TransactionType? TransactionType = null) : ICommand<PartyDto>;

public sealed class PartyHandler(IPartyRepository parties, ICompanyAccess access, IPermissionChecker permissions, Companies.ICoreUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<CreatePartyCommand, PartyDto>, IQueryHandler<ListPartiesQuery, IReadOnlyList<PartyDto>>, IPartyDirectory,
      IQueryHandler<GetPartyQuery, PartyDto>, ICommandHandler<UpdatePartyCommand, PartyDto>
{
    public async Task<Result<PartyDto>> Handle(GetPartyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var party = await parties.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return party is null || !await access.CanAccessAsync(party.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Error.NotFound("Party", query.Id)
            : ToPartyDto(party);
    }

    public async Task<Result<PartyDto>> Handle(UpdatePartyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var party = await parties.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (party is null || !await access.CanAccessAsync(party.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Party", command.Id);
        }

        if (command.CreditLimit != party.CreditLimit && !await permissions.HasPermissionAsync(CorePermissions.CreditControl, cancellationToken).ConfigureAwait(false))
        {
            return CreditControlOnly;
        }

        var updated = party.Update(command.Name, command.Type, command.Tin, command.VatRegistrationNumber, command.Phone, command.CreditLimit, command.TransactionType);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        party.ModifiedAt = clock.GetUtcNow();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToPartyDto(party);
    }

    private static readonly Error CreditControlOnly = Error.Validation("Only a credit controller may set or change a customer's credit limit.");

    private static PartyDto ToPartyDto(Party p) => ToDto(p);

    public async Task<Result<PartyDto>> Handle(CreatePartyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (command.CreditLimit is not null && !await permissions.HasPermissionAsync(CorePermissions.CreditControl, cancellationToken).ConfigureAwait(false))
        {
            return CreditControlOnly;
        }

        var created = Party.Create(command.CompanyId, command.Name, command.Type, command.Tin, command.VatRegistrationNumber, command.Phone, command.CreditLimit,
            command.TransactionType);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        created.Value.CreatedAt = clock.GetUtcNow();
        parties.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(created.Value);
    }

    public async Task<Result<IReadOnlyList<PartyDto>>> Handle(ListPartiesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return Result.Success<IReadOnlyList<PartyDto>>((await parties.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList());
    }

    public async Task<PartyInfo?> GetAsync(Guid partyId, CancellationToken cancellationToken)
    {
        var p = await parties.GetAsync(partyId, cancellationToken).ConfigureAwait(false);
        return p is null ? null : new PartyInfo(p.Id, p.CompanyId, p.Name, p.Type.ToString(), p.Tin?.Value, p.IsVatRegistered, p.CreditLimit, p.IsSubjectToWithholding);
    }

    private static PartyDto ToDto(Party p) => new(p.Id, p.CompanyId, p.Name, p.Type.ToString(), p.Tin?.Value, p.VatRegistrationNumber, p.Phone, p.CreditLimit, p.TransactionType.ToString());
}

public sealed record GetCustomerCreditQuery(Guid CustomerId, Guid CompanyId, decimal Amount, string? AgainstOrder) : IQuery<CreditCheck>;

/// <summary>
/// The credit limit check (docs/requirements/competitive-features.md #7): the limit kept on the customer, against what every installed module says the
/// customer owes or has on order. Selling calls it when a sales order is submitted, Accounting when a sales invoice is.
/// </summary>
public sealed class CustomerCredit(IPartyRepository parties, IEnumerable<ICustomerExposureSource> sources, ICompanyAccess access, IPermissionChecker permissions)
    : ICustomerCredit, IQueryHandler<GetCustomerCreditQuery, CreditCheck>
{
    public async Task<CreditCheck?> CheckAsync(Guid companyId, Guid customerId, decimal amount, string? againstOrder, CancellationToken cancellationToken)
    {
        var customer = await parties.GetAsync(customerId, cancellationToken).ConfigureAwait(false);
        if (customer is null || customer.CompanyId != companyId || customer.Type == PartyType.Supplier)
        {
            return null;
        }

        var parts = new List<CreditExposure>();
        foreach (var source in sources)
        {
            parts.Add(await source.ExposureAsync(companyId, customerId, cancellationToken).ConfigureAwait(false));
        }

        var exposure = parts.Sum(p => p.Amount);
        var counted = againstOrder is null ? 0m : parts.Sum(p => p.ByDocument.GetValueOrDefault(againstOrder));
        var adds = CreditPosition.Adds(amount, counted);
        var over = CreditPosition.IsOver(customer.CreditLimit, exposure, adds);
        var canOverride = await permissions.HasPermissionAsync(CorePermissions.CreditControl, cancellationToken).ConfigureAwait(false);
        return new CreditCheck(customer.Id, customer.Name, customer.CreditLimit, parts, exposure, amount, exposure + adds, over, canOverride);
    }

    public async Task<Result> EnsureWithinLimitAsync(Guid companyId, Guid customerId, decimal amount, string? againstOrder, CancellationToken cancellationToken)
    {
        // Most customers have no limit: then nothing needs adding up.
        if (await parties.GetAsync(customerId, cancellationToken).ConfigureAwait(false) is not { CreditLimit: not null })
        {
            return Result.Success();
        }

        var check = await CheckAsync(companyId, customerId, amount, againstOrder, cancellationToken).ConfigureAwait(false);
        if (check is null || !check.OverLimit || check.CanOverride)
        {
            return Result.Success();
        }

        return Result.Failure(Error.Validation(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"This takes {check.CustomerName} to {check.After:N2} birr, over their credit limit of {check.Limit:N2} (owed or on order now: {check.Exposure:N2}). A credit controller must submit it.")));
    }

    public async Task<Result<CreditCheck>> Handle(GetCustomerCreditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var check = await CheckAsync(query.CompanyId, query.CustomerId, Math.Max(0m, query.Amount), query.AgainstOrder, cancellationToken).ConfigureAwait(false);
        return check is null ? Error.NotFound("Customer", query.CustomerId) : check;
    }
}
