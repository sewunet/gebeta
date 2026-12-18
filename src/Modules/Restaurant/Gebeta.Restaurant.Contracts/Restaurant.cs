namespace Gebeta.Restaurant.Contracts;

public static class RestaurantPermissions
{
    /// <summary>See outlets, floor plans, stations and menus.</summary>
    public const string SetupRead = "restaurant.setup.read";

    /// <summary>Keep outlets, rooms, tables and stations, and choose which menus they use.</summary>
    public const string SetupManage = "restaurant.setup.manage";

    /// <summary>Write menus and their prices.</summary>
    public const string MenusManage = "restaurant.menus.manage";

    /// <summary>Mark a dish sold out or available again during service.</summary>
    public const string SoldOut = "restaurant.menus.sold-out";

    public const string OrdersRead = "restaurant.orders.read";

    /// <summary>Take orders, and add to, move and change one's own.</summary>
    public const string OrdersTake = "restaurant.orders.take";

    /// <summary>Work on every waiter's orders: put orders together, give one to another waiter.</summary>
    public const string OrdersManage = "restaurant.orders.manage";

    /// <summary>Cancel dishes already sent, or a whole order; kept apart because it is where money goes missing.</summary>
    public const string OrdersCancel = "restaurant.orders.cancel";

    /// <summary>Take payment, in one's own shift, and see the day's bills.</summary>
    public const string BillsTake = "restaurant.bills.take";

    /// <summary>Give a discount, or a meal on the house.</summary>
    public const string BillsDiscount = "restaurant.bills.discount";

    /// <summary>Give money back for a paid bill.</summary>
    public const string BillsRefund = "restaurant.bills.refund";

    /// <summary>See a station's tickets and move them on.</summary>
    public const string KitchenWork = "restaurant.kitchen.work";

    /// <summary>Open and close one's own cashier shift.</summary>
    public const string ShiftsOperate = "restaurant.shifts.operate";

    /// <summary>See every cashier's shifts, and close one left open.</summary>
    public const string ShiftsManage = "restaurant.shifts.manage";

    /// <summary>See recipes, what dishes cost to make, and the food cost of an outlet.</summary>
    public const string RecipesRead = "restaurant.recipes.read";

    public const string RecipesManage = "restaurant.recipes.manage";

    /// <summary>See what was sold, cancelled and given back, by whom, and the guests who order often.</summary>
    public const string ReportsRead = "restaurant.reports.read";

    public static IReadOnlyList<string> All { get; } =
        [SetupRead, SetupManage, MenusManage, SoldOut, OrdersRead, OrdersTake, OrdersManage, OrdersCancel, BillsTake, BillsDiscount, BillsRefund, KitchenWork, ShiftsOperate, ShiftsManage, RecipesRead, RecipesManage, ReportsRead];
}

/// <param name="Shape">Square, Rectangle or Round.</param>
public sealed record DiningTableDto(Guid Id, string Name, int Seats, string Shape, int X, int Y);

public sealed record RoomDto(Guid Id, string Name, Guid? MenuId, IReadOnlyList<DiningTableDto> Tables);

public sealed record StationDto(Guid Id, string Name, bool IsDefault, IReadOnlyList<string> ItemGroups);

/// <param name="Service">DineIn, Takeaway or Delivery.</param>
public sealed record ServiceMenuDto(string Service, Guid MenuId);

/// <param name="FastingRule">ShowFastingFirst or FastingOnly.</param>
/// <param name="TaxName">VAT, TOT or None, from the company's tax registration.</param>
public sealed record OutletDto(Guid Id, Guid CompanyId, string Code, string Name, string? Address, string? Phone, IReadOnlyList<string> Services, TimeOnly DayStartsAt,
    decimal ServiceChargePercent, bool PricesIncludeCharges, string FastingRule, string? FiscalMachineNumber, bool IsActive, Guid? MenuId,
    IReadOnlyList<RoomDto> Rooms, IReadOnlyList<StationDto> Stations, IReadOnlyList<ServiceMenuDto> ServiceMenus, string TaxName, decimal TaxPercent, OutletAccountsDto Accounts, Guid? WarehouseId = null,
    bool GuestOrdering = false);

