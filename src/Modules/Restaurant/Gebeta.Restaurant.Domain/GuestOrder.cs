using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

public enum OrderStatus
{
    Open,

    /// <summary>Everything on it is on paid bills.</summary>
    Paid,

    /// <summary>Its dishes and tables went to another order.</summary>
    Merged,
    Cancelled,
}

/// <summary>Where a kitchen ticket is.</summary>
public enum TicketStatus
{
    New,
    Preparing,
    Ready,
    Served,

    /// <summary>Everything on it was cancelled, and the station has seen that.</summary>
    Dismissed,
}

/// <summary>The dishes of one round that one station prepares: what a printer in the kitchen would print.</summary>
public sealed record KitchenTicket(Guid Id, int Round, Guid StationId, string Station, TicketStatus Status, DateTimeOffset SentAt, DateTimeOffset? StartedAt = null,
    DateTimeOffset? ReadyAt = null, DateTimeOffset? ServedAt = null)
{
    public bool IsOpen => Status is not (TicketStatus.Served or TicketStatus.Dismissed);
}

/// <summary>An extra chosen with a dish (extra injera, a double shot), at its price per portion.</summary>
/// <param name="ItemId">What it takes from the store, <paramref name="Quantity"/> per portion; none when it takes nothing worth counting.</param>
public sealed record ChosenAddOn(string Name, string? AmharicName, decimal Price, Guid? ItemId = null, decimal Quantity = 0m);

/// <summary>How the outlet charged when the order was opened; the order keeps it if the outlet changes its charges meanwhile.</summary>
public sealed record OrderCharges(bool PricesIncludeCharges, decimal ServiceChargePercent, string TaxName, decimal TaxPercent)
{
    public GuestPrice For(decimal unitPrice, decimal quantity) => GuestPrice.For(unitPrice * quantity, PricesIncludeCharges, ServiceChargePercent, TaxPercent);

    /// <summary>The dish with its packaging: a box per portion (half a kilo still takes one), with tax but no service charge.</summary>
    public GuestPrice For(OrderLine line, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(line);
        var dish = For(line.UnitPrice, quantity);
        if (line.Packaging == 0m)
        {
            return dish;
        }

        var box = GuestPrice.For(line.Packaging * Math.Ceiling(quantity), PricesIncludeCharges, 0m, TaxPercent);
        return GuestPrice.Sum([dish, box with { Packaging = box.Net }]);
    }
}

/// <summary>A dish as it is ordered, before it gets its place in an order.</summary>
public sealed record OrderedDish(Guid ItemId, string ItemCode, string Name, string? AmharicName, decimal Quantity, decimal Price, IReadOnlyList<ChosenAddOn> AddOns,
    string? Note, bool IsFasting, Guid StationId, string Station, decimal Packaging = 0m);

/// <param name="Round">The sending it belongs to: the first dishes are round 1, the coffee ordered afterwards round 2.</param>
/// <param name="Price">The menu price of one portion, without its add-ons.</param>
/// <param name="Packaging">Per portion; zero at the table.</param>
/// <param name="Billed">How much of it is on paid bills.</param>
/// <param name="AfterBill">Cancelled after the guest was given the bill, which a manager may want to ask about.</param>
/// <param name="WasPrepared">Cancelled after the station began on it: the food is waste.</param>
public sealed record OrderLine(Guid Id, int Round, Guid ItemId, string ItemCode, string Name, string? AmharicName, decimal Quantity, decimal Price,
    IReadOnlyList<ChosenAddOn> AddOns, string? Note, bool IsFasting, Guid StationId, string Station, string? CancelReason = null, string? CancelledBy = null,
    DateTimeOffset? CancelledAt = null, bool WasPrepared = false, decimal Packaging = 0m, decimal Billed = 0m,
    bool AfterBill = false)
{
    public bool IsCancelled => CancelReason is not null;

    public decimal Unbilled => IsCancelled ? 0m : Quantity - Billed;

    public decimal UnitPrice => Price + AddOns.Sum(a => a.Price);
}

