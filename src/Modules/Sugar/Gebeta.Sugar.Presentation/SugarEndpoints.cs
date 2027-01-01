using Gebeta.Application;
using Gebeta.Modularity;
using Gebeta.Sugar.Application;
using Gebeta.Sugar.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Sugar.Presentation;

public static class SugarEndpoints
{
    public sealed record ActiveBody(bool IsActive);

    public sealed record PlantBody(Guid VarietyId, DateOnly PlantedOn, decimal? AreaHa, decimal? EstimatedTch, Guid? ProcedureId = null);

    public sealed record RatoonBody(DateOnly? StartedOn, decimal? EstimatedTch, Guid? ProcedureId = null);

    public sealed record FinishBody(DateOnly EndedOn);

    public sealed record AbandonBody(DateOnly On, string Reason);

    public sealed record EstimateBody(decimal? EstimatedTch);

    public sealed record PolBody(decimal? Pol);

    public sealed record PaymentBody(DateOnly PaidOn, string Account, string? Reference);

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var s = endpoints.MapGroup("/api/sugar").WithTags("Sugar");
        MapSetup(s);
        MapFields(s);
        MapJobCards(s);
        MapTickets(s);
        MapGrowers(s);
        MapAdvances(s);
        MapRuns(s);
        MapMill(s);
        MapSales(s);
        SugarEstateEndpoints.Map(s);

