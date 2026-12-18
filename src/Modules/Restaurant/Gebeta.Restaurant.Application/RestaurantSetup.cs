using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

public interface IRestaurantUnitOfWork : IUnitOfWork;

/// <summary>Accounting when it is installed (the capability, given in Infrastructure).</summary>
public interface ILedger : IRestaurantLedger;

public interface IRestaurantNumbers : IDocumentNumbers;

/// <summary>Rates added to a meal (configuration <c>Restaurant</c>): VAT for a VAT-registered company, turnover tax on services for one that charges it.</summary>
public sealed class RestaurantOptions
{
    public decimal VatRatePercent { get; set; } = 15m;

    /// <summary>Turnover tax on meals, as services. VERIFY (docs/ethiopia.md).</summary>
    public decimal TotRatePercent { get; set; } = 10m;
}

public sealed record CreateOutletCommand(Guid CompanyId, OutletDetails Outlet) : ICommand<OutletDto>;

public sealed record UpdateOutletCommand(Guid Id, OutletDetails Outlet) : ICommand<OutletDto>;

public sealed record SetFloorCommand(Guid Id, IReadOnlyList<Room> Rooms) : ICommand<OutletDto>;

public sealed record SetStationsCommand(Guid Id, IReadOnlyList<Station> Stations) : ICommand<OutletDto>;

public sealed record RoomMenu(Guid RoomId, Guid MenuId);

public sealed record AssignMenusCommand(Guid Id, Guid? MenuId, IReadOnlyList<ServiceMenu>? ServiceMenus, IReadOnlyList<RoomMenu>? RoomMenus) : ICommand<OutletDto>;

/// <summary>Where the outlet's sales go in the books.</summary>
public sealed record SetOutletAccountsCommand(Guid Id, OutletAccounts Accounts) : ICommand<OutletDto>;

public sealed record ListOutletsQuery(Guid CompanyId) : IQuery<IReadOnlyList<OutletDto>>;

public sealed record GetOutletQuery(Guid Id) : IQuery<OutletDto>;

/// <summary>What the outlet offers; <paramref name="Date"/> defaults to its business day now.</summary>
public sealed record OfferedMenuQuery(Guid OutletId, ServiceType Service, Guid? RoomId, DateOnly? Date) : IQuery<OfferedMenuDto>;

