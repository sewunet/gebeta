using Gebeta.Application;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Gebeta.Sugar.Application;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;
using Gebeta.Sugar.Infrastructure.Persistence;
using Gebeta.Sugar.Presentation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Sugar.Infrastructure;

/// <summary>
/// Sugar estate (docs/modules/sugar.md): campaigns, fields and their crops, field job cards, weighbridge tickets, yields and costs; outgrowers, their advances
/// and cane payment runs; crushing seasons and daily mill reports; sugar allocations, loading orders and gate passes;
/// operation procedures and crop plans, machine rates and down time, canals and irrigation, field observations. Runs on Core alone; with Stock installed,
/// materials on job cards are issued from a warehouse, what the mill makes is received into one and the sugar loaded leaves it (<see cref="ISugarStock"/>); with
/// Accounting, advances and cane payments are posted and paid loading orders invoiced (<see cref="ISugarLedger"/>, <see cref="SugarJournalRequested"/>,
/// <see cref="SugarSaleMade"/>).
/// </summary>
public sealed class SugarModule : IErpModule
{
    public const string Id = "sugar";

    public ModuleInfo Info { get; } = new(Id, "Sugar estate", new Version(0, 5, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["stock", "accounting"];
    public IReadOnlyList<Type> PermissionNames => [typeof(SugarPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<SugarDbContext>((sp, options) => SugarDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<SugarDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, SugarRecordPermissions>(); // which permission guards a sugar record, for its attachments
        services.AddScoped<ISugarUnitOfWork>(sp => sp.GetRequiredService<SugarDbContext>());
        services.AddScoped<ISugarRepository, SugarRepository>();
        services.AddScoped<ISugarEstateRepository, SugarEstateRepository>();
        services.AddScoped<ISugarNumbers, SugarNumbers>();
        services.AddScoped<IModuleMigrator, SugarMigrator>();
        services.AddOutboxDispatcher<SugarDbContext>(Id, SugarDbContext.SchemaName);
        context.Capabilities.UseWithFallback<ISugarStock, NoSugarStock>();
        services.AddScoped<ISugarStockAccess, SugarStockAccess>();
        context.Capabilities.UseWithFallback<ISugarLedger, NoSugarLedger>();
        services.AddScoped<ISugarLedgerAccess, SugarLedgerAccess>();

        services.AddScoped<SugarSetupHandler>();
        services.AddScoped<IQueryHandler<ListSetupQuery, SugarSetupDto>>(sp => sp.GetRequiredService<SugarSetupHandler>());
        services.AddScoped<ICommandHandler<SaveCampaignCommand, CampaignDto>>(sp => sp.GetRequiredService<SugarSetupHandler>());
        services.AddScoped<ICommandHandler<SaveSectionCommand, FarmSectionDto>>(sp => sp.GetRequiredService<SugarSetupHandler>());
        services.AddScoped<ICommandHandler<SaveVarietyCommand, VarietyDto>>(sp => sp.GetRequiredService<SugarSetupHandler>());
        services.AddScoped<ICommandHandler<SaveOperationCommand, FieldOperationDto>>(sp => sp.GetRequiredService<SugarSetupHandler>());
        services.AddScoped<ICommandHandler<SaveMachineCommand, MachineDto>>(sp => sp.GetRequiredService<SugarSetupHandler>());
        services.AddScoped<ICommandHandler<SaveSugarSettingsCommand, SugarSettingsDto>>(sp => sp.GetRequiredService<SugarSetupHandler>());

        services.AddScoped<SugarFieldsHandler>();
        services.AddScoped<IQueryHandler<ListFieldsQuery, IReadOnlyList<CaneFieldDto>>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<IQueryHandler<GetFieldQuery, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<CreateFieldCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<UpdateFieldCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<SetFieldActiveCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<PlantFieldCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<RatoonFieldCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<FinishHarvestCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<ReopenHarvestCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<AbandonCropCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<EstimateCropCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());
        services.AddScoped<ICommandHandler<PlanCropCommand, CaneFieldDto>>(sp => sp.GetRequiredService<SugarFieldsHandler>());

        services.AddScoped<SugarDocumentsHandler>();
        services.AddScoped<ICommandHandler<CreateJobCardCommand, FieldJobCardDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<UpdateJobCardCommand, FieldJobCardDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<DeleteJobCardCommand, FieldJobCardDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<SubmitJobCardCommand, FieldJobCardDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<CancelJobCardCommand, FieldJobCardDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<IQueryHandler<GetJobCardQuery, FieldJobCardDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<IQueryHandler<ListJobCardsQuery, IReadOnlyList<FieldJobCardDto>>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<CreateTicketCommand, WeighbridgeTicketDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<UpdateTicketCommand, WeighbridgeTicketDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<DeleteTicketCommand, WeighbridgeTicketDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<SubmitTicketCommand, WeighbridgeTicketDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<CancelTicketCommand, WeighbridgeTicketDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<IQueryHandler<GetTicketQuery, WeighbridgeTicketDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<IQueryHandler<ListTicketsQuery, IReadOnlyList<WeighbridgeTicketDto>>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());
        services.AddScoped<ICommandHandler<RecordPolCommand, WeighbridgeTicketDto>>(sp => sp.GetRequiredService<SugarDocumentsHandler>());

        services.AddScoped<SugarGrowersHandler>();
        services.AddScoped<IQueryHandler<ListGrowersQuery, IReadOnlyList<GrowerDto>>>(sp => sp.GetRequiredService<SugarGrowersHandler>());
        services.AddScoped<IQueryHandler<GetGrowerQuery, GrowerDto>>(sp => sp.GetRequiredService<SugarGrowersHandler>());
        services.AddScoped<ICommandHandler<SaveGrowerCommand, GrowerDto>>(sp => sp.GetRequiredService<SugarGrowersHandler>());
        services.AddScoped<ICommandHandler<SaveCanePriceCommand, CanePriceDto>>(sp => sp.GetRequiredService<SugarGrowersHandler>());

        services.AddScoped<SugarPaymentsHandler>();
        services.AddScoped<ICommandHandler<CreateAdvanceCommand, GrowerAdvanceDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<UpdateAdvanceCommand, GrowerAdvanceDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<DeleteAdvanceCommand, GrowerAdvanceDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<SubmitAdvanceCommand, GrowerAdvanceDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<CancelAdvanceCommand, GrowerAdvanceDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<IQueryHandler<GetAdvanceQuery, GrowerAdvanceDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<IQueryHandler<ListAdvancesQuery, IReadOnlyList<GrowerAdvanceDto>>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<CreateRunCommand, CanePaymentRunDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<UpdateRunCommand, CanePaymentRunDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<DeleteRunCommand, CanePaymentRunDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<SubmitRunCommand, CanePaymentRunDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<CancelRunCommand, CanePaymentRunDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<ICommandHandler<RecordRunPaymentCommand, CanePaymentRunDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<IQueryHandler<GetRunQuery, CanePaymentRunDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<IQueryHandler<ListRunsQuery, IReadOnlyList<CanePaymentRunDto>>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());
        services.AddScoped<IQueryHandler<GrowerStatementQuery, GrowerStatementDto>>(sp => sp.GetRequiredService<SugarPaymentsHandler>());

        services.AddScoped<SugarMillHandler>();
        services.AddScoped<ICommandHandler<SaveMillProductCommand, MillProductDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<ICommandHandler<SaveSeasonCommand, CrushingSeasonDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<ICommandHandler<CreateMillReportCommand, DailyMillReportDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<ICommandHandler<UpdateMillReportCommand, DailyMillReportDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<ICommandHandler<DeleteMillReportCommand, DailyMillReportDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<ICommandHandler<SubmitMillReportCommand, DailyMillReportDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<ICommandHandler<CancelMillReportCommand, DailyMillReportDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<IQueryHandler<GetMillReportQuery, DailyMillReportDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<IQueryHandler<ListMillReportsQuery, IReadOnlyList<DailyMillReportDto>>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<IQueryHandler<MillDayQuery, MillDayDto>>(sp => sp.GetRequiredService<SugarMillHandler>());
        services.AddScoped<IQueryHandler<SeasonReportQuery, SeasonReportDto>>(sp => sp.GetRequiredService<SugarMillHandler>());

        services.AddScoped<SugarSalesHandler>();
        services.AddScoped<ICommandHandler<CreateAllocationCommand, SugarAllocationDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<UpdateAllocationCommand, SugarAllocationDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<DeleteAllocationCommand, SugarAllocationDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<SubmitAllocationCommand, SugarAllocationDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<CancelAllocationCommand, SugarAllocationDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<GetAllocationQuery, SugarAllocationDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<ListAllocationsQuery, IReadOnlyList<SugarAllocationDto>>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<CreateLoadingOrderCommand, LoadingOrderDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<UpdateLoadingOrderCommand, LoadingOrderDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<DeleteLoadingOrderCommand, LoadingOrderDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<SubmitLoadingOrderCommand, LoadingOrderDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<CancelLoadingOrderCommand, LoadingOrderDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<GetLoadingOrderQuery, LoadingOrderDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<ListLoadingOrdersQuery, IReadOnlyList<LoadingOrderDto>>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<LoadingOrderTermsQuery, SaleTermsDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<CreateGatePassCommand, GatePassDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<UpdateGatePassCommand, GatePassDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<DeleteGatePassCommand, GatePassDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<SubmitGatePassCommand, GatePassDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<ICommandHandler<CancelGatePassCommand, GatePassDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<GetGatePassQuery, GatePassDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<ListGatePassesQuery, IReadOnlyList<GatePassDto>>>(sp => sp.GetRequiredService<SugarSalesHandler>());
        services.AddScoped<IQueryHandler<SugarSalesReportQuery, SugarSalesReportDto>>(sp => sp.GetRequiredService<SugarSalesHandler>());

        services.AddScoped<SugarReportsHandler>();
        services.AddScoped<IQueryHandler<YieldReportQuery, YieldReportDto>>(sp => sp.GetRequiredService<SugarReportsHandler>());
        services.AddScoped<IQueryHandler<CaneSupplyQuery, CaneSupplyReportDto>>(sp => sp.GetRequiredService<SugarReportsHandler>());
        services.AddScoped<IQueryHandler<FieldCostQuery, FieldCostReportDto>>(sp => sp.GetRequiredService<SugarReportsHandler>());

        AddHandlers<SugarPlanningHandler>(services);
        AddHandlers<SugarMachinesHandler>(services);
        AddHandlers<SugarIrrigationHandler>(services);
        AddHandlers<SugarObservationsHandler>(services);
    }

    /// <summary>Registers a handler once a scope, as each command and query handler it is.</summary>
    private static void AddHandlers<THandler>(IServiceCollection services)
        where THandler : class
    {
        services.AddScoped<THandler>();
        foreach (var contract in typeof(THandler).GetInterfaces().Where(i => i.IsGenericType
            && (i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) || i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>))))
        {
            services.AddScoped(contract, sp => sp.GetRequiredService<THandler>());
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => SugarEndpoints.Map(endpoints);
}
