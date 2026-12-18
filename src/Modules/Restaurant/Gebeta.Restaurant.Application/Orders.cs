using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

/// <param name="AddOns">Names of the section's add-ons; their prices come from the menu.</param>
public sealed record DishInput(Guid ItemId, decimal Quantity, IReadOnlyList<string>? AddOns, string? Note);

/// <param name="Id">Made by the screen: sending the same order again returns it instead of opening a second one.</param>
/// <param name="WaiterId">An employee; by default the signed-in one.</param>
public sealed record PlaceOrderCommand(Guid Id, Guid OutletId, ServiceType Service, IReadOnlyList<Guid>? TableIds, Guid? WaiterId, OrderGuest Guest,
    IReadOnlyList<DishInput> Dishes) : ICommand<OrderDto>;

/// <param name="Key">Made by the screen, one per sending.</param>
public sealed record SendDishesCommand(Guid Id, Guid Key, IReadOnlyList<DishInput> Dishes) : ICommand<OrderDto>;

public sealed record ChangeGuestCommand(Guid Id, OrderGuest Guest) : ICommand<OrderDto>;

public sealed record SeatOrderCommand(Guid Id, IReadOnlyList<Guid> TableIds) : ICommand<OrderDto>;

/// <summary>Puts <paramref name="OtherId"/> into this order.</summary>
public sealed record MergeOrdersCommand(Guid Id, Guid OtherId) : ICommand<OrderDto>;

public sealed record ChangeWaiterCommand(Guid Id, Guid WaiterId) : ICommand<OrderDto>;

/// <param name="Quantity">Leave out to cancel all of it.</param>
public sealed record CancelDishCommand(Guid Id, Guid LineId, decimal? Quantity, string Reason) : ICommand<OrderDto>;

public sealed record CancelOrderCommand(Guid Id, string Reason) : ICommand<OrderDto>;

/// <summary>The waiter took what was ready to the guest.</summary>
public sealed record ServeTicketCommand(Guid Id, Guid TicketId) : ICommand<OrderDto>;

/// <summary>The guest was given the bill to look at; dishes cancelled after this are marked.</summary>
public sealed record BillPrintedCommand(Guid Id) : ICommand<OrderDto>;

public sealed record GetOrderQuery(Guid Id) : IQuery<OrderDto>;

/// <param name="Day">A business day; without it, the orders that are open now.</param>
public sealed record ListOrdersQuery(Guid OutletId, DateOnly? Day) : IQuery<IReadOnlyList<OrderDto>>;

public sealed record ListWaitersQuery(Guid OutletId) : IQuery<IReadOnlyList<WaiterDto>>;

