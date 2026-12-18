using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

/// <summary>A dish or drink on a menu. <paramref name="IsFasting"/> (የጾም): without meat, milk, butter or eggs.</summary>
/// <param name="Packaging">Charged per portion when it is taken away or delivered; zero for what needs no packaging.</param>
public sealed record MenuLine(Guid ItemId, string ItemCode, string Name, string? AmharicName, string Section, decimal Price, bool IsFasting, bool IsSoldOut,
    decimal Packaging = 0m);

/// <summary>An extra a guest may ask for with a dish: extra injera, a double shot. Its price may be zero.</summary>
/// <param name="ItemId">The item it uses (one injera), <paramref name="Quantity"/> of it per portion.</param>
public sealed record MenuAddOn(string Name, string? AmharicName, decimal Price, Guid? ItemId = null, decimal Quantity = 0m);

/// <summary>A heading of the menu (Breakfast, Yetsom, Hot drinks), in menu order, with the add-ons of its dishes.</summary>
public sealed record MenuSection(string Name, string? AmharicName, IReadOnlyList<MenuAddOn>? AddOns = null);

/// <summary>A menu of the company: sections and their dishes with prices, in English and Amharic. Outlets, rooms and ways of serving choose a menu.</summary>
public sealed class Menu : Entity, IAudited
{
    private List<MenuSection> _sections = [];
    private List<MenuLine> _lines = [];

    private Menu() => Name = string.Empty;

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public bool IsActive { get; private set; } = true;
    public IReadOnlyList<MenuSection> Sections => _sections;
    public IReadOnlyList<MenuLine> Lines => _lines;

    public static Menu Create(Guid companyId, string name)
    {
        var menu = new Menu { CompanyId = companyId };
        menu.Rename(name);
        return menu;
    }

    public void Rename(string name) => Name = Outlet.Text(name, 100, "Name the menu (at most 100 characters).");

    public void SetActive(bool active) => IsActive = active;

    /// <summary>Replaces the menu's contents; a dish that stays keeps being sold out until it is marked available again.</summary>
    public void ReplaceContents(IReadOnlyList<MenuSection> sections, IReadOnlyList<MenuLine> lines)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(lines);
        if (sections.Count > 60 || lines.Count > 2000)
        {
            throw new DomainException("restaurant.menu_size", "A menu has at most 60 sections and 2,000 dishes.");
        }

        var newSections = sections.Select(s => new MenuSection(Outlet.Text(s.Name, 60, "Name every section."), Outlet.Optional(s.AmharicName, 60), AddOns(s))).ToList();
        if (newSections.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            throw new DomainException("restaurant.menu_section", "Two sections have the same name.");
        }

        if (lines.GroupBy(l => l.ItemId).Any(g => g.Count() > 1))
        {
            throw new DomainException("restaurant.menu_twice", "An item is on a menu once; use another menu for another price.");
        }

        var soldOut = _lines.Where(l => l.IsSoldOut).Select(l => l.ItemId).ToHashSet();
        _lines = lines.Select(l =>
        {
            var section = newSections.FirstOrDefault(s => string.Equals(s.Name, l.Section?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new DomainException("restaurant.menu_section", $"{l.Name}: choose one of the menu's sections.");
            if (l.Price is <= 0 or > 1_000_000 || decimal.Round(l.Price, 2) != l.Price)
            {
                throw new DomainException("restaurant.menu_price", $"{l.Name}: give a price above zero, to the santim.");
            }

            if (l.Packaging is < 0 or > 100_000 || decimal.Round(l.Packaging, 2) != l.Packaging)
            {
                throw new DomainException("restaurant.menu_packaging", $"{l.Name}: the packaging costs zero or more, to the santim.");
            }

            return l with
            {
                Name = Outlet.Text(l.Name, 140, "Name every dish."), AmharicName = Outlet.Optional(l.AmharicName, 140), Section = section.Name,
                IsSoldOut = soldOut.Contains(l.ItemId),
            };
        }).ToList();
        _sections = newSections;
    }

    private static List<MenuAddOn> AddOns(MenuSection section)
    {
        var addOns = (section.AddOns ?? []).Select(a => a with { Name = Outlet.Text(a.Name, 60, "Name every add-on."), AmharicName = Outlet.Optional(a.AmharicName, 60), Quantity = a.ItemId is null ? 0m : a.Quantity }).ToList();
        if (addOns.FirstOrDefault(a => a.ItemId is not null && (a.Quantity is <= 0m or > 1000m || decimal.Round(a.Quantity, 3) != a.Quantity)) is { } wrong)
        {
            throw new DomainException("restaurant.menu_addon_item", $"{wrong.Name}: say how much of the item one portion uses, to three decimals.");
        }

        return addOns.Count > 40 || addOns.Any(a => a.Price is < 0 or > 1_000_000 || decimal.Round(a.Price, 2) != a.Price)
            || addOns.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)
            ? throw new DomainException("restaurant.menu_addon", $"{section.Name}: give each add-on its own name and a price of zero or more (at most 40).")
            : addOns;
    }

