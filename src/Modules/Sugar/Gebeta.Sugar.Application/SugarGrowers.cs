using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public sealed record ListGrowersQuery(Guid CompanyId) : IQuery<IReadOnlyList<GrowerDto>>;

public sealed record GetGrowerQuery(Guid Id) : IQuery<GrowerDto>;

/// <param name="Id">The grower to change; none for a new one.</param>
/// <param name="PartyId">The Core supplier the grower is.</param>
public sealed record SaveGrowerCommand(Guid? Id, Guid CompanyId, Guid PartyId, string Code, GrowerKind Kind, Guid? CooperativeId, decimal? LevyPerTonne, bool PayToCooperative,
    string? ContractNumber, DateOnly? ContractDate, decimal? LandHa, string? Village, string? BankName, string? BankAccount, string? Remark, bool IsActive = true)
    : ICommand<GrowerDto>;

/// <param name="Id">The price to change; none for a new one.</param>
public sealed record SaveCanePriceCommand(Guid? Id, Guid CompanyId, Guid CampaignId, DateOnly EffectiveFrom, decimal PricePerTonne, decimal? BasePol, decimal PremiumPerPoint,
    decimal DeductionPerPoint, decimal CuttingPerTonne, decimal HaulagePerTonne, string? Remark) : ICommand<CanePriceDto>;