/// <summary>Account codes the outlet's sales go to when Accounting is installed.</summary>
public sealed record OutletAccountsDto(string Sales, string ServiceCharge, string Cash, string Card, string Telebirr, string CbeBirr, string Bank, string Shortage, string Surplus,
    string Ingredients, string Waste);

public sealed record AddOnDto(string Name, string? AmharicName, decimal Price, Guid? ItemId = null, decimal Quantity = 0m);

public sealed record MenuSectionDto(string Name, string? AmharicName, IReadOnlyList<AddOnDto> AddOns);

public sealed record MenuLineDto(Guid ItemId, string ItemCode, string Name, string? AmharicName, string Section, decimal Price, bool IsFasting, bool IsSoldOut, decimal Packaging);

public sealed record MenuDto(Guid Id, Guid CompanyId, string Name, bool IsActive, IReadOnlyList<MenuSectionDto> Sections, IReadOnlyList<MenuLineDto> Lines);

public sealed record FastingDayDto(DateOnly Date, string Name, string AmharicName);

/// <param name="GuestPays">With service charge and VAT or turnover tax.</param>
public sealed record OfferedDishDto(Guid ItemId, string ItemCode, string Name, string? AmharicName, string Section, decimal Price, decimal Net, decimal ServiceCharge,
    decimal Tax, decimal GuestPays, bool IsFasting, bool IsSoldOut, Guid StationId, string Station, decimal Packaging);

/// <summary>The menu an outlet offers on a business day for a way of serving (and room). <paramref name="Fast"/> is set on a fasting day.</summary>
public sealed record OfferedMenuDto(Guid OutletId, Guid MenuId, string MenuName, DateOnly Date, FastingDayDto? Fast, string TaxName, decimal TaxPercent,
    decimal ServiceChargePercent, IReadOnlyList<MenuSectionDto> Sections, IReadOnlyList<OfferedDishDto> Dishes);

/// <param name="CountedCash">Set when the shift is closed.</param>
public sealed record ShiftMoneyDto(string Method, decimal Amount);

/// <param name="Money">Per way of paying, less what was given back. Empty for a cashier whose own shift is open: they count the drawer without knowing what should be in it.</param>
/// <param name="Difference">Counted less expected: above zero too much, below zero missing.</param>
/// <param name="Invoices">The numbers Accounting gave the shift's sales; empty while they are on their way, or without Accounting.</param>
public sealed record ShiftDto(Guid Id, Guid OutletId, string Number, string Cashier, DateOnly BusinessDay, DateTimeOffset OpenedAt, decimal OpeningFloat, bool IsOpen,
    DateTimeOffset? ClosedAt, decimal? CountedCash, string? Remark, IReadOnlyList<ShiftMoneyDto> Money, decimal? ExpectedCash,
    decimal? Difference, IReadOnlyList<string> Invoices);

/// <param name="Amount">What the guest pays for the line, with service charge, tax and packaging.</param>
/// <param name="Packaging">The packaging of one portion, as on the menu.</param>
/// <param name="Billed">How much of the quantity is paid.</param>
public sealed record OrderLineDto(Guid Id, int Round, Guid ItemId, string ItemCode, string Name, string? AmharicName, decimal Quantity, decimal UnitPrice,
    IReadOnlyList<AddOnDto> AddOns, string? Note, bool IsFasting, Guid StationId, string Station, decimal Amount, decimal Packaging, decimal Billed, string? CancelReason,
    string? CancelledBy);

public sealed record OrderRoundDto(int Number, DateTimeOffset At, string By);

/// <param name="Status">New, Preparing, Ready, Served or Dismissed.</param>
public sealed record OrderTicketDto(Guid Id, int Round, Guid StationId, string Station, string Status);

public sealed record KitchenLineDto(Guid Id, string Name, string? AmharicName, decimal Quantity, IReadOnlyList<AddOnDto> AddOns, string? Note, bool IsFasting, bool IsCancelled);

/// <summary>What a station has to prepare; without prices.</summary>
/// <param name="AllCancelled">Nothing is left to prepare; the station dismisses it.</param>
public sealed record KitchenTicketDto(Guid Id, Guid OrderId, string OrderNumber, int Round, Guid StationId, string Station, string Status, string Service,
    IReadOnlyList<string> Tables, string? Waiter, string? GuestName, string? Note, DateTimeOffset SentAt, DateTimeOffset? StartedAt, DateTimeOffset? ReadyAt, bool AllCancelled,
    IReadOnlyList<KitchenLineDto> Lines);

