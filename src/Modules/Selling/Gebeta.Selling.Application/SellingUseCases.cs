using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Orders;
using Gebeta.SharedKernel;

namespace Gebeta.Selling.Application;

public interface ISellingUnitOfWork : IUnitOfWork;

public interface ISellingNumbers : IDocumentNumbers;

/// <summary>Fulfilment of sales orders from the modules that hold it (Stock: delivered; Accounting: billed), or nothing when they are not installed.</summary>
public interface IOrderFulfilment
{
    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> DeliveredAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken);
}

/// <summary>What the customer pays for a net amount: VAT added at the company's rate (see <see cref="ISalesVatRate"/>).</summary>
public interface IOrderVat
{
    Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken);
}

public static class OrderVat
{
    /// <summary>The net amount with VAT at <paramref name="vatPercent"/>, to the santim.</summary>
    public static decimal Gross(decimal net, decimal vatPercent) => Rounding.ToCurrency(net * (1m + vatPercent / 100m));
}

/// <summary>Whether a sales order fits the customer's credit limit, with VAT added as the customer will pay it.</summary>
public sealed record SalesOrderCreditQuery(Guid CompanyId, Guid CustomerId, decimal NetAmount) : IQuery<CreditCheck>;

/// <param name="Rate">The rate before discount (the list price); the customer pays it less <paramref name="DiscountPercent"/>.</param>
/// <param name="Unit">One of the item's other units when the quantity and rate are in it; null for the stock unit.</param>
public sealed record SalesOrderLineInput(Guid ItemId, decimal Qty, decimal Rate, Guid? WarehouseId, decimal? DiscountPercent = null, string? Unit = null)
{
    /// <summary>The line as a quotation wrote it, with the unit's size then (the item may say another now). Never read from a request.</summary>
    internal PackedQty? Quoted { get; init; }
}

public sealed record CreateSalesOrderCommand(Guid CompanyId, Guid CustomerId, DateOnly OrderDate, DateOnly? DeliveryDate, IReadOnlyList<SalesOrderLineInput> Lines, string? Remark,
    Guid? AmendedFromId = null)
    : ICommand<SalesOrderDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateSalesOrderCommand(Guid Id, CreateSalesOrderCommand Body) : ICommand<SalesOrderDto>;

public sealed record DeleteSalesOrderCommand(Guid Id) : ICommand<SalesOrderDto>;

public enum SalesOrderAction
{
    Submit,
    Cancel,
    Close,
    Reopen,
}

public sealed record SalesOrderActionCommand(Guid Id, SalesOrderAction Action) : ICommand<SalesOrderDto>;

public sealed record GetSalesOrderQuery(Guid Id) : IQuery<SalesOrderDto>;

public sealed record ListSalesOrdersQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<SalesOrderDto>>;

