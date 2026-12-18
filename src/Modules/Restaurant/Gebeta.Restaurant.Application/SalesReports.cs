using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Restaurant.Application;

/// <summary>What an outlet, or all outlets of the company, sold over some business days, and what a manager should ask about.</summary>
public sealed record SalesReportQuery(Guid CompanyId, Guid? OutletId, DateOnly From, DateOnly To) : IQuery<SalesReportDto>;

public sealed class SalesReportHandler(IRestaurantRepository restaurant, ICompanyAccess access, TimeProvider clock) : IQueryHandler<SalesReportQuery, SalesReportDto>
{
    public async Task<Result<SalesReportDto>> Handle(SalesReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.From > query.To || query.To.DayNumber - query.From.DayNumber > 366)
        {
            return Error.Validation("Choose a period of at most a year.");
        }

        var outlets = (await restaurant.ListOutletsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(o => query.OutletId is null || o.Id == query.OutletId).ToList();
        if (query.OutletId is { } id && outlets.Count == 0)
        {
            return Error.NotFound("Outlet", id);
        }

        // Read one by one: a busy year is more than should be in memory together.
        var (ids, tally) = (outlets.Select(o => o.Id).ToList(), new SalesTally(outlets, RestaurantClock.Local(clock)));
        await foreach (var sold in restaurant.ReadBillsAsync(ids, query.From, query.To, cancellationToken).ConfigureAwait(false))
        {
            tally.Add(sold);
        }

        await foreach (var order in restaurant.ReadOrdersAsync(ids, query.From, query.To, cancellationToken).ConfigureAwait(false))
        {
            tally.Add(order);
        }

        foreach (var shift in await restaurant.ListClosedShiftsAsync(ids, query.From, query.To, cancellationToken).ConfigureAwait(false))
        {
            tally.Add(shift);
        }

        return tally.Report(query.From, query.To);
    }
}

/// <summary>Adds up bills, orders and shifts. A refund lowers the day, dish and waiter of the bill it was given for.</summary>
public sealed class SalesTally(IReadOnlyList<Outlet> outlets, DateTime localNow)
{
    private sealed class Sum
    {
        public string Name = string.Empty;
        public string? AmharicName;
        public int Bills;
        public decimal Quantity;
        public decimal Net;
        public decimal Total;

        public void Add(decimal net, decimal total, decimal quantity = 0m) => (Bills, Quantity, Net, Total) = (Bills + 1, Quantity + quantity, Net + net, Total + total);
    }

    private sealed class Visit
    {
        public int Guests;
        public bool AtTable;
        public DateTimeOffset Opened;
        public DateTimeOffset LastPaid;
    }

    private sealed class Regular
    {
        public string? Name;
        public string Phone = string.Empty;
        public readonly HashSet<Guid> Orders = [];
        public decimal Total;
        public DateOnly Last;
    }

    private readonly Dictionary<Guid, Outlet> _outlets = outlets.ToDictionary(o => o.Id);
    private readonly Dictionary<DateOnly, Sum> _days = [];
    private readonly Dictionary<int, Sum> _hours = [];
    private readonly Dictionary<ServiceType, Sum> _services = [];
    private readonly Dictionary<string, Sum> _waiters = [];
    private readonly Dictionary<Guid, Sum> _places = [];
    private readonly Dictionary<Guid, Sum> _dishes = [];
    private readonly Dictionary<string, Sum> _addOns = [];
    private readonly Dictionary<PaymentMethod, decimal> _money = [];
    private readonly Dictionary<Guid, Visit> _visits = [];
    private readonly Dictionary<string, Regular> _regulars = [];
    private readonly Dictionary<string, (int Count, double Minutes, double Longest)> _stations = [];
    private readonly Dictionary<string, (int Shifts, decimal Missing, decimal TooMuch)> _cashiers = [];
    private readonly List<CancelledDishDto> _cancelled = [];
    private readonly List<SalesCorrectionDto> _corrections = [];
    private readonly List<UnpaidOrderDto> _unpaid = [];
    private SaleParts _sold = SaleParts.None;
    private int _bills;

