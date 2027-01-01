using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Quotations;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Application;

public sealed record RfqLineInput(Guid ItemId, decimal Qty, Guid? WarehouseId);

public sealed record CreateRfqCommand(Guid CompanyId, DateOnly? Date, DateOnly ClosingDate, DateOnly RequiredBy, IReadOnlyList<RfqLineInput> Lines, IReadOnlyList<Guid>? SupplierIds,
    string? MaterialRequestNumber, string? Terms, Guid? AmendedFromId = null) : ICommand<RfqDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateRfqCommand(Guid Id, CreateRfqCommand Body) : ICommand<RfqDto>;

public sealed record DeleteRfqCommand(Guid Id) : ICommand<RfqDto>;

/// <param name="Action">open, close or cancel.</param>
public sealed record RfqActionCommand(Guid Id, string Action) : ICommand<RfqDto>;

public sealed record InviteSupplierCommand(Guid Id, Guid SupplierId) : ICommand<RfqDto>;

public sealed record RecordQuotationCommand(Guid Id, Guid SupplierId, string? Reference, DateOnly QuotedOn, DateOnly ValidUntil, int? DeliveryDays, string? PaymentTerms,
    IReadOnlyList<QuotedPriceDto> Prices) : ICommand<RfqDto>;

public sealed record AwardChoice(Guid ItemId, Guid? SupplierId, string? Reason);

/// <summary>Awards the lines (the lowest valid price unless chosen) and makes a draft purchase order for each supplier awarded.</summary>
public sealed record AwardRfqCommand(Guid Id, IReadOnlyList<AwardChoice>? Choices) : ICommand<RfqDto>;

public sealed record ListRfqsQuery(Guid CompanyId) : IQuery<IReadOnlyList<RfqDto>>;

public sealed record GetRfqQuery(Guid Id) : IQuery<RfqDto>;

