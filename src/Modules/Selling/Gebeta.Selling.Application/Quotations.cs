using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Guarantees;
using Gebeta.Selling.Domain.Margins;
using Gebeta.Selling.Domain.Quotations;
using Gebeta.SharedKernel;

namespace Gebeta.Selling.Application;

/// <param name="Unit">One of the item's other units when the quantity and rate are in it; null for the stock unit.</param>
public sealed record QuotationLineInput(Guid ItemId, decimal Qty, decimal Rate, decimal? DiscountPercent, Guid? WarehouseId, string? Unit = null);

/// <param name="TenderReference">The buyer's tender number: the quotation is then a tender bid, and needs <paramref name="TenderClosingDate"/>.</param>
/// <param name="BidBondRequired">The bid bond the tender asks for; the bid is submitted only with an active one of at least this much.</param>
public sealed record CreateQuotationCommand(Guid CompanyId, DateOnly? Date, Guid? CustomerId, string? ProspectName, string? ProspectTin, DateOnly? ValidUntil,
    IReadOnlyList<QuotationLineInput> Lines, string? DeliveryTerms, string? PaymentTerms, string? Remark, string? TenderReference = null, DateOnly? TenderClosingDate = null,
    string? ProductLine = null, decimal? BidBondRequired = null, Guid? AmendedFromId = null) : ICommand<SalesQuotationDto>;

public sealed record DeleteQuotationCommand(Guid Id) : ICommand<SalesQuotationDto>;

/// <summary>Changes a draft: lines are priced and costed again, the revision goes up and any approval falls away.</summary>
public sealed record ReviseQuotationCommand(Guid Id, DateOnly? ValidUntil, IReadOnlyList<QuotationLineInput> Lines, string? DeliveryTerms, string? PaymentTerms, string? Remark,
    string? TenderReference = null, DateOnly? TenderClosingDate = null, string? ProductLine = null, decimal? BidBondRequired = null) : ICommand<SalesQuotationDto>;

/// <param name="Action">send, request-approval or cancel.</param>
public sealed record QuotationActionCommand(Guid Id, string Action) : ICommand<SalesQuotationDto>;

/// <summary>A manager's decision on a margin under the minimum; a rejection says why.</summary>
public sealed record DecideQuotationMarginCommand(Guid Id, bool Approve, string? Comment) : ICommand<SalesQuotationDto>;

public sealed record MarkQuotationLostCommand(Guid Id, string Reason) : ICommand<SalesQuotationDto>;

/// <summary>The customer accepted: a draft sales order is made at the quoted net prices (for a prospect, <paramref name="CustomerId"/> names the customer now set up).</summary>
public sealed record AcceptQuotationCommand(Guid Id, Guid? CustomerId, DateOnly? DeliveryDate) : ICommand<SalesQuotationDto>;

public sealed record ListQuotationsQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<SalesQuotationDto>>;

public sealed record GetQuotationQuery(Guid Id) : IQuery<SalesQuotationDto>;