public sealed record OrderTableDto(Guid Id, string Name);

/// <param name="Status">Open, Paid, Merged or Cancelled.</param>
/// <param name="Packaging">Part of Net.</param>
/// <param name="MayChange">The signed-in user may add to it and move it: their own order, or they manage every order.</param>
public sealed record OrderDto(Guid Id, Guid OutletId, string Number, DateOnly BusinessDay, string Service, string Status, Guid? RoomId, IReadOnlyList<OrderTableDto> Tables,
    Guid? WaiterId, string? WaiterName, int Guests, string? GuestName, string? Phone, string? Address, string? Note, DateTimeOffset OpenedAt, string? OpenedBy,
    IReadOnlyList<OrderRoundDto> Rounds, IReadOnlyList<OrderLineDto> Lines, IReadOnlyList<OrderTicketDto> Tickets, decimal Net, decimal Packaging, decimal ServiceCharge, string TaxName, decimal TaxPercent, decimal Tax, decimal Total,
    Guid? MergedIntoId, string? CancelReason, DateTimeOffset? BillPrintedAt, bool MayChange);

/// <summary>An employee who may be an order's waiter.</summary>
public sealed record WaiterDto(Guid Id, string Number, string Name);

public sealed record BillLineDto(Guid OrderLineId, string Name, string? AmharicName, IReadOnlyList<AddOnDto> AddOns, decimal Quantity, decimal Amount);

/// <param name="Amount">Below zero when money was given back.</param>
/// <param name="Change">Handed back from the cash received.</param>
public sealed record BillPaymentDto(Guid Id, string Method, decimal Amount, string? TransactionNumber, decimal? Tendered, decimal? Change, string? Reason, string By, DateTimeOffset At);

/// <param name="Net">After the discount, with <paramref name="Packaging"/> in it.</param>
/// <param name="Number">Empty in a preview.</param>
public sealed record BillDto(Guid Id, Guid OutletId, Guid OrderId, string Number, DateOnly BusinessDay, DateTimeOffset At, string? Cashier, IReadOnlyList<BillLineDto> Lines,
    decimal Discount, string? DiscountReason, decimal Net, decimal Packaging, decimal ServiceCharge, string TaxName, decimal TaxPercent, decimal Tax, decimal Total,
    decimal Refunded, Guid? CustomerId, string? BuyerName, string? BuyerTin, string? FiscalReceiptNumber, IReadOnlyList<BillPaymentDto> Payments);

/// <param name="Amount">Received into the account; below zero when more was given back.</param>
public sealed record RestaurantReceipt(string AccountCode, string Method, decimal Amount);

/// <summary>One sales document of a shift. All walk-in guests together; a customer or a buyer with a TIN alone; or a credit note for money given back later.</summary>
/// <param name="Id">The same however often the event arrives.</param>
/// <param name="AgainstId">For a credit note: the document (a <see cref="RestaurantSale"/> id) it takes back from. Receipts are then what was paid out.</param>
/// <param name="Net">Food and drinks, without packaging, service charge and tax.</param>
/// <param name="TaxName">VAT, TOT or None.</param>
public sealed record RestaurantSale(Guid Id, string Reference, Guid? AgainstId, string? AgainstNumber, Guid? CustomerId, string? BuyerName, string? BuyerTin, decimal Net,
    decimal Packaging, decimal ServiceCharge, decimal Tax, string TaxName, decimal TaxPercent, IReadOnlyList<RestaurantReceipt> Receipts);

/// <summary>
/// A cashier shift was closed. Accounting, when installed, makes its sales invoices (already paid, except for what is on credit) and posts the difference
/// in the drawer; without Accounting nobody listens and the shift keeps its own figures.
/// </summary>
/// <param name="CashDifference">Above zero: too much; below: missing.</param>
public sealed record RestaurantShiftClosed(Guid ShiftId, Guid CloseId, string Number, Guid CompanyId, string Outlet, string Cashier, DateOnly BusinessDay, string SalesAccount,
    string ServiceChargeAccount, string CashAccount, string ShortAccount, string OverAccount, IReadOnlyList<RestaurantSale> Sales, decimal CashDifference, DateTimeOffset OccurredAt);

