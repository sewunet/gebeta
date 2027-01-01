using Gebeta.Application;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Gebeta.Stock.Application;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;
using Gebeta.Stock.Infrastructure.Persistence;
using Gebeta.Stock.Presentation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Stock.Infrastructure;

/// <summary>
/// Stock (docs/modules/stock.md): warehouses, stock entries, the stock ledger with FIFO or moving-average valuation,
/// and stock reports. Runs on Core alone; with Accounting installed each entry's value is posted to the general ledger.
/// </summary>
public sealed class StockModule : IErpModule
{
    public const string Id = "stock";

    public ModuleInfo Info { get; } = new(Id, "Stock", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["manufacturing", "accounting", "buying", "selling"];
    public IReadOnlyList<Type> PermissionNames => [typeof(StockPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<StockDbContext>((sp, options) => StockDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<StockDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, Persistence.StockRecordPermissions>(); // which permission guards a record, for its attachments
        services.AddScoped<IRelatedDocuments, Persistence.StockRelatedDocuments>(); // links in /api/documents/{id}/related
        services.AddScoped<IAlertCondition, Persistence.BelowReorderLevelCondition>(); // saved conditions for alert rules
        services.AddScoped<IStockUnitOfWork>(sp => sp.GetRequiredService<StockDbContext>());
        services.AddScoped<IStockNumbers, StockNumbers>();
        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<IModuleMigrator, StockMigrator>();
        services.AddOutboxDispatcher<StockDbContext>(Id, StockDbContext.SchemaName);
        context.Capabilities.Provide<Gebeta.Buying.Contracts.IPurchaseReceiptLookup, StockPurchaseReceipts>()
            .Provide<Gebeta.Selling.Contracts.ISalesDeliveryLookup, StockSalesDeliveries>()
            .Provide<Gebeta.Manufacturing.Contracts.IItemCostLookup, Persistence.StockItemCosts>()
            .Provide<Gebeta.Restaurant.Contracts.IRestaurantStock, Persistence.StockForRestaurant>()
            .Provide<Gebeta.Selling.Contracts.ISalesItemCosts, Persistence.StockItemCosts>()
            .Provide<Gebeta.Manufacturing.Contracts.IProductionStock, Persistence.StockProductionMovements>()
            .Provide<Gebeta.Sugar.Contracts.ISugarStock, Persistence.StockForSugar>()
            .Provide<Gebeta.Buying.Contracts.IMaterialRequestLookup, Persistence.StockMaterialRequests>()
            .UseWithFallback<Gebeta.Buying.Contracts.IMaterialRequestOrders, Persistence.NoRequestOrders>()
            .Provide<Gebeta.Selling.Contracts.ISalesStockLookup, Persistence.StockOnHandForSales>()
            .UseWithFallback<Gebeta.Selling.Contracts.ISalesReservations, Persistence.NoSalesReservations>();
        services.AddScoped<IRestaurantUseRepository, Persistence.RestaurantUseRepository>();
        services.AddIntegrationEventConsumer<Gebeta.Restaurant.Contracts.RestaurantIngredientsUsed, RestaurantIngredientsUsedConsumer, StockDbContext>(Id); // bills paid, cooked food cancelled
        services.AddScoped<IStockReservations, Persistence.StockReservations>();
        services.AddScoped<Gebeta.Stock.Domain.Requests.IMaterialRequestRepository, Persistence.MaterialRequestRepository>();
        services.AddScoped<IRequestPurchaseOrders, Persistence.RequestPurchaseOrdersFromBuying>();
        services.AddScoped<TransferReceiptHandler>();
        services.AddScoped<ICommandHandler<CreateTransferReceiptCommand, TransferReceiptDto>>(sp => sp.GetRequiredService<TransferReceiptHandler>());
        services.AddScoped<ICommandHandler<UpdateTransferReceiptCommand, TransferReceiptDto>>(sp => sp.GetRequiredService<TransferReceiptHandler>());
        services.AddScoped<ICommandHandler<DeleteTransferReceiptCommand, TransferReceiptDto>>(sp => sp.GetRequiredService<TransferReceiptHandler>());
        services.AddScoped<ICommandHandler<SubmitTransferReceiptCommand, TransferReceiptDto>>(sp => sp.GetRequiredService<TransferReceiptHandler>());
        services.AddScoped<ICommandHandler<CancelTransferReceiptCommand, TransferReceiptDto>>(sp => sp.GetRequiredService<TransferReceiptHandler>());
        services.AddScoped<IQueryHandler<GetTransferReceiptQuery, TransferReceiptDto>>(sp => sp.GetRequiredService<TransferReceiptHandler>());
        services.AddScoped<IQueryHandler<ListTransferReceiptsQuery, IReadOnlyList<TransferReceiptDto>>>(sp => sp.GetRequiredService<TransferReceiptHandler>());
        services.AddScoped<IQueryHandler<InTransitQuery, IReadOnlyList<StockEntryDto>>>(sp => sp.GetRequiredService<TransferReceiptHandler>());

        services.AddScoped<Gebeta.Stock.Domain.Requests.ISupplyPlanRepository, Persistence.SupplyPlanRepository>();
        services.AddScoped<SupplyPlanHandler>();
        services.AddScoped<ICommandHandler<CreateSupplyPlanCommand, SupplyPlanDto>>(sp => sp.GetRequiredService<SupplyPlanHandler>());
        services.AddScoped<ICommandHandler<UpdateSupplyPlanCommand, SupplyPlanDto>>(sp => sp.GetRequiredService<SupplyPlanHandler>());
        services.AddScoped<ICommandHandler<DeleteSupplyPlanCommand, SupplyPlanDto>>(sp => sp.GetRequiredService<SupplyPlanHandler>());
        services.AddScoped<ICommandHandler<SupplyPlanActionCommand, SupplyPlanDto>>(sp => sp.GetRequiredService<SupplyPlanHandler>());
        services.AddScoped<IQueryHandler<GetSupplyPlanQuery, SupplyPlanDto>>(sp => sp.GetRequiredService<SupplyPlanHandler>());
        services.AddScoped<IQueryHandler<ListSupplyPlansQuery, IReadOnlyList<SupplyPlanDto>>>(sp => sp.GetRequiredService<SupplyPlanHandler>());
        services.AddScoped<MaterialRequestHandler>();
        services.AddScoped<ICommandHandler<CreateMaterialRequestCommand, MaterialRequestDto>>(sp => sp.GetRequiredService<MaterialRequestHandler>());
        services.AddScoped<ICommandHandler<UpdateMaterialRequestCommand, MaterialRequestDto>>(sp => sp.GetRequiredService<MaterialRequestHandler>());
        services.AddScoped<ICommandHandler<DeleteMaterialRequestCommand, MaterialRequestDto>>(sp => sp.GetRequiredService<MaterialRequestHandler>());
        services.AddScoped<ICommandHandler<MaterialRequestActionCommand, MaterialRequestDto>>(sp => sp.GetRequiredService<MaterialRequestHandler>());
        services.AddScoped<IQueryHandler<GetMaterialRequestQuery, MaterialRequestDto>>(sp => sp.GetRequiredService<MaterialRequestHandler>());
        services.AddScoped<IQueryHandler<ListMaterialRequestsQuery, IReadOnlyList<MaterialRequestDto>>>(sp => sp.GetRequiredService<MaterialRequestHandler>());

        services.AddScoped<StockReposter>();
        services.AddScoped<LandedCostHandler>();
        services.AddIntegrationEventConsumer<Gebeta.Buying.Contracts.ImportLandedCostRequested, ImportLandedCostRequestedConsumer, StockDbContext>(Id); // LCs closed in Buying
        services.AddScoped<ICommandHandler<CreateLandedCostCommand, LandedCostDto>>(sp => sp.GetRequiredService<LandedCostHandler>());
        services.AddScoped<ICommandHandler<UpdateLandedCostCommand, LandedCostDto>>(sp => sp.GetRequiredService<LandedCostHandler>());
        services.AddScoped<ICommandHandler<DeleteLandedCostCommand, LandedCostDto>>(sp => sp.GetRequiredService<LandedCostHandler>());
        services.AddScoped<ICommandHandler<SubmitLandedCostCommand, LandedCostDto>>(sp => sp.GetRequiredService<LandedCostHandler>());
        services.AddScoped<ICommandHandler<CancelLandedCostCommand, LandedCostDto>>(sp => sp.GetRequiredService<LandedCostHandler>());
        services.AddScoped<IQueryHandler<GetLandedCostQuery, LandedCostDto>>(sp => sp.GetRequiredService<LandedCostHandler>());
        services.AddScoped<IQueryHandler<ListLandedCostsQuery, IReadOnlyList<LandedCostDto>>>(sp => sp.GetRequiredService<LandedCostHandler>());
        services.AddScoped<ReorderHandler>();
        services.AddScoped<IQueryHandler<GetReorderLevelsQuery, IReadOnlyList<ReorderLevelDto>>>(sp => sp.GetRequiredService<ReorderHandler>());
        services.AddScoped<ICommandHandler<SetReorderLevelsCommand, IReadOnlyList<ReorderLevelDto>>>(sp => sp.GetRequiredService<ReorderHandler>());
        services.AddScoped<IQueryHandler<ReorderReportQuery, ReorderReportDto>>(sp => sp.GetRequiredService<ReorderHandler>());
        services.AddScoped<BatchHandler>();
        services.AddScoped<IQueryHandler<ItemBatchesQuery, ItemBatchesDto>>(sp => sp.GetRequiredService<BatchHandler>());
        services.AddScoped<ICommandHandler<AssignBatchCommand, ItemBatchesDto>>(sp => sp.GetRequiredService<BatchHandler>());
        services.AddScoped<ICommandHandler<SetBatchDatesCommand, ItemBatchesDto>>(sp => sp.GetRequiredService<BatchHandler>());
        services.AddScoped<SerialHandler>();
        services.AddScoped<IQueryHandler<SearchSerialsQuery, IReadOnlyList<SerialDto>>>(sp => sp.GetRequiredService<SerialHandler>());
        services.AddScoped<IQueryHandler<GetSerialQuery, SerialDetailDto>>(sp => sp.GetRequiredService<SerialHandler>());
        services.AddScoped<StockHandler>();
        services.AddScoped<IQueryHandler<ListWarehousesQuery, IReadOnlyList<WarehouseDto>>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<ICommandHandler<CreateWarehouseCommand, WarehouseDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<IQueryHandler<GetItemStockSettingQuery, ItemStockSettingDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<ICommandHandler<SetItemValuationCommand, ItemStockSettingDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<ICommandHandler<CreateStockEntryCommand, StockEntryDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<ICommandHandler<UpdateStockEntryCommand, StockEntryDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<ICommandHandler<DeleteStockEntryCommand, StockEntryDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<ICommandHandler<SubmitStockEntryCommand, StockEntryDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<ICommandHandler<CancelStockEntryCommand, StockEntryDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<IQueryHandler<GetStockEntryQuery, StockEntryDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<IQueryHandler<ListStockEntriesQuery, IReadOnlyList<StockEntryDto>>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<IQueryHandler<StockBalanceQuery, StockBalanceDto>>(sp => sp.GetRequiredService<StockHandler>());
        services.AddScoped<IQueryHandler<StockLedgerQuery, StockLedgerDto>>(sp => sp.GetRequiredService<StockHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => StockEndpoints.Map(endpoints);
}
