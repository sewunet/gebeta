using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

public enum ServiceType
{
    DineIn,
    Takeaway,
    Delivery,
}

/// <summary>What the menu does on a fasting day.</summary>
public enum FastingRule
{
    /// <summary>Every dish is offered; fasting dishes are marked and come first.</summary>
    ShowFastingFirst,

    /// <summary>Only fasting dishes are offered.</summary>
    FastingOnly,
}

public enum TableShape
{
    Square,
    Rectangle,
    Round,
}

/// <summary>A table on the floor plan; X and Y are its place on the plan's grid.</summary>
public sealed record DiningTable(Guid Id, string Name, int Seats, TableShape Shape, int X, int Y);

/// <summary>A part of the outlet with its own tables: hall, terrace, VIP, garden. It may have its own menu (VIP prices).</summary>
public sealed record Room(Guid Id, string Name, Guid? MenuId, IReadOnlyList<DiningTable> Tables);

/// <summary>Where orders are prepared (kitchen, bar, coffee, juice, butchery): gets the dishes of its item groups.</summary>
public sealed record Station(Guid Id, string Name, bool IsDefault, IReadOnlyList<string> ItemGroups);

/// <summary>A menu used for one way of serving (delivery prices, for example) instead of the outlet's usual menu.</summary>
public sealed record ServiceMenu(ServiceType Service, Guid MenuId);

public sealed record OutletDetails(string Code, string Name, string? Address, string? Phone, IReadOnlyList<ServiceType> Services, TimeOnly DayStartsAt,
    decimal ServiceChargePercent, bool PricesIncludeCharges, FastingRule FastingRule, string? FiscalMachineNumber, bool IsActive);

/// <summary>A restaurant, café or bar of the company: how it serves and charges, its rooms and tables, its stations and the menus it uses.</summary>
public sealed class Outlet : Entity, IAudited
{
    public const int GridSize = 40;

    private List<ServiceType> _services = [];
    private List<Room> _rooms = [];
    private List<Station> _stations = [];
    private List<ServiceMenu> _serviceMenus = [];

    private Outlet()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public IReadOnlyList<ServiceType> Services => _services;

    /// <summary>When the business day starts: what a bar sells after midnight still belongs to the evening before.</summary>
    public TimeOnly DayStartsAt { get; private set; }

    public decimal ServiceChargePercent { get; private set; }

    /// <summary>Menu prices are what the guest pays; otherwise service charge and tax are added to them.</summary>
    public bool PricesIncludeCharges { get; private set; }

    public FastingRule FastingRule { get; private set; }

    /// <summary>The registration number of the outlet's sales register machine (fiscal printer).</summary>
    public string? FiscalMachineNumber { get; private set; }

    public bool IsActive { get; private set; } = true;
    public Guid? MenuId { get; private set; }
    public OutletAccounts Accounts { get; private set; } = new();

    /// <summary>The warehouse in Stock its ingredients come from; none when it does not track them.</summary>
    public Guid? WarehouseId { get; private set; }

    /// <summary>Guests may order with the QR code of their table; a waiter accepts it.</summary>
    public bool GuestOrdering { get; private set; }

    public IReadOnlyList<Room> Rooms => _rooms;
    public IReadOnlyList<Station> Stations => _stations;
    public IReadOnlyList<ServiceMenu> ServiceMenus => _serviceMenus;

    public static Outlet Create(Guid companyId, OutletDetails details)
    {
        var outlet = new Outlet { CompanyId = companyId };
        outlet.Update(details);
        outlet._stations = [new Station(Guid.CreateVersion7(), "Kitchen", true, [])];
        return outlet;
    }