/// <summary>Dishes sent together. <paramref name="Key"/> is made by the screen, so that sending again on a slow connection does not order twice.</summary>
public sealed record OrderRound(int Number, Guid Key, DateTimeOffset At, string By);

/// <summary>Who the order is for. A delivery needs a phone number and an address (sub-city, landmark), as streets seldom have numbers.</summary>
public sealed record OrderGuest(int Guests, string? Name, string? Phone, string? Address, string? Note);

/// <summary>An order at a table, to take away or to deliver: rounds of dishes for one waiter, until it is billed.</summary>
public sealed class GuestOrder : Entity, IAudited
{
    private List<Guid> _tableIds = [];
    private List<OrderRound> _rounds = [];
    private List<OrderLine> _lines = [];
    private List<KitchenTicket> _tickets = [];

    private GuestOrder()
    {
        Number = string.Empty;
        Charges = new(false, 0m, "None", 0m);
    }

    public Guid CompanyId { get; private set; }
    public Guid OutletId { get; private set; }
    public string Number { get; private set; }
    public DateOnly BusinessDay { get; private set; }
    public ServiceType Service { get; private set; }
    public OrderStatus Status { get; private set; }

    /// <summary>The room whose menu and prices the order uses: that of its first table.</summary>
    public Guid? RoomId { get; private set; }

    /// <summary>More than one when tables are put together for a group.</summary>
    public IReadOnlyList<Guid> TableIds => _tableIds;

    public Guid? WaiterId { get; private set; }
    public string? WaiterName { get; private set; }
    public int Guests { get; private set; } = 1;
    public string? GuestName { get; private set; }
    public string? Phone { get; private set; }
    public string? Address { get; private set; }
    public string? Note { get; private set; }
    public OrderCharges Charges { get; private set; }
    public IReadOnlyList<OrderRound> Rounds => _rounds;
    public IReadOnlyList<OrderLine> Lines => _lines;
    public IReadOnlyList<KitchenTicket> Tickets => _tickets;

    /// <summary>The kitchen still has work on it, also when the order itself is finished (paid in advance, or cancelled and not seen yet).</summary>
    public bool HasOpenTickets { get; private set; }

    /// <summary>When the guest was last given the bill; cleared when more is ordered.</summary>
    public DateTimeOffset? BillPrintedAt { get; private set; }

    public Guid? MergedIntoId { get; private set; }
    public string? CancelReason { get; private set; }

    public static GuestOrder Open(Guid id, Outlet outlet, ServiceType service, IReadOnlyList<Guid> tableIds, DateOnly businessDay, OrderCharges charges, OrderGuest guest)
    {
        ArgumentNullException.ThrowIfNull(outlet);
        if (id == Guid.Empty)
        {
            throw new DomainException("restaurant.order_key", "The order needs a key from the screen that takes it.");
        }

        if (!outlet.IsActive || !outlet.Services.Contains(service))
        {
            throw new DomainException("restaurant.order_service", "The outlet does not serve this way.");
        }

        var order = new GuestOrder { Id = id, CompanyId = outlet.CompanyId, OutletId = outlet.Id, Service = service, BusinessDay = businessDay, Charges = charges };
        if (service == ServiceType.DineIn)
        {
            order.Seat(outlet, tableIds);
        }
        else if (tableIds is { Count: > 0 })
        {
            throw new DomainException("restaurant.order_table", "Only an order at the table has tables.");
        }

        order.ChangeGuest(guest);
        return order;
    }

    public void AssignNumber(string number) => Number = number;

