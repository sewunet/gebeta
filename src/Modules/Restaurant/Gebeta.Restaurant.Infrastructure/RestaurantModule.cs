using Gebeta.Application;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Gebeta.Restaurant.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.Restaurant.Infrastructure.Persistence;
using Gebeta.Restaurant.Presentation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Restaurant.Infrastructure;

/// <summary>Restaurants, cafés and bars (docs/modules/restaurant.md): outlets with rooms, tables and kitchen stations, menus, shifts and orders. Runs on Core alone.</summary>
public sealed class RestaurantModule : IErpModule
{
    public const string Id = "restaurant";

    public ModuleInfo Info { get; } = new(Id, "Restaurant", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["accounting", "stock"];
    public IReadOnlyList<Type> PermissionNames => [typeof(RestaurantPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        var connectionString = context.Configuration.GetConnectionString("Main")
            ?? throw new ModuleLoadException("Connection string 'Main' is missing.");

        services.AddSingleton(context.Configuration.GetSection("Restaurant").Get<RestaurantOptions>() ?? new RestaurantOptions());
        services.AddDbContext<RestaurantDbContext>(options => RestaurantDbContext.Configure(options, connectionString));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<RestaurantDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRestaurantUnitOfWork>(sp => sp.GetRequiredService<RestaurantDbContext>());
        services.AddScoped<IRestaurantRepository, RestaurantRepository>();
        services.AddScoped<IRestaurantNumbers, RestaurantNumbers>();
        services.AddScoped<IModuleMigrator, RestaurantMigrator>();
        services.AddOutboxDispatcher<RestaurantDbContext>(Id, RestaurantDbContext.SchemaName);

        context.Capabilities.UseWithFallback<IRestaurantLedger, NoLedger>();
        services.AddScoped<ILedger, RestaurantLedger>();
        context.Capabilities.UseWithFallback<IRestaurantStock, NoStore>();
        services.AddScoped<IStore, RestaurantStore>();
        services.AddScoped<IngredientUse>();
        services.AddScoped<IQueryHandler<SalesReportQuery, SalesReportDto>, SalesReportHandler>();
        services.AddScoped<ICommandHandler<SetGuestOrderingCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<IGuestRequestRepository, GuestRequestRepository>();
        services.AddScoped<GuestOrderingHandler>();
        services.AddScoped<ICommandHandler<TableCodesCommand, IReadOnlyList<TableCodeDto>>>(sp => sp.GetRequiredService<GuestOrderingHandler>());
        services.AddScoped<IQueryHandler<GuestMenuQuery, GuestMenuDto>>(sp => sp.GetRequiredService<GuestOrderingHandler>());
        services.AddScoped<ICommandHandler<AskCommand, GuestAnswerDto>>(sp => sp.GetRequiredService<GuestOrderingHandler>());
        services.AddScoped<IQueryHandler<GuestAnswersQuery, IReadOnlyList<GuestAnswerDto>>>(sp => sp.GetRequiredService<GuestOrderingHandler>());
        services.AddScoped<IQueryHandler<ListGuestRequestsQuery, IReadOnlyList<GuestRequestDto>>>(sp => sp.GetRequiredService<GuestOrderingHandler>());
        services.AddScoped<ICommandHandler<AcceptGuestRequestCommand, bool>>(sp => sp.GetRequiredService<GuestOrderingHandler>());
        services.AddScoped<ICommandHandler<RefuseGuestRequestCommand, bool>>(sp => sp.GetRequiredService<GuestOrderingHandler>());
        services.AddScoped<RecipesHandler>();
        services.AddScoped<ICommandHandler<SetRecipeCommand, RecipeDto>>(sp => sp.GetRequiredService<RecipesHandler>());
        services.AddScoped<ICommandHandler<RemoveRecipeCommand, bool>>(sp => sp.GetRequiredService<RecipesHandler>());
        services.AddScoped<IQueryHandler<ListRecipesQuery, IReadOnlyList<RecipeDto>>>(sp => sp.GetRequiredService<RecipesHandler>());
        services.AddScoped<IQueryHandler<DishCostsQuery, IReadOnlyList<DishCostDto>>>(sp => sp.GetRequiredService<RecipesHandler>());
        services.AddScoped<IQueryHandler<FoodCostQuery, FoodCostDto>>(sp => sp.GetRequiredService<RecipesHandler>());
        services.AddScoped<IQueryHandler<ListStoresQuery, IReadOnlyList<RestaurantWarehouse>>>(sp => sp.GetRequiredService<RecipesHandler>());
        services.AddScoped<ICommandHandler<SetOutletStoreCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<ICustomerExposureSource, CreditMealsExposure>(); // meals on credit not yet with Accounting count against the limit

        services.AddScoped<OutletsHandler>();
        services.AddScoped<ICommandHandler<SetOutletAccountsCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<ICommandHandler<CreateOutletCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<ICommandHandler<UpdateOutletCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<ICommandHandler<SetFloorCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<ICommandHandler<SetStationsCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<ICommandHandler<AssignMenusCommand, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<IQueryHandler<ListOutletsQuery, IReadOnlyList<OutletDto>>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<IQueryHandler<GetOutletQuery, OutletDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<IQueryHandler<OfferedMenuQuery, OfferedMenuDto>>(sp => sp.GetRequiredService<OutletsHandler>());
        services.AddScoped<IQueryHandler<FastingDaysQuery, IReadOnlyList<FastingDayDto>>>(sp => sp.GetRequiredService<OutletsHandler>());

        services.AddScoped<MenusHandler>();
        services.AddScoped<ICommandHandler<CreateMenuCommand, MenuDto>>(sp => sp.GetRequiredService<MenusHandler>());
        services.AddScoped<ICommandHandler<ChangeMenuCommand, MenuDto>>(sp => sp.GetRequiredService<MenusHandler>());
        services.AddScoped<ICommandHandler<SetMenuContentsCommand, MenuDto>>(sp => sp.GetRequiredService<MenusHandler>());
        services.AddScoped<ICommandHandler<SetSoldOutCommand, MenuDto>>(sp => sp.GetRequiredService<MenusHandler>());
        services.AddScoped<IQueryHandler<ListMenusQuery, IReadOnlyList<MenuDto>>>(sp => sp.GetRequiredService<MenusHandler>());

        services.AddScoped<ShiftsHandler>();
        services.AddScoped<ICommandHandler<OpenShiftCommand, ShiftDto>>(sp => sp.GetRequiredService<ShiftsHandler>());
        services.AddScoped<ICommandHandler<CloseShiftCommand, ShiftDto>>(sp => sp.GetRequiredService<ShiftsHandler>());
        services.AddScoped<IQueryHandler<ListShiftsQuery, IReadOnlyList<ShiftDto>>>(sp => sp.GetRequiredService<ShiftsHandler>());

        services.AddScoped<OrdersHandler>();
        services.AddScoped<ICommandHandler<PlaceOrderCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<SendDishesCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<ChangeGuestCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<SeatOrderCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<MergeOrdersCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<ChangeWaiterCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<CancelDishCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<CancelOrderCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<BillPrintedCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<ICommandHandler<ServeTicketCommand, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<IQueryHandler<GetOrderQuery, OrderDto>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<IQueryHandler<ListOrdersQuery, IReadOnlyList<OrderDto>>>(sp => sp.GetRequiredService<OrdersHandler>());
        services.AddScoped<IQueryHandler<ListWaitersQuery, IReadOnlyList<WaiterDto>>>(sp => sp.GetRequiredService<OrdersHandler>());

        services.AddScoped<BillsHandler>();
        services.AddScoped<IQueryHandler<PreviewBillQuery, BillDto>>(sp => sp.GetRequiredService<BillsHandler>());
        services.AddScoped<ICommandHandler<PayBillCommand, BillDto>>(sp => sp.GetRequiredService<BillsHandler>());
        services.AddScoped<ICommandHandler<RefundBillCommand, BillDto>>(sp => sp.GetRequiredService<BillsHandler>());
        services.AddScoped<ICommandHandler<FiscalReceiptCommand, BillDto>>(sp => sp.GetRequiredService<BillsHandler>());
        services.AddScoped<IQueryHandler<ListBillsQuery, IReadOnlyList<BillDto>>>(sp => sp.GetRequiredService<BillsHandler>());

        services.AddScoped<KitchenHandler>();
        services.AddScoped<IQueryHandler<KitchenQuery, IReadOnlyList<KitchenTicketDto>>>(sp => sp.GetRequiredService<KitchenHandler>());
        services.AddScoped<ICommandHandler<MoveTicketCommand, KitchenTicketDto>>(sp => sp.GetRequiredService<KitchenHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => RestaurantEndpoints.Map(endpoints);
}

/// <summary>Asks the capability: Accounting when installed, otherwise <see cref="NoLedger"/>.</summary>
internal sealed class RestaurantLedger([FromKeyedServices(RestaurantModule.Id)] IRestaurantLedger ledger) : ILedger
{
    public Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        ledger.UnknownAccountAsync(companyId, codes, cancellationToken);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> InvoicesAsync(Guid companyId, IReadOnlyCollection<string> shiftNumbers, CancellationToken cancellationToken) =>
        ledger.InvoicesAsync(companyId, shiftNumbers, cancellationToken);
}

/// <summary>Without Accounting the codes are only noted, and no invoices are made.</summary>
internal sealed class NoLedger : IRestaurantLedger
{
    public Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> InvoicesAsync(Guid companyId, IReadOnlyCollection<string> shiftNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(new Dictionary<string, IReadOnlyList<string>>());
}

/// <summary>Asks the capability: Stock when installed, otherwise <see cref="NoStore"/>.</summary>
internal sealed class RestaurantStore([FromKeyedServices(RestaurantModule.Id)] IRestaurantStock stock) : IStore
{
    public Task<IReadOnlyList<RestaurantWarehouse>> WarehousesAsync(Guid companyId, CancellationToken cancellationToken) => stock.WarehousesAsync(companyId, cancellationToken);

    public Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        stock.UnitCostsAsync(companyId, itemIds, cancellationToken);

    public Task<RestaurantStockSummary> SummaryAsync(Guid companyId, Guid outletId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        stock.SummaryAsync(companyId, outletId, from, to, cancellationToken);
}

/// <summary>Without Stock there are no warehouses and no costs.</summary>
internal sealed class NoStore : IRestaurantStock
{
    public Task<IReadOnlyList<RestaurantWarehouse>> WarehousesAsync(Guid companyId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RestaurantWarehouse>>([]);

    public Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());

    public Task<RestaurantStockSummary> SummaryAsync(Guid companyId, Guid outletId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult(new RestaurantStockSummary(0m, 0m, []));
}