/// <summary>Requests for quotation: three quotations compared, each line awarded, orders made (docs/modules/buying.md).</summary>
public sealed class RfqHandler(
    IRfqRepository rfqs,
    PurchaseOrderHandler orders,
    IItemDirectory items,
    IPartyDirectory parties,
    IMaterialRequests requests,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IBuyingNumbers numbers,
    IBuyingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateRfqCommand, RfqDto>,
      ICommandHandler<RfqActionCommand, RfqDto>,
      ICommandHandler<UpdateRfqCommand, RfqDto>,
      ICommandHandler<DeleteRfqCommand, RfqDto>,
      ICommandHandler<InviteSupplierCommand, RfqDto>,
      ICommandHandler<RecordQuotationCommand, RfqDto>,
      ICommandHandler<AwardRfqCommand, RfqDto>,
      IQueryHandler<ListRfqsQuery, IReadOnlyList<RfqDto>>,
      IQueryHandler<GetRfqQuery, RfqDto>
{
    private const string Pattern = "RFQ-.FY.-.#####";

    public async Task<Result<RfqDto>> Handle(CreateRfqCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var rfq = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, rfq, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        rfq.AssignName(await numbers.NextAsync(rfq.CompanyId, rfq.DocumentType, Pattern, rfq.PostingDate, cancellationToken).ConfigureAwait(false));
        rfq.CreatedAt = clock.GetUtcNow();
        rfq.CreatedBy = currentUser.Username;
        rfqs.Add(rfq);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(rfq, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RfqDto>> Handle(UpdateRfqCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Request for quotation", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        if (draft.State != RfqState.Draft)
        {
            return Error.Validation($"{draft.Name} is {draft.State.ToString().ToLowerInvariant()}: only a draft is edited.");
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RfqDto>> Handle(DeleteRfqCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Request for quotation", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>A request from the fields of the form, checked, not yet numbered or saved.</summary>
    private async Task<Result<RequestForQuotation>> BuildAsync(CreateRfqCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<RfqLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            lines.Add(new RfqLine(item.Id, item.Code, item.Name, item.Uom, l.Qty, l.WarehouseId));
        }

        foreach (var s in command.SupplierIds ?? [])
        {
            if (await SupplierAsync(command.CompanyId, s, cancellationToken).ConfigureAwait(false) is null)
            {
                return Error.Validation("Invite suppliers of this company.");
            }
        }

        if (!string.IsNullOrWhiteSpace(command.MaterialRequestNumber))
        {
            var request = await requests.FindAsync(command.CompanyId, command.MaterialRequestNumber.Trim(), cancellationToken).ConfigureAwait(false);
            if (request is null || !request.IsOpenForOrdering)
            {
                return Error.Validation($"{command.MaterialRequestNumber} is not an approved purchase request still open.");
            }
        }

        var date = command.Date ?? Today();
        try
        {
            return RequestForQuotation.Create(command.CompanyId, date, command.ClosingDate, command.RequiredBy, lines, command.SupplierIds ?? [], command.MaterialRequestNumber,
                command.Terms);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public Task<Result<RfqDto>> Handle(RfqActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, rfq =>
        {
            switch (command.Action)
            {
                case "open": rfq.Open(); break;
                case "close": rfq.Close(); break;
                case "cancel": rfq.Withdraw(); break;
                default: throw new DomainException("buying.rfq_action", $"Unknown action {command.Action}.");
            }

            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<Result<RfqDto>> Handle(InviteSupplierCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async rfq =>
        {
            if (await SupplierAsync(rfq.CompanyId, command.SupplierId, cancellationToken).ConfigureAwait(false) is null)
            {
                throw new DomainException("buying.rfq_supplier", "Invite a supplier of this company.");
            }

            rfq.Invite(command.SupplierId);
        }, cancellationToken);
    }

    public Task<Result<RfqDto>> Handle(RecordQuotationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async rfq =>
        {
            var supplier = await SupplierAsync(rfq.CompanyId, command.SupplierId, cancellationToken).ConfigureAwait(false)
                ?? throw new DomainException("buying.rfq_supplier", "Record quotations from suppliers of this company.");
            rfq.RecordQuotation(new SupplierQuotation(supplier.Id, supplier.Name, Clean(command.Reference, 60), command.QuotedOn, command.ValidUntil, command.DeliveryDays,
                Clean(command.PaymentTerms, 200), (command.Prices ?? []).Select(p => new QuotedPrice(p.ItemId, p.Rate)).ToList()));
        }, cancellationToken);
    }

    public async Task<Result<RfqDto>> Handle(AwardRfqCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var rfq = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (rfq is null)
        {
            return Error.NotFound("Request for quotation", command.Id);
        }

        IReadOnlyList<LineAward> awards;
        try
        {
            awards = rfq.Award((command.Choices ?? []).ToDictionary(c => c.ItemId, c => (c.SupplierId, c.Reason)), Today());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        // One draft order per supplier, at the quoted prices, through the ordinary order rules (and its approval when it is submitted). Each order is saved in
        // its own numbering transaction, so the request is saved after them.
        var made = new List<string>();
        foreach (var group in awards.GroupBy(a => a.SupplierId))
        {
            var order = await orders.Handle(new CreatePurchaseOrderCommand(rfq.CompanyId, group.Key, Today(), rfq.RequiredBy < Today() ? Today() : rfq.RequiredBy,
                group.Select(a => new PurchaseOrderLineInput(a.ItemId, rfq.Lines.First(l => l.ItemId == a.ItemId).Qty, a.Rate, rfq.Lines.First(l => l.ItemId == a.ItemId).WarehouseId)).ToList(),
                $"Awarded on {rfq.Name}", null, rfq.MaterialRequestNumber, rfq.Name), cancellationToken).ConfigureAwait(false);
            if (order.IsFailure)
            {
                return order.Error!;
            }

            made.Add(order.Value.Number!);
        }

        rfq.LinkOrders(made);
        rfq.ModifiedAt = clock.GetUtcNow();
        rfq.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(rfq, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<RfqDto>>> Handle(ListRfqsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var all = await rfqs.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var names = await SupplierNamesAsync(all.SelectMany(r => r.Invited).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, all, cancellationToken).ConfigureAwait(false);
        return all.Select(r => ToDto(r, names, links.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<Result<RfqDto>> Handle(GetRfqQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rfq = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return rfq is null ? Error.NotFound("Request for quotation", query.Id) : await ToDtoAsync(rfq, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<RfqDto>> ChangeAsync(Guid id, Func<RequestForQuotation, Task> change, CancellationToken cancellationToken)
    {
        var rfq = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (rfq is null)
        {
            return Error.NotFound("Request for quotation", id);
        }

        try
        {
            await change(rfq).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        rfq.ModifiedAt = clock.GetUtcNow();
        rfq.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(rfq, cancellationToken).ConfigureAwait(false);
    }

    private async Task<PartyInfo?> SupplierAsync(Guid companyId, Guid supplierId, CancellationToken cancellationToken)
    {
        var party = await parties.GetAsync(supplierId, cancellationToken).ConfigureAwait(false);
        return party is not null && party.CompanyId == companyId && party.Type != "Customer" ? party : null;
    }

    private async Task<Dictionary<Guid, string>> SupplierNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var id in ids)
        {
            if (await parties.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } p)
            {
                names[id] = p.Name;
            }
        }

        return names;
    }

    private async Task<RequestForQuotation?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var rfq = await rfqs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return rfq is not null && await access.CanAccessAsync(rfq.CompanyId, cancellationToken).ConfigureAwait(false) ? rfq : null;
    }

    private async Task<RfqDto> ToDtoAsync(RequestForQuotation rfq, CancellationToken cancellationToken) =>
        ToDto(rfq, await SupplierNamesAsync(rfq.Invited, cancellationToken).ConfigureAwait(false),
            await DocumentLifecycle.LinksAsync(unitOfWork, rfq, cancellationToken).ConfigureAwait(false));

    private RfqDto ToDto(RequestForQuotation r, IReadOnlyDictionary<Guid, string> names, (DocumentLink? From, DocumentLink? By) links = default)
    {
        var (from, by) = links;
        var today = Today();
        var quotations = r.Quotations.Select(q =>
        {
            var priced = r.Lines.Where(l => q.RateFor(l.ItemId) is not null).ToList();
            return new SupplierQuotationDto(q.SupplierId, q.SupplierName, q.Reference, q.QuotedOn, q.ValidUntil, q.DeliveryDays, q.PaymentTerms,
                q.Prices.Select(p => new QuotedPriceDto(p.ItemId, p.Rate)).ToList(), priced.Sum(l => Rounding.ToCurrency(l.Qty * q.RateFor(l.ItemId)!.Value)),
                priced.Count == r.Lines.Count, q.ValidUntil < today);
        }).OrderBy(q => q.Complete ? 0 : 1).ThenBy(q => q.Total).ToList();
        var lowest = r.Lines.Select(l => (l.ItemId, Offers: r.Offers(l.ItemId, today))).Where(x => x.Offers.Count > 0)
            .ToDictionary(x => x.ItemId, x => x.Offers[0].Quotation.SupplierId);
        return new RfqDto(r.Id, r.Name, r.CompanyId, r.PostingDate, r.ClosingDate, r.RequiredBy, r.MaterialRequestNumber, r.Terms, r.State.ToString(),
            r.Lines.Select(l => new RfqLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.WarehouseId)).ToList(),
            r.Invited.Select(s => new InvitedSupplierDto(s, names.GetValueOrDefault(s, "?"), r.Quotations.Any(q => q.SupplierId == s))).ToList(),
            quotations, lowest,
            r.Awards.Select(a => new LineAwardDto(a.ItemId, a.SupplierId, names.GetValueOrDefault(a.SupplierId, "?"), a.Rate,
                Rounding.ToCurrency(a.Rate * r.Lines.First(l => l.ItemId == a.ItemId).Qty), a.Reason)).ToList(), r.Orders, r.DocStatus.ToString(),
            r.AmendedFromId, from?.Number, by?.Id, by?.Number);
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}