public sealed record FastingDaysQuery(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<FastingDayDto>>;

/// <summary>Outlets, floor plans, stations, the menus they use, and the menu offered on a day (docs/modules/restaurant.md).</summary>
public sealed class OutletsHandler(
    IRestaurantRepository restaurant,
    ICompanyDirectory companies,
    IItemDirectory items,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IRestaurantUnitOfWork unitOfWork,
    RestaurantOptions options,
    ILedger ledger,
    IStore store,
    TimeProvider clock)
    : ICommandHandler<CreateOutletCommand, OutletDto>,
      ICommandHandler<UpdateOutletCommand, OutletDto>,
      ICommandHandler<SetFloorCommand, OutletDto>,
      ICommandHandler<SetStationsCommand, OutletDto>,
      ICommandHandler<AssignMenusCommand, OutletDto>,
      ICommandHandler<SetOutletAccountsCommand, OutletDto>,
      ICommandHandler<SetOutletStoreCommand, OutletDto>,
      ICommandHandler<SetGuestOrderingCommand, OutletDto>,
      IQueryHandler<ListOutletsQuery, IReadOnlyList<OutletDto>>,
      IQueryHandler<GetOutletQuery, OutletDto>,
      IQueryHandler<OfferedMenuQuery, OfferedMenuDto>,
      IQueryHandler<FastingDaysQuery, IReadOnlyList<FastingDayDto>>
{
    private static readonly TimeZoneInfo Addis = TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa");

    public async Task<Result<OutletDto>> Handle(CreateOutletCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        Outlet outlet;
        try
        {
            outlet = Outlet.Create(command.CompanyId, command.Outlet);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await CodeTakenAsync(outlet, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"Outlet {outlet.Code} already exists.");
        }

        outlet.CreatedAt = clock.GetUtcNow();
        outlet.CreatedBy = currentUser.Username;
        restaurant.Add(outlet);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(outlet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OutletDto>> Handle(UpdateOutletCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async outlet =>
        {
            outlet.Update(command.Outlet);
            return await CodeTakenAsync(outlet, cancellationToken).ConfigureAwait(false) ? Error.Conflict($"Outlet {outlet.Code} already exists.") : null;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OutletDto>> Handle(SetFloorCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async outlet =>
        {
            outlet.ReplaceRooms(command.Rooms ?? []);
            var tables = outlet.Rooms.SelectMany(r => r.Tables).Select(t => t.Id).ToHashSet();
            if ((await restaurant.ListOpenOrdersAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(o => !tables.IsSupersetOf(o.TableIds)) is { } seated)
            {
                return Error.Conflict($"Guests of order {seated.Number} sit at a table you removed.");
            }

            return await MenusErrorAsync(outlet, cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OutletDto>> Handle(SetStationsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, outlet =>
        {
            outlet.ReplaceStations(command.Stations ?? []);
            return Task.FromResult<Error?>(null);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OutletDto>> Handle(AssignMenusCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var rooms = command.RoomMenus ?? [];
        if (rooms.GroupBy(r => r.RoomId).Any(g => g.Count() > 1))
        {
            return Error.Validation("Set one menu per room.");
        }

        return await ChangeAsync(command.Id, async outlet =>
        {
            outlet.AssignMenus(command.MenuId, command.ServiceMenus ?? [], rooms.ToDictionary(r => r.RoomId, r => (Guid?)r.MenuId));
            return await MenusErrorAsync(outlet, cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<OutletDto>> Handle(SetOutletAccountsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async outlet =>
        {
            outlet.SetAccounts(command.Accounts);
            return await ledger.UnknownAccountAsync(outlet.CompanyId, outlet.Accounts.All, cancellationToken).ConfigureAwait(false) is { } code
                ? Error.Validation($"Account {code} is not one of this company's accounts, or it is a group.") : null;
        }, cancellationToken);
    }

    public Task<Result<OutletDto>> Handle(SetGuestOrderingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, outlet =>
        {
            outlet.SetGuestOrdering(command.Enabled);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    public Task<Result<OutletDto>> Handle(SetOutletStoreCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async outlet =>
        {
            if (command.WarehouseId is { } id && (await store.WarehousesAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false)).All(w => w.Id != id))
            {
                return Error.Validation("Choose one of this company's warehouses in Stock.");
            }

            outlet.SetWarehouse(command.WarehouseId);
            return null;
        }, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<OutletDto>>> Handle(ListOutletsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var tax = await TaxAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return (await restaurant.ListOutletsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(o => ToDto(o, tax)).ToList();
    }

    public async Task<Result<OutletDto>> Handle(GetOutletQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var outlet = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return outlet is null ? Error.NotFound("Outlet", query.Id) : await ToDtoAsync(outlet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OfferedMenuDto>> Handle(OfferedMenuQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await AccessibleAsync(query.OutletId, cancellationToken).ConfigureAwait(false) is { } outlet
            ? await OfferAsync(outlet, query.Service, query.RoomId, query.Date, cancellationToken).ConfigureAwait(false)
            : Error.NotFound("Outlet", query.OutletId);
    }

    /// <summary>The menu of an outlet the caller may see: a signed-in user of the company, or a guest with the code of a table.</summary>
    internal async Task<Result<OfferedMenuDto>> OfferAsync(Outlet outlet, ServiceType service, Guid? roomId, DateOnly? day, CancellationToken cancellationToken)
    {
        if (!outlet.Services.Contains(service))
        {
            return Error.Validation("The outlet does not serve this way.");
        }

        if (roomId is { } room && outlet.Rooms.All(r => r.Id != room))
        {
            return Error.Validation("Choose a room of this outlet.");
        }

        var menu = outlet.MenuFor(service, roomId) is { } menuId ? await restaurant.GetMenuAsync(menuId, cancellationToken).ConfigureAwait(false) : null;
        if (menu is null)
        {
            return Error.Validation("Choose a menu for this outlet first.");
        }

        var date = day ?? outlet.BusinessDay(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Addis).DateTime);
        var fast = FastingCalendar.On(date);
        var tax = await TaxAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false);
        var catalogue = (await items.ListAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var dishes = menu.Offered(fast is not null, outlet.FastingRule)
            .Where(l => catalogue.TryGetValue(l.ItemId, out var item) && item.IsActive) // an item taken out of use is not offered
            .Select(l =>
            {
                var price = GuestPrice.For(l.Price, outlet.PricesIncludeCharges, outlet.ServiceChargePercent, tax.Percent);
                var station = outlet.StationFor(catalogue[l.ItemId].Group);
                return new OfferedDishDto(l.ItemId, l.ItemCode, l.Name, l.AmharicName, l.Section, l.Price, price.Net, price.ServiceCharge, price.Tax, price.Total, l.IsFasting,
                    l.IsSoldOut, station.Id, station.Name, service == ServiceType.DineIn ? 0m : l.Packaging);
            }).ToList();
        var sections = menu.Sections.Where(s => dishes.Any(d => d.Section == s.Name)).Select(MenusHandler.ToDto).ToList();
        return new OfferedMenuDto(outlet.Id, menu.Id, menu.Name, date, fast is null ? null : new FastingDayDto(fast.Date, fast.Name, fast.AmharicName), tax.Name, tax.Percent,
            outlet.ServiceChargePercent, sections, dishes);
    }

    public Task<Result<IReadOnlyList<FastingDayDto>>> Handle(FastingDaysQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        Result<IReadOnlyList<FastingDayDto>> result = query.To < query.From || query.To.DayNumber - query.From.DayNumber > 400
            ? Error.Validation("Choose a period of at most 400 days.")
            : FastingCalendar.Between(query.From, query.To).Select(f => new FastingDayDto(f.Date, f.Name, f.AmharicName)).ToList();
        return Task.FromResult(result);
    }

    private async Task<Result<OutletDto>> ChangeAsync(Guid id, Func<Outlet, Task<Error?>> change, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(id, cancellationToken).ConfigureAwait(false);
        var outlet = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (outlet is null)
        {
            return Error.NotFound("Outlet", id);
        }

        try
        {
            if (await change(outlet).ConfigureAwait(false) is { } error)
            {
                return error;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        outlet.ModifiedAt = clock.GetUtcNow();
        outlet.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(outlet, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Error?> MenusErrorAsync(Outlet outlet, CancellationToken cancellationToken)
    {
        var used = outlet.ServiceMenus.Select(m => (Guid?)m.MenuId).Concat(outlet.Rooms.Select(r => r.MenuId)).Append(outlet.MenuId).OfType<Guid>().ToHashSet();
        var menus = (await restaurant.ListMenusAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false)).Where(m => m.IsActive).Select(m => m.Id).ToHashSet();
        return used.IsSubsetOf(menus) ? null : Error.Validation("Choose active menus of this company.");
    }

    private async Task<bool> CodeTakenAsync(Outlet outlet, CancellationToken cancellationToken) =>
        (await restaurant.ListOutletsAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false)).Any(o => o.Code == outlet.Code && o.Id != outlet.Id);

    private async Task<Outlet?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var outlet = await restaurant.GetOutletAsync(id, cancellationToken).ConfigureAwait(false);
        return outlet is not null && await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false) ? outlet : null;
    }

    private async Task<(string Name, decimal Percent)> TaxAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var company = await companies.GetAsync(companyId, cancellationToken).ConfigureAwait(false);
        return company switch
        {
            { IsVatRegistered: true } => ("VAT", options.VatRatePercent),
            { ChargesTurnoverTax: true } => ("TOT", options.TotRatePercent),
            _ => ("None", 0m),
        };
    }

    private async Task<OutletDto> ToDtoAsync(Outlet outlet, CancellationToken cancellationToken) =>
        ToDto(outlet, await TaxAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false));

    private static OutletDto ToDto(Outlet o, (string Name, decimal Percent) tax) => new(o.Id, o.CompanyId, o.Code, o.Name, o.Address, o.Phone,
        o.Services.Select(s => s.ToString()).ToList(), o.DayStartsAt, o.ServiceChargePercent, o.PricesIncludeCharges, o.FastingRule.ToString(), o.FiscalMachineNumber,
        o.IsActive, o.MenuId,
        o.Rooms.Select(r => new RoomDto(r.Id, r.Name, r.MenuId, r.Tables.Select(t => new DiningTableDto(t.Id, t.Name, t.Seats, t.Shape.ToString(), t.X, t.Y)).ToList())).ToList(),
        o.Stations.Select(s => new StationDto(s.Id, s.Name, s.IsDefault, s.ItemGroups)).ToList(),
        o.ServiceMenus.Select(m => new ServiceMenuDto(m.Service.ToString(), m.MenuId)).ToList(), tax.Name, tax.Percent,
        new OutletAccountsDto(o.Accounts.Sales, o.Accounts.ServiceCharge, o.Accounts.Cash, o.Accounts.Card, o.Accounts.Telebirr, o.Accounts.CbeBirr, o.Accounts.Bank, o.Accounts.Shortage,
            o.Accounts.Surplus, o.Accounts.Ingredients, o.Accounts.Waste), o.WarehouseId, o.GuestOrdering);
}
