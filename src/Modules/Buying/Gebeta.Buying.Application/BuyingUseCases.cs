using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Agreements;
using Gebeta.Buying.Domain.Orders;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Application;

public interface IBuyingUnitOfWork : IUnitOfWork;

public interface IBuyingNumbers : IDocumentNumbers;

/// <summary>Fulfilment of purchase orders from the modules that hold it (Stock: received; Accounting: billed), or nothing when they are not installed.</summary>
public interface IOrderFulfilment
{
    /// <summary>False without Stock: nothing is ever received, so billing cannot be compared with receipts.</summary>
    bool ReceiptsTracked { get; }

    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> ReceivedAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken);
}

/// <param name="Unit">One of the item's other units when the quantity and rate are in it; null for the stock unit.</param>
public sealed record PurchaseOrderLineInput(Guid ItemId, decimal Qty, decimal Rate, Guid? WarehouseId, string? Unit = null);

/// <summary>Material requests a purchase order may name (from Stock, when installed; otherwise none are found).</summary>
public interface IMaterialRequests
{
    Task<MaterialRequestInfo?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken);
}

public sealed record CreatePurchaseOrderCommand(Guid CompanyId, Guid SupplierId, DateOnly OrderDate, DateOnly? RequiredBy, IReadOnlyList<PurchaseOrderLineInput> Lines, string? Remark,
    Guid? AgreementId = null, string? MaterialRequestNumber = null, string? RfqNumber = null, Guid? AmendedFromId = null)
    : ICommand<PurchaseOrderDto>;

/// <summary>A draft order changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdatePurchaseOrderCommand(Guid Id, CreatePurchaseOrderCommand Body) : ICommand<PurchaseOrderDto>;

public sealed record DeletePurchaseOrderCommand(Guid Id) : ICommand<PurchaseOrderDto>;

/// <summary>The approver's decision on an order waiting for approval: approve (it is submitted) or reject with a reason.</summary>
public sealed record DecidePurchaseOrderCommand(Guid Id, bool Approve, string? Reason) : ICommand<PurchaseOrderDto>;

public sealed record GetApprovalPolicyQuery(Guid CompanyId) : IQuery<ApprovalPolicyDto>;

public sealed record SetApprovalPolicyCommand(Guid CompanyId, decimal? Threshold) : ICommand<ApprovalPolicyDto>;

public enum PurchaseOrderAction
{
    Submit,
    Cancel,
    Close,
    Reopen,
}

public sealed record PurchaseOrderActionCommand(Guid Id, PurchaseOrderAction Action) : ICommand<PurchaseOrderDto>;

public sealed record GetPurchaseOrderQuery(Guid Id) : IQuery<PurchaseOrderDto>;

public sealed record ListPurchaseOrdersQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<PurchaseOrderDto>>;