public sealed class SalesOrderHandler(
    ISalesOrderRepository orders,
    IItemDirectory items,
    IPartyDirectory parties,
    IOrderFulfilment fulfilment,
    ICustomerCredit credit,
    IOrderVat vat,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISellingNumbers numbers,
    ISellingUnitOfWork unitOfWork,
    TimeProvider clock,
    SalesReservations reservations)
    : ICommandHandler<CreateSalesOrderCommand, SalesOrderDto>,
      ICommandHandler<UpdateSalesOrderCommand, SalesOrderDto>,
      ICommandHandler<DeleteSalesOrderCommand, SalesOrderDto>,
      ICommandHandler<SalesOrderActionCommand, SalesOrderDto>,
      IQueryHandler<GetSalesOrderQuery, SalesOrderDto>,
      IQueryHandler<ListSalesOrdersQuery, IReadOnlyList<SalesOrderDto>>,
      IQueryHandler<SalesOrderCreditQuery, CreditCheck>
{
    public const string DefaultPattern = "SO-.FY.-.#####";

    public async Task<Result<SalesOrderDto>> Handle(CreateSalesOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var order = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, order, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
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

    public async Task<Result<SalesOrderDto>> Handle(UpdateSalesOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Sales order", command.Id);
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

    public async Task<Result<SalesOrderDto>> Handle(DeleteSalesOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Sales order", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    private async Task<SalesOrderDto> ToDtoAsync(SalesOrder order, CancellationToken cancellationToken) =>
        (await ToDtosAsync([order], cancellationToken).ConfigureAwait(false))[0];

    /// <summary>An order from the fields of the form, checked, not yet numbered or saved.</summary>
    private async Task<Result<SalesOrder>> BuildAsync(CreateSalesOrderCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var customer = await parties.GetAsync(command.CustomerId, cancellationToken).ConfigureAwait(false);
        if (customer is null || customer.CompanyId != command.CompanyId || customer.Type == "Supplier")
        {
            return Error.Validation("Choose a customer of this company.");
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<SalesOrderLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            var discount = l.DiscountPercent ?? 0m;
            var written = l.Quoted is { } quoted ? WrittenQty.From(quoted, item.Code) : item.Read(l.Unit, l.Qty, l.Rate);
            if (written.IsFailure)
            {
                return written.Error!;
            }

            var (qty, rate, pack) = written.Value;
            var net = pack is null ? Math.Round(rate * (1m - discount / 100m), 4, MidpointRounding.AwayFromZero) : pack.PerStockUnit(pack.NetRate(discount));
            lines.Add(new SalesOrderLine(item.Id, item.Code, item.Name, item.Uom, qty, net, l.WarehouseId, rate, discount, pack));
        }

        try
        {
            return SalesOrder.Create(command.CompanyId, customer.Id, customer.Name, command.OrderDate, command.DeliveryDate ?? command.OrderDate, lines, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public async Task<Result<SalesOrderDto>> Handle(SalesOrderActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Sales order", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case SalesOrderAction.Submit:
                    if (order.DocStatus == DocStatus.Draft
                        && await credit.EnsureWithinLimitAsync(order.CompanyId, order.CustomerId,
                            OrderVat.Gross(order.NetTotal, await vat.VatPercentAsync(order.CompanyId, cancellationToken).ConfigureAwait(false)), null, cancellationToken)
                            .ConfigureAwait(false) is { IsFailure: true } over)
                    {
                        return over.Error!;
                    }

                    if (order.DocStatus == DocStatus.Draft && await reservations.RefusalAsync(order, cancellationToken).ConfigureAwait(false) is { } shortage)
                    {
                        return Error.Validation(shortage);
                    }

                    order.Submit();
                    break;
                case SalesOrderAction.Close: order.Close(); break;
                case SalesOrderAction.Reopen: order.Reopen(); break;
                default:
                    var delivered = await fulfilment.DeliveredAsync(order.CompanyId, [order.Name!], cancellationToken).ConfigureAwait(false);
                    var billed = await fulfilment.BilledAsync(order.CompanyId, [order.Name!], cancellationToken).ConfigureAwait(false);
                    if (delivered.GetValueOrDefault(order.Name!)?.Any(q => q.Qty != 0m) == true || billed.GetValueOrDefault(order.Name!)?.Any(q => q.Qty != 0m) == true)
                    {
                        return Error.Validation("Goods have been delivered or billed against this order; close it instead of cancelling.");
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
        return await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SalesOrderDto>> Handle(GetSalesOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return order is null ? Error.NotFound("Sales order", query.Id) : await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SalesOrderDto>>> Handle(ListSalesOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await orders.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<SalesOrderDto>>(await ToDtosAsync(list, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<CreditCheck>> Handle(SalesOrderCreditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var gross = OrderVat.Gross(Math.Max(0m, query.NetAmount), await vat.VatPercentAsync(query.CompanyId, cancellationToken).ConfigureAwait(false));
        var check = await credit.CheckAsync(query.CompanyId, query.CustomerId, gross, null, cancellationToken).ConfigureAwait(false);
        return check is null ? Error.NotFound("Customer", query.CustomerId) : check;
    }

    private async Task<SalesOrder?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return order is not null && await access.CanAccessAsync(order.CompanyId, cancellationToken).ConfigureAwait(false) ? order : null;
    }

    private async Task<List<SalesOrderDto>> ToDtosAsync(IReadOnlyList<SalesOrder> list, CancellationToken cancellationToken)
    {
        var live = list.Where(o => o.DocStatus != DocStatus.Draft && o.Name is not null).ToList();
        var delivered = new Dictionary<string, IReadOnlyList<OrderedItemQty>>();
        var billed = new Dictionary<string, IReadOnlyList<OrderedItemQty>>();
        foreach (var company in live.GroupBy(o => o.CompanyId))
        {
            var names = company.Select(o => o.Name!).ToList();
            foreach (var kv in await fulfilment.DeliveredAsync(company.Key, names, cancellationToken).ConfigureAwait(false))
            {
                delivered[kv.Key] = kv.Value;
            }

            foreach (var kv in await fulfilment.BilledAsync(company.Key, names, cancellationToken).ConfigureAwait(false))
            {
                billed[kv.Key] = kv.Value;
            }
        }

        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        static Dictionary<Guid, decimal> Sum(IReadOnlyList<OrderedItemQty>? q) =>
            (q ?? []).GroupBy(x => x.ItemId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        return list.Select(o =>
        {
            var r = Sum(o.Name is null ? null : delivered.GetValueOrDefault(o.Name));
            var b = Sum(o.Name is null ? null : billed.GetValueOrDefault(o.Name));
            var (from, by) = links.GetValueOrDefault(o.Id);
            return new SalesOrderDto(o.Id, o.Name, o.CompanyId, o.CustomerId, o.CustomerName, o.PostingDate, o.DeliveryDate, o.DocStatus.ToString(), o.StateFor(r, b).ToString(),
                o.Lines.Select(l => new SalesOrderLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.Rate, l.Amount, l.WarehouseId,
                    r.GetValueOrDefault(l.ItemId), b.GetValueOrDefault(l.ItemId), l.ListRate == 0m ? l.Rate : l.ListRate, l.DiscountPercent,
                    l.Pack?.Uom, l.Pack?.Size, l.Pack?.Qty, l.Pack?.Rate)).ToList(),
                o.NetTotal, o.PercentOf(r), o.PercentOf(b), o.Remark, o.AmendedFromId, from?.Number, by?.Id, by?.Number);
        }).ToList();
    }
}
