using Gebeta.Application;
using Gebeta.Fleet.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;
using Gebeta.Fleet.Infrastructure.Persistence;
using Gebeta.Fleet.Infrastructure.Tracking;
using Gebeta.Fleet.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Fleet.Infrastructure;

/// <summary>
/// Fleet management (docs/modules/fleet.md): vehicles and their papers, drivers and their licences, fuel, servicing, trips, what is due and what each
/// vehicle costs. Runs on Core alone; with Accounting installed, fuel and services paid in cash are posted to the general ledger
/// (<see cref="FleetJournalRequested"/>).
/// </summary>
public sealed class FleetModule : IErpModule
{
    public const string Id = "fleet";

    public ModuleInfo Info { get; } = new(Id, "Fleet", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["accounting"];
    public IReadOnlyList<Type> PermissionNames => [typeof(FleetPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<FleetDbContext>((sp, options) => FleetDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<FleetDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, FleetRecordPermissions>(); // which permission guards a fleet record, for its attachments
        services.AddScoped<IAlertCondition, FleetRenewalsDueCondition>(); // papers, licences and services due, for alert rules
        services.AddScoped<IFleetUnitOfWork>(sp => sp.GetRequiredService<FleetDbContext>());
        services.AddScoped<IFleetRepository, FleetRepository>();
        services.AddScoped<IFleetNumbers, FleetNumbers>();
        services.AddScoped<IModuleMigrator, FleetMigrator>();
        services.AddOutboxDispatcher<FleetDbContext>(Id, FleetDbContext.SchemaName);

        services.AddScoped<FleetSetupHandler>();
        services.AddScoped<ICommandHandler<CreateVehicleCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<ICommandHandler<UpdateVehicleCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<ICommandHandler<SetVehicleStatusCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<IQueryHandler<GetVehicleQuery, VehicleDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<IQueryHandler<ListVehiclesQuery, IReadOnlyList<VehicleDto>>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<ICommandHandler<AddVehicleDocumentCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<ICommandHandler<RemoveVehicleDocumentCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<ICommandHandler<CreateDriverCommand, DriverDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<ICommandHandler<UpdateDriverCommand, DriverDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<IQueryHandler<ListDriversQuery, IReadOnlyList<DriverDto>>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<IQueryHandler<FleetDueQuery, IReadOnlyList<DueItemDto>>>(sp => sp.GetRequiredService<FleetSetupHandler>());
        services.AddScoped<IQueryHandler<FleetCostQuery, FleetCostReportDto>>(sp => sp.GetRequiredService<FleetSetupHandler>());

        services.AddScoped<FleetCostsHandler>();
        services.AddScoped<ICommandHandler<CreateFuelCommand, FuelEntryDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<UpdateFuelCommand, FuelEntryDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<DeleteFuelCommand, FuelEntryDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<SubmitFuelCommand, FuelEntryDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<CancelFuelCommand, FuelEntryDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<IQueryHandler<GetFuelQuery, FuelEntryDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<IQueryHandler<ListFuelQuery, IReadOnlyList<FuelEntryDto>>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<CreateServiceCommand, ServiceRecordDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<UpdateServiceCommand, ServiceRecordDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<DeleteServiceCommand, ServiceRecordDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<SubmitServiceCommand, ServiceRecordDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<ICommandHandler<CancelServiceCommand, ServiceRecordDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<IQueryHandler<GetServiceQuery, ServiceRecordDto>>(sp => sp.GetRequiredService<FleetCostsHandler>());
        services.AddScoped<IQueryHandler<ListServicesQuery, IReadOnlyList<ServiceRecordDto>>>(sp => sp.GetRequiredService<FleetCostsHandler>());

        // GPS: the Traccar server when one is set up (Fleet:Traccar:BaseUrl), else none.
        services.Configure<TraccarOptions>(context.Configuration.GetSection(TraccarOptions.Section));
        if (context.Configuration.GetSection(TraccarOptions.Section).Get<TraccarOptions>() is { Configured: true })
        {
            services.AddHttpClient<IVehicleTracking, TraccarClient>();
            services.AddHttpClient(nameof(TraccarBranding));
            services.AddHostedService<TraccarBranding>(); // the GPS server's pages show Gebeta GPS (Fleet:Traccar:Brand)
        }
        else
        {
            services.AddSingleton<IVehicleTracking, NoVehicleTracking>();
        }

        services.AddScoped<FleetTrackingHandler>();
        services.AddScoped<IQueryHandler<TrackingStatusQuery, TrackingStatusDto>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<IQueryHandler<ListTrackerDevicesQuery, IReadOnlyList<TrackerDeviceDto>>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<ICommandHandler<LinkTrackerCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<ICommandHandler<AddTrackerCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<ICommandHandler<TakeGpsReadingCommand, VehicleDto>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<IQueryHandler<FleetPositionsQuery, IReadOnlyList<VehiclePositionDto>>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<IQueryHandler<TripGpsQuery, TripGpsDto>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<IQueryHandler<GpsEventsQuery, IReadOnlyList<VehicleEventDto>>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<IQueryHandler<FuelGpsQuery, IReadOnlyList<FuelGpsRowDto>>>(sp => sp.GetRequiredService<FleetTrackingHandler>());
        services.AddScoped<IAlertCondition, FleetGpsEventsCondition>();     // overspeed and tracker alarms, for alert rules
        services.AddScoped<IAlertCondition, FleetTrackerSilentCondition>(); // trackers gone quiet
        services.AddScoped<IAlertCondition, FleetOutsideUseCondition>();    // drives outside work with no approved trip

        services.AddScoped<FleetInsightsHandler>();
        services.AddScoped<IQueryHandler<GetFleetSettingsQuery, FleetSettingsDto>>(sp => sp.GetRequiredService<FleetInsightsHandler>());
        services.AddScoped<ICommandHandler<SaveFleetSettingsCommand, FleetSettingsDto>>(sp => sp.GetRequiredService<FleetInsightsHandler>());
        services.AddScoped<IQueryHandler<OutsideUseQuery, IReadOnlyList<OutsideUseDto>>>(sp => sp.GetRequiredService<FleetInsightsHandler>());
        services.AddScoped<IQueryHandler<DriverScoresQuery, IReadOnlyList<DriverScoreDto>>>(sp => sp.GetRequiredService<FleetInsightsHandler>());
        services.AddScoped<IQueryHandler<FuelQuotaQuery, FuelQuotaReportDto>>(sp => sp.GetRequiredService<FleetInsightsHandler>());

        services.AddScoped<FleetIncidentsHandler>();
        services.AddScoped<ICommandHandler<CreateIncidentCommand, IncidentDto>>(sp => sp.GetRequiredService<FleetIncidentsHandler>());
        services.AddScoped<ICommandHandler<UpdateIncidentCommand, IncidentDto>>(sp => sp.GetRequiredService<FleetIncidentsHandler>());
        services.AddScoped<ICommandHandler<CloseIncidentCommand, IncidentDto>>(sp => sp.GetRequiredService<FleetIncidentsHandler>());
        services.AddScoped<ICommandHandler<ReopenIncidentCommand, IncidentDto>>(sp => sp.GetRequiredService<FleetIncidentsHandler>());
        services.AddScoped<ICommandHandler<DeleteIncidentCommand, IncidentDto>>(sp => sp.GetRequiredService<FleetIncidentsHandler>());
        services.AddScoped<IQueryHandler<GetIncidentQuery, IncidentDto>>(sp => sp.GetRequiredService<FleetIncidentsHandler>());
        services.AddScoped<IQueryHandler<ListIncidentsQuery, IReadOnlyList<IncidentDto>>>(sp => sp.GetRequiredService<FleetIncidentsHandler>());

        services.AddScoped<FleetTripsHandler>();
        services.AddScoped<ICommandHandler<CreateTripCommand, TripDto>>(sp => sp.GetRequiredService<FleetTripsHandler>());
        services.AddScoped<ICommandHandler<UpdateTripCommand, TripDto>>(sp => sp.GetRequiredService<FleetTripsHandler>());
        services.AddScoped<ICommandHandler<DeleteTripCommand, TripDto>>(sp => sp.GetRequiredService<FleetTripsHandler>());
        services.AddScoped<ICommandHandler<ApproveTripCommand, TripDto>>(sp => sp.GetRequiredService<FleetTripsHandler>());
        services.AddScoped<ICommandHandler<CompleteTripCommand, TripDto>>(sp => sp.GetRequiredService<FleetTripsHandler>());
        services.AddScoped<ICommandHandler<CancelTripCommand, TripDto>>(sp => sp.GetRequiredService<FleetTripsHandler>());
        services.AddScoped<IQueryHandler<GetTripQuery, TripDto>>(sp => sp.GetRequiredService<FleetTripsHandler>());
        services.AddScoped<IQueryHandler<ListTripsQuery, IReadOnlyList<TripDto>>>(sp => sp.GetRequiredService<FleetTripsHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => FleetEndpoints.Map(endpoints);
}