public sealed class PurchaseOrderHandler(
    IPurchaseOrderRepository orders,
    IBlanketAgreementRepository agreements,
    IItemDirectory items,
    IPartyDirectory parties,
    IOrderFulfilment fulfilment,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IBuyingNumbers numbers,
    IBuyingUnitOfWork unitOfWork,
    TimeProvider clock,
    IMaterialRequests requests,
    INotifier? notifier = null)
    : ICommandHandler<CreatePurchaseOrderCommand, PurchaseOrderDto>,
      ICommandHandler<PurchaseOrderActionCommand, PurchaseOrderDto>,
      ICommandHandler<UpdatePurchaseOrderCommand, PurchaseOrderDto>,
      ICommandHandler<DeletePurchaseOrderCommand, PurchaseOrderDto>,
      IQueryHandler<GetPurchaseOrderQuery, PurchaseOrderDto>,
      IQueryHandler<ListPurchaseOrdersQuery, IReadOnlyList<PurchaseOrderDto>>,
      ICommandHandler<DecidePurchaseOrderCommand, PurchaseOrderDto>,
      IQueryHandler<GetApprovalPolicyQuery, ApprovalPolicyDto>,
      ICommandHandler<SetApprovalPolicyCommand, ApprovalPolicyDto>
{
    public const string DefaultPattern = "PO-.FY.-.#####";

    public async Task<Result<PurchaseOrderDto>> Handle(CreatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var order = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, order, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        order.AssignName(await numbers.NextAsync(command.CompanyId, order.DocumentType, DefaultPattern, command.OrderDate, cancellationToken).ConfigureAwait(false));
        order.CreatedAt = clock.GetUtcNow();
        order.CreatedBy = currentUser.Username;
        orders.Add(order);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Editing an order sent for approval or rejected takes it back to a plain draft: it is sent for approval again.</summary>
    public async Task<Result<PurchaseOrderDto>> Handle(UpdatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Purchase order", command.Id);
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

    public async Task<Result<PurchaseOrderDto>> Handle(DeletePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Purchase order", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>An order from the fields of the form, checked, not yet numbered or saved.</summary>
    private async Task<Result<PurchaseOrder>> BuildAsync(CreatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var supplier = await parties.GetAsync(command.SupplierId, cancellationToken).ConfigureAwait(false);
        if (supplier is null || supplier.CompanyId != command.CompanyId || supplier.Type == "Customer")
        {
            return Error.Validation("Choose a supplier of this company.");
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<PurchaseOrderLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            var written = item.Read(l.Unit, l.Qty, l.Rate);
            if (written.IsFailure)
            {
                return written.Error!;
            }

            lines.Add(new PurchaseOrderLine(item.Id, item.Code, item.Name, item.Uom, written.Value.Qty, written.Value.Rate, l.WarehouseId, written.Value.Pack));
        }

        PurchaseOrder order;
        try
        {
            order = PurchaseOrder.Create(command.CompanyId, supplier.Id, supplier.Name, command.OrderDate, command.RequiredBy ?? command.OrderDate, lines, command.Remark,
                command.AgreementId, command.MaterialRequestNumber);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (command.AgreementId is { } agreementId)
        {
            // An early answer; submitting checks again under a lock.
            var agreement = await agreements.GetAsync(agreementId, cancellationToken).ConfigureAwait(false);
            if (agreement is null || agreement.CompanyId != command.CompanyId)
            {
                return Error.Validation("Choose an agreement of this company.");
            }

            if (await CheckCallOffAsync(agreement, order, cancellationToken).ConfigureAwait(false) is { } refusal)
            {
                return Error.Validation(refusal);
            }
        }

        if (order.MaterialRequestNumber is { } requestNumber)
        {
            // Ordering more than requested is allowed (pack sizes, minimum order quantities); items not requested are not.
            var request = await requests.FindAsync(command.CompanyId, requestNumber, cancellationToken).ConfigureAwait(false);
            if (request is null)
            {
                return Error.Validation($"Material request {requestNumber} was not found.");
            }

            if (!request.IsOpenForOrdering)
            {
                return Error.Validation($"{request.Number} is not an approved purchase request still open; it cannot be ordered against.");
            }

            if (order.Lines.FirstOrDefault(l => request.Lines.All(r => r.ItemId != l.ItemId)) is { } extra)
            {
                return Error.Validation($"{extra.ItemCode} is not on {request.Number}.");
            }
        }

        if (!string.IsNullOrWhiteSpace(command.RfqNumber))
        {
            order.FromRfq(command.RfqNumber.Trim());
        }

        return order;
    }

    public async Task<Result<PurchaseOrderDto>> Handle(PurchaseOrderActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Purchase order", command.Id);
        }

        // Submitting an order that calls off against an agreement takes a lock on the agreement, so two orders cannot overdraw it together.
        await using var transaction = command.Action == PurchaseOrderAction.Submit && order.AgreementId is not null
            ? await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;
        try
        {
            switch (command.Action)
            {
                case PurchaseOrderAction.Submit:
                    if (order.AgreementId is { } agreementId)
                    {
                        var agreement = await agreements.GetLockedAsync(agreementId, cancellationToken).ConfigureAwait(false);
                        if (agreement is null)
                        {
                            return Error.Validation("The agreement of this order no longer exists.");
                        }

                        if (await CheckCallOffAsync(agreement, order, cancellationToken).ConfigureAwait(false) is { } refusal)
                        {
                            return Error.Validation(refusal);
                        }
                    }

                    var policy = await orders.ApprovalPolicyAsync(order.CompanyId, cancellationToken).ConfigureAwait(false);
                    if (policy?.Requires(order.NetTotal) == true && order.Approval != ApprovalStatus.Approved)
                    {
                        order.RequestApproval(currentUser.Username ?? "unknown"); // stays a draft until someone else approves it
                    }
                    else
                    {
                        order.Submit();
                    }

                    break;
                case PurchaseOrderAction.Close: order.Close(); break;
                case PurchaseOrderAction.Reopen: order.Reopen(); break;
                default:
                    var received = await fulfilment.ReceivedAsync(order.CompanyId, [order.Name!], cancellationToken).ConfigureAwait(false);
                    var billed = await fulfilment.BilledAsync(order.CompanyId, [order.Name!], cancellationToken).ConfigureAwait(false);
                    if (received.GetValueOrDefault(order.Name!)?.Any(q => q.Qty != 0m) == true || billed.GetValueOrDefault(order.Name!)?.Any(q => q.Qty != 0m) == true)
                    {
                        return Error.Validation("Goods have been received or billed against this order; close it instead of cancelling.");
                    }

                    order.Cancel();
                    break;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        order.ModifiedAt = clock.GetUtcNow();
        order.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        // Tell whoever created the order when someone else cancels it. After the cancellation is saved; the notifier never fails the action.
        if (command.Action == PurchaseOrderAction.Cancel && order.CreatedBy is { Length: > 0 } creator
            && !string.Equals(creator, currentUser.Username, StringComparison.OrdinalIgnoreCase))
        {
            await (notifier ?? NoNotifier.Instance).NotifyUserAsync(order.CompanyId, creator,
                new NotificationMessage($"Purchase order cancelled · የግዢ ትዕዛዝ ተሰርዟል: {order.Name}", string.Join(" · ", new[] { order.SupplierName, currentUser.Username }.Where(x => x is { Length: > 0 })),
                    "PurchaseOrder", order.Id, NotificationSeverity.Warning), cancellationToken).ConfigureAwait(false);
        }

        return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PurchaseOrderDto>> Handle(DecidePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Purchase order", command.Id);
        }

        await using var transaction = command.Approve && order.AgreementId is not null ? await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
        try
        {
            if (command.Approve)
            {
                if (order.AgreementId is { } agreementId)
                {
                    var agreement = await agreements.GetLockedAsync(agreementId, cancellationToken).ConfigureAwait(false);
                    if (agreement is null)
                    {
                        return Error.Validation("The agreement of this order no longer exists.");
                    }

                    if (await CheckCallOffAsync(agreement, order, cancellationToken).ConfigureAwait(false) is { } refusal)
                    {
                        return Error.Validation(refusal);
                    }
                }

                order.Approve(currentUser.Username ?? "unknown", clock.GetUtcNow());
            }
            else
            {
                order.Reject(currentUser.Username ?? "unknown", command.Reason ?? string.Empty);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        order.ModifiedAt = clock.GetUtcNow();
        order.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        // Whoever sent the order for approval hears the decision.
        if (order.ApprovalRequestedBy is { Length: > 0 } requester)
        {
            await (notifier ?? NoNotifier.Instance).NotifyUserAsync(order.CompanyId, requester, new NotificationMessage(
                command.Approve ? $"Purchase order approved · የግዢ ትዕዛዝ ጸድቋል: {order.Name}" : $"Purchase order rejected · የግዢ ትዕዛዝ አልጸደቀም: {order.Name}",
                command.Approve ? $"{order.SupplierName} · {currentUser.Username}" : $"{currentUser.Username}: {order.RejectReason}",
                "PurchaseOrder", order.Id, command.Approve ? NotificationSeverity.Info : NotificationSeverity.Warning), cancellationToken).ConfigureAwait(false);
        }

        return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ApprovalPolicyDto>> Handle(GetApprovalPolicyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return new ApprovalPolicyDto((await orders.ApprovalPolicyAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))?.Threshold);
    }

    public async Task<Result<ApprovalPolicyDto>> Handle(SetApprovalPolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var policy = await orders.ApprovalPolicyAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (policy is null)
        {
            policy = PurchaseApprovalPolicy.For(command.CompanyId);
            policy.CreatedAt = clock.GetUtcNow();
            policy.CreatedBy = currentUser.Username;
            orders.Add(policy);
        }

        try
        {
            policy.Change(command.Threshold);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        policy.ModifiedAt = clock.GetUtcNow();
        policy.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ApprovalPolicyDto(policy.Threshold);
    }

    public async Task<Result<PurchaseOrderDto>> Handle(GetPurchaseOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return order is null ? Error.NotFound("Purchase order", query.Id) : await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<PurchaseOrderDto>>> Handle(ListPurchaseOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await orders.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<PurchaseOrderDto>>(await ToDtosAsync(list, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Why the order may not call off against the agreement as it stands, or null when it may.</summary>
    private async Task<string?> CheckCallOffAsync(BlanketAgreement agreement, PurchaseOrder order, CancellationToken cancellationToken)
    {
        var called = await orders.CalledOffAsync([agreement.Id], cancellationToken).ConfigureAwait(false);
        try
        {
            agreement.CheckCallOff(order.SupplierId, order.PostingDate, order.Lines, BlanketAgreement.Summarise(called.GetValueOrDefault(agreement.Id) ?? []));
            return null;
        }
        catch (DomainException ex)
        {
            return ex.Message;
        }
    }

    private async Task<PurchaseOrder?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return order is not null && await access.CanAccessAsync(order.CompanyId, cancellationToken).ConfigureAwait(false) ? order : null;
    }

    private async Task<PurchaseOrderDto> ToDtoAsync(PurchaseOrder order, CancellationToken cancellationToken) =>
        (await ToDtosAsync([order], cancellationToken).ConfigureAwait(false))[0];

    private async Task<List<PurchaseOrderDto>> ToDtosAsync(IReadOnlyList<PurchaseOrder> list, CancellationToken cancellationToken)
    {
        var live = list.Where(o => o.DocStatus != DocStatus.Draft && o.Name is not null).ToList();
        var received = new Dictionary<string, IReadOnlyList<OrderedItemQty>>();
        var billed = new Dictionary<string, IReadOnlyList<OrderedItemQty>>();
        foreach (var company in live.GroupBy(o => o.CompanyId))
        {
            var names = company.Select(o => o.Name!).ToList();
            foreach (var kv in await fulfilment.ReceivedAsync(company.Key, names, cancellationToken).ConfigureAwait(false))
            {
                received[kv.Key] = kv.Value;
            }

            foreach (var kv in await fulfilment.BilledAsync(company.Key, names, cancellationToken).ConfigureAwait(false))
            {
                billed[kv.Key] = kv.Value;
            }
        }

        var agreementNumbers = (await agreements.GetManyAsync(list.Where(o => o.AgreementId is not null).Select(o => o.AgreementId!.Value).Distinct().ToList(), cancellationToken)
            .ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Name);
        // Goods billed beyond what was received (three-way match): shown on the order as an exception. Services are never received, so only goods count.
        var goods = new HashSet<Guid>();
        if (fulfilment.ReceiptsTracked)
        {
            foreach (var company in live.Select(o => o.CompanyId).Distinct())
            {
                goods.UnionWith((await items.ListAsync(company, cancellationToken).ConfigureAwait(false)).Where(i => i.IsStockItem).Select(i => i.Id));
            }
        }

        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);

        static Dictionary<Guid, decimal> Sum(IReadOnlyList<OrderedItemQty>? q) =>
            (q ?? []).GroupBy(x => x.ItemId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        return list.Select(o =>
        {
            var r = Sum(o.Name is null ? null : received.GetValueOrDefault(o.Name));
            var b = Sum(o.Name is null ? null : billed.GetValueOrDefault(o.Name));
            var (from, by) = links.GetValueOrDefault(o.Id);
            return new PurchaseOrderDto(o.Id, o.Name, o.CompanyId, o.SupplierId, o.SupplierName, o.PostingDate, o.RequiredBy, o.DocStatus.ToString(), o.StateFor(r, b).ToString(),
                o.Lines.Select(l => new PurchaseOrderLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.Rate, l.Amount, l.WarehouseId,
                    r.GetValueOrDefault(l.ItemId), b.GetValueOrDefault(l.ItemId), l.Pack?.Uom, l.Pack?.Size, l.Pack?.Qty, l.Pack?.Rate)).ToList(),
                o.NetTotal, o.PercentOf(r), o.PercentOf(b), o.Remark, o.AgreementId, o.AgreementId is { } a ? agreementNumbers.GetValueOrDefault(a) : null,
                o.Lines.Any(l => goods.Contains(l.ItemId) && b.GetValueOrDefault(l.ItemId) > r.GetValueOrDefault(l.ItemId)), o.MaterialRequestNumber,
                o.Approval.ToString(), o.ApprovalRequestedBy, o.ApprovedBy, o.ApprovedAt, o.RejectReason, o.RfqNumber, o.CreatedBy,
                o.AmendedFromId, from?.Number, by?.Id, by?.Number);
        }).ToList();
    }
}
