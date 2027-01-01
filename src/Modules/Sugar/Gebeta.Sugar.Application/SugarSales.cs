using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public sealed record CreateAllocationCommand(Guid CompanyId, DateOnly PeriodFrom, DateOnly PeriodTo, string Title, IReadOnlyList<AllocationLineInput> Lines, string? Remark,
    Guid? AmendedFromId = null) : ICommand<SugarAllocationDto>;

public sealed record UpdateAllocationCommand(Guid Id, CreateAllocationCommand Body) : ICommand<SugarAllocationDto>;

public sealed record DeleteAllocationCommand(Guid Id) : ICommand<SugarAllocationDto>;

public sealed record SubmitAllocationCommand(Guid Id) : ICommand<SugarAllocationDto>;

public sealed record CancelAllocationCommand(Guid Id) : ICommand<SugarAllocationDto>;

public sealed record GetAllocationQuery(Guid Id) : IQuery<SugarAllocationDto>;

public sealed record ListAllocationsQuery(Guid CompanyId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<SugarAllocationDto>>;

public sealed record CreateLoadingOrderCommand(Guid CompanyId, Guid AllocationId, Guid AllocationLineId, DateOnly Date, decimal Qty, SalePayment Payment, string? TruckPlate,
    string? Driver, string? Remark, Guid? AmendedFromId = null) : ICommand<LoadingOrderDto>;

public sealed record UpdateLoadingOrderCommand(Guid Id, CreateLoadingOrderCommand Body) : ICommand<LoadingOrderDto>;

public sealed record DeleteLoadingOrderCommand(Guid Id) : ICommand<LoadingOrderDto>;

public sealed record SubmitLoadingOrderCommand(Guid Id) : ICommand<LoadingOrderDto>;

public sealed record CancelLoadingOrderCommand(Guid Id) : ICommand<LoadingOrderDto>;

public sealed record GetLoadingOrderQuery(Guid Id) : IQuery<LoadingOrderDto>;

public sealed record ListLoadingOrdersQuery(Guid CompanyId, Guid? AllocationId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<LoadingOrderDto>>;

/// <summary>What an order for this quantity comes to, for the form: the balance left, VAT, and what a buyer that withholds would withhold.</summary>
/// <param name="ExcludingId">The draft being edited, not counted against the balance.</param>
public sealed record LoadingOrderTermsQuery(Guid CompanyId, Guid AllocationId, Guid AllocationLineId, decimal Qty, Guid? ExcludingId) : IQuery<SaleTermsDto>;

/// <param name="Available">What is left of the allocation line for this order.</param>
/// <param name="SuggestedWithheld">3% of the price before VAT when it is above the threshold and the buyer is a business (B2B, B2G); the buyer decides.</param>
public sealed record SaleTermsDto(decimal Available, decimal Price, decimal VatPercent, decimal Net, decimal Vat, decimal Total, decimal SuggestedWithheld,
    decimal WithholdingRatePercent, decimal WithholdingThreshold);

public sealed record CreateGatePassCommand(Guid CompanyId, Guid LoadingOrderId, DateOnly Date, decimal Qty, string TruckPlate, string? Trailer, string Driver, string? DriverLicence,
    string? CheckedBy, string? Remark, Guid? AmendedFromId = null) : ICommand<GatePassDto>;

public sealed record UpdateGatePassCommand(Guid Id, CreateGatePassCommand Body) : ICommand<GatePassDto>;

public sealed record DeleteGatePassCommand(Guid Id) : ICommand<GatePassDto>;

public sealed record SubmitGatePassCommand(Guid Id) : ICommand<GatePassDto>;

public sealed record CancelGatePassCommand(Guid Id) : ICommand<GatePassDto>;

public sealed record GetGatePassQuery(Guid Id) : IQuery<GatePassDto>;

public sealed record ListGatePassesQuery(Guid CompanyId, Guid? LoadingOrderId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<GatePassDto>>;

public sealed record SugarSalesReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<SugarSalesReportDto>;

/// <summary>
/// Sugar sales by allocation (docs/modules/sugar.md, "Sugar sales and allocation"). An allocation says what each buyer may take in a period at the price set; a
/// loading order is taken against it, paid before it is submitted, and invoiced through Accounting; gate passes let the trucks out, taking the bags out of
/// Stock.
/// </summary>
public sealed class SugarSalesHandler(
    ISugarRepository sugar,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarNumbers numbers,
    ISugarUnitOfWork unitOfWork,
    IPartyDirectory parties,
    ISugarLedgerAccess ledger,
    ISugarStockAccess stock,
    TimeProvider clock)
    : SugarDocumentHandlerBase(access, currentUser, numbers, unitOfWork, clock),
      ICommandHandler<CreateAllocationCommand, SugarAllocationDto>,
      ICommandHandler<UpdateAllocationCommand, SugarAllocationDto>,
      ICommandHandler<DeleteAllocationCommand, SugarAllocationDto>,
      ICommandHandler<SubmitAllocationCommand, SugarAllocationDto>,
      ICommandHandler<CancelAllocationCommand, SugarAllocationDto>,
      IQueryHandler<GetAllocationQuery, SugarAllocationDto>,
      IQueryHandler<ListAllocationsQuery, IReadOnlyList<SugarAllocationDto>>,
      ICommandHandler<CreateLoadingOrderCommand, LoadingOrderDto>,
      ICommandHandler<UpdateLoadingOrderCommand, LoadingOrderDto>,
      ICommandHandler<DeleteLoadingOrderCommand, LoadingOrderDto>,
      ICommandHandler<SubmitLoadingOrderCommand, LoadingOrderDto>,
      ICommandHandler<CancelLoadingOrderCommand, LoadingOrderDto>,
      IQueryHandler<GetLoadingOrderQuery, LoadingOrderDto>,
      IQueryHandler<ListLoadingOrdersQuery, IReadOnlyList<LoadingOrderDto>>,
      IQueryHandler<LoadingOrderTermsQuery, SaleTermsDto>,
      ICommandHandler<CreateGatePassCommand, GatePassDto>,
      ICommandHandler<UpdateGatePassCommand, GatePassDto>,
      ICommandHandler<DeleteGatePassCommand, GatePassDto>,
      ICommandHandler<SubmitGatePassCommand, GatePassDto>,
      ICommandHandler<CancelGatePassCommand, GatePassDto>,
      IQueryHandler<GetGatePassQuery, GatePassDto>,
      IQueryHandler<ListGatePassesQuery, IReadOnlyList<GatePassDto>>,
      IQueryHandler<SugarSalesReportQuery, SugarSalesReportDto>
{
    public const string AllocationPattern = "ALC-.FY.-.#####";
    public const string OrderPattern = "LO-.FY.-.#####";
    public const string GatePassPattern = "GP-.FY.-.#####";

    // ---------------------------------------------------------------- allocations

    public async Task<Result<SugarAllocationDto>> Handle(CreateAllocationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAllocationAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var allocation = built.Value;
        if (await AmendAsync(allocation, command.AmendedFromId, sugar.GetAllocationAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(allocation, AllocationPattern, () => sugar.Add(allocation), cancellationToken).ConfigureAwait(false);
        return await AllocationDtoAsync(allocation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SugarAllocationDto>> Handle(UpdateAllocationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetAllocationAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Sugar allocation", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAllocationAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await AllocationDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SugarAllocationDto>> Handle(DeleteAllocationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetAllocationAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Sugar allocation", command.Id);
        }

        var shown = await AllocationDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    public async Task<Result<SugarAllocationDto>> Handle(SubmitAllocationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var allocation = await AccessibleAsync(command.Id, sugar.GetAllocationAsync, cancellationToken).ConfigureAwait(false);
        if (allocation is null)
        {
            return Error.NotFound("Sugar allocation", command.Id);
        }

        try
        {
            allocation.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(allocation);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await AllocationDtoAsync(allocation, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Only while no loading order stands against it: cancel those first, or keep the allocation.</summary>
    public async Task<Result<SugarAllocationDto>> Handle(CancelAllocationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var allocation = await AccessibleAsync(command.Id, sugar.GetAllocationAsync, cancellationToken).ConfigureAwait(false);
        if (allocation is null)
        {
            return Error.NotFound("Sugar allocation", command.Id);
        }

        var standing = (await sugar.LoadingOrdersAsync(allocation.CompanyId, allocation.Id, null, null, cancellationToken).ConfigureAwait(false))
            .Where(o => o.DocStatus != DocStatus.Cancelled).ToList();
        if (standing.Count > 0)
        {
            return Error.Validation($"{standing.Count} loading order{(standing.Count == 1 ? string.Empty : "s")} ({string.Join(", ", standing.Take(3).Select(o => o.Name ?? "a draft"))}) "
                + $"stand against {allocation.Name}: cancel or delete them first.");
        }

        try
        {
            allocation.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(allocation);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await AllocationDtoAsync(allocation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SugarAllocationDto>> Handle(GetAllocationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var allocation = await AccessibleAsync(query.Id, sugar.GetAllocationAsync, cancellationToken).ConfigureAwait(false);
        return allocation is null ? Error.NotFound("Sugar allocation", query.Id) : await AllocationDtoAsync(allocation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SugarAllocationDto>>> Handle(ListAllocationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var allocations = await sugar.AllocationsAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var orders = (await sugar.LoadingOrdersAsync(query.CompanyId, null, null, null, cancellationToken).ConfigureAwait(false))
            .Where(o => o.DocStatus == DocStatus.Submitted).ToLookup(o => o.AllocationId);
        return allocations.OrderByDescending(a => a.PostingDate).ThenByDescending(a => a.Name, StringComparer.Ordinal)
            .Select(a => SalesMapping.ToDto(a, orders[a.Id].ToList(), null, null)).ToList();
    }

    private async Task<Result<SugarAllocation>> BuildAllocationAsync(CreateAllocationCommand c, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var lines = new List<AllocationLine>();
        foreach (var input in c.Lines ?? [])
        {
            var buyer = await parties.GetAsync(input.BuyerId, cancellationToken).ConfigureAwait(false);
            if (buyer is null || buyer.CompanyId != c.CompanyId)
            {
                return Error.Validation("A buyer on the allocation is not one of the company's customers.");
            }

            if (buyer.Type != "Customer")
            {
                return Error.Validation($"{buyer.Name} is a {buyer.Type.ToLowerInvariant()}: sugar is allocated to customers.");
            }

            var product = await sugar.GetProductAsync(input.ProductId, cancellationToken).ConfigureAwait(false);
            if (product is null || product.CompanyId != c.CompanyId)
            {
                return Error.Validation("A product on the allocation is not one of the mill's products.");
            }

            if (!product.IsActive)
            {
                return Error.Validation($"{product.Code} is not active.");
            }

            var warehouse = product.ItemId is null || !stock.Available ? null : input.WarehouseId ?? product.WarehouseId;
            lines.Add(new AllocationLine(Guid.Empty, buyer.Id, buyer.Name, buyer.Tin, input.Channel, input.Region ?? string.Empty, product.Id, product.Code, product.Name,
                product.UnitKg, product.ItemId, warehouse, input.Qty, input.Price));
        }

        try
        {
            return SugarAllocation.Create(c.CompanyId, c.PeriodFrom, c.PeriodTo, c.Title, lines, c.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<SugarAllocationDto> AllocationDtoAsync(SugarAllocation allocation, CancellationToken cancellationToken)
    {
        var orders = (await sugar.LoadingOrdersAsync(allocation.CompanyId, allocation.Id, null, null, cancellationToken).ConfigureAwait(false))
            .Where(o => o.DocStatus == DocStatus.Submitted).ToList();
        var from = allocation.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<SugarAllocation>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = allocation.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<SugarAllocation>(allocation.Id, cancellationToken).ConfigureAwait(false) : null;
        return SalesMapping.ToDto(allocation, orders, from, by);
    }

    // ---------------------------------------------------------------- loading orders

    public async Task<Result<LoadingOrderDto>> Handle(CreateLoadingOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildOrderAsync(command, null, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var order = built.Value;
        if (await AmendAsync(order, command.AmendedFromId, sugar.GetLoadingOrderAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(order, OrderPattern, () => sugar.Add(order), cancellationToken).ConfigureAwait(false);
        return await OrderDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoadingOrderDto>> Handle(UpdateLoadingOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetLoadingOrderAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Loading order", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildOrderAsync(command.Body with { AmendedFromId = null }, draft.Id, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await OrderDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoadingOrderDto>> Handle(DeleteLoadingOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetLoadingOrderAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Loading order", command.Id);
        }

        var shown = await OrderDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>
    /// Checks the payment and the balance of the allocation again, submits the order and asks Accounting for the sales invoice, already paid. Two orders on one
    /// allocation submitted at once: the allocation is touched, so one of them waits and is checked again.
    /// </summary>
    public async Task<Result<LoadingOrderDto>> Handle(SubmitLoadingOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await AccessibleAsync(command.Id, sugar.GetLoadingOrderAsync, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Loading order", command.Id);
        }

        if (order.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{order.Name} is {order.DocStatus.ToString().ToLowerInvariant()}: only a draft is submitted.");
        }

        var allocation = await sugar.GetAllocationAsync(order.AllocationId, cancellationToken).ConfigureAwait(false);
        if (allocation is null || allocation.DocStatus != DocStatus.Submitted || allocation.Line(order.AllocationLineId) is not { } line)
        {
            return Error.Validation($"{order.AllocationNumber} is no longer a submitted allocation: the order cannot be submitted against it.");
        }

        var settings = await sugar.GetSettingsAsync(order.CompanyId, cancellationToken).ConfigureAwait(false) ?? SugarSettings.For(order.CompanyId);
        try
        {
            LoadingOrder.EnsureWithin(order.Qty, await AvailableAsync(allocation, line, order.Id, cancellationToken).ConfigureAwait(false), line);
            order.EnsurePaid();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await ledger.UnknownAccountAsync(order.CompanyId, [settings.SalesAccount, order.Payment.DepositAccount!], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return Error.Validation($"There is no account {unknown} to post to in the chart of accounts.");
        }

        try
        {
            order.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var p = order.Payment;
        UnitOfWork.Publish(new SugarSaleMade(order.Id, order.Name!, order.CompanyId, order.PostingDate, order.BuyerId, order.BuyerName, order.BuyerTin,
            $"{order.ProductName} × {order.Qty:0.###} · {order.Name} · {allocation.Title}", order.ItemId, order.Qty, order.Price, order.Net, order.Vat, p.Withheld,
            order.WithholdingPercent, settings.SalesAccount, p.DepositAccount!, $"{LoadingOrder.MethodName(p.Method)} {p.Reference}{(p.Bank is null ? string.Empty : $", {p.Bank}")}",
            Clock.GetUtcNow()));
        Touch(order);
        Touch(allocation);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await OrderDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A paid order nothing was loaded on: Accounting makes the credit note, and what the buyer paid is owed back to them.</summary>
    public async Task<Result<LoadingOrderDto>> Handle(CancelLoadingOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await AccessibleAsync(command.Id, sugar.GetLoadingOrderAsync, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Loading order", command.Id);
        }

        var drafts = (await sugar.GatePassesAsync(order.CompanyId, order.Id, null, null, cancellationToken).ConfigureAwait(false)).Where(g => g.DocStatus == DocStatus.Draft).ToList();
        if (drafts.Count > 0)
        {
            return Error.Validation($"{order.Name} has a gate pass in draft ({drafts[0].Name}): delete it first.");
        }

        var creditNote = Guid.CreateVersion7();
        try
        {
            order.CancelSale(creditNote);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var today = DateOnly.FromDateTime(Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime); // Addis Ababa
        UnitOfWork.Publish(new SugarSaleCancelled(order.Id, creditNote, order.Name!, order.CompanyId, today < order.PostingDate ? order.PostingDate : today, Clock.GetUtcNow()));
        Touch(order);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await OrderDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoadingOrderDto>> Handle(GetLoadingOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await AccessibleAsync(query.Id, sugar.GetLoadingOrderAsync, cancellationToken).ConfigureAwait(false);
        return order is null ? Error.NotFound("Loading order", query.Id) : await OrderDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<LoadingOrderDto>>> Handle(ListLoadingOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var orders = await sugar.LoadingOrdersAsync(query.CompanyId, query.AllocationId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var invoices = ledger.Available && orders.Count > 0
            ? await ledger.InvoiceNumbersAsync(query.CompanyId, orders.Select(o => o.Id).ToList(), cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, string>();
        return orders.Select(o => SalesMapping.ToDto(o, [], invoices.GetValueOrDefault(o.Id), null, null, null)).ToList();
    }

    public async Task<Result<SaleTermsDto>> Handle(LoadingOrderTermsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var allocation = await AccessibleAsync(query.AllocationId, sugar.GetAllocationAsync, cancellationToken).ConfigureAwait(false);
        if (allocation is null || allocation.CompanyId != query.CompanyId)
        {
            return Error.NotFound("Sugar allocation", query.AllocationId);
        }

        if (allocation.Line(query.AllocationLineId) is not { } line)
        {
            return Error.Validation($"That line is not on {allocation.Name}.");
        }

        var available = await AvailableAsync(allocation, line, query.ExcludingId, cancellationToken).ConfigureAwait(false);
        var vatPercent = await ledger.VatPercentAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var net = Rounding.ToCurrency(Math.Max(query.Qty, 0m) * line.Price);
        var vat = Rounding.ToCurrency(net * vatPercent / 100m);
        var terms = WithholdingTerms.EthiopianDefault;
        var buyer = await parties.GetAsync(line.BuyerId, cancellationToken).ConfigureAwait(false);
        var withheld = buyer is { IsSubjectToWithholding: true } && net > terms.GoodsThreshold ? Rounding.ToCurrency(net * terms.RatePercent / 100m) : 0m;
        return new SaleTermsDto(available, line.Price, vatPercent, net, vat, net + vat, withheld, terms.RatePercent, terms.GoodsThreshold);
    }

    private async Task<Result<LoadingOrder>> BuildOrderAsync(CreateLoadingOrderCommand c, Guid? excludingId, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var allocation = await sugar.GetAllocationAsync(c.AllocationId, cancellationToken).ConfigureAwait(false);
        if (allocation is null || allocation.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a submitted allocation of the company.");
        }

        var line = allocation.Line(c.AllocationLineId);
        var available = line is null ? 0m : await AvailableAsync(allocation, line, excludingId, cancellationToken).ConfigureAwait(false);
        var vatPercent = await ledger.VatPercentAsync(c.CompanyId, cancellationToken).ConfigureAwait(false);
        try
        {
            return LoadingOrder.Create(allocation, c.AllocationLineId, c.Date, c.Qty, available, vatPercent,
                c.Payment ?? new SalePayment(SalePaymentMethod.Cpo, null, null, null, 0m, null, 0m, null), c.TruckPlate, c.Driver, c.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    /// <summary>What is left of the line: its quantity less the submitted orders against it (the one being changed not counted).</summary>
    private async Task<decimal> AvailableAsync(SugarAllocation allocation, AllocationLine line, Guid? excludingId, CancellationToken cancellationToken) =>
        line.Qty - (await sugar.LoadingOrdersAsync(allocation.CompanyId, allocation.Id, null, null, cancellationToken).ConfigureAwait(false))
            .Where(o => o.AllocationLineId == line.Id && o.DocStatus == DocStatus.Submitted && o.Id != excludingId).Sum(o => o.Qty);

    private async Task<LoadingOrderDto> OrderDtoAsync(LoadingOrder order, CancellationToken cancellationToken)
    {
        var passes = await sugar.GatePassesAsync(order.CompanyId, order.Id, null, null, cancellationToken).ConfigureAwait(false);
        var ids = new List<Guid> { order.Id };
        if (order.CreditNoteId is { } cn)
        {
            ids.Add(cn);
        }

        var invoices = ledger.Available ? await ledger.InvoiceNumbersAsync(order.CompanyId, ids, cancellationToken).ConfigureAwait(false) : new Dictionary<Guid, string>();
        var from = order.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<LoadingOrder>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = order.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<LoadingOrder>(order.Id, cancellationToken).ConfigureAwait(false) : null;
        return SalesMapping.ToDto(order, passes, invoices.GetValueOrDefault(order.Id), order.CreditNoteId is { } c ? invoices.GetValueOrDefault(c) : null, from, by);
    }

    // ---------------------------------------------------------------- gate passes

    public async Task<Result<GatePassDto>> Handle(CreateGatePassCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildPassAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var pass = built.Value;
        if (await AmendAsync(pass, command.AmendedFromId, sugar.GetGatePassAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(pass, GatePassPattern, () => sugar.Add(pass), cancellationToken).ConfigureAwait(false);
        return await PassDtoAsync(pass, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GatePassDto>> Handle(UpdateGatePassCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetGatePassAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Gate pass", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildPassAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await PassDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GatePassDto>> Handle(DeleteGatePassCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetGatePassAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Gate pass", command.Id);
        }

        var shown = await PassDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>Counts the truck on the order (never beyond what was paid for) and takes the bags out of the warehouse, at their cost, to cost of sales.</summary>
    public async Task<Result<GatePassDto>> Handle(SubmitGatePassCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var pass = await AccessibleAsync(command.Id, sugar.GetGatePassAsync, cancellationToken).ConfigureAwait(false);
        if (pass is null)
        {
            return Error.NotFound("Gate pass", command.Id);
        }

        if (pass.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{pass.Name} is {pass.DocStatus.ToString().ToLowerInvariant()}: only a draft is submitted.");
        }

        var order = await sugar.GetLoadingOrderAsync(pass.LoadingOrderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.Validation($"{pass.LoadingOrderNumber} is not found.");
        }

        try
        {
            order.RecordLoading(pass.Qty);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        SugarStockMovement? issued = null;
        if (pass.IssuesStock && stock.Available)
        {
            var settings = await sugar.GetSettingsAsync(pass.CompanyId, cancellationToken).ConfigureAwait(false) ?? SugarSettings.For(pass.CompanyId);
            var (movement, problem) = await stock.IssueAsync(pass.CompanyId, pass.Name!, pass.PostingDate, settings.CostOfSalesAccount,
                [new SugarStockLine(pass.ItemId!.Value, pass.Qty, pass.WarehouseId!.Value)], cancellationToken).ConfigureAwait(false);
            if (movement is null)
            {
                return Error.Validation($"Stock did not let the bags out: {problem}");
            }

            issued = movement;
            pass.RecordIssue(movement.EntryId, movement.Number);
        }

        try
        {
            pass.Submit();
            Touch(pass);
            Touch(order);
            await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            if (issued is not null)
            {
                await stock.CancelAsync(issued.EntryId, cancellationToken).ConfigureAwait(false); // nothing leaves the warehouse on a pass that was not submitted
            }

            return Error.Validation(ex.Message);
        }

        return await PassDtoAsync(pass, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The truck did not leave, or came back: the bags return to the warehouse and to what is left to load on the order.</summary>
    public async Task<Result<GatePassDto>> Handle(CancelGatePassCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var pass = await AccessibleAsync(command.Id, sugar.GetGatePassAsync, cancellationToken).ConfigureAwait(false);
        if (pass is null)
        {
            return Error.NotFound("Gate pass", command.Id);
        }

        var order = await sugar.GetLoadingOrderAsync(pass.LoadingOrderId, cancellationToken).ConfigureAwait(false);
        try
        {
            pass.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (pass.StockEntryId is { } entry && await stock.CancelAsync(entry, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            return Error.Validation($"Stock did not take the bags back: {problem}");
        }

        if (order is not null)
        {
            order.UndoLoading(pass.Qty);
            Touch(order);
        }

        Touch(pass);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await PassDtoAsync(pass, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GatePassDto>> Handle(GetGatePassQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var pass = await AccessibleAsync(query.Id, sugar.GetGatePassAsync, cancellationToken).ConfigureAwait(false);
        return pass is null ? Error.NotFound("Gate pass", query.Id) : await PassDtoAsync(pass, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<GatePassDto>>> Handle(ListGatePassesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var passes = await sugar.GatePassesAsync(query.CompanyId, query.LoadingOrderId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return passes.Select(p => SalesMapping.ToDto(p, null, null, null)).ToList();
    }

    private async Task<Result<GatePass>> BuildPassAsync(CreateGatePassCommand c, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var order = await sugar.GetLoadingOrderAsync(c.LoadingOrderId, cancellationToken).ConfigureAwait(false);
        if (order is null || order.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a submitted loading order of the company.");
        }

        try
        {
            return GatePass.Create(order, c.Date, c.Qty, c.TruckPlate, c.Trailer, c.Driver, c.DriverLicence, c.CheckedBy, c.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<GatePassDto> PassDtoAsync(GatePass pass, CancellationToken cancellationToken)
    {
        var order = await sugar.GetLoadingOrderAsync(pass.LoadingOrderId, cancellationToken).ConfigureAwait(false);
        var from = pass.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<GatePass>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = pass.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<GatePass>(pass.Id, cancellationToken).ConfigureAwait(false) : null;
        return SalesMapping.ToDto(pass, order, from, by);
    }

    // ---------------------------------------------------------------- report

    /// <summary>The orders of the period by buyer, product and region, against what was allocated to them, with the totals by region and by channel.</summary>
    public async Task<Result<SugarSalesReportDto>> Handle(SugarSalesReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From)
        {
            return Error.Validation("The period cannot end before it starts.");
        }

        var orders = (await sugar.LoadingOrdersAsync(query.CompanyId, null, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(o => o.DocStatus == DocStatus.Submitted).ToList();
        var allocated = (await sugar.AllocationsAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(a => a.DocStatus == DocStatus.Submitted).SelectMany(a => a.Lines).ToList();
        var keys = orders.Select(o => (o.BuyerId, o.ProductCode, Region: o.Region.ToUpperInvariant()))
            .Concat(allocated.Select(l => (l.BuyerId, l.ProductCode, Region: l.Region.ToUpperInvariant()))).Distinct().ToList();
        var rows = keys.Select(k =>
        {
            var mine = orders.Where(o => o.BuyerId == k.BuyerId && o.ProductCode == k.ProductCode && string.Equals(o.Region, k.Region, StringComparison.OrdinalIgnoreCase)).ToList();
            var lines = allocated.Where(l => l.BuyerId == k.BuyerId && l.ProductCode == k.ProductCode && string.Equals(l.Region, k.Region, StringComparison.OrdinalIgnoreCase)).ToList();
            var (name, channel, region, product) = mine.Count > 0
                ? (mine[0].BuyerName, mine[0].Channel, mine[0].Region, mine[0].ProductName)
                : (lines[0].BuyerName, lines[0].Channel, lines[0].Region, lines[0].ProductName);
            return new SugarSalesRowDto(k.BuyerId, name, channel.ToString(), region, k.ProductCode, product, lines.Sum(l => l.Qty), mine.Sum(o => o.Qty), mine.Sum(o => o.Tonnes),
                mine.Sum(o => o.Net), mine.Sum(o => o.Vat), mine.Sum(o => o.Loaded), mine.Count);
        }).OrderByDescending(r => r.Tonnes).ThenBy(r => r.BuyerName, StringComparer.OrdinalIgnoreCase).ToList();
        static List<SugarSalesTotalDto> By(IEnumerable<LoadingOrder> orders, Func<LoadingOrder, string> key) =>
            orders.GroupBy(key, StringComparer.OrdinalIgnoreCase).Select(g => new SugarSalesTotalDto(g.First() is var first ? key(first) : g.Key, g.Sum(o => o.Tonnes), g.Sum(o => o.Net)))
                .OrderByDescending(t => t.Tonnes).ToList();
        return new SugarSalesReportDto(query.From, query.To, rows, orders.Sum(o => o.Tonnes), orders.Sum(o => o.Net), orders.Sum(o => o.Vat),
            orders.Sum(o => Math.Round(o.Loaded * o.UnitKg / 1000m, 3, MidpointRounding.AwayFromZero)), By(orders, o => o.Region), By(orders, o => o.Channel.ToString()));
    }
}

internal static class SalesMapping
{
    public static SugarAllocationDto ToDto(SugarAllocation a, IReadOnlyList<LoadingOrder> submitted, DocumentLink? from, DocumentLink? by)
    {
        var lines = a.Lines.Select(l =>
        {
            var orders = submitted.Where(o => o.AllocationLineId == l.Id).ToList();
            var ordered = orders.Sum(o => o.Qty);
            return new AllocationLineDto(l.Id, l.BuyerId, l.BuyerName, l.BuyerTin, l.Channel.ToString(), l.Region, l.ProductId, l.ProductCode, l.ProductName, l.UnitKg, l.WarehouseId,
                l.Qty, l.Tonnes, l.Price, l.Amount, ordered, orders.Sum(o => o.Loaded), l.Qty - ordered);
        }).ToList();
        return new SugarAllocationDto(a.Id, a.CompanyId, a.Name, a.DocStatus.ToString(), a.PostingDate, a.PeriodTo, a.Title, a.Remark, lines, a.Qty, a.Tonnes, a.Amount,
            lines.Sum(l => l.Ordered), lines.Sum(l => l.Loaded), lines.Sum(l => l.Balance), submitted.Count, from?.Id ?? a.AmendedFromId, from?.Number, by?.Id, by?.Number);
    }

    public static LoadingOrderDto ToDto(LoadingOrder o, IReadOnlyList<GatePass> passes, string? invoice, string? creditNote, DocumentLink? from, DocumentLink? by)
    {
        var p = o.Payment;
        return new LoadingOrderDto(o.Id, o.CompanyId, o.Name, o.DocStatus.ToString(), o.PostingDate, o.AllocationId, o.AllocationNumber, o.AllocationLineId, o.BuyerId, o.BuyerName,
            o.BuyerTin, o.Channel.ToString(), o.Region, o.ProductId, o.ProductCode, o.ProductName, o.UnitKg, o.WarehouseId, o.Qty, o.Tonnes, o.Price, o.Net, o.VatPercent, o.Vat,
            o.Total, o.Payable, new SalePaymentDto(p.Method.ToString(), p.Reference, p.Bank, p.PaidOn, p.Amount, p.DepositAccount, p.Withheld, p.WithholdingReceipt), o.IsPaid,
            o.TruckPlate, o.Driver, o.Remark, o.Loaded, o.Remaining,
            passes.OrderBy(g => g.PostingDate).ThenBy(g => g.Name, StringComparer.Ordinal)
                .Select(g => new GatePassSummaryDto(g.Id, g.Name, g.DocStatus.ToString(), g.PostingDate, g.Qty, g.TruckPlate, g.Driver)).ToList(),
            invoice, creditNote, from?.Id ?? o.AmendedFromId, from?.Number, by?.Id, by?.Number);
    }

    public static GatePassDto ToDto(GatePass g, LoadingOrder? order, DocumentLink? from, DocumentLink? by) =>
        new(g.Id, g.CompanyId, g.Name, g.DocStatus.ToString(), g.PostingDate, g.LoadingOrderId, g.LoadingOrderNumber, g.BuyerId, g.BuyerName, g.ProductId, g.ProductCode,
            g.ProductName, g.UnitKg, g.WarehouseId, g.Qty, g.Tonnes, g.TruckPlate, g.Trailer, g.Driver, g.DriverLicence, g.CheckedBy, g.Remark, g.StockEntryId, g.StockEntryNumber,
            order?.Qty ?? 0m, order?.Loaded ?? 0m, from?.Id ?? g.AmendedFromId, from?.Number, by?.Id, by?.Number);
}