    public void Add(SoldBill sold)
    {
        ArgumentNullException.ThrowIfNull(sold);
        var bill = sold.Bill;
        var kept = bill.RefundParts().Aggregate(bill.Parts(bill.Total), (left, r) => left - r.Parts);
        var (net, total) = (kept.Net + kept.Packaging, kept.Total);
        _sold += kept;
        _bills++;
        Of(_days, bill.BusinessDay).Add(net, total);
        Of(_hours, RestaurantClock.Local(bill.CreatedAt).Hour).Add(net, total);
        Of(_services, sold.Service).Add(net, total);
        Of(_waiters, sold.Waiter).Add(net, total);
        Of(_places, bill.OutletId).Add(net, total);

        // Each dish has its part of what the bill kept after discount and refunds.
        var full = bill.Lines.Sum(l => l.Price.Net);
        foreach (var l in bill.Lines)
        {
            var dish = Of(_dishes, l.ItemId);
            (dish.Name, dish.AmharicName) = (l.Name, l.AmharicName);
            dish.Add(full == 0m ? 0m : net * l.Price.Net / full, 0m, l.Quantity);
            foreach (var a in l.AddOns)
            {
                var extra = Of(_addOns, a.Name);
                (extra.Name, extra.AmharicName) = (a.Name, a.AmharicName);
                extra.Add(a.Price * l.Quantity, 0m, l.Quantity);
            }
        }

        foreach (var p in bill.Payments)
        {
            _money[p.Method] = _money.GetValueOrDefault(p.Method) + p.Amount;
            if (p.Amount < 0m)
            {
                _corrections.Add(new("Refund", p.At, bill.BusinessDay, bill.Number, -p.Amount, p.Reason, p.By));
            }
        }

        if (bill.Discount > 0m)
        {
            _corrections.Add(new("Discount", bill.CreatedAt, bill.BusinessDay, bill.Number, bill.Discount, bill.DiscountReason, bill.CreatedBy));
        }

        if (!_visits.TryGetValue(bill.OrderId, out var visit))
        {
            _visits[bill.OrderId] = visit = new Visit { Guests = sold.Guests, AtTable = sold.Service == ServiceType.DineIn, Opened = sold.OpenedAt };
        }

        visit.LastPaid = bill.CreatedAt > visit.LastPaid ? bill.CreatedAt : visit.LastPaid;
        if (PhoneKey(sold.Phone) is { } phone)
        {
            var guest = Of(_regulars, phone);
            guest.Orders.Add(bill.OrderId);
            guest.Total += total;
            if (bill.BusinessDay >= guest.Last)
            {
                (guest.Last, guest.Phone, guest.Name) = (bill.BusinessDay, sold.Phone!, sold.GuestName ?? guest.Name);
            }
        }
    }

    public void Add(GuestOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        _cancelled.AddRange(order.Lines.Where(l => l.IsCancelled).Select(l => new CancelledDishDto(l.CancelledAt ?? order.CreatedAt, order.BusinessDay, order.Number, l.Name, l.AmharicName, l.Quantity,
            order.PriceOf(l).Total, l.CancelReason!, l.CancelledBy ?? string.Empty, l.WasPrepared, l.AfterBill)));
        foreach (var t in order.Tickets.Where(t => t.ReadyAt >= t.SentAt))
        {
            var (count, all, longest) = _stations.GetValueOrDefault(t.Station);
            var minutes = (t.ReadyAt!.Value - t.SentAt).TotalMinutes;
            _stations[t.Station] = (count + 1, all + minutes, Math.Max(longest, minutes));
        }

        // Left open after its day ended: eaten and never paid, or forgotten.
        if (order.Status == OrderStatus.Open && _outlets.TryGetValue(order.OutletId, out var outlet) && order.BusinessDay < outlet.BusinessDay(localNow))
        {
            var left = GuestPrice.Sum(order.Lines.Where(l => l.Unbilled > 0m).Select(l => order.Charges.For(l, l.Unbilled))).Total;
            _unpaid.Add(new(order.Number, order.BusinessDay, outlet.Name, order.WaiterName ?? order.CreatedBy ?? string.Empty, left));
        }
    }

    public void Add(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        var (shifts, missing, tooMuch) = _cashiers.GetValueOrDefault(shift.Cashier);
        var difference = shift.Difference ?? 0m;
        _cashiers[shift.Cashier] = (shifts + 1, missing + Math.Max(0m, -difference), tooMuch + Math.Max(0m, difference));
    }

