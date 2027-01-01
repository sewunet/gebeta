using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Guarantees;
using Gebeta.Selling.Domain.Margins;
using Gebeta.Selling.Domain.Quotations;
using Gebeta.SharedKernel;

namespace Gebeta.Selling.Application;

/// <summary>Unit costs from Stock (see <see cref="ISalesItemCosts"/>); none known without it.</summary>
public interface IQuotationCosts
{
    Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

public sealed record GetMarginPolicyQuery(Guid CompanyId) : IQuery<MarginPolicyDto>;

/// <summary>Replaces the company's minimum margins: a default (null: none) and one per item group.</summary>
public sealed record SetMarginPolicyCommand(Guid CompanyId, decimal? DefaultMinPercent, IReadOnlyList<MarginRuleDto>? Rules) : ICommand<MarginPolicyDto>;

/// <summary>The company's minimum margins per item group (product line), which quotations and tender bids are checked against.</summary>
public sealed class MarginPolicyHandler(IMarginPolicyRepository policies, IItemDirectory items, ICompanyAccess access, ICurrentUser currentUser, ISellingUnitOfWork unitOfWork,
    TimeProvider clock) : IQueryHandler<GetMarginPolicyQuery, MarginPolicyDto>, ICommandHandler<SetMarginPolicyCommand, MarginPolicyDto>
{
    public async Task<Result<MarginPolicyDto>> Handle(GetMarginPolicyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return await ToDtoAsync(query.CompanyId, await policies.GetAsync(query.CompanyId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MarginPolicyDto>> Handle(SetMarginPolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var policy = await policies.GetAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (policy is null)
        {
            policy = MarginPolicy.For(command.CompanyId);
            policy.CreatedAt = clock.GetUtcNow();
            policy.CreatedBy = currentUser.Username;
            policies.Add(policy);
        }

        try
        {
            policy.Set(command.DefaultMinPercent, (command.Rules ?? []).Select(r => new MarginRule(r.ItemGroup ?? string.Empty, r.MinMarginPercent)).ToList());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        policy.ModifiedAt = clock.GetUtcNow();
        policy.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(command.CompanyId, policy, cancellationToken).ConfigureAwait(false);
    }

    private async Task<MarginPolicyDto> ToDtoAsync(Guid companyId, MarginPolicy? policy, CancellationToken cancellationToken)
    {
        var groups = (await items.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Select(i => i.Group).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return new MarginPolicyDto(companyId, policy?.DefaultMinPercent, (policy?.Rules ?? []).Select(r => new MarginRuleDto(r.ItemGroup, r.MinMarginPercent)).ToList(), groups);
    }
}

public sealed record ListGuaranteesQuery(Guid CompanyId) : IQuery<IReadOnlyList<SalesGuaranteeDto>>;

/// <param name="Kind">BidBond, Performance or AdvancePayment.</param>
/// <param name="Form">Cpo, BankGuarantee, InsuranceBond or Cash.</param>
/// <param name="QuotationId">The bid it secures; the buyer then defaults to the quotation's customer or prospect.</param>
public sealed record CreateGuaranteeCommand(Guid CompanyId, string Kind, string Form, Guid? QuotationId, string? Beneficiary, decimal Amount, string? Issuer, string? Reference,
    DateOnly IssueDate, DateOnly ExpiryDate, string? Remark, Guid? AmendedFromId = null) : ICommand<SalesGuaranteeDto>;

/// <param name="Action">extend (with <paramref name="Date"/> the new expiry), return or forfeit (with <paramref name="Date"/> the day, default today), or cancel one
/// recorded in error.</param>
public sealed record GuaranteeActionCommand(Guid Id, string Action, DateOnly? Date, string? Remark) : ICommand<SalesGuaranteeDto>;

/// <summary>Bid bonds and performance guarantees given to buyers, watched until they come back.</summary>
public sealed class GuaranteeHandler(ISalesGuaranteeRepository guarantees, ISalesQuotationRepository quotations, ICompanyAccess access, ICurrentUser currentUser,
    ISellingNumbers numbers, ISellingUnitOfWork unitOfWork, TimeProvider clock)
    : IQueryHandler<ListGuaranteesQuery, IReadOnlyList<SalesGuaranteeDto>>, ICommandHandler<CreateGuaranteeCommand, SalesGuaranteeDto>,
      ICommandHandler<GuaranteeActionCommand, SalesGuaranteeDto>
{
    private const string Pattern = "BG-.FY.-.#####";

    public async Task<Result<IReadOnlyList<SalesGuaranteeDto>>> Handle(ListGuaranteesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = Today(clock);
        var list = await guarantees.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(g => ToDto(g, today, links.GetValueOrDefault(g.Id))).ToList();
    }

    public async Task<Result<SalesGuaranteeDto>> Handle(CreateGuaranteeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (!Enum.TryParse<GuaranteeKind>(command.Kind, true, out var kind) || !Enum.TryParse<GuaranteeForm>(command.Form, true, out var form))
        {
            return Error.Validation("Choose the kind (bid bond, performance, advance payment) and the form (CPO, bank guarantee, insurance bond, cash).");
        }

        SalesQuotation? q = null;
        if (command.QuotationId is { } qid && ((q = await quotations.GetAsync(qid, cancellationToken).ConfigureAwait(false)) is null || q.CompanyId != command.CompanyId))
        {
            return Error.Validation("Choose a quotation or tender bid of this company.");
        }

        if (q is not null && q.State is QuotationState.Cancelled or QuotationState.Lost)
        {
            return Error.Validation($"{q.Name} is {q.State}.");
        }

        SalesGuarantee g;
        try
        {
            g = SalesGuarantee.Create(command.CompanyId, kind, form, q?.Id, q?.Name, string.IsNullOrWhiteSpace(command.Beneficiary) ? q?.To ?? string.Empty : command.Beneficiary,
                command.Amount, command.Issuer ?? string.Empty, command.Reference, command.IssueDate, command.ExpiryDate, command.Remark, submit: false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DocumentLifecycle.AmendAsync(unitOfWork, g, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        g.Submit(); // a guarantee is in force from the day it is recorded

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        g.AssignName(await numbers.NextAsync(g.CompanyId, g.DocumentType, Pattern, g.PostingDate, cancellationToken).ConfigureAwait(false));
        g.CreatedAt = clock.GetUtcNow();
        g.CreatedBy = currentUser.Username;
        guarantees.Add(g);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(g, cancellationToken).ConfigureAwait(false);
    }

    private async Task<SalesGuarantee?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var g = await guarantees.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return g is not null && await access.CanAccessAsync(g.CompanyId, cancellationToken).ConfigureAwait(false) ? g : null;
    }

    private async Task<SalesGuaranteeDto> ToDtoAsync(SalesGuarantee g, CancellationToken cancellationToken) =>
        ToDto(g, Today(clock), await DocumentLifecycle.LinksAsync(unitOfWork, g, cancellationToken).ConfigureAwait(false));

    public async Task<Result<SalesGuaranteeDto>> Handle(GuaranteeActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var g = await guarantees.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (g is null || !await access.CanAccessAsync(g.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Guarantee", command.Id);
        }

        var today = Today(clock);
        try
        {
            switch (command.Action)
            {
                case "extend": g.Extend(command.Date ?? throw new DomainException("selling.guarantee_extend", "Give the new expiry date.")); break;
                case "return": g.Settle(GuaranteeState.Returned, command.Date ?? today, command.Remark); break;
                case "forfeit": g.Settle(GuaranteeState.Forfeited, command.Date ?? today, command.Remark); break;
                case "cancel": g.Withdraw(); break;
                default: return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        g.ModifiedAt = clock.GetUtcNow();
        g.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(g, today);
    }

    public static SalesGuaranteeDto ToDto(SalesGuarantee g, DateOnly today, (DocumentLink? From, DocumentLink? By) links = default)
    {
        ArgumentNullException.ThrowIfNull(g);
        return new SalesGuaranteeDto(g.Id, g.Name, g.CompanyId, g.Kind.ToString(), g.Form.ToString(), g.QuotationId, g.QuotationNumber, g.Beneficiary, g.Amount, g.Issuer,
            g.Reference, g.PostingDate, g.ExpiryDate, g.ExpiryDate.DayNumber - today.DayNumber, g.IsExpired(today) ? "Expired" : g.State.ToString(), g.SettledOn, g.Remark,
            g.DocStatus.ToString(), g.AmendedFromId, links.From?.Number, links.By?.Id, links.By?.Number);
    }

    internal static DateOnly Today(TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
}

/// <summary>On hand, held for open orders and available, per item and store, for the items being priced.</summary>
public sealed record AvailabilityQuery(Guid CompanyId, IReadOnlyList<Guid> ItemIds) : IQuery<IReadOnlyList<AvailabilityDto>>;

/// <summary>
/// Live availability while pricing a quotation or tender (what an order would be checked against when submitted): per store, on hand less what open
/// orders naming that store hold; and for the item as a whole (no store), everything on hand less everything held, with the unit cost and minimum
/// margin a quotation line would get. Without Stock only the item rows, with the minimum margin.
/// </summary>
public sealed class AvailabilityHandler(IStockAvailability stock, SalesReservations reservations, IQuotationCosts costs, IMarginPolicyRepository margins, IItemDirectory items,
    ICompanyAccess access) : IQueryHandler<AvailabilityQuery, IReadOnlyList<AvailabilityDto>>
{
    public async Task<Result<IReadOnlyList<AvailabilityDto>>> Handle(AvailabilityQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var catalogue = (await items.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var ids = (query.ItemIds ?? []).Distinct().Where(catalogue.ContainsKey).Take(200).ToList();
        if (ids.Count == 0)
        {
            return Array.Empty<AvailabilityDto>();
        }

        // The same cost and minimum the quotation line will get when it is saved: only stock items are costed and checked.
        var policy = await margins.GetAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var stocked = ids.Where(i => catalogue[i].IsStockItem).ToList();
        var unitCosts = stocked.Count == 0 ? new Dictionary<Guid, decimal>() : await costs.UnitCostsAsync(query.CompanyId, stocked, cancellationToken).ConfigureAwait(false);
        decimal? Cost(Guid i) => unitCosts.TryGetValue(i, out var c) ? c : null;
        decimal? Min(Guid i) => catalogue[i].IsStockItem ? policy?.MinimumFor(catalogue[i].Group) : null;
        if (!stock.Tracked)
        {
            return ids.Select(i => new AvailabilityDto(i, null, 0m, 0m, 0m, null, Min(i))).ToList();
        }

        var onHand = await stock.OnHandAsync(query.CompanyId, stocked, cancellationToken).ConfigureAwait(false);
        var held = (await reservations.ReservedAsync(query.CompanyId, null, cancellationToken).ConfigureAwait(false)).Where(r => ids.Contains(r.ItemId)).ToList();
        var rows = new List<AvailabilityDto>();
        foreach (var item in ids)
        {
            var have = onHand.Where(h => h.ItemId == item).ToList();
            var holds = held.Where(r => r.ItemId == item).ToList();
            var totalHave = have.Sum(h => h.Qty);
            var totalHeld = holds.Sum(r => r.Qty);
            rows.Add(new AvailabilityDto(item, null, totalHave, totalHeld, Math.Max(0m, totalHave - totalHeld), Cost(item), Min(item)));
            foreach (var w in have.Select(h => h.WarehouseId).Union(holds.Select(r => r.WarehouseId).OfType<Guid>()).Distinct())
            {
                var whHave = have.Where(h => h.WarehouseId == w).Sum(h => h.Qty);

                // Orders naming no store hold against every store, as when an order is submitted.
                var whHeld = holds.Where(r => r.WarehouseId == w || r.WarehouseId is null).Sum(r => r.Qty);
                rows.Add(new AvailabilityDto(item, w, whHave, whHeld, Math.Max(0m, whHave - whHeld)));
            }
        }

        return rows;
    }
}
