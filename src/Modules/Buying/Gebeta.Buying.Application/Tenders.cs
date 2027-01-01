using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Tenders;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Application;

public sealed record TenderLineInput(Guid ItemId, decimal Qty);

public sealed record CreateTenderCommand(Guid CompanyId, string Title, DateOnly? Date, DateOnly ClosingDate, decimal TechnicalWeight, decimal PriceWeight,
    decimal MinimumTechnicalScore, bool TwoEnvelope, IReadOnlyList<string>? Committee, IReadOnlyList<TenderLineInput> Lines, IReadOnlyList<TenderCriterionDto>? Criteria,
    TenderBidType BidType = TenderBidType.TechnicalAndCommercial, decimal BidDocumentPrice = 0m, Guid? AmendedFromId = null)
    : ICommand<TenderDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateTenderCommand(Guid Id, CreateTenderCommand Body) : ICommand<TenderDto>;

public sealed record DeleteTenderCommand(Guid Id) : ICommand<TenderDto>;

/// <param name="AccountCode">The cash or bank account the price was paid into (none for a free document).</param>
public sealed record SellBidDocumentCommand(Guid Id, Guid SupplierId, DateOnly Date, string? ReceiptNumber, string? AccountCode) : ICommand<TenderDto>;

public sealed record ListTendersQuery(Guid CompanyId) : IQuery<IReadOnlyList<TenderDto>>;

public sealed record GetTenderQuery(Guid Id) : IQuery<TenderDto>;

/// <param name="Action">publish, close-bidding or cancel.</param>
public sealed record TenderActionCommand(Guid Id, string Action) : ICommand<TenderDto>;

/// <param name="UnitPrices">One unit price per tender line, in order.</param>
/// <param name="OfferedSpecs">What the supplier offers, by criterion name.</param>
public sealed record AddBidCommand(Guid Id, Guid SupplierId, DateOnly SubmittedOn, IReadOnlyList<decimal> UnitPrices, IReadOnlyDictionary<string, string?>? OfferedSpecs)
    : ICommand<TenderDto>;

public sealed record ScoreBidCommand(Guid Id, Guid BidId, IReadOnlyDictionary<string, decimal> Points) : ICommand<TenderDto>;

/// <param name="BidId">The bid to award; none: the best ranked.</param>
/// <param name="WarehouseId">Where the goods go, on the purchase order lines.</param>
public sealed record AwardTenderCommand(Guid Id, Guid? BidId, DateOnly? RequiredBy, Guid? WarehouseId) : ICommand<TenderDto>;