        s.MapGet("/reports/yield", async (Guid companyId, Guid? campaignId, IQueryHandler<YieldReportQuery, YieldReportDto> h, CancellationToken ct) =>
                (await h.Handle(new YieldReportQuery(companyId, campaignId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SugarYieldReport").RequirePermission(SugarPermissions.ReportsRead);
        s.MapGet("/reports/cane-supply", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<CaneSupplyQuery, CaneSupplyReportDto> h, CancellationToken ct) =>
                (await h.Handle(new CaneSupplyQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SugarCaneSupplyReport").RequirePermission(SugarPermissions.ReportsRead);
        s.MapGet("/reports/field-costs", async (Guid companyId, Guid? campaignId, IQueryHandler<FieldCostQuery, FieldCostReportDto> h, CancellationToken ct) =>
                (await h.Handle(new FieldCostQuery(companyId, campaignId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SugarFieldCostReport").RequirePermission(SugarPermissions.ReportsRead);
    }

    private static void MapSetup(RouteGroupBuilder s)
    {
        // Read by everyone who writes job cards and tickets too: the forms pick from it.
        s.MapGet("/setup", async (Guid companyId, IQueryHandler<ListSetupQuery, SugarSetupDto> h, CancellationToken ct) =>
                (await h.Handle(new ListSetupQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarSetup")
            .RequirePermission(SugarPermissions.SetupRead, SugarPermissions.FieldsRead, SugarPermissions.JobCardsCreate, SugarPermissions.WeighbridgeCreate,
                SugarPermissions.GrowersRead, SugarPermissions.PaymentsRead, SugarPermissions.MillRead, SugarPermissions.SalesRead);

        s.MapPost("/products", async (SaveMillProductCommand c, ICommandHandler<SaveMillProductCommand, MillProductDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarMillProduct").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/products/{id:guid}", async (Guid id, SaveMillProductCommand c, ICommandHandler<SaveMillProductCommand, MillProductDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarMillProduct").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPost("/seasons", async (SaveSeasonCommand c, ICommandHandler<SaveSeasonCommand, CrushingSeasonDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarSeason").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/seasons/{id:guid}", async (Guid id, SaveSeasonCommand c, ICommandHandler<SaveSeasonCommand, CrushingSeasonDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarSeason").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/prices", async (SaveCanePriceCommand c, ICommandHandler<SaveCanePriceCommand, CanePriceDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarCanePrice").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/prices/{id:guid}", async (Guid id, SaveCanePriceCommand c, ICommandHandler<SaveCanePriceCommand, CanePriceDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarCanePrice").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/campaigns", async (SaveCampaignCommand c, ICommandHandler<SaveCampaignCommand, CampaignDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarCampaign").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/campaigns/{id:guid}", async (Guid id, SaveCampaignCommand c, ICommandHandler<SaveCampaignCommand, CampaignDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarCampaign").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/sections", async (SaveSectionCommand c, ICommandHandler<SaveSectionCommand, FarmSectionDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarSection").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/sections/{id:guid}", async (Guid id, SaveSectionCommand c, ICommandHandler<SaveSectionCommand, FarmSectionDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarSection").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/varieties", async (SaveVarietyCommand c, ICommandHandler<SaveVarietyCommand, VarietyDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarVariety").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/varieties/{id:guid}", async (Guid id, SaveVarietyCommand c, ICommandHandler<SaveVarietyCommand, VarietyDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarVariety").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/operations", async (SaveOperationCommand c, ICommandHandler<SaveOperationCommand, FieldOperationDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarOperation").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/operations/{id:guid}", async (Guid id, SaveOperationCommand c, ICommandHandler<SaveOperationCommand, FieldOperationDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarOperation").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPost("/machines", async (SaveMachineCommand c, ICommandHandler<SaveMachineCommand, MachineDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarMachine").RequirePermission(SugarPermissions.SetupEdit);
        s.MapPut("/machines/{id:guid}", async (Guid id, SaveMachineCommand c, ICommandHandler<SaveMachineCommand, MachineDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarMachine").RequirePermission(SugarPermissions.SetupEdit);

        s.MapPut("/settings", async (SaveSugarSettingsCommand c, ICommandHandler<SaveSugarSettingsCommand, SugarSettingsDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SaveSugarSettings").RequirePermission(SugarPermissions.SetupEdit);
    }

    private static void MapFields(RouteGroupBuilder s)
    {
        s.MapGet("/fields", async (Guid companyId, Guid? sectionId, IQueryHandler<ListFieldsQuery, IReadOnlyList<CaneFieldDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListFieldsQuery(companyId, sectionId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarFields")
            .RequirePermission(SugarPermissions.FieldsRead, SugarPermissions.JobCardsCreate, SugarPermissions.WeighbridgeCreate);
        s.MapGet("/fields/{id:guid}", async (Guid id, IQueryHandler<GetFieldQuery, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new GetFieldQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarField").RequirePermission(SugarPermissions.FieldsRead);
        s.MapPost("/fields", async (CreateFieldCommand c, ICommandHandler<CreateFieldCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarField").RequirePermission(SugarPermissions.FieldsCreate);
        s.MapPut("/fields/{id:guid}", async (Guid id, FieldInput body, ICommandHandler<UpdateFieldCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateFieldCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarField").RequirePermission(SugarPermissions.FieldsEdit);
        s.MapPost("/fields/{id:guid}/active", async (Guid id, ActiveBody body, ICommandHandler<SetFieldActiveCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new SetFieldActiveCommand(id, body.IsActive), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetSugarFieldActive").RequirePermission(SugarPermissions.FieldsEdit);
        s.MapPost("/fields/{id:guid}/plant", async (Guid id, PlantBody b, ICommandHandler<PlantFieldCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new PlantFieldCommand(id, b.VarietyId, b.PlantedOn, b.AreaHa, b.EstimatedTch, b.ProcedureId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PlantSugarField").RequirePermission(SugarPermissions.FieldsEdit);
        s.MapPost("/fields/{id:guid}/ratoon", async (Guid id, RatoonBody b, ICommandHandler<RatoonFieldCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new RatoonFieldCommand(id, b.StartedOn, b.EstimatedTch, b.ProcedureId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RatoonSugarField").RequirePermission(SugarPermissions.FieldsEdit);
        s.MapPost("/fields/{id:guid}/finish-harvest", async (Guid id, FinishBody b, ICommandHandler<FinishHarvestCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new FinishHarvestCommand(id, b.EndedOn), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FinishSugarHarvest").RequirePermission(SugarPermissions.FieldsEdit);
        s.MapPost("/fields/{id:guid}/reopen-harvest", async (Guid id, ICommandHandler<ReopenHarvestCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new ReopenHarvestCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReopenSugarHarvest").RequirePermission(SugarPermissions.FieldsEdit);
        s.MapPost("/fields/{id:guid}/abandon", async (Guid id, AbandonBody b, ICommandHandler<AbandonCropCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new AbandonCropCommand(id, b.On, b.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AbandonSugarCrop").RequirePermission(SugarPermissions.FieldsEdit);
        s.MapPost("/fields/{id:guid}/estimate", async (Guid id, EstimateBody b, ICommandHandler<EstimateCropCommand, CaneFieldDto> h, CancellationToken ct) =>
                (await h.Handle(new EstimateCropCommand(id, b.EstimatedTch), ct).ConfigureAwait(false)).ToHttp())
            .WithName("EstimateSugarCrop").RequirePermission(SugarPermissions.FieldsEdit);
    }

    private static void MapJobCards(RouteGroupBuilder s)
    {
        s.MapGet("/job-cards", async (Guid companyId, DateOnly? from, DateOnly? to, Guid? fieldId, IQueryHandler<ListJobCardsQuery, IReadOnlyList<FieldJobCardDto>> h,
                    CancellationToken ct) =>
                (await h.Handle(new ListJobCardsQuery(companyId, from, to, fieldId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarJobCards").RequirePermission(SugarPermissions.JobCardsRead);
        s.MapGet("/job-cards/{id:guid}", async (Guid id, IQueryHandler<GetJobCardQuery, FieldJobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new GetJobCardQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarJobCard").RequirePermission(SugarPermissions.JobCardsRead);
        s.MapPost("/job-cards", async (CreateJobCardCommand c, ICommandHandler<CreateJobCardCommand, FieldJobCardDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarJobCard").RequirePermission(SugarPermissions.JobCardsCreate);
        s.MapPut("/job-cards/{id:guid}", async (Guid id, CreateJobCardCommand body, ICommandHandler<UpdateJobCardCommand, FieldJobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateJobCardCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarJobCard").RequirePermission(SugarPermissions.JobCardsCreate);
        s.MapDelete("/job-cards/{id:guid}", async (Guid id, ICommandHandler<DeleteJobCardCommand, FieldJobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteJobCardCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarJobCard").RequirePermission(SugarPermissions.JobCardsCreate);
        s.MapPost("/job-cards/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitJobCardCommand, FieldJobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitJobCardCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarJobCard").RequirePermission(SugarPermissions.JobCardsSubmit);
        s.MapPost("/job-cards/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelJobCardCommand, FieldJobCardDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelJobCardCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarJobCard").RequirePermission(SugarPermissions.JobCardsCancel);
    }

    private static void MapTickets(RouteGroupBuilder s)
    {
        s.MapGet("/tickets", async (Guid companyId, DateOnly? from, DateOnly? to, Guid? fieldId, IQueryHandler<ListTicketsQuery, IReadOnlyList<WeighbridgeTicketDto>> h,
                    CancellationToken ct) =>
                (await h.Handle(new ListTicketsQuery(companyId, from, to, fieldId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarTickets").RequirePermission(SugarPermissions.WeighbridgeRead);
        s.MapGet("/tickets/{id:guid}", async (Guid id, IQueryHandler<GetTicketQuery, WeighbridgeTicketDto> h, CancellationToken ct) =>
                (await h.Handle(new GetTicketQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarTicket").RequirePermission(SugarPermissions.WeighbridgeRead);
        s.MapPost("/tickets", async (CreateTicketCommand c, ICommandHandler<CreateTicketCommand, WeighbridgeTicketDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarTicket").RequirePermission(SugarPermissions.WeighbridgeCreate);
        s.MapPut("/tickets/{id:guid}", async (Guid id, CreateTicketCommand body, ICommandHandler<UpdateTicketCommand, WeighbridgeTicketDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateTicketCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarTicket").RequirePermission(SugarPermissions.WeighbridgeCreate);
        s.MapDelete("/tickets/{id:guid}", async (Guid id, ICommandHandler<DeleteTicketCommand, WeighbridgeTicketDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteTicketCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarTicket").RequirePermission(SugarPermissions.WeighbridgeCreate);
        s.MapPost("/tickets/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitTicketCommand, WeighbridgeTicketDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitTicketCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarTicket").RequirePermission(SugarPermissions.WeighbridgeSubmit);
        s.MapPost("/tickets/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelTicketCommand, WeighbridgeTicketDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelTicketCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarTicket").RequirePermission(SugarPermissions.WeighbridgeCancel);
        s.MapPost("/tickets/{id:guid}/pol", async (Guid id, PolBody b, ICommandHandler<RecordPolCommand, WeighbridgeTicketDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordPolCommand(id, b.Pol), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordSugarTicketPol").RequirePermission(SugarPermissions.WeighbridgeCreate);
    }

    private static void MapGrowers(RouteGroupBuilder s)
    {
        s.MapGet("/growers", async (Guid companyId, IQueryHandler<ListGrowersQuery, IReadOnlyList<GrowerDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListGrowersQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarGrowers")
            .RequirePermission(SugarPermissions.GrowersRead, SugarPermissions.FieldsRead, SugarPermissions.AdvancesRead, SugarPermissions.PaymentsRead);
        s.MapGet("/growers/{id:guid}", async (Guid id, IQueryHandler<GetGrowerQuery, GrowerDto> h, CancellationToken ct) =>
                (await h.Handle(new GetGrowerQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarGrower").RequirePermission(SugarPermissions.GrowersRead);
        s.MapPost("/growers", async (SaveGrowerCommand c, ICommandHandler<SaveGrowerCommand, GrowerDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = null }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarGrower").RequirePermission(SugarPermissions.GrowersEdit);
        s.MapPut("/growers/{id:guid}", async (Guid id, SaveGrowerCommand c, ICommandHandler<SaveGrowerCommand, GrowerDto> h, CancellationToken ct) =>
                (await h.Handle(c with { Id = id }, ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarGrower").RequirePermission(SugarPermissions.GrowersEdit);
        s.MapGet("/growers/{id:guid}/statement", async (Guid id, DateOnly from, DateOnly to, IQueryHandler<GrowerStatementQuery, GrowerStatementDto> h, CancellationToken ct) =>
                (await h.Handle(new GrowerStatementQuery(id, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarGrowerStatement").RequirePermission(SugarPermissions.GrowersRead);
    }

    private static void MapAdvances(RouteGroupBuilder s)
    {
        s.MapGet("/advances", async (Guid companyId, Guid? growerId, IQueryHandler<ListAdvancesQuery, IReadOnlyList<GrowerAdvanceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAdvancesQuery(companyId, growerId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarAdvances").RequirePermission(SugarPermissions.AdvancesRead);
        s.MapGet("/advances/{id:guid}", async (Guid id, IQueryHandler<GetAdvanceQuery, GrowerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new GetAdvanceQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarAdvance").RequirePermission(SugarPermissions.AdvancesRead);
        s.MapPost("/advances", async (CreateAdvanceCommand c, ICommandHandler<CreateAdvanceCommand, GrowerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarAdvance").RequirePermission(SugarPermissions.AdvancesCreate);
        s.MapPut("/advances/{id:guid}", async (Guid id, CreateAdvanceCommand body, ICommandHandler<UpdateAdvanceCommand, GrowerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateAdvanceCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarAdvance").RequirePermission(SugarPermissions.AdvancesCreate);
        s.MapDelete("/advances/{id:guid}", async (Guid id, ICommandHandler<DeleteAdvanceCommand, GrowerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteAdvanceCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarAdvance").RequirePermission(SugarPermissions.AdvancesCreate);
        s.MapPost("/advances/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitAdvanceCommand, GrowerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitAdvanceCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarAdvance").RequirePermission(SugarPermissions.AdvancesSubmit);
        s.MapPost("/advances/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelAdvanceCommand, GrowerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelAdvanceCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarAdvance").RequirePermission(SugarPermissions.AdvancesCancel);
    }

    private static void MapRuns(RouteGroupBuilder s)
    {
        s.MapGet("/payment-runs", async (Guid companyId, Guid? campaignId, IQueryHandler<ListRunsQuery, IReadOnlyList<CanePaymentRunDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListRunsQuery(companyId, campaignId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarPaymentRuns").RequirePermission(SugarPermissions.PaymentsRead);
        s.MapGet("/payment-runs/{id:guid}", async (Guid id, IQueryHandler<GetRunQuery, CanePaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(new GetRunQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarPaymentRun").RequirePermission(SugarPermissions.PaymentsRead);
        s.MapPost("/payment-runs", async (CreateRunCommand c, ICommandHandler<CreateRunCommand, CanePaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarPaymentRun").RequirePermission(SugarPermissions.PaymentsCreate);
        s.MapPut("/payment-runs/{id:guid}", async (Guid id, CreateRunCommand body, ICommandHandler<UpdateRunCommand, CanePaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateRunCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarPaymentRun").RequirePermission(SugarPermissions.PaymentsCreate);
        s.MapDelete("/payment-runs/{id:guid}", async (Guid id, ICommandHandler<DeleteRunCommand, CanePaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteRunCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarPaymentRun").RequirePermission(SugarPermissions.PaymentsCreate);
        s.MapPost("/payment-runs/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitRunCommand, CanePaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitRunCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarPaymentRun").RequirePermission(SugarPermissions.PaymentsSubmit);
        s.MapPost("/payment-runs/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelRunCommand, CanePaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelRunCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarPaymentRun").RequirePermission(SugarPermissions.PaymentsCancel);
        s.MapPost("/payment-runs/{id:guid}/pay", async (Guid id, PaymentBody b, ICommandHandler<RecordRunPaymentCommand, CanePaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordRunPaymentCommand(id, b.PaidOn, b.Account, b.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PaySugarPaymentRun").RequirePermission(SugarPermissions.PaymentsSubmit);
    }

    private static void MapMill(RouteGroupBuilder s)
    {
        s.MapGet("/mill-reports", async (Guid companyId, Guid? seasonId, DateOnly? from, DateOnly? to,
                    IQueryHandler<ListMillReportsQuery, IReadOnlyList<DailyMillReportDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListMillReportsQuery(companyId, seasonId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarMillReports").RequirePermission(SugarPermissions.MillRead);
        s.MapGet("/mill-reports/day", async (Guid companyId, DateOnly date, IQueryHandler<MillDayQuery, MillDayDto> h, CancellationToken ct) =>
                (await h.Handle(new MillDayQuery(companyId, date), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarMillDay").RequirePermission(SugarPermissions.MillCreate);
        s.MapGet("/mill-reports/{id:guid}", async (Guid id, IQueryHandler<GetMillReportQuery, DailyMillReportDto> h, CancellationToken ct) =>
                (await h.Handle(new GetMillReportQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarMillReport").RequirePermission(SugarPermissions.MillRead);
        s.MapPost("/mill-reports", async (CreateMillReportCommand c, ICommandHandler<CreateMillReportCommand, DailyMillReportDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarMillReport").RequirePermission(SugarPermissions.MillCreate);
        s.MapPut("/mill-reports/{id:guid}", async (Guid id, CreateMillReportCommand body, ICommandHandler<UpdateMillReportCommand, DailyMillReportDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateMillReportCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarMillReport").RequirePermission(SugarPermissions.MillCreate);
        s.MapDelete("/mill-reports/{id:guid}", async (Guid id, ICommandHandler<DeleteMillReportCommand, DailyMillReportDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteMillReportCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarMillReport").RequirePermission(SugarPermissions.MillCreate);
        s.MapPost("/mill-reports/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitMillReportCommand, DailyMillReportDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitMillReportCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarMillReport").RequirePermission(SugarPermissions.MillSubmit);
        s.MapPost("/mill-reports/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelMillReportCommand, DailyMillReportDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelMillReportCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarMillReport").RequirePermission(SugarPermissions.MillCancel);
        s.MapGet("/reports/season/{seasonId:guid}", async (Guid seasonId, IQueryHandler<SeasonReportQuery, SeasonReportDto> h, CancellationToken ct) =>
                (await h.Handle(new SeasonReportQuery(seasonId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SugarSeasonReport").RequirePermission(SugarPermissions.MillRead, SugarPermissions.ReportsRead);
    }

    private static void MapSales(RouteGroupBuilder s)
    {
        s.MapGet("/allocations", async (Guid companyId, DateOnly? from, DateOnly? to, IQueryHandler<ListAllocationsQuery, IReadOnlyList<SugarAllocationDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAllocationsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarAllocations").RequirePermission(SugarPermissions.SalesRead);
        s.MapGet("/allocations/{id:guid}", async (Guid id, IQueryHandler<GetAllocationQuery, SugarAllocationDto> h, CancellationToken ct) =>
                (await h.Handle(new GetAllocationQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarAllocation").RequirePermission(SugarPermissions.SalesRead);
        s.MapPost("/allocations", async (CreateAllocationCommand c, ICommandHandler<CreateAllocationCommand, SugarAllocationDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarAllocation").RequirePermission(SugarPermissions.SalesCreate);
        s.MapPut("/allocations/{id:guid}", async (Guid id, CreateAllocationCommand body, ICommandHandler<UpdateAllocationCommand, SugarAllocationDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateAllocationCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarAllocation").RequirePermission(SugarPermissions.SalesCreate);
        s.MapDelete("/allocations/{id:guid}", async (Guid id, ICommandHandler<DeleteAllocationCommand, SugarAllocationDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteAllocationCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarAllocation").RequirePermission(SugarPermissions.SalesCreate);
        s.MapPost("/allocations/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitAllocationCommand, SugarAllocationDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitAllocationCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarAllocation").RequirePermission(SugarPermissions.SalesSubmit);
        s.MapPost("/allocations/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelAllocationCommand, SugarAllocationDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelAllocationCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarAllocation").RequirePermission(SugarPermissions.SalesCancel);
        s.MapGet("/loading-orders/terms", async (Guid companyId, Guid allocationId, Guid lineId, decimal qty, Guid? excludingId,
                    IQueryHandler<LoadingOrderTermsQuery, SaleTermsDto> h, CancellationToken ct) =>
                (await h.Handle(new LoadingOrderTermsQuery(companyId, allocationId, lineId, qty, excludingId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarLoadingOrderTerms").RequirePermission(SugarPermissions.SalesCreate);
        s.MapGet("/loading-orders", async (Guid companyId, Guid? allocationId, DateOnly? from, DateOnly? to, IQueryHandler<ListLoadingOrdersQuery, IReadOnlyList<LoadingOrderDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLoadingOrdersQuery(companyId, allocationId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarLoadingOrders").RequirePermission(SugarPermissions.SalesRead, SugarPermissions.GatePassesCreate);
        s.MapGet("/loading-orders/{id:guid}", async (Guid id, IQueryHandler<GetLoadingOrderQuery, LoadingOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new GetLoadingOrderQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarLoadingOrder").RequirePermission(SugarPermissions.SalesRead, SugarPermissions.GatePassesCreate);
        s.MapPost("/loading-orders", async (CreateLoadingOrderCommand c, ICommandHandler<CreateLoadingOrderCommand, LoadingOrderDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarLoadingOrder").RequirePermission(SugarPermissions.SalesCreate);
        s.MapPut("/loading-orders/{id:guid}", async (Guid id, CreateLoadingOrderCommand body, ICommandHandler<UpdateLoadingOrderCommand, LoadingOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateLoadingOrderCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarLoadingOrder").RequirePermission(SugarPermissions.SalesCreate);
        s.MapDelete("/loading-orders/{id:guid}", async (Guid id, ICommandHandler<DeleteLoadingOrderCommand, LoadingOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteLoadingOrderCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarLoadingOrder").RequirePermission(SugarPermissions.SalesCreate);
        s.MapPost("/loading-orders/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitLoadingOrderCommand, LoadingOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitLoadingOrderCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarLoadingOrder").RequirePermission(SugarPermissions.SalesSubmit);
        s.MapPost("/loading-orders/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelLoadingOrderCommand, LoadingOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelLoadingOrderCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarLoadingOrder").RequirePermission(SugarPermissions.SalesCancel);
        s.MapGet("/gate-passes", async (Guid companyId, Guid? loadingOrderId, DateOnly? from, DateOnly? to, IQueryHandler<ListGatePassesQuery, IReadOnlyList<GatePassDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListGatePassesQuery(companyId, loadingOrderId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSugarGatePasses").RequirePermission(SugarPermissions.GatePassesRead, SugarPermissions.SalesRead);
        s.MapGet("/gate-passes/{id:guid}", async (Guid id, IQueryHandler<GetGatePassQuery, GatePassDto> h, CancellationToken ct) =>
                (await h.Handle(new GetGatePassQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSugarGatePass").RequirePermission(SugarPermissions.GatePassesRead, SugarPermissions.SalesRead);
        s.MapPost("/gate-passes", async (CreateGatePassCommand c, ICommandHandler<CreateGatePassCommand, GatePassDto> h, CancellationToken ct) =>
                (await h.Handle(c, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSugarGatePass").RequirePermission(SugarPermissions.GatePassesCreate);
        s.MapPut("/gate-passes/{id:guid}", async (Guid id, CreateGatePassCommand body, ICommandHandler<UpdateGatePassCommand, GatePassDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateGatePassCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSugarGatePass").RequirePermission(SugarPermissions.GatePassesCreate);
        s.MapDelete("/gate-passes/{id:guid}", async (Guid id, ICommandHandler<DeleteGatePassCommand, GatePassDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteGatePassCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSugarGatePass").RequirePermission(SugarPermissions.GatePassesCreate);
        s.MapPost("/gate-passes/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitGatePassCommand, GatePassDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitGatePassCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSugarGatePass").RequirePermission(SugarPermissions.GatePassesSubmit);
        s.MapPost("/gate-passes/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelGatePassCommand, GatePassDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelGatePassCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSugarGatePass").RequirePermission(SugarPermissions.GatePassesCancel);
        s.MapGet("/reports/sugar-sales", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<SugarSalesReportQuery, SugarSalesReportDto> h, CancellationToken ct) =>
                (await h.Handle(new SugarSalesReportQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SugarSalesReport").RequirePermission(SugarPermissions.SalesRead, SugarPermissions.ReportsRead);
    }
}