    public SalesReportDto Report(DateOnly from, DateOnly to)
    {
        var atTable = _visits.Values.Where(v => v.AtTable).ToList();
        var (net, guests) = (_sold.Net + _sold.Packaging, _visits.Values.Sum(v => v.Guests));
        var totals = new SalesTotalsDto(_bills, _visits.Count, guests, net, _sold.ServiceCharge, _sold.Tax, _sold.Total, Corrected("Discount"), Corrected("Refund"),
            _bills == 0 ? 0m : Rounding.ToCurrency(_sold.Total / _bills), guests == 0 ? 0m : Rounding.ToCurrency(_sold.Total / guests),
            atTable.Count == 0 ? null : (int)Math.Round(atTable.Average(v => (v.LastPaid - v.Opened).TotalMinutes)));
        var months = _days.GroupBy(d => EthiopianDate.FromGregorian(d.Key) is var e ? (e.Year, e.Month) : default).OrderBy(g => g.Key)
            .Select(g => new SalesRowDto($"{g.Key.Year:0000}-{g.Key.Month:00}", null, g.Sum(d => d.Value.Bills), g.Sum(d => d.Value.Net), g.Sum(d => d.Value.Total))).ToList();
        return new SalesReportDto(from, to, totals,
            _days.OrderBy(d => d.Key).Select(d => Row($"{d.Key:yyyy-MM-dd}", null, d.Value)).ToList(), months,
            _hours.OrderBy(h => h.Key).Select(h => Row($"{h.Key:00}", null, h.Value)).ToList(),
            Largest(_services, k => k.ToString(), _ => null), Largest(_waiters, k => k, k => k), Largest(_places, k => k.ToString(), k => _outlets.GetValueOrDefault(k)?.Name),
            _money.Where(m => m.Value != 0m).OrderByDescending(m => m.Value).Select(m => new ShiftMoneyDto(m.Key.ToString(), m.Value)).ToList(),
            Dishes(_dishes.Select(d => (d.Key.ToString(), d.Value)), net), Dishes(_addOns.Select(a => (a.Key, a.Value)), null),
            _cancelled.OrderByDescending(c => c.At).ToList(), _corrections.OrderByDescending(c => c.At).ToList(), _unpaid.OrderBy(u => u.BusinessDay).ThenBy(u => u.Number, StringComparer.Ordinal).ToList(),
            _cashiers.OrderByDescending(c => c.Value.Missing).ThenBy(c => c.Key, StringComparer.Ordinal).Select(c => new CashierDifferenceDto(c.Key, c.Value.Shifts, c.Value.Missing, c.Value.TooMuch)).ToList(),
            _stations.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => new StationSpeedDto(s.Key, s.Value.Count, (int)Math.Round(s.Value.Minutes / s.Value.Count), (int)Math.Round(s.Value.Longest))).ToList(),
            _regulars.Values.Where(r => r.Orders.Count > 1).OrderByDescending(r => r.Orders.Count).ThenByDescending(r => r.Total).Take(50)
                .Select(r => new RegularGuestDto(r.Name, r.Phone, r.Orders.Count, r.Total, r.Last)).ToList());

        decimal Corrected(string kind) => _corrections.Where(c => c.Kind == kind).Sum(c => c.Amount);
    }

    private static List<DishSalesDto> Dishes(IEnumerable<(string Key, Sum Sum)> dishes, decimal? net) => dishes.OrderByDescending(d => d.Sum.Net).ThenBy(d => d.Sum.Name, StringComparer.Ordinal)
        .Select(d => new DishSalesDto(d.Key, d.Sum.Name, d.Sum.AmharicName, d.Sum.Quantity, Rounding.ToCurrency(d.Sum.Net), net > 0m ? Math.Round(100m * d.Sum.Net / net.Value, 1) : null)).ToList();

    private static List<SalesRowDto> Largest<TKey>(Dictionary<TKey, Sum> sums, Func<TKey, string> key, Func<TKey, string?> name)
        where TKey : notnull => sums.OrderByDescending(s => s.Value.Total).ThenBy(s => key(s.Key), StringComparer.Ordinal).Select(s => Row(key(s.Key), name(s.Key), s.Value)).ToList();

    private static SalesRowDto Row(string key, string? name, Sum sum) => new(key, name, sum.Bills, sum.Net, sum.Total);

    private static T Of<TKey, T>(Dictionary<TKey, T> all, TKey key)
        where TKey : notnull
        where T : new()
    {
        if (!all.TryGetValue(key, out var found))
        {
            all[key] = found = new T();
        }

        return found;
    }

    /// <summary>0911 22 33 44 and +251911223344 are the same telephone.</summary>
    private static string? PhoneKey(string? phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return digits.Length < 9 ? null : digits[^9..];
    }
}