    public void ChangeGuest(OrderGuest guest)
    {
        ArgumentNullException.ThrowIfNull(guest);
        MustBeOpen();
        if (guest.Guests is < 1 or > 1000)
        {
            throw new DomainException("restaurant.guests", "The number of guests is 1 to 1,000.");
        }

        var (name, phone, address, note) = (Outlet.Optional(guest.Name, 140), Outlet.Optional(guest.Phone, 30), Outlet.Optional(guest.Address, 300), Outlet.Optional(guest.Note, 300));
        if (Service == ServiceType.Delivery && (phone is null || address is null))
        {
            throw new DomainException("restaurant.delivery", "A delivery needs the guest's phone number and address (sub-city and a landmark).");
        }

        (Guests, GuestName, Phone, Address, Note) = (guest.Guests, name, phone, address, note);
    }

    public void AssignWaiter(Guid? waiterId, string? name)
    {
        MustBeOpen();
        (WaiterId, WaiterName) = (waiterId, waiterId is null ? null : name);
    }

    /// <summary>Moves the order to other tables, or puts tables together. Dishes already ordered keep their prices.</summary>
    public void Seat(Outlet outlet, IReadOnlyList<Guid> tableIds)
    {
        ArgumentNullException.ThrowIfNull(outlet);
        MustBeOpen();
        var wanted = (tableIds ?? []).Distinct().ToList();
        if (Service != ServiceType.DineIn || wanted.Count == 0 || wanted.Any(id => outlet.Rooms.All(r => r.Tables.All(t => t.Id != id))))
        {
            throw new DomainException("restaurant.order_table", "Choose tables of this outlet.");
        }

        _tableIds = wanted;
        RoomId = outlet.Rooms.First(r => r.Tables.Any(t => t.Id == wanted[0])).Id;
    }

    public bool HasRound(Guid key) => _rounds.Any(r => r.Key == key);

    /// <summary>Sends dishes. They cannot be changed afterwards, only cancelled with a reason.</summary>
    public void Send(Guid key, IReadOnlyList<OrderedDish> dishes, string by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(dishes);
        MustBeOpen();
        if (key == Guid.Empty || dishes.Count is 0 or > 200 || _lines.Count + dishes.Count > 1000)
        {
            throw new DomainException("restaurant.round", "Send at least one dish, and at most 200 at a time.");
        }

        var round = new OrderRound(NextRound(), key, at, by);
        foreach (var d in dishes)
        {
            if (d.Quantity is <= 0 or > 1000 || decimal.Round(d.Quantity, 3) != d.Quantity)
            {
                throw new DomainException("restaurant.quantity", $"{d.Name}: the quantity is more than 0 and at most 1,000, to three decimals (0.5 for half a kilo).");
            }

            _lines.Add(new OrderLine(Guid.CreateVersion7(), round.Number, d.ItemId, d.ItemCode, d.Name, d.AmharicName, d.Quantity, d.Price, d.AddOns,
                Outlet.Optional(d.Note, 200), d.IsFasting, d.StationId, d.Station,
                Packaging: Service == ServiceType.DineIn ? 0m : d.Packaging));
        }

        _rounds.Add(round);
        BillPrintedAt = null;
        SetTickets([.. _tickets, .. dishes.GroupBy(d => d.StationId).Select(g => new KitchenTicket(Guid.CreateVersion7(), round.Number, g.Key, g.First().Station, TicketStatus.New, at))]);
    }

    public IReadOnlyList<OrderLine> LinesOf(KitchenTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        return _lines.Where(l => l.Round == ticket.Round && l.StationId == ticket.StationId).ToList();
    }

