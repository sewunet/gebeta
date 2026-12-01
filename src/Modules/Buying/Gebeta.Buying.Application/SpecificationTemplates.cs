using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Tenders;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Application;

public sealed record ListSpecificationTemplatesQuery(Guid CompanyId) : IQuery<IReadOnlyList<SpecificationTemplateDto>>;

/// <summary>Sets an item's standard specification; no components removes it.</summary>
public sealed record SetSpecificationTemplateCommand(Guid CompanyId, Guid ItemId, IReadOnlyList<SpecificationComponentDto>? Components)
    : ICommand<IReadOnlyList<SpecificationTemplateDto>>;

/// <summary>The technical criteria for a tender on these items, from their templates (items without one add nothing).</summary>
public sealed record TenderCriteriaFromTemplatesQuery(Guid CompanyId, IReadOnlyList<Guid> ItemIds) : IQuery<IReadOnlyList<TenderCriterionDto>>;

/// <summary>Item specification templates (docs/modules/buying.md, "Specification templates").</summary>
public sealed class SpecificationTemplateHandler(
    ISpecificationTemplateRepository templates,
    IItemDirectory items,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IBuyingUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<ListSpecificationTemplatesQuery, IReadOnlyList<SpecificationTemplateDto>>,
      ICommandHandler<SetSpecificationTemplateCommand, IReadOnlyList<SpecificationTemplateDto>>,
      IQueryHandler<TenderCriteriaFromTemplatesQuery, IReadOnlyList<TenderCriterionDto>>
{
    public async Task<Result<IReadOnlyList<SpecificationTemplateDto>>> Handle(ListSpecificationTemplatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return await ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SpecificationTemplateDto>>> Handle(SetSpecificationTemplateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var existing = (await templates.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(t => t.ItemId == command.ItemId);
        var components = (command.Components ?? []).Select(c => new SpecificationComponent(c.Component, c.RecommendedSpec, c.MeritPoints)).ToList();
        try
        {
            if (components.Count == 0)
            {
                if (existing is not null)
                {
                    templates.Remove(existing);
                }
            }
            else if (existing is null)
            {
                var item = await items.GetAsync(command.ItemId, cancellationToken).ConfigureAwait(false);
                if (item is null || item.CompanyId != command.CompanyId)
                {
                    return Error.Validation("Choose an item of this company.");
                }

                var created = SpecificationTemplate.Create(command.CompanyId, item.Id, item.Code, item.Name, components);
                created.CreatedAt = clock.GetUtcNow();
                created.CreatedBy = currentUser.Username;
                templates.Add(created);
            }
            else
            {
                existing.Change(components);
                existing.ModifiedAt = clock.GetUtcNow();
                existing.ModifiedBy = currentUser.Username;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<TenderCriterionDto>>> Handle(TenderCriteriaFromTemplatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var itemIds = query.ItemIds.Distinct().ToList();
        var byItem = (await templates.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.ItemId);
        var prefix = itemIds.Count > 1;
        return itemIds.Where(byItem.ContainsKey).SelectMany(id => byItem[id].Criteria(prefix))
            .Select(c => new TenderCriterionDto(c.Name, c.RecommendedSpec, c.MeritPoints)).ToList();
    }

    private async Task<List<SpecificationTemplateDto>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await templates.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).OrderBy(t => t.ItemCode, StringComparer.OrdinalIgnoreCase)
        .Select(t => new SpecificationTemplateDto(t.Id, t.ItemId, t.ItemCode, t.ItemName,
            t.Components.Select(c => new SpecificationComponentDto(c.Component, c.RecommendedSpec, c.MeritPoints)).ToList(), t.TotalPoints))
        .ToList();
}
