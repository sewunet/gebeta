using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Quotations;
using Gebeta.SharedKernel;

namespace Gebeta.Selling.Application;

public sealed record QuotationLineInput(Guid ItemId, decimal Qty, decimal Rate, decimal? DiscountPercent, Guid? WarehouseId);

public sealed record CreateQuotationCommand(Guid CompanyId, DateOnly? Date, Guid? CustomerId, string? ProspectName, string? ProspectTin, DateOnly? ValidUntil,
    IReadOnlyList<QuotationLineInput> Lines, string? DeliveryTerms, string? PaymentTerms, string? Remark) : ICommand<SalesQuotationDto>;

/// <param name="Action">send or cancel.</param>
public sealed record QuotationActionCommand(Guid Id, string Action) : ICommand<SalesQuotationDto>;

public sealed record MarkQuotationLostCommand(Guid Id, string Reason) : ICommand<SalesQuotationDto>;

/// <summary>The customer accepted: a draft sales order is made at the quoted net prices (for a prospect, <paramref name="CustomerId"/> names the customer now set up).</summary>
public sealed record AcceptQuotationCommand(Guid Id, Guid? CustomerId, DateOnly? DeliveryDate) : ICommand<SalesQuotationDto>;

public sealed record ListQuotationsQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<SalesQuotationDto>>;

public sealed record GetQuotationQuery(Guid Id) : IQuery<SalesQuotationDto>;

/// <summary>Quotations and pro-forma invoices to customers (docs/modules/selling.md).</summary>
public sealed class QuotationHandler(
    ISalesQuotationRepository quotations,
    SalesOrderHandler orders,
    IItemDirectory items,
    IPartyDirectory parties,
    IOrderVat vat,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISellingNumbers numbers,
    ISellingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateQuotationCommand, SalesQuotationDto>,
      ICommandHandler<QuotationActionCommand, SalesQuotationDto>,
      ICommandHandler<MarkQuotationLostCommand, SalesQuotationDto>,
      ICommandHandler<AcceptQuotationCommand, SalesQuotationDto>,
      IQueryHandler<ListQuotationsQuery, IReadOnlyList<SalesQuotationDto>>,
      IQueryHandler<GetQuotationQuery, SalesQuotationDto>
{
    public const int DefaultValidityDays = 30;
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

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<QuotationLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            lines.Add(new QuotationLine(item.Id, item.Code, item.Name, item.Uom, l.Qty, l.Rate, l.DiscountPercent ?? 0m, l.WarehouseId));
        }

        var date = command.Date ?? Today();
        SalesQuotation quotation;
        try
        {
            quotation = SalesQuotation.Create(command.CompanyId, date, customer?.Id, customer?.Name, command.ProspectName, command.ProspectTin,
                command.ValidUntil ?? date.AddDays(DefaultValidityDays), lines, command.DeliveryTerms, command.PaymentTerms, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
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

    public Task<Result<SalesQuotationDto>> Handle(QuotationActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, q =>
        {
            switch (command.Action)
            {
                case "send": q.Send(); break;
                case "cancel": q.Withdraw(); break;
                default: throw new DomainException("selling.quotation_action", $"Unknown action {command.Action}.");
            }
        }, cancellationToken);
    }

    public Task<Result<SalesQuotationDto>> Handle(MarkQuotationLostCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, q => q.MarkLost(command.Reason), cancellationToken);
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
            q.Lines.Select(l => new SalesOrderLineInput(l.ItemId, l.Qty, l.Rate, l.WarehouseId, l.DiscountPercent)).ToList(), $"From quotation {q.Name}"), cancellationToken).ConfigureAwait(false);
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
        return (await quotations.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false)).Select(q => ToDto(q, rate, null)).ToList();
    }

    public async Task<Result<SalesQuotationDto>> Handle(GetQuotationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var q = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return q is null ? Error.NotFound("Quotation", query.Id) : await ToDtoAsync(q, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<SalesQuotationDto>> ChangeAsync(Guid id, Action<SalesQuotation> change, CancellationToken cancellationToken)
    {
        var q = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (q is null)
        {
            return Error.NotFound("Quotation", id);
        }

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
        return ToDto(q, await vat.VatPercentAsync(q.CompanyId, cancellationToken).ConfigureAwait(false), tin);
    }

    private SalesQuotationDto ToDto(SalesQuotation q, decimal vatPercent, string? customerTin)
    {
        var vatAmount = Rounding.ToCurrency(q.NetTotal * vatPercent / 100m);
        var state = q.IsExpired(Today()) ? "Expired" : q.State.ToString();
        return new SalesQuotationDto(q.Id, q.Name, q.CompanyId, q.PostingDate, q.CustomerId, q.CustomerName, q.ProspectName, customerTin ?? q.ProspectTin, q.ValidUntil, state,
            q.Lines.Select(l => new QuotationLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.Rate, l.DiscountPercent, l.NetRate, l.Amount, l.WarehouseId)).ToList(),
            Rounding.ToCurrency(q.DiscountTotal), q.NetTotal, vatPercent, vatAmount, q.NetTotal + vatAmount, q.DeliveryTerms, q.PaymentTerms, q.Remark, q.LostReason, q.OrderId,
            q.OrderNumber, q.CreatedBy);
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
}