    public void Update(OutletDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var code = Text(details.Code, 20, "Give the outlet a code (at most 20 characters).").ToUpperInvariant();
        var name = Text(details.Name, 140, "Name the outlet (at most 140 characters).");
        var services = (details.Services ?? []).Distinct().Order().ToList();
        if (services.Count == 0)
        {
            throw new DomainException("restaurant.services", "Choose at least one way of serving: dine-in, takeaway or delivery.");
        }

        if (details.ServiceChargePercent is < 0 or > 25)
        {
            throw new DomainException("restaurant.service_charge", "The service charge is between 0 and 25 percent.");
        }

        if (services.Contains(ServiceType.DineIn) is false && _rooms.Count > 0)
        {
            throw new DomainException("restaurant.dine_in", "The outlet has tables; remove them before it stops serving at tables.");
        }

        if (_serviceMenus.Any(m => !services.Contains(m.Service)))
        {
            throw new DomainException("restaurant.service_menu", "A menu is set for a way of serving the outlet would no longer offer; clear it first.");
        }

        (Code, Name, _services) = (code, name, services);
        Address = Optional(details.Address, 300);
        Phone = Optional(details.Phone, 30);
        DayStartsAt = details.DayStartsAt;
        ServiceChargePercent = details.ServiceChargePercent;
        PricesIncludeCharges = details.PricesIncludeCharges;
        FastingRule = details.FastingRule;
        FiscalMachineNumber = Optional(details.FiscalMachineNumber, 40);
        IsActive = details.IsActive;
    }

    public void SetGuestOrdering(bool enabled) =>
        GuestOrdering = !enabled || _services.Contains(ServiceType.DineIn) ? enabled : throw new DomainException("restaurant.guest_ordering", "Guests order at a table; this outlet does not serve at tables.");

    public void SetWarehouse(Guid? warehouseId) => WarehouseId = warehouseId;

    public void SetAccounts(OutletAccounts accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        Accounts = accounts.Checked();
    }

    /// <summary>Replaces the floor plan. A room or table sent with its id stays the same one; without an id it is new.</summary>
    public void ReplaceRooms(IReadOnlyList<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        if (rooms.Count > 0 && !_services.Contains(ServiceType.DineIn))
        {
            throw new DomainException("restaurant.dine_in", "This outlet does not serve at tables.");
        }

        if (rooms.Count > 30 || rooms.Sum(r => r.Tables?.Count ?? 0) > 500)
        {
            throw new DomainException("restaurant.floor_size", "An outlet has at most 30 rooms and 500 tables.");
        }

        var knownRooms = _rooms.Select(r => r.Id).ToHashSet();
        var knownTables = _rooms.SelectMany(r => r.Tables).Select(t => t.Id).ToHashSet();
        var result = rooms.Select(r => new Room(Keep(r.Id, knownRooms), Text(r.Name, 60, "Name every room."), r.MenuId, (r.Tables ?? []).Select(t =>
        {
            if (t.Seats is < 1 or > 100 || t.X is < 0 or >= GridSize || t.Y is < 0 or >= GridSize)
            {
                throw new DomainException("restaurant.table", $"Table {t.Name}: seats are 1 to 100, and its place must be on the floor plan.");
            }

            return t with { Id = Keep(t.Id, knownTables), Name = Text(t.Name, 20, "Name or number every table.") };
        }).ToList())).ToList();
        Unique(result.Select(r => r.Name), "Two rooms have the same name.");
        Unique(result.SelectMany(r => r.Tables).Select(t => t.Name), "Two tables have the same name; a waiter could not tell them apart.");
        if (result.SelectMany(r => r.Tables).GroupBy(t => t.Id).Any(g => g.Count() > 1) || result.GroupBy(r => r.Id).Any(g => g.Count() > 1))
        {
            throw new DomainException("restaurant.floor_twice", "A room or table appears twice.");
        }

        _rooms = result;
    }

