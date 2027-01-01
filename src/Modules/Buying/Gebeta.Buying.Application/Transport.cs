using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Orders;
using Gebeta.Buying.Domain.Transport;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Application;

public sealed record TransportLineInput(Guid ItemId, decimal Qty);

/// <param name="DistanceKm">Taken from the route distances when both ends are our warehouses and none is given.</param>
/// <param name="Quintals">The weight loaded, if known; otherwise given on delivery.</param>
public sealed record CreateTransportOrderCommand(Guid CompanyId, DateOnly Date, Guid TransporterId, Guid? FromWarehouseId, string? FromPlace, Guid ToWarehouseId,
    decimal? DistanceKm, decimal RatePerQuintalKm, decimal? Quintals, IReadOnlyList<TransportLineInput>? Lines, Guid? PurchaseOrderId, string? DispatchReference,
    string? PlateNumber, string? DriverName, string? DriverPhone, string? Remark, Guid? AmendedFromId = null) : ICommand<TransportOrderDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateTransportOrderCommand(Guid Id, CreateTransportOrderCommand Body) : ICommand<TransportOrderDto>;

public sealed record DeleteTransportOrderCommand(Guid Id) : ICommand<TransportOrderDto>;

public enum TransportAction
{
    Submit,
    Cancel,
}

public sealed record TransportActionCommand(Guid Id, TransportAction Action) : ICommand<TransportOrderDto>;

public sealed record ChangeDestinationCommand(Guid Id, Guid WarehouseId, decimal? DistanceKm, string Reason) : ICommand<TransportOrderDto>;

public sealed record DeliverTransportCommand(Guid Id, DateOnly Date, decimal? Quintals, IReadOnlyList<decimal>? DeliveredQtys) : ICommand<TransportOrderDto>;

/// <summary>Links the transporter's bill: a purchase invoice of this company from the transporter.</summary>
public sealed record RecordTransportBillCommand(Guid Id, Guid InvoiceId) : ICommand<TransportOrderDto>;

public sealed record GetTransportOrderQuery(Guid Id) : IQuery<TransportOrderDto>;

public sealed record ListTransportOrdersQuery(Guid CompanyId) : IQuery<IReadOnlyList<TransportOrderDto>>;

public sealed record ListRoutesQuery(Guid CompanyId) : IQuery<IReadOnlyList<RouteDistanceDto>>;

/// <summary>Sets (or, with no distance, removes) the distance between two warehouses.</summary>
public sealed record SetRouteCommand(Guid CompanyId, Guid FromWarehouseId, Guid ToWarehouseId, decimal? DistanceKm) : ICommand<IReadOnlyList<RouteDistanceDto>>;

/// <summary>Purchase invoices by id (Accounting's, when installed).</summary>
public interface ITransportBills
{
    Task<IReadOnlyDictionary<Guid, PurchaseBillInfo>> FindAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);
}