    public void SetSoldOut(Guid itemId, bool soldOut)
    {
        var index = _lines.FindIndex(l => l.ItemId == itemId);
        if (index < 0)
        {
            throw new DomainException("restaurant.menu_item", "This item is not on the menu.");
        }

        _lines = _lines.Select((l, i) => i == index ? l with { IsSoldOut = soldOut } : l).ToList();
    }

    /// <summary>The dishes offered, section by section; on a fasting day the fasting ones first, or only those.</summary>
    public IReadOnlyList<MenuLine> Offered(bool fastingDay, FastingRule rule)
    {
        var order = _sections.Select((s, i) => (s.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.OrdinalIgnoreCase);
        return _lines.Where(l => !fastingDay || rule != FastingRule.FastingOnly || l.IsFasting)
            .OrderBy(l => order[l.Section]).ThenByDescending(l => fastingDay && l.IsFasting).ToList();
    }
}

public interface IRestaurantRepository
{
    Task<Outlet?> GetOutletAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Outlet>> ListOutletsAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(Outlet outlet);
    Task<Menu?> GetMenuAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Menu>> ListMenusAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(Menu menu);
    Task<IReadOnlyList<Recipe>> ListRecipesAsync(Guid companyId, CancellationToken cancellationToken);
    /// <summary>The bills of the outlets' business days, one at a time, with what their order knows.</summary>
    IAsyncEnumerable<SoldBill> ReadBillsAsync(IReadOnlyList<Guid> outletIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    IAsyncEnumerable<GuestOrder> ReadOrdersAsync(IReadOnlyList<Guid> outletIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<IReadOnlyList<Shift>> ListClosedShiftsAsync(IReadOnlyList<Guid> outletIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    void Add(Recipe recipe);
    void Remove(Recipe recipe);

    /// <summary>What was sold on the business days, with packaging but before service charge and tax, less what was given back.</summary>
    Task<decimal> NetSalesAsync(Guid outletId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Holds the outlet until the transaction ends. Everything that touches its orders, shifts or floor takes it first, so two waiters cannot seat guests at
    /// one table, and a shift cannot close while an order comes in. Read the records after it.
    /// </summary>
    Task LockOutletAsync(Guid outletId, CancellationToken cancellationToken);

    Task<Guid?> OutletOfOrderAsync(Guid orderId, CancellationToken cancellationToken);
    Task<GuestOrder?> GetOrderAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<GuestOrder>> ListOpenOrdersAsync(Guid outletId, CancellationToken cancellationToken);
    Task<IReadOnlyList<GuestOrder>> ListOrdersAsync(Guid outletId, DateOnly businessDay, CancellationToken cancellationToken);

    /// <summary>Orders with a ticket the kitchen has not finished, the oldest first.</summary>
    Task<IReadOnlyList<GuestOrder>> ListKitchenOrdersAsync(Guid outletId, CancellationToken cancellationToken);
    void Add(GuestOrder order);
    Task<Guid?> OutletOfBillAsync(Guid billId, CancellationToken cancellationToken);
    Task<Bill?> GetBillAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Bill>> ListBillsAsync(Guid outletId, DateOnly businessDay, CancellationToken cancellationToken);

    /// <summary>Bills paid in the shift, and bills it gave money back for.</summary>
    Task<IReadOnlyList<Bill>> ListBillsOfShiftAsync(Guid shiftId, CancellationToken cancellationToken);

    /// <summary>What each shift took per way of paying, less what it gave back; credit is in it.</summary>
    Task<IReadOnlyList<(Guid ShiftId, PaymentMethod Method, decimal Amount)>> MoneyOfShiftsAsync(IReadOnlyCollection<Guid> shiftIds, CancellationToken cancellationToken);

    /// <summary>The number of the bill already paid with this transaction, anywhere in the company. Keeps the number to the caller until its transaction ends.</summary>
    Task<string?> BillOfTransactionAsync(Guid companyId, PaymentMethod method, string transactionNumber, CancellationToken cancellationToken);
    void Add(Bill bill);
    Task<Guid?> OutletOfShiftAsync(Guid shiftId, CancellationToken cancellationToken);
    Task<Shift?> GetShiftAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Shift>> ListOpenShiftsAsync(Guid outletId, CancellationToken cancellationToken);

    /// <summary>The latest shifts, open ones included.</summary>
    Task<IReadOnlyList<Shift>> ListShiftsAsync(Guid outletId, int count, CancellationToken cancellationToken);
    void Add(Shift shift);
}
