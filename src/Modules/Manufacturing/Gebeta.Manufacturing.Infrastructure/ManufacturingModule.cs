using Gebeta.Application;
using Gebeta.Manufacturing.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Maintenance;
using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.Manufacturing.Domain.WorkOrders;
using Gebeta.Manufacturing.Infrastructure.Persistence;
using Gebeta.Manufacturing.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Manufacturing.Infrastructure;

/// <summary>
/// Manufacturing: workstations and bills of materials (work orders and job cards follow). Runs on Core alone, costing BOMs from the estimates on their lines;
/// with Stock installed, materials take their valuation rate from stock (a capability Stock provides, with an empty fallback).
/// </summary>
public sealed class ManufacturingModule : IErpModule
{
    public const string Id = "manufacturing";

    public ModuleInfo Info { get; } = new(Id, "Manufacturing", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["stock", "accounting", "payroll"];
    public IReadOnlyList<Type> PermissionNames => [typeof(ManufacturingPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<ManufacturingDbContext>((sp, options) => ManufacturingDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<ManufacturingDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, ManufacturingRecordPermissions>();
        services.AddScoped<IRelatedDocuments, ManufacturingRelatedDocuments>(); // its numbers in /api/documents/find // which permission guards a record, for its attachments
        services.AddScoped<IManufacturingUnitOfWork>(sp => sp.GetRequiredService<ManufacturingDbContext>());
        services.AddScoped<IWorkstationRepository, WorkstationRepository>();
        services.AddScoped<IBomRepository, BomRepository>();
        services.AddScoped<IWorkOrderRepository, WorkOrderRepository>();
        services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
        services.AddScoped<IManufacturingNumbers, ManufacturingNumbers>();
        services.AddScoped<IModuleMigrator, ManufacturingMigrator>();
        services.AddOutboxDispatcher<ManufacturingDbContext>(Id, ManufacturingDbContext.SchemaName);
        context.Capabilities.UseWithFallback<IItemCostLookup, NoItemCosts>()
            .UseWithFallback<IProductionStock, NoProductionStock>()
            .Provide<Gebeta.Payroll.Contracts.IShopFloorTimeLookup, JobCardShopFloorTime>();
        services.AddScoped<IProductionStockAccess, ProductionStockAccess>();
        services.AddScoped<IItemCosts, ItemCosts>();

        services.AddScoped<WorkstationHandler>();
        services.AddScoped<ICommandHandler<CreateWorkstationCommand, WorkstationDto>>(sp => sp.GetRequiredService<WorkstationHandler>());
        services.AddScoped<ICommandHandler<UpdateWorkstationCommand, WorkstationDto>>(sp => sp.GetRequiredService<WorkstationHandler>());
        services.AddScoped<IQueryHandler<ListWorkstationsQuery, IReadOnlyList<WorkstationDto>>>(sp => sp.GetRequiredService<WorkstationHandler>());
        services.AddScoped<IQueryHandler<GetWorkstationQuery, WorkstationDto>>(sp => sp.GetRequiredService<WorkstationHandler>());

        services.AddScoped<BomHandler>();
        services.AddScoped<ICommandHandler<CreateBomCommand, BomDto>>(sp => sp.GetRequiredService<BomHandler>());
        services.AddScoped<ICommandHandler<UpdateBomCommand, BomDto>>(sp => sp.GetRequiredService<BomHandler>());
        services.AddScoped<ICommandHandler<BomActionCommand, BomDto>>(sp => sp.GetRequiredService<BomHandler>());
        services.AddScoped<ICommandHandler<NewBomVersionCommand, BomDto>>(sp => sp.GetRequiredService<BomHandler>());
        services.AddScoped<ICommandHandler<DeleteBomCommand, BomDto>>(sp => sp.GetRequiredService<BomHandler>());
        services.AddScoped<IQueryHandler<GetBomQuery, BomDto>>(sp => sp.GetRequiredService<BomHandler>());
        services.AddScoped<IQueryHandler<ListBomsQuery, IReadOnlyList<BomDto>>>(sp => sp.GetRequiredService<BomHandler>());

        services.AddScoped<WorkOrderHandler>();
        services.AddScoped<ICommandHandler<CreateWorkOrderCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<UpdateWorkOrderCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<DeleteWorkOrderCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<WorkOrderActionCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<RecordProductionCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<RecordMaterialsUsedCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<IQueryHandler<GetWorkOrderQuery, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<IQueryHandler<ListWorkOrdersQuery, IReadOnlyList<WorkOrderDto>>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<LogTimeCommand, JobCardDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<CompleteJobCardCommand, JobCardDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<IssueMaterialsCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<ICommandHandler<ReceiveProductionCommand, WorkOrderDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());

        services.AddScoped<MaintenanceHandler>();
        services.AddScoped<IQueryHandler<DowntimeReportQuery, DowntimeReportDto>, DowntimeReportHandler>();
        services.AddScoped<ICommandHandler<CreateDepartmentCommand, MaintenanceDepartmentDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<UpdateDepartmentCommand, MaintenanceDepartmentDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<IQueryHandler<ListDepartmentsQuery, IReadOnlyList<MaintenanceDepartmentDto>>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<CreateMaintenanceRequestCommand, MaintenanceRequestDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<LogMaintenanceLabourCommand, MaintenanceRequestDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<UseMaintenancePartsCommand, MaintenanceRequestDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<CompleteMaintenanceCommand, MaintenanceRequestDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<CancelMaintenanceCommand, MaintenanceRequestDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<IQueryHandler<GetMaintenanceRequestQuery, MaintenanceRequestDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<IQueryHandler<ListMaintenanceRequestsQuery, IReadOnlyList<MaintenanceRequestDto>>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<CreateMaintenancePlanCommand, MaintenancePlanDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<UpdateMaintenancePlanCommand, MaintenancePlanDto>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<IQueryHandler<ListMaintenancePlansQuery, IReadOnlyList<MaintenancePlanDto>>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<ICommandHandler<RaiseFromPlansCommand, IReadOnlyList<MaintenanceRequestDto>>>(sp => sp.GetRequiredService<MaintenanceHandler>());
        services.AddScoped<IQueryHandler<GetJobCardQuery, JobCardDto>>(sp => sp.GetRequiredService<WorkOrderHandler>());
        services.AddScoped<IQueryHandler<ListOpenJobCardsQuery, IReadOnlyList<JobCardDto>>>(sp => sp.GetRequiredService<WorkOrderHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => ManufacturingEndpoints.Map(endpoints);
}
