using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Pricing;
using Gebeta.SharedKernel;

namespace Gebeta.Selling.Application;

public sealed record CreatePriceListCommand(Guid CompanyId, string Name, bool IsDefault) : ICommand<PriceListDto>;

public sealed record ChangePriceListCommand(Guid Id, string Name, bool IsDefault, bool IsActive) : ICommand<PriceListDto>;

public sealed record SetPricesCommand(Guid Id, IReadOnlyList<PriceRuleDto> Rules) : ICommand<PriceListDto>;

public sealed record SetPriceListCustomersCommand(Guid Id, IReadOnlyList<Guid> CustomerIds) : ICommand<PriceListDto>;

public sealed record ListPriceListsQuery(Guid CompanyId) : IQuery<IReadOnlyList<PriceListDto>>;

/// <summary>The prices a customer gets for items and quantities on a date: their list's, or the default list's when theirs does not price the item.</summary>
public sealed record ItemPricesQuery(Guid CompanyId, Guid? CustomerId, IReadOnlyList<(Guid ItemId, decimal Qty)> Items, DateOnly? On) : IQuery<IReadOnlyList<ItemPriceDto>>;

/// <summary>Price lists, their prices and customers, and the price lookup orders and quotations use (docs/modules/selling.md).</summary>
public sealed class PricingHandler(
    IPriceListRepository lists,
    IItemDirectory items,
    IPartyDirectory parties,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISellingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreatePriceListCommand, PriceListDto>,
      ICommandHandler<ChangePriceListCommand, PriceListDto>,
      ICommandHandler<SetPricesCommand, PriceListDto>,
      ICommandHandler<SetPriceListCustomersCommand, PriceListDto>,
      IQueryHandler<ListPriceListsQuery, IReadOnlyList<PriceListDto>>,
      IQueryHandler<ItemPricesQuery, IReadOnlyList<ItemPriceDto>>
{
    public async Task<Result<PriceListDto>> Handle(CreatePriceListCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var existing = await lists.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (existing.Any(l => string.Equals(l.Name, command.Name?.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"A price list named {command.Name} exists.");
        }

        PriceList list;
        try
        {
            list = PriceList.Create(command.CompanyId, command.Name ?? string.Empty, command.IsDefault || existing.Count == 0); // the first list is the default
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (list.IsDefault)
        {
            await ClearDefaultAsync(command.CompanyId, null, cancellationToken).ConfigureAwait(false);
        }

        list.CreatedAt = clock.GetUtcNow();
        list.CreatedBy = currentUser.Username;
        lists.Add(list);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(list);
    }

    public async Task<Result<PriceListDto>> Handle(ChangePriceListCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async list =>
        {
            list.Rename(command.Name);
            if (command.IsDefault && !list.IsDefault)
            {
                await ClearDefaultAsync(list.CompanyId, list.Id, cancellationToken).ConfigureAwait(false);
                list.SetDefault(true);
            }
            else if (!command.IsDefault && list.IsDefault)
            {
                throw new DomainException("selling.pricelist_default", "A company keeps one default price list; make another the default instead.");
            }

            list.SetActive(command.IsActive);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PriceListDto>> Handle(SetPricesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async list =>
        {
            var catalogue = (await items.ListAsync(list.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
            var rules = new List<PriceRule>();
            foreach (var r in command.Rules ?? [])
            {
                if (!catalogue.TryGetValue(r.ItemId, out var item))
                {
                    throw new DomainException("selling.pricelist_item", "Price items of this company.");
                }

                rules.Add(new PriceRule(item.Id, item.Code, r.MinQty, r.Rate, r.From, r.To));
            }

            list.ReplaceRules(rules);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PriceListDto>> Handle(SetPriceListCustomersCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async list =>
        {
            var ids = (command.CustomerIds ?? []).Distinct().ToList();
            foreach (var id in ids)
            {
                var p = await parties.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (p is null || p.CompanyId != list.CompanyId || p.Type == "Supplier")
                {
                    throw new DomainException("selling.pricelist_customer", "Put customers of this company on the list.");
                }
            }

            // A customer is on one list: putting them here takes them off any other.
            foreach (var other in (await lists.ListAsync(list.CompanyId, cancellationToken).ConfigureAwait(false)).Where(o => o.Id != list.Id && o.Customers.Any(ids.Contains)))
            {
                var tracked = (await lists.GetAsync(other.Id, cancellationToken).ConfigureAwait(false))!;
                tracked.ReplaceCustomers(tracked.Customers.Where(c => !ids.Contains(c)).ToList());
            }

            list.ReplaceCustomers(ids);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<PriceListDto>>> Handle(ListPriceListsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await lists.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<IReadOnlyList<ItemPriceDto>>> Handle(ItemPricesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var on = query.On ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
        var all = (await lists.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(l => l.IsActive).ToList();
        var own = query.CustomerId is { } c ? all.FirstOrDefault(l => l.Customers.Contains(c)) : null;
        var fallback = all.FirstOrDefault(l => l.IsDefault);
        return (query.Items ?? []).Select(i =>
        {
            if (own?.PriceFor(i.ItemId, i.Qty, on) is { } r)
            {
                return new ItemPriceDto(i.ItemId, r, own.Name);
            }

            return fallback?.PriceFor(i.ItemId, i.Qty, on) is { } d ? new ItemPriceDto(i.ItemId, d, fallback.Name) : new ItemPriceDto(i.ItemId, null, null);
        }).ToList();
    }

    private async Task ClearDefaultAsync(Guid companyId, Guid? except, CancellationToken cancellationToken)
    {
        foreach (var other in (await lists.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(l => l.IsDefault && l.Id != except))
        {
            (await lists.GetAsync(other.Id, cancellationToken).ConfigureAwait(false))!.SetDefault(false);
        }
    }

    private async Task<Result<PriceListDto>> ChangeAsync(Guid id, Func<PriceList, Task> change, CancellationToken cancellationToken)
    {
        var list = await lists.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (list is null || !await access.CanAccessAsync(list.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Price list", id);
        }

        try
        {
            await change(list).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        list.ModifiedAt = clock.GetUtcNow();
        list.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(list);
    }

    private static PriceListDto ToDto(PriceList l) => new(l.Id, l.CompanyId, l.Name, l.IsDefault, l.IsActive,
        l.Rules.Select(r => new PriceRuleDto(r.ItemId, r.ItemCode, r.MinQty, r.Rate, r.From, r.To)).ToList(), l.Customers);
}
