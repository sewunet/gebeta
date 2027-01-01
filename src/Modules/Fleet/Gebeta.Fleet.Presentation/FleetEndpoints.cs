using Gebeta.Application;
using Gebeta.Fleet.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Fleet.Presentation;

public static class FleetEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var f = endpoints.MapGroup("/api/fleet").WithTags("Fleet");

        // Vehicles and their papers.
        f.MapGet("/vehicles", async (Guid companyId, IQueryHandler<ListVehiclesQuery, IReadOnlyList<VehicleDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListVehiclesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListVehicles").RequirePermission(FleetPermissions.VehiclesRead);
        f.MapGet("/vehicles/{id:guid}", async (Guid id, IQueryHandler<GetVehicleQuery, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new GetVehicleQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetVehicle").RequirePermission(FleetPermissions.VehiclesRead);
        f.MapPost("/vehicles", async (CreateVehicleCommand command, ICommandHandler<CreateVehicleCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateVehicle").RequirePermission(FleetPermissions.VehiclesCreate);
        f.MapPut("/vehicles/{id:guid}", async (Guid id, VehicleInput body, ICommandHandler<UpdateVehicleCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateVehicleCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateVehicle").RequirePermission(FleetPermissions.VehiclesEdit);
        f.MapPost("/vehicles/{id:guid}/status", async (Guid id, StatusBody body, ICommandHandler<SetVehicleStatusCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new SetVehicleStatusCommand(id, body.Status), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetVehicleStatus").RequirePermission(FleetPermissions.VehiclesEdit);
        f.MapPost("/vehicles/{id:guid}/documents", async (Guid id, DocumentBody body, ICommandHandler<AddVehicleDocumentCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new AddVehicleDocumentCommand(id, body.Kind, body.Reference, body.Issuer, body.IssuedOn, body.ExpiresOn, body.Cost, body.Remark), ct)
                    .ConfigureAwait(false)).ToHttp())
            .WithName("AddVehicleDocument").RequirePermission(FleetPermissions.VehiclesEdit);
        f.MapDelete("/vehicle-documents/{id:guid}", async (Guid id, ICommandHandler<RemoveVehicleDocumentCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new RemoveVehicleDocumentCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RemoveVehicleDocument").RequirePermission(FleetPermissions.VehiclesEdit);

        // Drivers.
        f.MapGet("/drivers", async (Guid companyId, IQueryHandler<ListDriversQuery, IReadOnlyList<DriverDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListDriversQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListDrivers").RequirePermission(FleetPermissions.DriversRead, FleetPermissions.TripsCreate);
        f.MapPost("/drivers", async (CreateDriverCommand command, ICommandHandler<CreateDriverCommand, DriverDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateDriver").RequirePermission(FleetPermissions.DriversCreate);
        f.MapPut("/drivers/{id:guid}", async (Guid id, DriverInput body, ICommandHandler<UpdateDriverCommand, DriverDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateDriverCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateDriver").RequirePermission(FleetPermissions.DriversEdit);

        // Fuel: drafts edited or deleted by whoever may write them, submitted, cancelled, amended (create with amendedFromId).
        f.MapGet("/fuel", async (Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, IQueryHandler<ListFuelQuery, IReadOnlyList<FuelEntryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListFuelQuery(companyId, from, to, vehicleId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListFuelEntries").RequirePermission(FleetPermissions.FuelRead);
        f.MapGet("/fuel/{id:guid}", async (Guid id, IQueryHandler<GetFuelQuery, FuelEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new GetFuelQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetFuelEntry").RequirePermission(FleetPermissions.FuelRead);
        f.MapPost("/fuel", async (CreateFuelCommand command, ICommandHandler<CreateFuelCommand, FuelEntryDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateFuelEntry").RequirePermission(FleetPermissions.FuelCreate);
        f.MapPut("/fuel/{id:guid}", async (Guid id, CreateFuelCommand body, ICommandHandler<UpdateFuelCommand, FuelEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateFuelCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateFuelEntry").RequirePermission(FleetPermissions.FuelCreate);
        f.MapDelete("/fuel/{id:guid}", async (Guid id, ICommandHandler<DeleteFuelCommand, FuelEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteFuelCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteFuelEntry").RequirePermission(FleetPermissions.FuelCreate);
        f.MapPost("/fuel/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitFuelCommand, FuelEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitFuelCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitFuelEntry").RequirePermission(FleetPermissions.FuelSubmit);
        f.MapPost("/fuel/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelFuelCommand, FuelEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelFuelCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelFuelEntry").RequirePermission(FleetPermissions.FuelCancel);

        // Services and repairs, as fuel.
        f.MapGet("/services", async (Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, IQueryHandler<ListServicesQuery, IReadOnlyList<ServiceRecordDto>> h,
                    CancellationToken ct) =>
                (await h.Handle(new ListServicesQuery(companyId, from, to, vehicleId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListVehicleServices").RequirePermission(FleetPermissions.ServicesRead);
        f.MapGet("/services/{id:guid}", async (Guid id, IQueryHandler<GetServiceQuery, ServiceRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new GetServiceQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetVehicleService").RequirePermission(FleetPermissions.ServicesRead);
        f.MapPost("/services", async (CreateServiceCommand command, ICommandHandler<CreateServiceCommand, ServiceRecordDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateVehicleService").RequirePermission(FleetPermissions.ServicesCreate);
        f.MapPut("/services/{id:guid}", async (Guid id, CreateServiceCommand body, ICommandHandler<UpdateServiceCommand, ServiceRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateServiceCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateVehicleService").RequirePermission(FleetPermissions.ServicesCreate);
        f.MapDelete("/services/{id:guid}", async (Guid id, ICommandHandler<DeleteServiceCommand, ServiceRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteServiceCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteVehicleService").RequirePermission(FleetPermissions.ServicesCreate);
        f.MapPost("/services/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitServiceCommand, ServiceRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitServiceCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitVehicleService").RequirePermission(FleetPermissions.ServicesSubmit);
        f.MapPost("/services/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelServiceCommand, ServiceRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelServiceCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelVehicleService").RequirePermission(FleetPermissions.ServicesCancel);

        // Trips: requested, approved, completed, cancelled.
        f.MapGet("/trips", async (Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, IQueryHandler<ListTripsQuery, IReadOnlyList<TripDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListTripsQuery(companyId, from, to, vehicleId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListVehicleTrips").RequirePermission(FleetPermissions.TripsRead);
        f.MapGet("/trips/{id:guid}", async (Guid id, IQueryHandler<GetTripQuery, TripDto> h, CancellationToken ct) =>
                (await h.Handle(new GetTripQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetVehicleTrip").RequirePermission(FleetPermissions.TripsRead);
        f.MapPost("/trips", async (CreateTripCommand command, ICommandHandler<CreateTripCommand, TripDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateVehicleTrip").RequirePermission(FleetPermissions.TripsCreate);
        f.MapPut("/trips/{id:guid}", async (Guid id, CreateTripCommand body, ICommandHandler<UpdateTripCommand, TripDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateTripCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateVehicleTrip").RequirePermission(FleetPermissions.TripsCreate);
        f.MapDelete("/trips/{id:guid}", async (Guid id, ICommandHandler<DeleteTripCommand, TripDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteTripCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteVehicleTrip").RequirePermission(FleetPermissions.TripsCreate);
        f.MapPost("/trips/{id:guid}/approve", async (Guid id, ICommandHandler<ApproveTripCommand, TripDto> h, CancellationToken ct) =>
                (await h.Handle(new ApproveTripCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApproveVehicleTrip").RequirePermission(FleetPermissions.TripsApprove);
        f.MapPost("/trips/{id:guid}/complete", async (Guid id, CompleteBody body, ICommandHandler<CompleteTripCommand, TripDto> h, CancellationToken ct) =>
                (await h.Handle(new CompleteTripCommand(id, body.ReturnedOn, body.OdometerOut, body.OdometerIn, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CompleteVehicleTrip").RequirePermission(FleetPermissions.TripsEdit);
        f.MapPost("/trips/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelTripCommand, TripDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelTripCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelVehicleTrip").RequirePermission(FleetPermissions.TripsCancel);

        // GPS tracking through the Traccar server (docs/modules/fleet.md, "GPS tracking").
        f.MapGet("/tracking/status", async (IQueryHandler<TrackingStatusQuery, TrackingStatusDto> h, CancellationToken ct) =>
                (await h.Handle(new TrackingStatusQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FleetTrackingStatus").RequirePermission(FleetPermissions.VehiclesRead, FleetPermissions.TrackingRead);
        f.MapGet("/tracking/devices", async (Guid companyId, IQueryHandler<ListTrackerDevicesQuery, IReadOnlyList<TrackerDeviceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListTrackerDevicesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTrackerDevices").RequirePermission(FleetPermissions.VehiclesEdit);
        f.MapGet("/tracking/positions", async (Guid companyId, IQueryHandler<FleetPositionsQuery, IReadOnlyList<VehiclePositionDto>> h, CancellationToken ct) =>
                (await h.Handle(new FleetPositionsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FleetPositions").RequirePermission(FleetPermissions.TrackingRead);
        f.MapPut("/vehicles/{id:guid}/tracker", async (Guid id, TrackerBody body, ICommandHandler<LinkTrackerCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new LinkTrackerCommand(id, body.DeviceId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LinkVehicleTracker").RequirePermission(FleetPermissions.VehiclesEdit);
        f.MapPost("/vehicles/{id:guid}/tracker", async (Guid id, NewTrackerBody body, ICommandHandler<AddTrackerCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new AddTrackerCommand(id, body.UniqueId, body.Phone, body.Model), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AddVehicleTracker").RequirePermission(FleetPermissions.VehiclesEdit);
        f.MapPost("/vehicles/{id:guid}/gps-reading", async (Guid id, ICommandHandler<TakeGpsReadingCommand, VehicleDto> h, CancellationToken ct) =>
                (await h.Handle(new TakeGpsReadingCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TakeGpsReading").RequirePermission(FleetPermissions.VehiclesEdit);
        f.MapGet("/trips/{id:guid}/gps", async (Guid id, IQueryHandler<TripGpsQuery, TripGpsDto> h, CancellationToken ct) =>
                (await h.Handle(new TripGpsQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TripGps").RequirePermission(FleetPermissions.TrackingRead);
        f.MapGet("/tracking/events", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<GpsEventsQuery, IReadOnlyList<VehicleEventDto>> h, CancellationToken ct) =>
                (await h.Handle(new GpsEventsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GpsEvents").RequirePermission(FleetPermissions.TrackingRead);
        f.MapGet("/tracking/fuel-check", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<FuelGpsQuery, IReadOnlyList<FuelGpsRowDto>> h, CancellationToken ct) =>
                (await h.Handle(new FuelGpsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FuelGpsCheck").RequirePermission(FleetPermissions.TrackingRead, FleetPermissions.FuelRead);
        f.MapGet("/tracking/outside-use", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<OutsideUseQuery, IReadOnlyList<OutsideUseDto>> h, CancellationToken ct) =>
                (await h.Handle(new OutsideUseQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("OutsideUse").RequirePermission(FleetPermissions.TrackingRead);
        f.MapGet("/driver-scores", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<DriverScoresQuery, IReadOnlyList<DriverScoreDto>> h, CancellationToken ct) =>
                (await h.Handle(new DriverScoresQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DriverScores").RequirePermission(FleetPermissions.ReportsRead, FleetPermissions.TrackingRead);
        f.MapGet("/fuel-quota", async (Guid companyId, DateOnly? on, IQueryHandler<FuelQuotaQuery, FuelQuotaReportDto> h, CancellationToken ct) =>
                (await h.Handle(new FuelQuotaQuery(companyId, on), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FuelQuota").RequirePermission(FleetPermissions.FuelRead, FleetPermissions.ReportsRead);
        f.MapGet("/settings", async (Guid companyId, IQueryHandler<GetFleetSettingsQuery, FleetSettingsDto> h, CancellationToken ct) =>
                (await h.Handle(new GetFleetSettingsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FleetSettings").RequirePermission(FleetPermissions.VehiclesRead);
        f.MapPut("/settings", async (SaveFleetSettingsCommand command, ICommandHandler<SaveFleetSettingsCommand, FleetSettingsDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SaveFleetSettings").RequirePermission(FleetPermissions.VehiclesEdit);

        f.MapGet("/incidents", async (Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, bool? open, IQueryHandler<ListIncidentsQuery, IReadOnlyList<IncidentDto>> h,
                CancellationToken ct) => (await h.Handle(new ListIncidentsQuery(companyId, from, to, vehicleId, open), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListIncidents").RequirePermission(FleetPermissions.IncidentsRead);
        f.MapGet("/incidents/{id:guid}", async (Guid id, IQueryHandler<GetIncidentQuery, IncidentDto> h, CancellationToken ct) =>
                (await h.Handle(new GetIncidentQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetIncident").RequirePermission(FleetPermissions.IncidentsRead);
        f.MapPost("/incidents", async (CreateIncidentCommand command, ICommandHandler<CreateIncidentCommand, IncidentDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateIncident").RequirePermission(FleetPermissions.IncidentsCreate);
        f.MapPut("/incidents/{id:guid}", async (Guid id, IncidentInput body, ICommandHandler<UpdateIncidentCommand, IncidentDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateIncidentCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateIncident").RequirePermission(FleetPermissions.IncidentsEdit);
        f.MapPost("/incidents/{id:guid}/close", async (Guid id, CloseBody? body, ICommandHandler<CloseIncidentCommand, IncidentDto> h, CancellationToken ct) =>
                (await h.Handle(new CloseIncidentCommand(id, body?.On), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CloseIncident").RequirePermission(FleetPermissions.IncidentsEdit);
        f.MapPost("/incidents/{id:guid}/reopen", async (Guid id, ICommandHandler<ReopenIncidentCommand, IncidentDto> h, CancellationToken ct) =>
                (await h.Handle(new ReopenIncidentCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReopenIncident").RequirePermission(FleetPermissions.IncidentsEdit);
        f.MapDelete("/incidents/{id:guid}", async (Guid id, ICommandHandler<DeleteIncidentCommand, IncidentDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteIncidentCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DeleteIncident").RequirePermission(FleetPermissions.IncidentsCreate);

        // What is due, and what each vehicle cost.
        f.MapGet("/due", async (Guid companyId, int? days, IQueryHandler<FleetDueQuery, IReadOnlyList<DueItemDto>> h, CancellationToken ct) =>
                (await h.Handle(new FleetDueQuery(companyId, days ?? FleetDue.DefaultDays), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FleetDue").RequirePermission(FleetPermissions.ReportsRead);
        f.MapGet("/costs", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<FleetCostQuery, FleetCostReportDto> h, CancellationToken ct) =>
                (await h.Handle(new FleetCostQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FleetCosts").RequirePermission(FleetPermissions.ReportsRead);
    }
}

public sealed record StatusBody(VehicleStatus Status);

public sealed record DocumentBody(VehicleDocumentKind Kind, string? Reference, string? Issuer, DateOnly? IssuedOn, DateOnly ExpiresOn, decimal? Cost, string? Remark);

public sealed record TrackerBody(long? DeviceId);

public sealed record NewTrackerBody(string UniqueId, string? Phone, string? Model);

public sealed record CloseBody(DateOnly? On);

public sealed record CompleteBody(DateOnly ReturnedOn, int OdometerOut, int OdometerIn, string? Remark);
