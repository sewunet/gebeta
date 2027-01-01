using Gebeta.Application;
using Gebeta.Modularity;
using Gebeta.Sugar.Application;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Sugar.Presentation;

/// <summary>The estate step's endpoints (docs/modules/sugar.md, section 5).</summary>
public static class SugarEstateEndpoints
{
    /// <param name="ProcedureId">The procedure to plan the crop from; none takes the plan off.</param>
    public sealed record PlanBody(Guid? ProcedureId);

    internal static void Map(RouteGroupBuilder s)
    {
        MapSetup(s);
        MapDowntime(s);
        MapIrrigation(s);
        MapObservations(s);
        MapReports(s);
    }

    private static void MapSetup(RouteGroupBuilder s)
    {
        s.MapGet("/estate-setup", async (Guid companyId, IQueryHandler<EstateSetupQuery, EstateSetupDto> h, CancellationToken ct) =>
                (await h.Handle(new EstateSetupQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarEstateSetup")
            .RequirePermission(SugarPermissions.SetupRead, SugarPermissions.FieldsRead, SugarPermissions.JobCardsCreate, SugarPermissions.DowntimeCreate,
                SugarPermissions.IrrigationCreate, SugarPermissions.ObservationsEdit);

        s.MapPost("/procedures", async (SaveProcedureCommand c, ICommandHandler<SaveProcedureCommand, OperationProcedureDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarProcedure").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/procedures/{id:guid}", async (Guid id, SaveProcedureCommand c, ICommandHandler<SaveProcedureCommand, OperationProcedureDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarProcedure").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/machine-rates", async (SaveMachineRateCommand c, ICommandHandler<SaveMachineRateCommand, MachineRateDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarMachineRate").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/machine-rates/{id:guid}", async (Guid id, SaveMachineRateCommand c, ICommandHandler<SaveMachineRateCommand, MachineRateDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarMachineRate").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/canals", async (SaveCanalCommand c, ICommandHandler<SaveCanalCommand, CanalDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarCanal").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/canals/{id:guid}", async (Guid id, SaveCanalCommand c, ICommandHandler<SaveCanalCommand, CanalDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarCanal").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/stations", async (SaveStationCommand c, ICommandHandler<SaveStationCommand, WeatherStationDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarStation").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/stations/{id:guid}", async (Guid id, SaveStationCommand c, ICommandHandler<SaveStationCommand, WeatherStationDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarStation").RequirePermission(SugarPermissions.SetupEdit);

        s.MapGet("/fields/{id:guid}/crops/{cropId:guid}/plan", async (Guid id, Guid cropId, IQueryHandler<CropPlanQuery, CropPlanDto> h, CancellationToken ct) =>
                (await h.Handle(new CropPlanQuery(id, cropId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarCropPlan").RequirePermission(SugarPermissions.FieldsRead);
        s.MapPost("/fields/{id:guid}/crops/{cropId:guid}/plan", async (Guid id, Guid cropId, PlanBody b, ICommandHandler<PlanCropCommand, CaneFieldDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new PlanCropCommand(id, cropId, b.ProcedureId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PlanSugarCrop").RequirePermission(SugarPermissions.FieldsEdit);
    }

    private static void MapDowntime(RouteGroupBuilder s)
    {
        s.MapGet("/machine-downtime", async (Guid companyId, Guid? machineId, DateOnly? from, DateOnly? to,
                    IQueryHandler<ListDowntimeQuery, IReadOnlyList<MachineDowntimeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListDowntimeQuery(companyId, machineId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarDowntime").RequirePermission(SugarPermissions.DowntimeRead);
        s.MapGet("/machine-downtime/{id:guid}", async (Guid id, IQueryHandler<GetDowntimeQuery, MachineDowntimeDto> h, CancellationToken ct) =>
                (await h.Handle(new GetDowntimeQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarDowntime").RequirePermission(SugarPermissions.DowntimeRead);
        s.MapPost("/machine-downtime", async (CreateDowntimeCommand c, ICommandHandler<CreateDowntimeCommand, MachineDowntimeDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarDowntime").RequirePermission(SugarPermissions.DowntimeCreate);
        s.MapPut("/machine-downtime/{id:guid}", async (Guid id, CreateDowntimeCommand body, ICommandHandler<UpdateDowntimeCommand, MachineDowntimeDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new UpdateDowntimeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarDowntime").RequirePermission(SugarPermissions.DowntimeCreate);
        s.MapDelete("/machine-downtime/{id:guid}", async (Guid id, ICommandHandler<DeleteDowntimeCommand, MachineDowntimeDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteDowntimeCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarDowntime").RequirePermission(SugarPermissions.DowntimeCreate);
        s.MapPost("/machine-downtime/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitDowntimeCommand, MachineDowntimeDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitDowntimeCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarDowntime").RequirePermission(SugarPermissions.DowntimeSubmit);
        s.MapPost("/machine-downtime/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelDowntimeCommand, MachineDowntimeDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelDowntimeCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarDowntime").RequirePermission(SugarPermissions.DowntimeCancel);
    }

    private static void MapIrrigation(RouteGroupBuilder s)
    {
        s.MapGet("/irrigation", async (Guid companyId, Guid? fieldId, DateOnly? from, DateOnly? to,
                    IQueryHandler<ListIrrigationQuery, IReadOnlyList<IrrigationRecordDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListIrrigationQuery(companyId, fieldId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarIrrigation").RequirePermission(SugarPermissions.IrrigationRead);
        s.MapGet("/irrigation/{id:guid}", async (Guid id, IQueryHandler<GetIrrigationQuery, IrrigationRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new GetIrrigationQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarIrrigation").RequirePermission(SugarPermissions.IrrigationRead);
        s.MapPost("/irrigation", async (CreateIrrigationCommand c, ICommandHandler<CreateIrrigationCommand, IrrigationRecordDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarIrrigation").RequirePermission(SugarPermissions.IrrigationCreate);
        s.MapPut("/irrigation/{id:guid}", async (Guid id, CreateIrrigationCommand body, ICommandHandler<UpdateIrrigationCommand, IrrigationRecordDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new UpdateIrrigationCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarIrrigation").RequirePermission(SugarPermissions.IrrigationCreate);
        s.MapDelete("/irrigation/{id:guid}", async (Guid id, ICommandHandler<DeleteIrrigationCommand, IrrigationRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteIrrigationCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarIrrigation").RequirePermission(SugarPermissions.IrrigationCreate);
        s.MapPost("/irrigation/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitIrrigationCommand, IrrigationRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitIrrigationCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarIrrigation").RequirePermission(SugarPermissions.IrrigationSubmit);
        s.MapPost("/irrigation/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelIrrigationCommand, IrrigationRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelIrrigationCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarIrrigation").RequirePermission(SugarPermissions.IrrigationCancel);
    }

    private static void MapObservations(RouteGroupBuilder s)
    {
        s.MapGet("/observations", async (Guid companyId, ObservationKind? kind, Guid? fieldId, DateOnly? from, DateOnly? to,
                    IQueryHandler<ListObservationsQuery, IReadOnlyList<FieldObservationDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListObservationsQuery(companyId, kind, fieldId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarObservations").RequirePermission(SugarPermissions.ObservationsRead);
        s.MapGet("/observations/{id:guid}", async (Guid id, IQueryHandler<GetObservationQuery, FieldObservationDto> h, CancellationToken ct) =>
                (await h.Handle(new GetObservationQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarObservation").RequirePermission(SugarPermissions.ObservationsRead);
        s.MapPost("/observations", async (ObservationInput body, ICommandHandler<CreateObservationCommand, FieldObservationDto> h, CancellationToken ct) =>
                (await h.Handle(new CreateObservationCommand(body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarObservation").RequirePermission(SugarPermissions.ObservationsEdit);
        s.MapPut("/observations/{id:guid}", async (Guid id, ObservationInput body, ICommandHandler<UpdateObservationCommand, FieldObservationDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new UpdateObservationCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarObservation").RequirePermission(SugarPermissions.ObservationsEdit);
        s.MapDelete("/observations/{id:guid}", async (Guid id, ICommandHandler<DeleteObservationCommand, FieldObservationDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteObservationCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarObservation").RequirePermission(SugarPermissions.ObservationsEdit);
    }

    private static void MapReports(RouteGroupBuilder s)
    {
        s.MapGet("/reports/plantation", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<PlantationReportQuery, PlantationReportDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new PlantationReportQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarPlantationReport").RequirePermission(SugarPermissions.ReportsRead);
        s.MapGet("/reports/machinery", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<MachineryReportQuery, MachineryReportDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new MachineryReportQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarMachineryReport").RequirePermission(SugarPermissions.ReportsRead, SugarPermissions.DowntimeRead);
        s.MapGet("/reports/irrigation", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<IrrigationReportQuery, IrrigationReportDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new IrrigationReportQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarIrrigationReport").RequirePermission(SugarPermissions.ReportsRead, SugarPermissions.IrrigationRead);
        s.MapGet("/reports/dry-list", async (Guid companyId, DateOnly? asOf, int? daysAhead, IQueryHandler<DryListQuery, DryListDto> h, CancellationToken ct) =>
                (await h.Handle(new DryListQuery(companyId, asOf, daysAhead), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarDryList").RequirePermission(SugarPermissions.ReportsRead, SugarPermissions.IrrigationRead);
        s.MapGet("/reports/observations", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ObservationReportQuery, ObservationReportDto> h,
                    CancellationToken ct) =>
                (await h.Handle(new ObservationReportQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarObservationReport").RequirePermission(SugarPermissions.ReportsRead, SugarPermissions.ObservationsRead);
    }
}