/// <summary>Quotations and pro-forma invoices to customers (docs/modules/selling.md).</summary>
public sealed class QuotationHandler(
    ISalesQuotationRepository quotations,
    IMarginPolicyRepository margins,
    ISalesGuaranteeRepository guarantees,
    IQuotationCosts costs,
    SalesOrderHandler orders,
    IItemDirectory items,
    IPartyDirectory parties,
    IOrderVat vat,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISellingNumbers numbers,
    ISellingUnitOfWork unitOfWork,
    TimeProvider clock,
    INotifier? notifier = null)
    : ICommandHandler<CreateQuotationCommand, SalesQuotationDto>,
      ICommandHandler<ReviseQuotationCommand, SalesQuotationDto>,
      ICommandHandler<DeleteQuotationCommand, SalesQuotationDto>,
      ICommandHandler<DecideQuotationMarginCommand, SalesQuotationDto>,
      ICommandHandler<QuotationActionCommand, SalesQuotationDto>,
      ICommandHandler<MarkQuotationLostCommand, SalesQuotationDto>,
      ICommandHandler<AcceptQuotationCommand, SalesQuotationDto>,
      IQueryHandler<ListQuotationsQuery, IReadOnlyList<SalesQuotationDto>>,
      IQueryHandler<GetQuotationQuery, SalesQuotationDto>
{
    public const int DefaultValidityDays = 30;

    /// <summary>A tender bid stays valid this long after the tender closes unless another date is given (bid validity; VERIFY against the tender's own terms).</summary>
    public const int DefaultBidValidityDays = 90;

    /// <summary>The role told when a quotation waits for margin approval.</summary>
    public const string ApproverRole = "Sales Manager";

    private const string Pattern = "QTN-.FY.-.#####";

    public async Task<Result<SalesQuotationDto>> Handle(CreateQuotationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        PartyInfo? customer = null;
        if (command.CustomerId is { } cid && (customer = await CustomerAsync(command.CompanyId, cid, cancellationToken).ConfigureAwait(false)) is null)
        {
            return Error.Validation("Choose a customer of this company.");
        }

        var read = await LinesAsync(command.CompanyId, command.Lines, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        var lines = read.Value;

        var date = command.Date ?? Today();
        var tender = new TenderTerms(command.TenderReference, command.TenderClosingDate, command.ProductLine ?? CommonGroup(lines), command.BidBondRequired);
        SalesQuotation quotation;
        try
        {
            quotation = SalesQuotation.Create(command.CompanyId, date, customer?.Id, customer?.Name, command.ProspectName, command.ProspectTin,
                command.ValidUntil ?? DefaultValidity(date, tender), lines, command.DeliveryTerms, command.PaymentTerms, command.Remark, tender, currentUser.Username);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DocumentLifecycle.AmendAsync(unitOfWork, quotation, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        quotation.AssignName(await numbers.NextAsync(quotation.CompanyId, quotation.DocumentType, Pattern, date, cancellationToken).ConfigureAwait(false));
        quotation.CreatedAt = clock.GetUtcNow();
        quotation.CreatedBy = currentUser.Username;
        quotations.Add(quotation);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(quotation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SalesQuotationDto>> Handle(DeleteQuotationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Quotation", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    public async Task<Result<SalesQuotationDto>> Handle(ReviseQuotationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var q = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (q is null)
        {
            return Error.NotFound("Quotation", command.Id);
        }

        var read = await LinesAsync(q.CompanyId, command.Lines, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        var lines = read.Value;

        var tender = new TenderTerms(command.TenderReference, command.TenderClosingDate, command.ProductLine ?? CommonGroup(lines), command.BidBondRequired);
        return await ChangeAsync(q, x => x.Revise(command.ValidUntil ?? DefaultValidity(x.PostingDate, tender), lines, command.DeliveryTerms, command.PaymentTerms,
            command.Remark, tender, currentUser.Username ?? "system", clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SalesQuotationDto>> Handle(QuotationActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var q = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (q is null)
        {
            return Error.NotFound("Quotation", command.Id);
        }

        var bondHeld = 0m;
        if (command.Action == "send" && q.TenderClosingDate is { } closing)
        {
            bondHeld = (await guarantees.ForQuotationAsync(q.Id, cancellationToken).ConfigureAwait(false))
                .Where(g => g.Kind == GuaranteeKind.BidBond && g.Covers(closing)).Sum(g => g.Amount);
        }

        var result = await ChangeAsync(q, x =>
        {
            switch (command.Action)
            {
                case "send": x.Send(Today(), bondHeld); break;
                case "request-approval": x.RequestApproval(currentUser.Username ?? "system", clock.GetUtcNow()); break;
                case "cancel": x.Withdraw(); break;
                default: throw new DomainException("selling.quotation_action", $"Unknown action {command.Action}.");
            }
        }, cancellationToken).ConfigureAwait(false);

        // The sales managers hear that prices wait for them. After the change is saved; the notifier never fails the action.
        if (result.IsSuccess && command.Action == "request-approval")
        {
            var under = string.Join("; ", q.Lines.Where(l => l.BelowMinimum).Select(l => l.MarginPercent is { } m ? $"{l.ItemCode} {m:0.##}% (min. {l.MinMarginPercent:0.##}%)" : $"{l.ItemCode} cost not known"));
            await (notifier ?? NoNotifier.Instance).NotifyRoleAsync(q.CompanyId, ApproverRole, new NotificationMessage(
                $"{(q.IsTender ? "Tender bid needs approval · የጨረታ ዋጋ ይሁንታ ይፈልጋል" : "Quotation needs approval · የዋጋ ማቅረቢያ ይሁንታ ይፈልጋል")}: {q.Name}",
                $"{q.To} · {currentUser.Username}: {under}", "SalesQuotation", q.Id, NotificationSeverity.Warning), cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    public async Task<Result<SalesQuotationDto>> Handle(DecideQuotationMarginCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var q = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (q is null)
        {
            return Error.NotFound("Quotation", command.Id);
        }

        var by = currentUser.Username ?? "system";
        var result = await ChangeAsync(q, x =>
        {
            if (command.Approve)
            {
                x.Approve(by, clock.GetUtcNow(), command.Comment);
            }
            else
            {
                x.Reject(by, clock.GetUtcNow(), command.Comment ?? string.Empty);
            }
        }, cancellationToken).ConfigureAwait(false);

        if (result.IsSuccess && q.ApprovalRequestedBy is { Length: > 0 } requester)
        {
            await (notifier ?? NoNotifier.Instance).NotifyUserAsync(q.CompanyId, requester, new NotificationMessage(
                command.Approve ? $"Quotation prices approved · የዋጋ ማቅረቢያው ዋጋ ጸድቋል: {q.Name}" : $"Quotation prices not approved · የዋጋ ማቅረቢያው ዋጋ አልጸደቀም: {q.Name}",
                command.Approve ? $"{q.To} · {by}" : $"{by}: {command.Comment}",
                "SalesQuotation", q.Id, command.Approve ? NotificationSeverity.Info : NotificationSeverity.Warning), cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    public async Task<Result<SalesQuotationDto>> Handle(MarkQuotationLostCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var q = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        return q is null ? Error.NotFound("Quotation", command.Id) : await ChangeAsync(q, x => x.MarkLost(command.Reason), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SalesQuotationDto>> Handle(AcceptQuotationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var q = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (q is null)
        {
            return Error.NotFound("Quotation", command.Id);
        }

        var customerId = q.CustomerId ?? command.CustomerId;
        if (customerId is null || await CustomerAsync(q.CompanyId, customerId.Value, cancellationToken).ConfigureAwait(false) is not { } customer)
        {
            return Error.Validation($"{q.ProspectName} is a prospect: set them up as a customer and choose them to make the order.");
        }

        if (q.State != QuotationState.Sent || q.IsExpired(Today()))
        {
            return Error.Validation(q.IsExpired(Today()) ? $"{q.Name} expired on {q.ValidUntil:yyyy-MM-dd}; quote again with today's prices." : $"{q.Name} is {q.State}; a sent quotation is accepted.");
        }

        // The order is made through the ordinary order rules, at the net prices quoted.
        var order = await orders.Handle(new CreateSalesOrderCommand(q.CompanyId, customer.Id, Today(), command.DeliveryDate,
            q.Lines.Select(l => new SalesOrderLineInput(l.ItemId, l.Qty, l.Rate, l.WarehouseId, l.DiscountPercent) { Quoted = l.Pack }).ToList(), $"From quotation {q.Name}"), cancellationToken).ConfigureAwait(false);
        if (order.IsFailure)
        {
            return order.Error!;
        }

        try
        {
            q.Accept(customer.Id, customer.Name, order.Value.Id, order.Value.Number!, Today());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        q.ModifiedAt = clock.GetUtcNow();
        q.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(q, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SalesQuotationDto>>> Handle(ListQuotationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var rate = await vat.VatPercentAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var list = await quotations.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(q => ToDto(q, rate, null, null, links.GetValueOrDefault(q.Id))).ToList();
    }

    public async Task<Result<SalesQuotationDto>> Handle(GetQuotationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var q = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return q is null ? Error.NotFound("Quotation", query.Id) : await ToDtoAsync(q, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<SalesQuotationDto>> ChangeAsync(SalesQuotation q, Action<SalesQuotation> change, CancellationToken cancellationToken)
    {
        try
        {
            change(q);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        q.ModifiedAt = clock.GetUtcNow();
        q.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(q, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The lines with each item's cost from Stock (never typed in) and the minimum margin the company's policy sets for its group. Only stock items are
    /// checked: a service has no stock cost.
    /// </summary>
    private async Task<Result<List<QuotationLine>>> LinesAsync(Guid companyId, IReadOnlyList<QuotationLineInput>? input, CancellationToken cancellationToken)
    {
        var catalogue = (await items.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var wanted = (input ?? []).ToList();
        if (wanted.Any(l => !catalogue.TryGetValue(l.ItemId, out var i) || !i.IsActive))
        {
            return Error.Validation("Every line needs an active item of this company.");
        }

        var policy = await margins.GetAsync(companyId, cancellationToken).ConfigureAwait(false);
        var stocked = wanted.Select(l => catalogue[l.ItemId]).Where(i => i.IsStockItem).Select(i => i.Id).Distinct().ToList();
        var unitCosts = stocked.Count == 0 ? new Dictionary<Guid, decimal>() : await costs.UnitCostsAsync(companyId, stocked, cancellationToken).ConfigureAwait(false);
        var lines = new List<QuotationLine>();
        foreach (var l in wanted)
        {
            var item = catalogue[l.ItemId];
            var written = item.Read(l.Unit, l.Qty, l.Rate);
            if (written.IsFailure)
            {
                return written.Error!;
            }

            decimal? cost = unitCosts.TryGetValue(item.Id, out var c) ? c : null;
            var min = item.IsStockItem ? policy?.MinimumFor(item.Group) : null;
            lines.Add(new QuotationLine(item.Id, item.Code, item.Name, item.Uom, written.Value.Qty, written.Value.Rate, l.DiscountPercent ?? 0m, l.WarehouseId, cost, min, item.Group,
                written.Value.Pack));
        }

        return lines;
    }

    /// <summary>The product line when every line is of the same item group.</summary>
    private static string? CommonGroup(List<QuotationLine> lines) =>
        lines.Select(l => l.ItemGroup).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [{ } only] ? only : null;

    private static DateOnly DefaultValidity(DateOnly date, TenderTerms tender) =>
        !string.IsNullOrWhiteSpace(tender.Reference) && tender.ClosingDate is { } closing ? closing.AddDays(DefaultBidValidityDays) : date.AddDays(DefaultValidityDays);

    private async Task<PartyInfo?> CustomerAsync(Guid companyId, Guid id, CancellationToken cancellationToken)
    {
        var p = await parties.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return p is not null && p.CompanyId == companyId && p.Type != "Supplier" ? p : null;
    }

    private async Task<SalesQuotation?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var q = await quotations.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return q is not null && await access.CanAccessAsync(q.CompanyId, cancellationToken).ConfigureAwait(false) ? q : null;
    }

    private async Task<SalesQuotationDto> ToDtoAsync(SalesQuotation q, CancellationToken cancellationToken)
    {
        var tin = q.CustomerId is { } c ? (await parties.GetAsync(c, cancellationToken).ConfigureAwait(false))?.Tin : null;
        var held = await guarantees.ForQuotationAsync(q.Id, cancellationToken).ConfigureAwait(false);
        return ToDto(q, await vat.VatPercentAsync(q.CompanyId, cancellationToken).ConfigureAwait(false), tin, held,
            await DocumentLifecycle.LinksAsync(unitOfWork, q, cancellationToken).ConfigureAwait(false));
    }

    private SalesQuotationDto ToDto(SalesQuotation q, decimal vatPercent, string? customerTin, IReadOnlyList<SalesGuarantee>? held = null,
        (DocumentLink? From, DocumentLink? By) links = default)
    {
        var vatAmount = Rounding.ToCurrency(q.NetTotal * vatPercent / 100m);
        var today = Today();
        var state = q.IsExpired(today) ? "Expired" : q.State.ToString();
        var bondHeld = q.TenderClosingDate is { } closing ? (held ?? []).Where(g => g.Kind == GuaranteeKind.BidBond && g.Covers(closing)).Sum(g => g.Amount) : 0m;
        return new SalesQuotationDto(q.Id, q.Name, q.CompanyId, q.PostingDate, q.CustomerId, q.CustomerName, q.ProspectName, customerTin ?? q.ProspectTin, q.ValidUntil, state,
            q.Lines.Select(l => new QuotationLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.Rate, l.DiscountPercent, l.NetRate, l.Amount, l.WarehouseId,
                l.UnitCost, l.MarginPercent, l.MinMarginPercent, l.BelowMinimum, l.ItemGroup,
                l.Pack?.Uom, l.Pack?.Size, l.Pack?.Qty, l.Pack?.Rate)).ToList(),
            Rounding.ToCurrency(q.DiscountTotal), q.NetTotal, vatPercent, vatAmount, q.NetTotal + vatAmount, q.DeliveryTerms, q.PaymentTerms, q.Remark, q.LostReason, q.OrderId,
            q.OrderNumber, q.CreatedBy, q.TenderReference, q.TenderClosingDate, q.ProductLine, q.BidBondRequired, q.SalesOwner ?? q.CreatedBy, q.Revision, q.CostTotal,
            q.MarginPercent, q.NeedsApproval, q.Approval.ToString(), q.ApprovedBy,
            q.Approvals.Select(a => new QuotationApprovalEventDto(a.Action, a.By, a.At, a.Revision, a.MarginPercent, a.Comment)).ToList(), bondHeld,
            held?.Select(g => GuaranteeHandler.ToDto(g, today)).ToList(), q.DocStatus.ToString(), q.AmendedFromId, links.From?.Number, links.By?.Id, links.By?.Number);
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
}