/// <summary>Outgrowers and cooperatives (Core suppliers with Sugar's contract), and the cane prices of each campaign (docs/modules/sugar.md, "Outgrowers").</summary>
public sealed class SugarGrowersHandler(
    ISugarRepository sugar,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarUnitOfWork unitOfWork,
    IPartyDirectory parties,
    TimeProvider clock)
    : IQueryHandler<ListGrowersQuery, IReadOnlyList<GrowerDto>>,
      IQueryHandler<GetGrowerQuery, GrowerDto>,
      ICommandHandler<SaveGrowerCommand, GrowerDto>,
      ICommandHandler<SaveCanePriceCommand, CanePriceDto>
{
    public async Task<Result<IReadOnlyList<GrowerDto>>> Handle(ListGrowersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var growers = await sugar.GrowersAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var toDto = await MapperAsync(query.CompanyId, growers, cancellationToken).ConfigureAwait(false);
        return growers.Select(toDto).ToList();
    }

    public async Task<Result<GrowerDto>> Handle(GetGrowerQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var grower = await sugar.GetGrowerAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (grower is null || !await access.CanAccessAsync(grower.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Grower", query.Id);
        }

        return await DtoAsync(grower, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GrowerDto>> Handle(SaveGrowerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        Grower? grower = null;
        if (command.Id is { } id)
        {
            grower = await sugar.GetGrowerAsync(id, cancellationToken).ConfigureAwait(false);
            if (grower is null || grower.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Grower", id);
            }

            if (grower.PartyId != command.PartyId)
            {
                return Error.Validation("A grower stays the same supplier: make a new grower for another one.");
            }
        }

        var party = await parties.GetAsync(command.PartyId, cancellationToken).ConfigureAwait(false);
        if (party is null || party.CompanyId != command.CompanyId || party.Type == "Customer")
        {
            return Error.Validation("Choose a supplier of this company: a grower is paid as a supplier.");
        }

        if (await sugar.PartyIsGrowerAsync(command.CompanyId, command.PartyId, grower?.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"{party.Name} is already a grower.");
        }

        Grower? cooperative = null;
        if (command.CooperativeId is { } coopId)
        {
            cooperative = await sugar.GetGrowerAsync(coopId, cancellationToken).ConfigureAwait(false);
        }

        if (grower is not null && command.Kind != GrowerKind.Cooperative && grower.Kind == GrowerKind.Cooperative
            && (await sugar.GrowersAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(g => g.CooperativeId == grower.Id))
        {
            return Error.Validation($"{grower.Name} has members: move them to another cooperative first.");
        }

        var details = new GrowerDetails(command.Code, command.Kind, command.CooperativeId, command.LevyPerTonne, command.PayToCooperative, command.ContractNumber,
            command.ContractDate, command.LandHa, command.Village, command.BankName, command.BankAccount, command.Remark);
        try
        {
            if (grower is null)
            {
                grower = Grower.Create(command.CompanyId, party.Id, party.Name, party.Tin, party.IsSubjectToWithholding, details, cooperative);
            }
            else
            {
                grower.Refresh(party.Name, party.Tin, party.IsSubjectToWithholding);
                grower.Update(details, cooperative, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await sugar.CodeTakenAsync<Grower>(command.CompanyId, grower.Code, grower.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a grower {grower.Code}.");
        }

        if (command.Id is null)
        {
            grower.CreatedAt = clock.GetUtcNow();
            grower.CreatedBy = currentUser.Username;
            sugar.Add(grower);
        }
        else
        {
            grower.ModifiedAt = clock.GetUtcNow();
            grower.ModifiedBy = currentUser.Username;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(grower, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CanePriceDto>> Handle(SaveCanePriceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var campaign = await sugar.GetCampaignAsync(command.CampaignId, cancellationToken).ConfigureAwait(false);
        if (campaign is null || campaign.CompanyId != command.CompanyId)
        {
            return Error.Validation("Choose a campaign of this company.");
        }

        CanePrice? price = null;
        if (command.Id is { } id)
        {
            price = await sugar.GetPriceAsync(id, cancellationToken).ConfigureAwait(false);
            if (price is null || price.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Cane price", id);
            }
        }

        var terms = new PriceTerms(command.PricePerTonne, command.BasePol, command.PremiumPerPoint, command.DeductionPerPoint, command.CuttingPerTonne, command.HaulagePerTonne);
        try
        {
            if (price is null)
            {
                price = CanePrice.Create(campaign, command.EffectiveFrom, terms, command.Remark);
            }
            else
            {
                price.Update(campaign, command.EffectiveFrom, terms, command.Remark);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var others = (await sugar.PricesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Where(p => p.Id != price.Id && p.CampaignId == campaign.Id);
        if (others.Any(p => p.EffectiveFrom == price.EffectiveFrom))
        {
            return Error.Conflict($"Campaign {campaign.Name} already has a price from {price.EffectiveFrom:yyyy-MM-dd}: change that one.");
        }

        if (command.Id is null)
        {
            price.CreatedAt = clock.GetUtcNow();
            price.CreatedBy = currentUser.Username;
            sugar.Add(price);
        }
        else
        {
            price.ModifiedAt = clock.GetUtcNow();
            price.ModifiedBy = currentUser.Username;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(price, campaign.Name);
    }

    private async Task<GrowerDto> DtoAsync(Grower grower, CancellationToken cancellationToken)
    {
        var growers = await sugar.GrowersAsync(grower.CompanyId, cancellationToken).ConfigureAwait(false);
        return (await MapperAsync(grower.CompanyId, growers, cancellationToken).ConfigureAwait(false))(grower);
    }

    /// <summary>Each grower with their plots, what is still to recover from them and what is still to pay them.</summary>
    private async Task<Func<Grower, GrowerDto>> MapperAsync(Guid companyId, IReadOnlyList<Grower> growers, CancellationToken cancellationToken)
    {
        var byId = growers.ToDictionary(g => g.Id);
        var fields = await sugar.FieldsAsync(companyId, cancellationToken).ConfigureAwait(false);
        var advances = (await sugar.AdvancesAsync(companyId, null, cancellationToken).ConfigureAwait(false))
            .Where(a => a.DocStatus == DocStatus.Submitted).GroupBy(a => a.GrowerId).ToDictionary(g => g.Key, g => g.Sum(a => a.Balance));
        var unpaid = (await sugar.RunsAsync(companyId, null, cancellationToken).ConfigureAwait(false))
            .Where(r => r.DocStatus == DocStatus.Submitted && r.PaidOn is null).SelectMany(r => r.Lines)
            .GroupBy(l => l.GrowerId).ToDictionary(g => g.Key, g => g.Sum(l => l.Net));
        return g => SugarMapping.ToDto(g, byId, fields, advances.GetValueOrDefault(g.Id), unpaid.GetValueOrDefault(g.Id));
    }
}