    /// <summary>
    /// Moves a ticket on (a coffee may go from new to served at once), or one step back after a tap by mistake. A ticket with everything cancelled can only
    /// be dismissed. Doing the same twice changes nothing.
    /// </summary>
    public void MoveTicket(Guid ticketId, TicketStatus to, DateTimeOffset at)
    {
        var ticket = _tickets.FirstOrDefault(t => t.Id == ticketId) ?? throw new DomainException("restaurant.ticket", "This ticket is not there any more.");
        if (ticket.Status == to)
        {
            return;
        }

        var cancelled = LinesOf(ticket).All(l => l.IsCancelled);
        if (!ticket.IsOpen || cancelled != (to == TicketStatus.Dismissed) || to < ticket.Status - 1)
        {
            throw new DomainException("restaurant.ticket", cancelled ? "Everything on this ticket was cancelled; dismiss it."
                : ticket.IsOpen ? "A ticket goes forward, or one step back." : "This ticket is finished already.");
        }

        var moved = to switch
        {
            TicketStatus.New => ticket with { StartedAt = null },
            TicketStatus.Preparing => ticket with { StartedAt = ticket.StartedAt ?? at, ReadyAt = null },
            TicketStatus.Ready => ticket with { StartedAt = ticket.StartedAt ?? at, ReadyAt = at },
            TicketStatus.Served => ticket with { StartedAt = ticket.StartedAt ?? at, ReadyAt = ticket.ReadyAt ?? at, ServedAt = at },
            _ => ticket,
        };
        SetTickets(_tickets.Select(t => t.Id == ticketId ? moved with { Status = to } : t).ToList());
    }

    private void SetTickets(List<KitchenTicket> tickets) => (_tickets, HasOpenTickets) = (tickets, tickets.Any(t => t.IsOpen));

    private bool IsPrepared(OrderLine line) =>
        _tickets.Any(t => t.Round == line.Round && t.StationId == line.StationId && t.Status is (TicketStatus.Preparing or TicketStatus.Ready or TicketStatus.Served));

    /// <summary>Cancels a dish, or some of it (one beer of three); it stays on the order, marked, with the reason.</summary>
    public void CancelLine(Guid lineId, decimal? quantity, string reason, string by, DateTimeOffset at)
    {
        MustBeOpen();
        var why = Reason(reason);
        var index = _lines.FindIndex(l => l.Id == lineId && !l.IsCancelled);
        if (index < 0)
        {
            throw new DomainException("restaurant.line", "This dish is not on the order any more.");
        }

        var line = _lines[index];
        var cancelled = quantity ?? line.Unbilled;
        if (cancelled <= 0 || cancelled > line.Unbilled || decimal.Round(cancelled, 3) != cancelled)
        {
            throw new DomainException("restaurant.quantity", $"{line.Name}: cancel more than 0 and at most {line.Unbilled:0.###}; what is paid is refunded on its bill.");
        }

        var gone = line with { Quantity = cancelled, CancelReason = why, CancelledBy = by, CancelledAt = at, WasPrepared = IsPrepared(line), Billed = 0m, AfterBill = BillPrintedAt is not null };
        if (cancelled == line.Quantity)
        {
            _lines[index] = gone;
            CloseWhenPaid();
            return;
        }

        _lines[index] = line with { Quantity = line.Quantity - cancelled };
        _lines.Insert(index + 1, gone with { Id = Guid.CreateVersion7() });
        CloseWhenPaid();
    }

    public void Cancel(string reason, string by, DateTimeOffset at)
    {
        MustBeOpen();
        var why = Reason(reason);
        if (_lines.Any(l => l.Billed > 0m))
        {
            throw new DomainException("restaurant.order_billed", "Some of this order is paid. Cancel the other dishes one by one.");
        }

        _lines = _lines.Select(l => l.IsCancelled ? l : l with { CancelReason = why, CancelledBy = by, CancelledAt = at, WasPrepared = IsPrepared(l), AfterBill = BillPrintedAt is not null }).ToList();
        (Status, CancelReason) = (OrderStatus.Cancelled, why);
    }