/// <summary>Orders at the table, to take away and to deliver (docs/modules/restaurant.md).</summary>
public sealed class OrdersHandler(
    IRestaurantRepository restaurant,
    IQueryHandler<OfferedMenuQuery, OfferedMenuDto> menus,
    IRestaurantNumbers numbers,
    IngredientUse ingredients,
    IEmployeeList employees,
    ICurrentEmployee currentEmployee,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IPermissionChecker permissions,
    IRestaurantUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<PlaceOrderCommand, OrderDto>,
      ICommandHandler<SendDishesCommand, OrderDto>,
      ICommandHandler<ChangeGuestCommand, OrderDto>,
      ICommandHandler<SeatOrderCommand, OrderDto>,
      ICommandHandler<MergeOrdersCommand, OrderDto>,
      ICommandHandler<ChangeWaiterCommand, OrderDto>,
      ICommandHandler<CancelDishCommand, OrderDto>,
      ICommandHandler<CancelOrderCommand, OrderDto>,
      ICommandHandler<ServeTicketCommand, OrderDto>,
      ICommandHandler<BillPrintedCommand, OrderDto>,
      IQueryHandler<GetOrderQuery, OrderDto>,
      IQueryHandler<ListOrdersQuery, IReadOnlyList<OrderDto>>,
      IQueryHandler<ListWaitersQuery, IReadOnlyList<WaiterDto>>
{
    private string By => currentUser.Username ?? "unknown";

    public async Task<Result<OrderDto>> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(command.OutletId, cancellationToken).ConfigureAwait(false);
        if (await OutletAsync(command.OutletId, cancellationToken).ConfigureAwait(false) is not { } outlet)
        {
            return Error.NotFound("Outlet", command.OutletId);
        }

        if (await restaurant.GetOrderAsync(command.Id, cancellationToken).ConfigureAwait(false) is { } sent)
        {
            return sent.OutletId == outlet.Id ? await ToDtoAsync(sent, outlet, cancellationToken).ConfigureAwait(false) : Error.Conflict("This order key is taken.");
        }

        if (await ShiftErrorAsync(outlet, cancellationToken).ConfigureAwait(false) is { } closed)
        {
            return closed;
        }

        var me = await currentEmployee.EmployeeIdAsync(cancellationToken).ConfigureAwait(false);
        var waiterId = command.WaiterId ?? me;
        var waiter = waiterId is { } id ? (await WaitersAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(w => w.Id == id) : null;
        if (command.WaiterId is not null && waiter is null)
        {
            return Error.Validation("Choose an active employee of this company as the waiter.");
        }

        try
        {
            var roomId = command.TableIds is { Count: > 0 } tables ? outlet.Rooms.FirstOrDefault(r => r.Tables.Any(t => t.Id == tables[0]))?.Id : null;
            var day = outlet.BusinessDay(RestaurantClock.Local(clock));
            var dishes = await DishesAsync(outlet, command.Service, roomId, command.Dishes, cancellationToken).ConfigureAwait(false);
            if (dishes.IsFailure)
            {
                return dishes.Error!;
            }

            var (lines, menu) = dishes.Value;
            var order = GuestOrder.Open(command.Id, outlet, command.Service, command.TableIds ?? [], day,
                new OrderCharges(outlet.PricesIncludeCharges, outlet.ServiceChargePercent, menu.TaxName, menu.TaxPercent), command.Guest);
            if (await TakenAsync(order, outlet, cancellationToken).ConfigureAwait(false) is { } taken)
            {
                return taken;
            }

            order.AssignWaiter(waiter?.Id, waiter?.Name);
            order.Send(command.Id, lines, By, clock.GetUtcNow());
            order.AssignNumber(await numbers.NextAsync(outlet.CompanyId, "Restaurant Order", "ORD-.FY.-.######", day, cancellationToken).ConfigureAwait(false));
            order.CreatedAt = clock.GetUtcNow();
            order.CreatedBy = By;
            restaurant.Add(order);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return await ToDtoAsync(order, outlet, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public Task<Result<OrderDto>> Handle(SendDishesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, true, async (order, outlet) =>
        {
            if (order.HasRound(command.Key))
            {
                return null; // sent before; the answer was lost on the way back
            }

            if (await ShiftErrorAsync(outlet, cancellationToken).ConfigureAwait(false) is { } closed)
            {
                return closed;
            }

            var dishes = await DishesAsync(outlet, order.Service, order.RoomId, command.Dishes, cancellationToken).ConfigureAwait(false);
            if (dishes.IsFailure)
            {
                return dishes.Error;
            }

            order.Send(command.Key, dishes.Value.Dishes, By, clock.GetUtcNow());
            return null;
        }, cancellationToken);
    }

    public Task<Result<OrderDto>> Handle(ChangeGuestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, true, (order, _) =>
        {
            order.ChangeGuest(command.Guest);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    public Task<Result<OrderDto>> Handle(SeatOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, true, async (order, outlet) =>
        {
            order.Seat(outlet, command.TableIds);
            return await TakenAsync(order, outlet, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task<Result<OrderDto>> Handle(MergeOrdersCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, false, async (order, outlet) =>
        {
            if (await restaurant.GetOrderAsync(command.OtherId, cancellationToken).ConfigureAwait(false) is not { } other || other.OutletId != outlet.Id)
            {
                return Error.Validation("Choose another open order of this outlet, served the same way.");
            }

            order.Merge(other);
            other.ModifiedAt = clock.GetUtcNow();
            other.ModifiedBy = By;
            return null;
        }, cancellationToken);
    }

    public Task<Result<OrderDto>> Handle(ChangeWaiterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, false, async (order, _) =>
        {
            if ((await WaitersAsync(order.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(w => w.Id == command.WaiterId) is not { } waiter)
            {
                return Error.Validation("Choose an active employee of this company as the waiter.");
            }

            order.AssignWaiter(waiter.Id, waiter.Name);
            return null;
        }, cancellationToken);
    }

    public Task<Result<OrderDto>> Handle(CancelDishCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CancelAsync(command.Id, order => order.CancelLine(command.LineId, command.Quantity, command.Reason, By, clock.GetUtcNow()), cancellationToken);
    }

    public Task<Result<OrderDto>> Handle(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CancelAsync(command.Id, order => order.Cancel(command.Reason, By, clock.GetUtcNow()), cancellationToken);
    }

    /// <summary>Cancels, and takes the ingredients of what a station had begun from the store as waste.</summary>
    private Task<Result<OrderDto>> CancelAsync(Guid id, Action<GuestOrder> cancel, CancellationToken cancellationToken) =>
        ChangeAsync(id, false, async (order, outlet) =>
        {
            var before = order.Lines.Where(l => l.IsCancelled).Select(l => l.Id).ToHashSet();
            cancel(order);
            var wasted = order.Lines.Where(l => l.IsCancelled && l.WasPrepared && !before.Contains(l.Id)).Select(l => (l, l.Quantity)).ToList();
            await ingredients.PublishAsync(outlet, order, Guid.CreateVersion7(), order.Number, true, wasted, cancellationToken).ConfigureAwait(false);
            return null;
        }, cancellationToken);

    public Task<Result<OrderDto>> Handle(ServeTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, true, (order, _) =>
        {
            order.MoveTicket(command.TicketId, TicketStatus.Served, clock.GetUtcNow());
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    public Task<Result<OrderDto>> Handle(BillPrintedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, true, (order, _) =>
        {
            order.MarkBillPrinted(clock.GetUtcNow());
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    public async Task<Result<OrderDto>> Handle(GetOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await restaurant.GetOrderAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } order
            && await OutletAsync(order.OutletId, cancellationToken).ConfigureAwait(false) is { } outlet
            ? await ToDtoAsync(order, outlet, cancellationToken).ConfigureAwait(false)
            : Error.NotFound("Order", query.Id);
    }

    public async Task<Result<IReadOnlyList<OrderDto>>> Handle(ListOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await OutletAsync(query.OutletId, cancellationToken).ConfigureAwait(false) is not { } outlet)
        {
            return Error.NotFound("Outlet", query.OutletId);
        }

        var orders = query.Day is { } day
            ? await restaurant.ListOrdersAsync(outlet.Id, day, cancellationToken).ConfigureAwait(false)
            : await restaurant.ListOpenOrdersAsync(outlet.Id, cancellationToken).ConfigureAwait(false);
        var mine = await MineAsync(cancellationToken).ConfigureAwait(false);
        return orders.Select(o => ToDto(o, outlet, mine(o))).ToList();
    }

    public async Task<Result<IReadOnlyList<WaiterDto>>> Handle(ListWaitersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await OutletAsync(query.OutletId, cancellationToken).ConfigureAwait(false) is { } outlet
            ? Result.Success(await WaitersAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
            : Error.NotFound("Outlet", query.OutletId);
    }

    /// <param name="ownOnly">Waiters may do this on their own orders; on another's it takes <see cref="RestaurantPermissions.OrdersManage"/>.</param>
    private async Task<Result<OrderDto>> ChangeAsync(Guid id, bool ownOnly, Func<GuestOrder, Outlet, Task<Error?>> change, CancellationToken cancellationToken)
    {
        if (await restaurant.OutletOfOrderAsync(id, cancellationToken).ConfigureAwait(false) is not { } outletId)
        {
            return Error.NotFound("Order", id);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var outlet = await OutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var order = await restaurant.GetOrderAsync(id, cancellationToken).ConfigureAwait(false);
        if (outlet is null || order is null)
        {
            return Error.NotFound("Order", id);
        }

        if (ownOnly && !(await MineAsync(cancellationToken).ConfigureAwait(false))(order))
        {
            return Error.Conflict($"Order {order.Number} belongs to {order.WaiterName ?? order.CreatedBy}.");
        }

        try
        {
            if (await change(order, outlet).ConfigureAwait(false) is { } error)
            {
                return error;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        order.ModifiedAt = clock.GetUtcNow();
        order.ModifiedBy = By;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(order, outlet, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether an order is the signed-in person's to work on: they are its waiter, they took it (a tablet the waiters share), or they manage all.</summary>
    private async Task<Func<GuestOrder, bool>> MineAsync(CancellationToken cancellationToken)
    {
        if (await permissions.HasPermissionAsync(RestaurantPermissions.OrdersManage, cancellationToken).ConfigureAwait(false))
        {
            return _ => true;
        }

        if (!await permissions.HasPermissionAsync(RestaurantPermissions.OrdersTake, cancellationToken).ConfigureAwait(false))
        {
            return _ => false;
        }

        var me = await currentEmployee.EmployeeIdAsync(cancellationToken).ConfigureAwait(false);
        return o => (me is not null && o.WaiterId == me) || o.CreatedBy == By;
    }

    /// <summary>The dishes as the menu offers them now, at its prices; nothing sold out or off today's menu.</summary>
    private async Task<Result<(IReadOnlyList<OrderedDish> Dishes, OfferedMenuDto Menu)>> DishesAsync(Outlet outlet, ServiceType service, Guid? roomId, IReadOnlyList<DishInput>? input,
        CancellationToken cancellationToken)
    {
        var offered = await menus.Handle(new OfferedMenuQuery(outlet.Id, service, roomId, null), cancellationToken).ConfigureAwait(false);
        if (offered.IsFailure)
        {
            return offered.Error!;
        }

        var menu = offered.Value;
        var byItem = menu.Dishes.ToDictionary(d => d.ItemId);
        var result = new List<OrderedDish>();
        foreach (var i in input ?? [])
        {
            if (!byItem.TryGetValue(i.ItemId, out var dish))
            {
                return Error.Conflict("A dish you chose is not on today's menu any more. Reload the menu.");
            }

            if (dish.IsSoldOut)
            {
                return Error.Conflict($"{dish.Name} is sold out.");
            }

            var section = menu.Sections.First(s => s.Name == dish.Section);
            var addOns = new List<ChosenAddOn>();
            foreach (var name in (i.AddOns ?? []).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (section.AddOns.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } addOn)
                {
                    return Error.Conflict($"{name} is not offered with {dish.Name}.");
                }

                addOns.Add(new ChosenAddOn(addOn.Name, addOn.AmharicName, addOn.Price, addOn.ItemId, addOn.Quantity));
            }

            result.Add(new OrderedDish(dish.ItemId, dish.ItemCode, dish.Name, dish.AmharicName, i.Quantity, dish.Price, addOns, i.Note, dish.IsFasting, dish.StationId, dish.Station,
                dish.Packaging));
        }

        return (result, menu);
    }

    private async Task<Error?> ShiftErrorAsync(Outlet outlet, CancellationToken cancellationToken) =>
        (await restaurant.ListOpenShiftsAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).Count > 0 ? null
            : Error.Conflict($"No cashier shift is open at {outlet.Name}. A cashier opens one first.");

    private async Task<Error?> TakenAsync(GuestOrder order, Outlet outlet, CancellationToken cancellationToken) =>
        (await restaurant.ListOpenOrdersAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(o => o.Id != order.Id && o.TableIds.Intersect(order.TableIds).Any())
            is { } other ? Error.Conflict($"Table {string.Join(", ", TablesOf(outlet, other.TableIds.Intersect(order.TableIds)).Select(t => t.Name))} has order {other.Number} already.") : null;

    private async Task<Outlet?> OutletAsync(Guid id, CancellationToken cancellationToken)
    {
        var outlet = await restaurant.GetOutletAsync(id, cancellationToken).ConfigureAwait(false);
        return outlet is not null && await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false) ? outlet : null;
    }

    private async Task<IReadOnlyList<WaiterDto>> WaitersAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await employees.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(e => e.Status == "Active")
            .OrderBy(e => e.FullName, StringComparer.Ordinal).Select(e => new WaiterDto(e.Id, e.Number, e.FullName)).ToList();

    internal static IEnumerable<DiningTable> TablesOf(Outlet outlet, IEnumerable<Guid> ids) =>
        ids.Select(id => outlet.Rooms.SelectMany(r => r.Tables).FirstOrDefault(t => t.Id == id)).OfType<DiningTable>();

    private async Task<OrderDto> ToDtoAsync(GuestOrder order, Outlet outlet, CancellationToken cancellationToken) =>
        ToDto(order, outlet, (await MineAsync(cancellationToken).ConfigureAwait(false))(order));

    private static OrderDto ToDto(GuestOrder o, Outlet outlet, bool mine)
    {
        var total = o.Total();
        return new OrderDto(o.Id, o.OutletId, o.Number, o.BusinessDay, o.Service.ToString(), o.Status.ToString(), o.RoomId,
            TablesOf(outlet, o.TableIds).Select(t => new OrderTableDto(t.Id, t.Name)).ToList(), o.WaiterId, o.WaiterName, o.Guests, o.GuestName, o.Phone, o.Address, o.Note,
            o.CreatedAt, o.CreatedBy, o.Rounds.Select(r => new OrderRoundDto(r.Number, r.At, r.By)).ToList(),
            o.Lines.Select(l => new OrderLineDto(l.Id, l.Round, l.ItemId, l.ItemCode, l.Name, l.AmharicName, l.Quantity, l.UnitPrice,
                l.AddOns.Select(a => new AddOnDto(a.Name, a.AmharicName, a.Price)).ToList(), l.Note, l.IsFasting, l.StationId, l.Station, o.PriceOf(l).Total, l.Packaging, l.Billed, l.CancelReason,
                l.CancelledBy)).ToList(),
            o.Tickets.Select(k => new OrderTicketDto(k.Id, k.Round, k.StationId, k.Station, k.Status.ToString())).ToList(),
            total.Net, total.Packaging, total.ServiceCharge, o.Charges.TaxName, o.Charges.TaxPercent, total.Tax, total.Total, o.MergedIntoId, o.CancelReason, o.BillPrintedAt, mine && o.Status == OrderStatus.Open);
    }
}
