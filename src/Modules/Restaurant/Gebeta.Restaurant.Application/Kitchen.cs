using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

/// <param name="StationId">Leave out for every station.</param>
public sealed record KitchenQuery(Guid OutletId, Guid? StationId) : IQuery<IReadOnlyList<KitchenTicketDto>>;

public sealed record MoveTicketCommand(Guid OrderId, Guid TicketId, TicketStatus Status) : ICommand<KitchenTicketDto>;

/// <summary>The kitchen, bar and coffee screens: tickets waiting at a station, moved on as they are prepared.</summary>
public sealed class KitchenHandler(IRestaurantRepository restaurant, ICompanyAccess access, ICurrentUser currentUser, IRestaurantUnitOfWork unitOfWork, TimeProvider clock)
    : IQueryHandler<KitchenQuery, IReadOnlyList<KitchenTicketDto>>, ICommandHandler<MoveTicketCommand, KitchenTicketDto>
{
    public async Task<Result<IReadOnlyList<KitchenTicketDto>>> Handle(KitchenQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var outlet = await restaurant.GetOutletAsync(query.OutletId, cancellationToken).ConfigureAwait(false);
        if (outlet is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Outlet", query.OutletId);
        }

        var station = outlet.Stations.FirstOrDefault(s => s.Id == query.StationId);
        if (query.StationId is not null && station is null)
        {
            return Error.Validation("Choose a station of this outlet.");
        }

        // Tickets of a station that was removed meanwhile show at the default one, so no dish is forgotten.
        bool Mine(KitchenTicket t) => station is null || t.StationId == station.Id || (station.IsDefault && outlet.Stations.All(s => s.Id != t.StationId));
        return (await restaurant.ListKitchenOrdersAsync(outlet.Id, cancellationToken).ConfigureAwait(false))
            .SelectMany(o => o.Tickets.Where(t => t.IsOpen && Mine(t)).Select(t => ToDto(o, t, outlet))).OrderBy(t => t.SentAt).ToList();
    }

    public async Task<Result<KitchenTicketDto>> Handle(MoveTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await restaurant.OutletOfOrderAsync(command.OrderId, cancellationToken).ConfigureAwait(false) is not { } outletId)
        {
            return Error.NotFound("Order", command.OrderId);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var outlet = await restaurant.GetOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var order = await restaurant.GetOrderAsync(command.OrderId, cancellationToken).ConfigureAwait(false);
        if (outlet is null || order is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Order", command.OrderId);
        }

        try
        {
            order.MoveTicket(command.TicketId, command.Status, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        order.ModifiedAt = clock.GetUtcNow();
        order.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(order, order.Tickets.Single(t => t.Id == command.TicketId), outlet);
    }

    private static KitchenTicketDto ToDto(GuestOrder o, KitchenTicket t, Outlet outlet)
    {
        var lines = o.LinesOf(t);
        return new KitchenTicketDto(t.Id, o.Id, o.Number, t.Round, t.StationId, t.Station, t.Status.ToString(), o.Service.ToString(),
            OrdersHandler.TablesOf(outlet, o.TableIds).Select(x => x.Name).ToList(), o.WaiterName ?? o.CreatedBy, o.GuestName, o.Note, t.SentAt, t.StartedAt, t.ReadyAt,
            lines.All(l => l.IsCancelled),
            lines.Select(l => new KitchenLineDto(l.Id, l.Name, l.AmharicName, l.Quantity, l.AddOns.Select(a => new AddOnDto(a.Name, a.AmharicName, a.Price)).ToList(), l.Note,
                l.IsFasting, l.IsCancelled)).ToList());
    }
}