    /// <summary>Takes over the dishes, guests and tables of another order, for guests who sit together and want one bill.</summary>
    public void Merge(GuestOrder other)
    {
        ArgumentNullException.ThrowIfNull(other);
        MustBeOpen();
        other.MustBeOpen();
        if (other.Id == Id || other.OutletId != OutletId || other.Service != Service)
        {
            throw new DomainException("restaurant.merge", "Choose another open order of this outlet, served the same way.");
        }

        if (other._lines.Any(l => l.Billed > 0m))
        {
            throw new DomainException("restaurant.merge_billed", "Some of the other order is paid already; finish it on its own.");
        }

        if (other.Charges != Charges)
        {
            throw new DomainException("restaurant.merge_charges", "The service charge or tax changed between the two orders; bill them separately.");
        }

        var shift = NextRound() - 1;
        _rounds.AddRange(other._rounds.Select(r => r with { Number = r.Number + shift }));
        _lines.AddRange(other._lines.Select(l => l with { Round = l.Round + shift }));
        SetTickets([.. _tickets, .. other._tickets.Select(t => t with { Round = t.Round + shift })]);
        other.SetTickets([]);
        _tableIds = _tableIds.Union(other._tableIds).ToList();
        Guests = Math.Min(1000, Guests + other.Guests);
        (other.Status, other.MergedIntoId) = (OrderStatus.Merged, Id);
        (other._tableIds, other._lines) = ([], []); // counted once, on this order
    }

    public GuestPrice Total() => GuestPrice.Sum(_lines.Where(l => !l.IsCancelled).Select(PriceOf));

    public void MarkBillPrinted(DateTimeOffset at)
    {
        MustBeOpen();
        BillPrintedAt = at;
    }

    /// <summary>The chosen dishes with how much of each; none chosen means everything not paid yet.</summary>
    public IReadOnlyList<(OrderLine Line, decimal Quantity)> Billable(IReadOnlyList<(Guid LineId, decimal Quantity)> chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        MustBeOpen();
        var result = chosen.Count == 0 ? _lines.Where(l => l.Unbilled > 0m).Select(l => (Line: l, Quantity: l.Unbilled)).ToList()
            : chosen.Select(c => (Line: _lines.FirstOrDefault(l => l.Id == c.LineId) ?? throw new DomainException("restaurant.line", "A dish is not on the order any more."), c.Quantity)).ToList();
        if (result.Count == 0 || result.GroupBy(x => x.Line.Id).Any(g => g.Count() > 1) || result.Any(x => x.Quantity <= 0m || x.Quantity > x.Line.Unbilled || decimal.Round(x.Quantity, 3) != x.Quantity))
        {
            throw new DomainException("restaurant.bill_lines", "Choose dishes that are not cancelled or paid yet, and no more than was ordered. Someone may have taken payment meanwhile; reload the order.");
        }

        return result;
    }

    /// <summary>Counts the bill's dishes as paid; the order is finished, and its table free, when nothing is left.</summary>
    public void Settle(Bill bill)
    {
        ArgumentNullException.ThrowIfNull(bill);
        MustBeOpen();
        var paid = bill.Lines.ToDictionary(l => l.OrderLineId, l => l.Quantity);
        _lines = _lines.Select(l => paid.TryGetValue(l.Id, out var quantity) ? l with { Billed = l.Billed + quantity } : l).ToList();
        CloseWhenPaid();
    }

    private void CloseWhenPaid()
    {
        if (_lines.Any(l => l.Billed > 0m) && _lines.All(l => l.Unbilled == 0m))
        {
            Status = OrderStatus.Paid;
        }
    }

    public GuestPrice PriceOf(OrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Charges.For(line, line.Quantity);
    }

    private int NextRound() => _rounds.Count == 0 ? 1 : _rounds.Max(r => r.Number) + 1;

    private static string Reason(string reason) => Outlet.Text(reason, 200, "Say why it is cancelled (at most 200 characters).");

    private void MustBeOpen()
    {
        if (Status != OrderStatus.Open)
        {
            throw new DomainException("restaurant.order_closed", Status switch
            {
                OrderStatus.Merged => "This order was put together with another one.",
                OrderStatus.Paid => "This order is paid already.",
                _ => "This order was cancelled.",
            });
        }
    }
}