/// <summary>What Restaurant asks Accounting right away. Without Accounting any code is accepted and nothing is posted.</summary>
public interface IRestaurantLedger
{
    /// <summary>The first code that is not an account one can post to; null when all are.</summary>
    Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    /// <summary>The numbers of the invoices and credit notes made for each shift.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> InvoicesAsync(Guid companyId, IReadOnlyCollection<string> shiftNumbers, CancellationToken cancellationToken);
}

public sealed record IngredientDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Quantity, bool TakeawayOnly);

/// <param name="Yield">How many portions, or how much in <paramref name="Uom"/>, the ingredients make.</param>
public sealed record RecipeDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Yield, IReadOnlyList<IngredientDto> Ingredients);

/// <param name="Menu">Null for something dishes are made with, which is not on a menu itself.</param>
/// <param name="Price">Before service charge and tax.</param>
/// <param name="IsBought">Sold as it is bought: it needs no recipe.</param>
/// <param name="Cost">Null without a recipe, or while the cost of an ingredient is not known (<paramref name="MissingCosts"/>).</param>
public sealed record DishCostDto(Guid ItemId, string Name, string? AmharicName, string? Menu, string? Section, decimal? Price, bool HasRecipe, bool IsBought, decimal? Cost,
    decimal? FoodCostPercent, IReadOnlyList<string> MissingCosts);

/// <param name="Sales">Before service charge and tax, less refunds.</param>
/// <param name="FoodCostPercent">Ingredients and waste against sales.</param>
public sealed record FoodCostDto(DateOnly From, DateOnly To, decimal Sales, decimal Ingredients, decimal Waste, decimal? FoodCostPercent, IReadOnlyList<RestaurantShortageDto> Shortages);

/// <summary>Used, but not in the store's books: goods received not entered yet, or a recipe that does not fit.</summary>
public sealed record RestaurantShortageDto(string ItemName, string Uom, decimal Quantity, string LastReference);

public sealed record RestaurantWarehouse(Guid Id, string Code, string Name);

public sealed record RestaurantIngredient(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Quantity);

/// <summary>Dishes were paid, or cooked dishes were cancelled: Stock, when installed, takes their ingredients from the outlet's warehouse.</summary>
/// <param name="UseId">The same however often the event arrives.</param>
/// <param name="Reference">The bill, or the order of a cancelled dish.</param>
public sealed record RestaurantIngredientsUsed(Guid UseId, Guid CompanyId, Guid OutletId, Guid WarehouseId, string Reference, bool IsWaste, DateOnly BusinessDay, string AccountCode,
    IReadOnlyList<RestaurantIngredient> Lines, DateTimeOffset OccurredAt);

public sealed record RestaurantStockSummary(decimal Ingredients, decimal Waste, IReadOnlyList<RestaurantShortageDto> Shortages);