/// <summary>Tenders (docs/modules/buying.md): bids recorded, scored by the committee, weighed on technical and price scores, and the winner's purchase order made.</summary>
public sealed class TenderHandler(
    ITenderRepository tenders,
    IItemDirectory items,
    IPartyDirectory parties,
    PurchaseOrderHandler orders,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IBuyingNumbers numbers,
    IBuyingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateTenderCommand, TenderDto>,
      ICommandHandler<UpdateTenderCommand, TenderDto>,
      ICommandHandler<DeleteTenderCommand, TenderDto>,
      IQueryHandler<ListTendersQuery, IReadOnlyList<TenderDto>>,
      IQueryHandler<GetTenderQuery, TenderDto>,
      ICommandHandler<TenderActionCommand, TenderDto>,
      ICommandHandler<AddBidCommand, TenderDto>,
      ICommandHandler<ScoreBidCommand, TenderDto>,
      ICommandHandler<AwardTenderCommand, TenderDto>,
      ICommandHandler<SellBidDocumentCommand, TenderDto>
{
    public const string Pattern = "TND-.FY.-.#####";

    /// <summary>Money from selling bid documents.</summary>
    public const string BidDocumentIncomeAccount = "4200";

    public async Task<Result<TenderDto>> Handle(CreateTenderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var tender = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, tender, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        tender.AssignName(await numbers.NextAsync(tender.CompanyId, tender.DocumentType, Pattern, tender.PostingDate, cancellationToken).ConfigureAwait(false));
        tender.CreatedAt = clock.GetUtcNow();
        tender.CreatedBy = currentUser.Username;
        tenders.Add(tender);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(tender, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TenderDto>> Handle(UpdateTenderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Tender", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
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

    public async Task<Result<TenderDto>> Handle(DeleteTenderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Tender", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    private async Task<TenderDto> ToDtoAsync(Tender tender, CancellationToken cancellationToken) =>
        ToDto(tender, await DocumentLifecycle.LinksAsync(unitOfWork, tender, cancellationToken).ConfigureAwait(false));

    /// <summary>A tender from the fields of the form, checked, not yet numbered or saved.</summary>
    private async Task<Result<Tender>> BuildAsync(CreateTenderCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<TenderLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            lines.Add(new TenderLine(item.Id, item.Code, item.Name, item.Uom, l.Qty));
        }

        var date = command.Date ?? Today();
        try
        {
            return Tender.Create(command.CompanyId, date, command.Title, command.ClosingDate, command.TechnicalWeight, command.PriceWeight, command.MinimumTechnicalScore,
                command.TwoEnvelope, command.Committee ?? [], lines,
                (command.Criteria ?? []).Select(c => new TenderCriterion(c.Name, c.RecommendedSpec, c.MeritPoints)).ToList(), command.BidType, command.BidDocumentPrice);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public async Task<Result<IReadOnlyList<TenderDto>>> Handle(ListTendersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await tenders.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(t => ToDto(t, links.GetValueOrDefault(t.Id))).ToList();
    }

    public async Task<Result<TenderDto>> Handle(GetTenderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } tender ? await ToDtoAsync(tender, cancellationToken).ConfigureAwait(false) : Error.NotFound("Tender", query.Id);
    }

    public async Task<Result<TenderDto>> Handle(TenderActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, t =>
        {
            switch (command.Action)
            {
                case "publish": t.Submit(); break;
                case "close-bidding": t.CloseBidding(); break;
                case "cancel":
                    if (t.AwardedBidId is not null)
                    {
                        throw new DomainException("buying.tender_awarded", t.OrderNumber is null
                            ? $"{t.Name} is awarded and cannot be cancelled."
                            : $"{t.Name} is awarded; cancel its purchase order {t.OrderNumber} instead.");
                    }

                    t.Cancel();
                    break;
                default: throw new DomainException("buying.tender_action", $"Unknown action {command.Action}.");
            }

            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TenderDto>> Handle(AddBidCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async t =>
        {
            var supplier = await parties.GetAsync(command.SupplierId, cancellationToken).ConfigureAwait(false);
            if (supplier is null || supplier.CompanyId != t.CompanyId || supplier.Type == "Customer")
            {
                throw new DomainException("buying.tender_supplier", "Choose a supplier of this company.");
            }

            t.AddBid(supplier.Id, supplier.Name, command.SubmittedOn, command.UnitPrices ?? [], command.OfferedSpecs ?? new Dictionary<string, string?>());
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A supplier buys the bid document; the price received posts Dr the cash or bank account / Cr Other Income.</summary>
    public async Task<Result<TenderDto>> Handle(SellBidDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async t =>
        {
            var supplier = await parties.GetAsync(command.SupplierId, cancellationToken).ConfigureAwait(false);
            if (supplier is null || supplier.CompanyId != t.CompanyId || supplier.Type == "Customer")
            {
                throw new DomainException("buying.tender_supplier", "Choose a supplier of this company.");
            }

            var sale = t.SellDocument(supplier.Id, supplier.Name, command.Date, command.ReceiptNumber, command.AccountCode);
            if (sale.Amount > 0m)
            {
                unitOfWork.Publish(new BuyingJournalRequested(sale.Id, t.Name!, t.CompanyId, sale.Date,
                    $"Bid document of tender {t.Name} sold to {supplier.Name}{(sale.ReceiptNumber is { } r ? $" (receipt {r})" : "")}",
                    [new BuyingJournalLine(sale.AccountCode!, sale.Amount, 0m), new BuyingJournalLine(BidDocumentIncomeAccount, 0m, sale.Amount)], clock.GetUtcNow()));
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TenderDto>> Handle(ScoreBidCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, t =>
        {
            t.Score(command.BidId, command.Points ?? new Dictionary<string, decimal>(), currentUser.Username ?? "unknown", clock.GetUtcNow());
            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Awards the tender and makes the winner's draft purchase order at its unit prices (checked like any order).</summary>
    public async Task<Result<TenderDto>> Handle(AwardTenderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tender = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (tender is null)
        {
            return Error.NotFound("Tender", command.Id);
        }

        Bid winner;
        try
        {
            winner = tender.Award(command.BidId);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (tender.BidType == TenderBidType.Technical)
        {
            // A technical tender picks the winner; the prices are agreed with it afterwards, so no purchase order is made here.
            tender.ModifiedAt = clock.GetUtcNow();
            tender.ModifiedBy = currentUser.Username;
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return ToDto(tender);
        }

        var order = await orders.Handle(new CreatePurchaseOrderCommand(tender.CompanyId, winner.SupplierId, Today(), command.RequiredBy,
            tender.Lines.Select((l, i) => new PurchaseOrderLineInput(l.ItemId, l.Qty, winner.UnitPrices[i], command.WarehouseId)).ToList(),
            $"Awarded under tender {tender.Name}: {tender.Title}"), cancellationToken).ConfigureAwait(false);
        if (order.IsFailure)
        {
            return order.Error!;
        }

        tender.RecordOrder(order.Value.Id, order.Value.Number ?? string.Empty);
        tender.ModifiedAt = clock.GetUtcNow();
        tender.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(tender);
    }

    private async Task<Result<TenderDto>> ChangeAsync(Guid id, Func<Tender, Task> change, CancellationToken cancellationToken)
    {
        var tender = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (tender is null)
        {
            return Error.NotFound("Tender", id);
        }

        try
        {
            await change(tender).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        tender.ModifiedAt = clock.GetUtcNow();
        tender.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(tender);
    }

    private async Task<Tender?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var tender = await tenders.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return tender is not null && await access.CanAccessAsync(tender.CompanyId, cancellationToken).ConfigureAwait(false) ? tender : null;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static TenderDto ToDto(Tender t) => ToDto(t, default);

    private static TenderDto ToDto(Tender t, (DocumentLink? From, DocumentLink? By) links)
    {
        var (from, by) = links;
        var results = t.Results().ToDictionary(r => r.BidId);
        return new TenderDto(t.Id, t.Name, t.CompanyId, t.Title, t.PostingDate, t.ClosingDate, t.TechnicalWeight, t.PriceWeight, t.MinimumTechnicalScore, t.TwoEnvelope,
            t.Committee, t.Lines.Select(l => new TenderLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty)).ToList(),
            t.Criteria.Select(c => new TenderCriterionDto(c.Name, c.RecommendedSpec, c.MeritPoints)).ToList(),
            t.Bids.Select(b =>
            {
                var r = results[b.Id];
                return new BidDto(b.Id, b.SupplierId, b.SupplierName, b.SubmittedOn, b.UnitPrices, r.Total,
                    b.Criteria.Select(c => new BidCriterionDto(c.Name, c.OfferedSpec, c.Points)).ToList(), b.ScoredBy, r.TechnicalPercent, r.Qualified, r.PricePercent,
                    r.Combined, r.Rank);
            }).OrderBy(b => b.Rank ?? int.MaxValue).ThenBy(b => b.Total).ToList(),
            t.Stage.ToString(), t.AwardedBidId, t.OrderId, t.OrderNumber, t.BidType.ToString(), t.BidDocumentPrice,
            t.DocumentSales.Select(d => new BidDocumentSaleDto(d.Id, d.SupplierId, d.SupplierName, d.Date, d.Amount, d.ReceiptNumber, d.AccountCode)).ToList(),
            t.DocStatus.ToString(), t.AmendedFromId, from?.Number, by?.Id, by?.Number);
    }
}