    /// <summary>Replaces the stations. Each item group goes to one station; the default one gets every dish whose group no station takes.</summary>
    public void ReplaceStations(IReadOnlyList<Station> stations)
    {
        ArgumentNullException.ThrowIfNull(stations);
        if (stations.Count is 0 or > 30 || stations.Count(s => s.IsDefault) != 1)
        {
            throw new DomainException("restaurant.stations", "Keep at least one station (at most 30), exactly one of them the default.");
        }

        var known = _stations.Select(s => s.Id).ToHashSet();
        var result = stations.Select(s => new Station(Keep(s.Id, known), Text(s.Name, 60, "Name every station."), s.IsDefault,
            (s.ItemGroups ?? []).Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList())).ToList();
        Unique(result.Select(s => s.Name), "Two stations have the same name.");
        Unique(result.SelectMany(s => s.ItemGroups), "An item group goes to one station only.");
        if (result.GroupBy(s => s.Id).Any(g => g.Count() > 1))
        {
            throw new DomainException("restaurant.station_twice", "A station appears twice.");
        }

        _stations = result;
    }

    /// <summary>The menus the outlet uses: the usual one, one per way of serving, and one per room (a room's menu is for its tables only).</summary>
    public void AssignMenus(Guid? menuId, IReadOnlyList<ServiceMenu> serviceMenus, IReadOnlyDictionary<Guid, Guid?> roomMenus)
    {
        ArgumentNullException.ThrowIfNull(roomMenus);
        var services = (serviceMenus ?? []).ToList();
        if (services.GroupBy(m => m.Service).Any(g => g.Count() > 1) || services.Any(m => !_services.Contains(m.Service)))
        {
            throw new DomainException("restaurant.service_menu", "Set one menu per way of serving, for those the outlet offers.");
        }

        if (roomMenus.Keys.Any(id => _rooms.All(r => r.Id != id)))
        {
            throw new DomainException("restaurant.room_menu", "Choose rooms of this outlet.");
        }

        MenuId = menuId;
        _serviceMenus = services;
        _rooms = _rooms.Select(r => r with { MenuId = roomMenus.GetValueOrDefault(r.Id) }).ToList();
    }

    /// <summary>The menu for an order: the room's at a table, else the one for the way of serving, else the usual one.</summary>
    public Guid? MenuFor(ServiceType service, Guid? roomId) =>
        (service == ServiceType.DineIn ? _rooms.FirstOrDefault(r => r.Id == roomId)?.MenuId : null)
        ?? _serviceMenus.FirstOrDefault(m => m.Service == service)?.MenuId
        ?? MenuId;

    public bool UsesMenu(Guid menuId) => MenuId == menuId || _serviceMenus.Any(m => m.MenuId == menuId) || _rooms.Any(r => r.MenuId == menuId);

    /// <summary>The station that prepares an item of this group.</summary>
    public Station StationFor(string? itemGroup) =>
        _stations.FirstOrDefault(s => itemGroup is not null && s.ItemGroups.Contains(itemGroup.Trim(), StringComparer.OrdinalIgnoreCase)) ?? _stations.Single(s => s.IsDefault);

    /// <summary>The business day a moment belongs to.</summary>
    public DateOnly BusinessDay(DateTime local) => DateOnly.FromDateTime(local.TimeOfDay < DayStartsAt.ToTimeSpan() ? local.AddDays(-1) : local);

    private static Guid Keep(Guid id, HashSet<Guid> known) => id == Guid.Empty ? Guid.CreateVersion7()
        : known.Contains(id) ? id
        : throw new DomainException("restaurant.unknown_id", "The floor or stations were changed by someone else; reload and try again.");

    private static void Unique(IEnumerable<string> names, string message)
    {
        if (names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            throw new DomainException("restaurant.duplicate", message);
        }
    }

    internal static string Text(string? value, int max, string message) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max ? throw new DomainException("restaurant.text", message) : value.Trim();

    internal static string? Optional(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null
        : value.Trim().Length > max ? throw new DomainException("restaurant.text", $"“{value.Trim()[..20]}…” is longer than {max} characters.")
        : value.Trim();
}