/// <summary>What Restaurant asks Stock. Without Stock there are recipes, but no costs and nothing is taken.</summary>
public interface IRestaurantStock
{
    Task<IReadOnlyList<RestaurantWarehouse>> WarehousesAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>What one unit costs now, for the items in stock.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    Task<RestaurantStockSummary> SummaryAsync(Guid companyId, Guid outletId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <param name="Orders">Orders with at least one bill: one order split among friends is several bills.</param>
/// <param name="Net">Dishes, drinks and packaging after discounts and refunds, before service charge and tax.</param>
/// <param name="Discounts">With service charge and tax in it, as the guests saw it.</param>
/// <param name="TableMinutes">From the first order at a table to its last payment, on average.</param>
public sealed record SalesTotalsDto(int Bills, int Orders, int Guests, decimal Net, decimal ServiceCharge, decimal Tax, decimal Total, decimal Discounts, decimal Refunds, decimal PerBill,
    decimal PerGuest, int? TableMinutes);

/// <param name="Key">The day, the Ethiopian month (2019-04), the hour of payment in Addis Ababa (13), the way of serving, the waiter or the outlet.</param>
public sealed record SalesRowDto(string Key, string? Name, int Bills, decimal Net, decimal Total);

/// <param name="Net">Of a dish: its part of what the bills kept after discounts and refunds. Of an add-on: at its menu price.</param>
public sealed record DishSalesDto(string Key, string Name, string? AmharicName, decimal Quantity, decimal Net, decimal? Percent);

/// <param name="Amount">What the guest would have paid.</param>
/// <param name="AfterBill">The guest had been given the bill: ask whether the money was taken.</param>
public sealed record CancelledDishDto(DateTimeOffset At, DateOnly BusinessDay, string OrderNumber, string Name, string? AmharicName, decimal Quantity, decimal Amount, string Reason, string By,
    bool WasPrepared, bool AfterBill);

/// <param name="Kind">Discount or Refund.</param>
public sealed record SalesCorrectionDto(string Kind, DateTimeOffset At, DateOnly BusinessDay, string BillNumber, decimal Amount, string? Reason, string? By);

/// <summary>An order still open though its business day is over.</summary>
public sealed record UnpaidOrderDto(string Number, DateOnly BusinessDay, string Outlet, string Waiter, decimal Amount);

public sealed record CashierDifferenceDto(string Cashier, int Shifts, decimal Missing, decimal TooMuch);

/// <summary>How long a station took from an order until it was ready.</summary>
public sealed record StationSpeedDto(string Station, int Tickets, int AverageMinutes, int LongestMinutes);

/// <summary>A guest who ordered more than once, known by the telephone number of takeaway and delivery orders.</summary>
public sealed record RegularGuestDto(string? Name, string Phone, int Orders, decimal Total, DateOnly LastDay);

public sealed record SalesReportDto(DateOnly From, DateOnly To, SalesTotalsDto Totals, IReadOnlyList<SalesRowDto> Days, IReadOnlyList<SalesRowDto> Months, IReadOnlyList<SalesRowDto> Hours,
    IReadOnlyList<SalesRowDto> Services, IReadOnlyList<SalesRowDto> Waiters, IReadOnlyList<SalesRowDto> Outlets, IReadOnlyList<ShiftMoneyDto> Payments, IReadOnlyList<DishSalesDto> Dishes,
    IReadOnlyList<DishSalesDto> AddOns, IReadOnlyList<CancelledDishDto> Cancelled, IReadOnlyList<SalesCorrectionDto> Corrections, IReadOnlyList<UnpaidOrderDto> Unpaid,
    IReadOnlyList<CashierDifferenceDto> Cashiers, IReadOnlyList<StationSpeedDto> Stations, IReadOnlyList<RegularGuestDto> Regulars);

/// <param name="Code">What the QR code holds, after the address of the system: /t/{code}.</param>
public sealed record TableCodeDto(Guid TableId, string Room, string Table, string Code);

/// <param name="Pays">With service charge and tax.</param>
public sealed record GuestAddOnDto(string Name, string? AmharicName, decimal Pays);

public sealed record GuestSectionDto(string Name, string? AmharicName, IReadOnlyList<GuestAddOnDto> AddOns);

public sealed record GuestDishDto(Guid ItemId, string Name, string? AmharicName, string Section, decimal Pays, bool IsFasting, bool IsSoldOut);

/// <summary>What a guest sees who scans the code on a table.</summary>
/// <param name="IsOpen">A cashier shift is open, so orders are taken.</param>
public sealed record GuestMenuDto(string Outlet, string Table, bool IsOpen, FastingDayDto? Fast, IReadOnlyList<GuestSectionDto> Sections, IReadOnlyList<GuestDishDto> Dishes);

/// <param name="Status">Waiting, Accepted or Refused; or not taken: Closed, Changed (a dish is not to be had any more) or TooMany.</param>
public sealed record GuestAnswerDto(Guid Id, string Status, string? Reason);

public sealed record GuestRequestDishDto(string Name, string? AmharicName, decimal Quantity, IReadOnlyList<GuestAddOnDto> AddOns, string? Note);

/// <param name="Kind">Order, Waiter or Bill.</param>
public sealed record GuestRequestDto(Guid Id, Guid TableId, string Table, string Kind, DateTimeOffset At, int Guests, IReadOnlyList<GuestRequestDishDto> Dishes, decimal Total);