/// <summary>Transport orders and route distances (docs/modules/buying.md, "Transport orders").</summary>
public sealed class TransportHandler(
    ITransportRepository transport,
    IPurchaseOrderRepository orders,
    IPartyDirectory parties,
    IItemDirectory items,
    ITransportBills bills,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IBuyingNumbers numbers,
    IBuyingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateTransportOrderCommand, TransportOrderDto>,
      ICommandHandler<UpdateTransportOrderCommand, TransportOrderDto>,
      ICommandHandler<DeleteTransportOrderCommand, TransportOrderDto>,
      ICommandHandler<TransportActionCommand, TransportOrderDto>,
      ICommandHandler<ChangeDestinationCommand, TransportOrderDto>,
      ICommandHandler<DeliverTransportCommand, TransportOrderDto>,
      ICommandHandler<RecordTransportBillCommand, TransportOrderDto>,
      IQueryHandler<GetTransportOrderQuery, TransportOrderDto>,
      IQueryHandler<ListTransportOrdersQuery, IReadOnlyList<TransportOrderDto>>,
      IQueryHandler<ListRoutesQuery, IReadOnlyList<RouteDistanceDto>>,
      ICommandHandler<SetRouteCommand, IReadOnlyList<RouteDistanceDto>>
{
    public const string Pattern = "TO-.FY.-.#####";

    /// <summary>Freight on goods moved between our stores or sold: an expense of distribution.</summary>
    public const string FreightExpenseAccount = "6450";

    /// <summary>Freight on goods bought: billed on Stock Received But Not Billed and added to the goods' cost by a landed cost on their receipt.</summary>
    public const string InboundFreightAccount = "2150";

    public async Task<Result<TransportOrderDto>> Handle(CreateTransportOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var created = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, created, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        created.AssignName(await numbers.NextAsync(command.CompanyId, created.DocumentType, Pattern, command.Date, cancellationToken).ConfigureAwait(false));
        created.CreatedAt = clock.GetUtcNow();
        created.CreatedBy = currentUser.Username;
        transport.Add(created);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(created, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TransportOrderDto>> Handle(UpdateTransportOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Transport order", command.Id);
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

    public async Task<Result<TransportOrderDto>> Handle(DeleteTransportOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Transport order", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>A transport order from the fields of the form, checked, not yet numbered or saved.</summary>
    private async Task<Result<TransportOrder>> BuildAsync(CreateTransportOrderCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var transporter = await parties.GetAsync(command.TransporterId, cancellationToken).ConfigureAwait(false);
        if (transporter is null || transporter.CompanyId != command.CompanyId || transporter.Type == "Customer")
        {
            return Error.Validation("Choose a transporter (a supplier) of this company.");
        }

        (Guid, string)? order = null;
        if (command.PurchaseOrderId is { } orderId)
        {
            var po = await orders.GetAsync(orderId, cancellationToken).ConfigureAwait(false);
            if (po is null || po.CompanyId != command.CompanyId || po.DocStatus != DocStatus.Submitted)
            {
                return Error.Validation("Choose a submitted purchase order of this company.");
            }

            order = (po.Id, po.Name!);
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<TransportLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item))
            {
                return Error.Validation("Every line carried needs an item of this company.");
            }

            lines.Add(new TransportLine(item.Id, item.Code, item.Name, item.Uom, l.Qty));
        }

        var distance = command.DistanceKm ?? await RouteKmAsync(command.CompanyId, command.FromWarehouseId, command.ToWarehouseId, cancellationToken).ConfigureAwait(false);
        if (distance is null)
        {
            return Error.Validation("Give the distance in kilometres (no route distance is kept between these places).");
        }

        try
        {
            return TransportOrder.Create(command.CompanyId, command.Date, (transporter.Id, transporter.Name), command.FromWarehouseId, command.FromPlace, command.ToWarehouseId,
                distance.Value, command.RatePerQuintalKm, command.Quintals, lines, order, command.DispatchReference, command.PlateNumber, command.DriverName, command.DriverPhone,
                command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public Task<Result<TransportOrderDto>> Handle(TransportActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async o =>
        {
            if (command.Action == TransportAction.Submit)
            {
                o.Submit();
                return;
            }

            if (o.InvoiceId is { } invoiceId && (await bills.FindAsync([invoiceId], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(invoiceId) is not { Status: not "Cancelled" })
            {
                o.ClearBill(); // its bill was cancelled
            }

            o.Cancel();
        }, cancellationToken);
    }

    public async Task<Result<TransportOrderDto>> Handle(ChangeDestinationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Transport order", command.Id);
        }

        var km = command.DistanceKm ?? await RouteKmAsync(order.CompanyId, order.FromWarehouseId, command.WarehouseId, cancellationToken).ConfigureAwait(false);
        if (km is null)
        {
            return Error.Validation("Give the distance to the new destination (no route distance is kept).");
        }

        return await ChangeAsync(command.Id, o =>
        {
            o.ChangeDestination(command.WarehouseId, km.Value, command.Reason, currentUser.Username ?? "system", clock.GetUtcNow());
            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<TransportOrderDto>> Handle(DeliverTransportCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, o =>
        {
            o.Deliver(command.Date, command.Quintals, command.DeliveredQtys);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<Result<TransportOrderDto>> Handle(RecordTransportBillCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async o =>
        {
            var bill = (await bills.FindAsync([command.InvoiceId], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(command.InvoiceId);
            if (bill is null || bill.CompanyId != o.CompanyId || bill.IsReturn || bill.Status == "Cancelled")
            {
                throw new DomainException("transport.bill", "Link a purchase invoice of this company (draft or submitted).");
            }

            if (bill.SupplierId != o.TransporterId)
            {
                throw new DomainException("transport.bill", $"{bill.Number} is not from {o.TransporterName}.");
            }

            if (o.InvoiceId is { } old && old != bill.Id
                && (await bills.FindAsync([old], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(old) is not { Status: not "Cancelled" })
            {
                o.ClearBill(); // the earlier bill was cancelled; this one replaces it
            }

            o.RecordBill(bill.Id, bill.Number);
        }, cancellationToken);
    }

    public async Task<Result<TransportOrderDto>> Handle(GetTransportOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return order is null ? Error.NotFound("Transport order", query.Id) : await ToDtoAsync(order, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<TransportOrderDto>>> Handle(ListTransportOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await transport.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var found = await bills.FindAsync(list.Where(o => o.InvoiceId is not null).Select(o => o.InvoiceId!.Value).ToList(), cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(o => ToDto(o, found, links.GetValueOrDefault(o.Id))).ToList();
    }

    public async Task<Result<IReadOnlyList<RouteDistanceDto>>> Handle(ListRoutesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return await RoutesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<RouteDistanceDto>>> Handle(SetRouteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var routes = await transport.RoutesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        var route = routes.FirstOrDefault(r => r.Joins(command.FromWarehouseId, command.ToWarehouseId));
        try
        {
            if (command.DistanceKm is not { } km)
            {
                if (route is not null)
                {
                    transport.Remove(route);
                }
            }
            else if (route is null)
            {
                route = RouteDistance.Create(command.CompanyId, command.FromWarehouseId, command.ToWarehouseId, km);
                route.CreatedAt = clock.GetUtcNow();
                route.CreatedBy = currentUser.Username;
                transport.Add(route);
            }
            else
            {
                route.Change(km);
                route.ModifiedAt = clock.GetUtcNow();
                route.ModifiedBy = currentUser.Username;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await RoutesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<RouteDistanceDto>> RoutesAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await transport.RoutesAsync(companyId, cancellationToken).ConfigureAwait(false))
        .Select(r => new RouteDistanceDto(r.Id, r.FromWarehouseId, r.ToWarehouseId, r.DistanceKm)).ToList();

    private async Task<decimal?> RouteKmAsync(Guid companyId, Guid? from, Guid to, CancellationToken cancellationToken) =>
        from is { } f ? (await transport.RoutesAsync(companyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(r => r.Joins(f, to))?.DistanceKm : null;

    private async Task<Result<TransportOrderDto>> ChangeAsync(Guid id, Func<TransportOrder, Task> change, CancellationToken cancellationToken)
    {
        var order = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Error.NotFound("Transport order", id);
        }

        try
        {
            await change(order).ConfigureAwait(false);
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

    private async Task<TransportOrder?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await transport.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return order is not null && await access.CanAccessAsync(order.CompanyId, cancellationToken).ConfigureAwait(false) ? order : null;
    }

    private async Task<TransportOrderDto> ToDtoAsync(TransportOrder o, CancellationToken cancellationToken) =>
        ToDto(o, o.InvoiceId is { } id ? await bills.FindAsync([id], cancellationToken).ConfigureAwait(false) : new Dictionary<Guid, PurchaseBillInfo>(),
            await DocumentLifecycle.LinksAsync(unitOfWork, o, cancellationToken).ConfigureAwait(false));

    private static TransportOrderDto ToDto(TransportOrder o, IReadOnlyDictionary<Guid, PurchaseBillInfo> found, (DocumentLink? From, DocumentLink? By) links = default) =>
        new(o.Id, o.Name, o.CompanyId, o.PostingDate, o.TransporterId, o.TransporterName, o.PlateNumber, o.DriverName, o.DriverPhone, o.PurchaseOrderId, o.PurchaseOrderNumber,
            o.DispatchReference, o.FromWarehouseId, o.FromPlace, o.ToWarehouseId, o.DistanceKm, o.RatePerQuintalKm, o.Quintals, o.Amount, o.DeliveredOn, o.InvoiceId,
            o.InvoiceId is { } n ? found.GetValueOrDefault(n)?.Number ?? o.InvoiceNumber : null, o.InvoiceId is { } i ? found.GetValueOrDefault(i)?.Status : null, o.PurchaseOrderId is null ? FreightExpenseAccount : InboundFreightAccount,
            o.Remark, o.Stage.ToString(),
            o.Lines.Select(l => new TransportLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.DeliveredQty)).ToList(),
            o.Changes.Select(c => new DestinationChangeDto(c.OldWarehouseId, c.NewWarehouseId, c.OldDistanceKm, c.NewDistanceKm, c.OldAmount, c.NewAmount, c.Reason,
                c.ChangedBy, c.ChangedAt)).ToList(),
            o.DocStatus.ToString(), o.AmendedFromId, links.From?.Number, links.By?.Id, links.By?.Number);
}
