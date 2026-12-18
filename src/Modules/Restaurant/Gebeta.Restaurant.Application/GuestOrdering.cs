using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

/// <summary>Lets guests order with the QR code of their table, or stops it.</summary>
public sealed record SetGuestOrderingCommand(Guid Id, bool Enabled) : ICommand<OutletDto>;

/// <summary>The codes of the outlet's tables, made where missing. <paramref name="RenewTableId"/> gets a new one: the card on that table no longer works.</summary>
public sealed record TableCodesCommand(Guid OutletId, Guid? RenewTableId) : ICommand<IReadOnlyList<TableCodeDto>>;

/// <summary>What a guest sees who scans a code. Needs no sign-in.</summary>
public sealed record GuestMenuQuery(string Code) : IQuery<GuestMenuDto>;

/// <param name="Id">Made by the guest's phone: the same request sent again is there once.</param>
public sealed record AskCommand(string Code, Guid Id, GuestRequestKind Kind, int Guests, IReadOnlyList<DishInput>? Dishes) : ICommand<GuestAnswerDto>;

/// <summary>How far the phone's own requests are.</summary>
public sealed record GuestAnswersQuery(string Code, IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<GuestAnswerDto>>;

public sealed record ListGuestRequestsQuery(Guid OutletId) : IQuery<IReadOnlyList<GuestRequestDto>>;

/// <summary>The waiter agrees: an order goes to the kitchen, on the table's open order when it has one.</summary>
public sealed record AcceptGuestRequestCommand(Guid Id) : ICommand<bool>;

public sealed record RefuseGuestRequestCommand(Guid Id, string Reason) : ICommand<bool>;

/// <summary>Ordering from the table with a QR code (docs/modules/restaurant.md).</summary>
public sealed class GuestOrderingHandler(
    IRestaurantRepository restaurant,
    IGuestRequestRepository requests,
    OutletsHandler outlets,
    OrdersHandler orders,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IRestaurantUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<TableCodesCommand, IReadOnlyList<TableCodeDto>>,
      IQueryHandler<GuestMenuQuery, GuestMenuDto>,
      ICommandHandler<AskCommand, GuestAnswerDto>,
      IQueryHandler<GuestAnswersQuery, IReadOnlyList<GuestAnswerDto>>,
      IQueryHandler<ListGuestRequestsQuery, IReadOnlyList<GuestRequestDto>>,
      ICommandHandler<AcceptGuestRequestCommand, bool>,
      ICommandHandler<RefuseGuestRequestCommand, bool>
{
    // A whole table may order at once; nobody needs more than this, and a waiter could not keep up with it.
    private const int MostWaiting = 4;
    private const int MostInTenMinutes = 12;

    private static readonly Error NoTable = Error.NotFound("Table", "code");

    private string By => currentUser.Username ?? "unknown";

    public async Task<Result<IReadOnlyList<TableCodeDto>>> Handle(TableCodesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(command.OutletId, cancellationToken).ConfigureAwait(false);
        if (await AccessibleAsync(command.OutletId, cancellationToken).ConfigureAwait(false) is not { } outlet)
        {
            return Error.NotFound("Outlet", command.OutletId);
        }

        var codes = (await requests.ListCodesAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.TableId);
        var result = new List<TableCodeDto>();
        foreach (var (room, table) in outlet.Rooms.SelectMany(r => r.Tables.Select(t => (r, t))))
        {
            if (!codes.TryGetValue(table.Id, out var code))
            {
                requests.Add(code = TableCode.For(outlet, table.Id));
            }
            else if (table.Id == command.RenewTableId)
            {
                code.Renew();
            }

            result.Add(new(table.Id, room.Name, table.Name, code.Code));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<Result<GuestMenuDto>> Handle(GuestMenuQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await PlaceAsync(query.Code, cancellationToken).ConfigureAwait(false) is not { } place)
        {
            return NoTable;
        }

        var offered = await outlets.OfferAsync(place.Outlet, ServiceType.DineIn, place.Room.Id, null, cancellationToken).ConfigureAwait(false);
        if (offered.IsFailure)
        {
            return NoTable;
        }

        // Only what is on a printed menu: no item codes, stock items or stations.
        var menu = offered.Value;
        decimal Pays(decimal price) => GuestPrice.For(price, place.Outlet.PricesIncludeCharges, place.Outlet.ServiceChargePercent, menu.TaxPercent).Total;
        return new GuestMenuDto(place.Outlet.Name, place.Table.Name, await IsOpenAsync(place.Outlet, cancellationToken).ConfigureAwait(false), menu.Fast,
            menu.Sections.Select(s => new GuestSectionDto(s.Name, s.AmharicName, s.AddOns.Select(a => new GuestAddOnDto(a.Name, a.AmharicName, Pays(a.Price))).ToList())).ToList(),
            menu.Dishes.Select(d => new GuestDishDto(d.ItemId, d.Name, d.AmharicName, d.Section, d.GuestPays, d.IsFasting, d.IsSoldOut)).ToList());
    }

    public async Task<Result<GuestAnswerDto>> Handle(AskCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await PlaceAsync(command.Code, cancellationToken).ConfigureAwait(false) is not { } place)
        {
            return NoTable;
        }

        var offered = await outlets.OfferAsync(place.Outlet, ServiceType.DineIn, place.Room.Id, null, cancellationToken).ConfigureAwait(false);
        if (offered.IsFailure || !await IsOpenAsync(place.Outlet, cancellationToken).ConfigureAwait(false))
        {
            return new GuestAnswerDto(command.Id, "Closed", null);
        }

        GuestRequest request;
        try
        {
            if (Dishes(place.Outlet, offered.Value, command.Dishes ?? []) is not { } chosen)
            {
                return new GuestAnswerDto(command.Id, "Changed", null);
            }

            request = GuestRequest.Create(command.Id, place.Code, command.Kind, command.Guests, chosen.Dishes, chosen.Total, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(place.Outlet.Id, cancellationToken).ConfigureAwait(false);
        if (await requests.GetAsync(command.Id, cancellationToken).ConfigureAwait(false) is { } sent)
        {
            return sent.TableId == place.Table.Id ? Answer(sent) : NoTable;
        }

        var recent = await requests.ListOfTableAsync(place.Outlet.Id, place.Table.Id, clock.GetUtcNow() - GuestRequest.Lifetime, cancellationToken).ConfigureAwait(false);
        if (command.Kind != GuestRequestKind.Order && recent.FirstOrDefault(r => r.Kind == command.Kind && r.Status == GuestRequestStatus.Waiting) is { } asked)
        {
            return Answer(asked); // the waiter has been called already
        }

        if (recent.Count(r => r.Status == GuestRequestStatus.Waiting) >= MostWaiting || recent.Count(r => r.At > clock.GetUtcNow().AddMinutes(-10)) >= MostInTenMinutes)
        {
            return new GuestAnswerDto(command.Id, "TooMany", null);
        }

        requests.Add(request);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Answer(request);
    }

    public async Task<Result<IReadOnlyList<GuestAnswerDto>>> Handle(GuestAnswersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await PlaceAsync(query.Code, cancellationToken).ConfigureAwait(false) is not { } place)
        {
            return NoTable;
        }

        // Asked by their keys, which only the phone that sent them knows; not what others at the table did.
        return (await requests.ListOfTableAsync(place.Outlet.Id, place.Table.Id, clock.GetUtcNow() - GuestRequest.Lifetime, cancellationToken).ConfigureAwait(false))
            .Where(r => query.Ids.Contains(r.Id)).Select(Answer).ToList();
    }

    public async Task<Result<IReadOnlyList<GuestRequestDto>>> Handle(ListGuestRequestsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await AccessibleAsync(query.OutletId, cancellationToken).ConfigureAwait(false) is not { } outlet)
        {
            return Error.NotFound("Outlet", query.OutletId);
        }

        return (await requests.ListWaitingAsync(outlet.Id, clock.GetUtcNow() - GuestRequest.Lifetime, cancellationToken).ConfigureAwait(false))
            .Select(r => new GuestRequestDto(r.Id, r.TableId, OrdersHandler.TablesOf(outlet, [r.TableId]).FirstOrDefault()?.Name ?? "?", r.Kind.ToString(), r.At, r.Guests,
                r.Dishes.Select(d => new GuestRequestDishDto(d.Name, d.AmharicName, d.Quantity, d.AddOns.Select(a => new GuestAddOnDto(a.Name, a.AmharicName, 0m)).ToList(), d.Note)).ToList(), r.Total))
            .ToList();
    }

    public async Task<Result<bool>> Handle(AcceptGuestRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var found = await FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var request = found.Value;
        if (request.Status != GuestRequestStatus.Waiting)
        {
            return request.Status == GuestRequestStatus.Accepted ? true : Error.Conflict("This request was refused already.");
        }

        // Taking the order is an ordinary order of the waiter, under the request's key: done twice, by two waiters or after a lost answer, it is there once.
        if (request.Kind == GuestRequestKind.Order && await restaurant.GetOrderAsync(request.Id, cancellationToken).ConfigureAwait(false) is null)
        {
            var dishes = request.Dishes.Select(d => new DishInput(d.ItemId, d.Quantity, d.AddOns.Select(a => a.Name).ToList(), d.Note)).ToList();
            var open = (await restaurant.ListOpenOrdersAsync(request.OutletId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(o => o.TableIds.Contains(request.TableId));
            var taken = open is null
                ? await orders.Handle(new PlaceOrderCommand(request.Id, request.OutletId, ServiceType.DineIn, [request.TableId], null, new OrderGuest(request.Guests, null, null, null, null), dishes), cancellationToken)
                    .ConfigureAwait(false)
                : await orders.Handle(new SendDishesCommand(open.Id, request.Id, dishes), cancellationToken).ConfigureAwait(false);
            if (taken.IsFailure)
            {
                return taken.Error!;
            }
        }

        await requests.AcceptAsync(request.Id, By, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<Result<bool>> Handle(RefuseGuestRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var found = await FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 200)
        {
            return Error.Validation("Tell the guest why, in at most 200 characters.");
        }

        return await requests.RefuseAsync(command.Id, command.Reason.Trim(), By, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false)
            ? true : Error.Conflict("Someone dealt with this request already.");
    }

    private async Task<Result<GuestRequest>> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await requests.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } request && await access.CanAccessAsync(request.CompanyId, cancellationToken).ConfigureAwait(false)
            ? request : Error.NotFound("Request", id);

    /// <summary>The table of a code, when its outlet takes orders this way.</summary>
    private async Task<(TableCode Code, Outlet Outlet, Room Room, DiningTable Table)?> PlaceAsync(string? code, CancellationToken cancellationToken)
    {
        if (code?.Length != TableCode.Length || await requests.FindCodeAsync(code, cancellationToken).ConfigureAwait(false) is not { } found
            || await restaurant.GetOutletAsync(found.OutletId, cancellationToken).ConfigureAwait(false) is not { IsActive: true, GuestOrdering: true } outlet
            || outlet.Rooms.FirstOrDefault(r => r.Tables.Any(t => t.Id == found.TableId)) is not { } room)
        {
            return null;
        }

        return (found, outlet, room, room.Tables.First(t => t.Id == found.TableId));
    }

    private async Task<bool> IsOpenAsync(Outlet outlet, CancellationToken cancellationToken) =>
        (await restaurant.ListOpenShiftsAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).Count > 0;

    private async Task<Outlet?> AccessibleAsync(Guid id, CancellationToken cancellationToken) =>
        await restaurant.GetOutletAsync(id, cancellationToken).ConfigureAwait(false) is { } outlet && await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false) ? outlet : null;

    /// <summary>The dishes with their names from the menu; null when one is not to be had any more.</summary>
    private static (IReadOnlyList<GuestDish> Dishes, decimal Total)? Dishes(Outlet outlet, OfferedMenuDto menu, IReadOnlyList<DishInput> input)
    {
        var (result, total) = (new List<GuestDish>(), 0m);
        foreach (var i in input.Take(31))
        {
            var dish = menu.Dishes.FirstOrDefault(d => d.ItemId == i.ItemId);
            var names = (i.AddOns ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var addOns = menu.Sections.FirstOrDefault(s => s.Name == dish?.Section)?.AddOns.Where(a => names.Contains(a.Name, StringComparer.OrdinalIgnoreCase)).ToList() ?? [];
            if (dish is null || dish.IsSoldOut || addOns.Count != names.Count)
            {
                return null;
            }

            result.Add(new GuestDish(dish.ItemId, dish.Name, dish.AmharicName, i.Quantity, addOns.Select(a => new GuestAddOn(a.Name, a.AmharicName)).ToList(), string.IsNullOrWhiteSpace(i.Note) ? null : i.Note.Trim()));
            total += i.Quantity is > 0m and <= 20m
                ? GuestPrice.For((dish.Price + addOns.Sum(a => a.Price)) * i.Quantity, outlet.PricesIncludeCharges, outlet.ServiceChargePercent, menu.TaxPercent).Total : 0m;
        }

        return (result, total);
    }

    private static GuestAnswerDto Answer(GuestRequest r) => new(r.Id, r.Status.ToString(), r.Reason);
}
