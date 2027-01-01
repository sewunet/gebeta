using Gebeta.Application;
using Gebeta.Buying.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Buying.Presentation;

public static class BuyingEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var po = endpoints.MapGroup("/api/buying/purchase-orders").WithTags("Buying");

        // Tenders: bids recorded, scored by the committee, weighed on technical and price scores, awarded to a purchase order.
        var tn = endpoints.MapGroup("/api/buying/tenders").WithTags("Buying: Tenders");
        tn.MapGet("/", async (Guid companyId, IQueryHandler<ListTendersQuery, IReadOnlyList<TenderDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListTendersQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTenders").RequirePermission(BuyingPermissions.TendersRead);
        tn.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetTenderQuery, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(new GetTenderQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetTender").RequirePermission(BuyingPermissions.TendersRead);
        tn.MapPost("/", async (CreateTenderCommand command, ICommandHandler<CreateTenderCommand, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateTender").RequirePermission(BuyingPermissions.TendersCreate);
        tn.MapPut("/{id:guid}", async (Guid id, CreateTenderCommand body, ICommandHandler<UpdateTenderCommand, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateTenderCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateTender").RequirePermission(BuyingPermissions.TendersCreate);
        tn.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteTenderCommand, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteTenderCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteTender").RequirePermission(BuyingPermissions.TendersCreate);
        foreach (var action in new[] { "publish", "close-bidding", "cancel" })
        {
            tn.MapPost($"/{{id:guid}}/{action}", async (Guid id, ICommandHandler<TenderActionCommand, TenderDto> h, CancellationToken ct) =>
                    (await h.Handle(new TenderActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"Tender{string.Concat(action.Split('-').Select(w => char.ToUpperInvariant(w[0]) + w[1..]))}").RequirePermission(action == "cancel" ? BuyingPermissions.TendersCancel : BuyingPermissions.TendersEdit);
        }

        tn.MapPost("/{id:guid}/documents", async (Guid id, DocumentSaleBody body, ICommandHandler<SellBidDocumentCommand, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(new SellBidDocumentCommand(id, body.SupplierId, body.Date, body.ReceiptNumber, body.AccountCode), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SellBidDocument").RequirePermission(BuyingPermissions.TendersEdit);
        tn.MapPost("/{id:guid}/bids", async (Guid id, BidBody body, ICommandHandler<AddBidCommand, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(new AddBidCommand(id, body.SupplierId, body.SubmittedOn, body.UnitPrices ?? [], body.OfferedSpecs), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AddBid").RequirePermission(BuyingPermissions.TendersEdit);
        tn.MapPut("/{id:guid}/bids/{bidId:guid}/score", async (Guid id, Guid bidId, ScoreBody body, ICommandHandler<ScoreBidCommand, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(new ScoreBidCommand(id, bidId, body.Points ?? new Dictionary<string, decimal>()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ScoreBid").RequirePermission(BuyingPermissions.TendersEvaluate);
        tn.MapPost("/{id:guid}/award", async (Guid id, AwardBody body, ICommandHandler<AwardTenderCommand, TenderDto> h, CancellationToken ct) =>
                (await h.Handle(new AwardTenderCommand(id, body.BidId, body.RequiredBy, body.WarehouseId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AwardTender").RequirePermission(BuyingPermissions.TendersEdit);

        // Specification templates: an item's standard components and merit points, from which a tender's criteria are filled.
        var sp = endpoints.MapGroup("/api/buying/specifications").WithTags("Buying: Tenders");
        sp.MapGet("/", async (Guid companyId, IQueryHandler<ListSpecificationTemplatesQuery, IReadOnlyList<SpecificationTemplateDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSpecificationTemplatesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSpecificationTemplates").RequirePermission(BuyingPermissions.TendersRead);
        sp.MapPut("/", async (SetSpecificationTemplateCommand command, ICommandHandler<SetSpecificationTemplateCommand, IReadOnlyList<SpecificationTemplateDto>> h,
                    CancellationToken ct) => (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetSpecificationTemplate").RequirePermission(BuyingPermissions.TendersEdit);
        sp.MapGet("/criteria", async (Guid companyId, Guid[] itemIds, IQueryHandler<TenderCriteriaFromTemplatesQuery, IReadOnlyList<TenderCriterionDto>> h, CancellationToken ct) =>
                (await h.Handle(new TenderCriteriaFromTemplatesQuery(companyId, itemIds), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TenderCriteriaFromTemplates").RequirePermission(BuyingPermissions.TendersRead);

        // Transport orders: freight per quintal per kilometre, destination changes on the road, delivery, and the transporter's bill.
        var to = endpoints.MapGroup("/api/buying/transport").WithTags("Buying: Transport");
        to.MapGet("/orders", async (Guid companyId, IQueryHandler<ListTransportOrdersQuery, IReadOnlyList<TransportOrderDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListTransportOrdersQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTransportOrders").RequirePermission(BuyingPermissions.TransportRead);
        to.MapGet("/orders/{id:guid}", async (Guid id, IQueryHandler<GetTransportOrderQuery, TransportOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new GetTransportOrderQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetTransportOrder").RequirePermission(BuyingPermissions.TransportRead);
        to.MapPost("/orders", async (CreateTransportOrderCommand command, ICommandHandler<CreateTransportOrderCommand, TransportOrderDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateTransportOrder").RequirePermission(BuyingPermissions.TransportCreate);
        to.MapPut("/orders/{id:guid}", async (Guid id, CreateTransportOrderCommand body, ICommandHandler<UpdateTransportOrderCommand, TransportOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateTransportOrderCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateTransportOrder").RequirePermission(BuyingPermissions.TransportCreate);
        to.MapDelete("/orders/{id:guid}", async (Guid id, ICommandHandler<DeleteTransportOrderCommand, TransportOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteTransportOrderCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteTransportOrder").RequirePermission(BuyingPermissions.TransportCreate);
        foreach (var (route, action) in new[] { ("submit", TransportAction.Submit), ("cancel", TransportAction.Cancel) })
        {
            to.MapPost($"/orders/{{id:guid}}/{route}", async (Guid id, ICommandHandler<TransportActionCommand, TransportOrderDto> h, CancellationToken ct) =>
                    (await h.Handle(new TransportActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"TransportOrder_{route}").RequirePermission(action == TransportAction.Cancel ? BuyingPermissions.TransportCancel : BuyingPermissions.TransportCreate);
        }

        to.MapPost("/orders/{id:guid}/destination", async (Guid id, DestinationBody body, ICommandHandler<ChangeDestinationCommand, TransportOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeDestinationCommand(id, body.WarehouseId, body.DistanceKm, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeTransportDestination").RequirePermission(BuyingPermissions.TransportEdit);
        to.MapPost("/orders/{id:guid}/deliver", async (Guid id, DeliverBody body, ICommandHandler<DeliverTransportCommand, TransportOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DeliverTransportCommand(id, body.Date, body.Quintals, body.DeliveredQtys), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DeliverTransport").RequirePermission(BuyingPermissions.TransportEdit);
        to.MapPost("/orders/{id:guid}/bill", async (Guid id, BillBody body, ICommandHandler<RecordTransportBillCommand, TransportOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordTransportBillCommand(id, body.InvoiceId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordTransportBill").RequirePermission(BuyingPermissions.TransportEdit);
        to.MapGet("/routes", async (Guid companyId, IQueryHandler<ListRoutesQuery, IReadOnlyList<RouteDistanceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListRoutesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRouteDistances").RequirePermission(BuyingPermissions.TransportRead);
        to.MapPut("/routes", async (SetRouteCommand command, ICommandHandler<SetRouteCommand, IReadOnlyList<RouteDistanceDto>> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetRouteDistance").RequirePermission(BuyingPermissions.TransportEdit);

        // Import letters of credit: costs posted as paid, moved into the goods' stock value when the LC is closed on the receipt.
        var lc = endpoints.MapGroup("/api/buying/letters-of-credit").WithTags("Buying: Letters of credit");
        lc.MapGet("/", async (Guid companyId, IQueryHandler<ListLettersOfCreditQuery, IReadOnlyList<LetterOfCreditDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLettersOfCreditQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListLettersOfCredit").RequirePermission(BuyingPermissions.LcRead);
        lc.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetLetterOfCreditQuery, LetterOfCreditDto> h, CancellationToken ct) =>
                (await h.Handle(new GetLetterOfCreditQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetLetterOfCredit").RequirePermission(BuyingPermissions.LcRead);
        lc.MapPost("/", async (OpenLetterOfCreditCommand command, ICommandHandler<OpenLetterOfCreditCommand, LetterOfCreditDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("OpenLetterOfCredit").RequirePermission(BuyingPermissions.LcCreate);
        lc.MapPost("/{id:guid}/costs", async (Guid id, LcCostBody body, ICommandHandler<AddLcCostCommand, LetterOfCreditDto> h, CancellationToken ct) =>
                (await h.Handle(new AddLcCostCommand(id, body.Date, body.Kind, body.Description, body.Amount, body.PaidFromAccountCode ?? string.Empty, body.Reference), ct)
                    .ConfigureAwait(false)).ToHttp())
            .WithName("AddLcCost").RequirePermission(BuyingPermissions.LcEdit);
        lc.MapDelete("/{id:guid}/costs/{costId:guid}", async (Guid id, Guid costId, ICommandHandler<RemoveLcCostCommand, LetterOfCreditDto> h, CancellationToken ct) =>
                (await h.Handle(new RemoveLcCostCommand(id, costId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RemoveLcCost").RequirePermission(BuyingPermissions.LcEdit);
        lc.MapPost("/{id:guid}/close", async (Guid id, CloseLcBody body, ICommandHandler<CloseLetterOfCreditCommand, LetterOfCreditDto> h, CancellationToken ct) =>
                (await h.Handle(new CloseLetterOfCreditCommand(id, body.ReceiptId, body.Date), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CloseLetterOfCredit").RequirePermission(BuyingPermissions.LcEdit);
        lc.MapPost("/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelLetterOfCreditCommand, LetterOfCreditDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelLetterOfCreditCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelLetterOfCredit").RequirePermission(BuyingPermissions.LcCancel);

        po.MapGet("/", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListPurchaseOrdersQuery, IReadOnlyList<PurchaseOrderDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListPurchaseOrdersQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListPurchaseOrders").RequirePermission(BuyingPermissions.OrdersRead);
        po.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetPurchaseOrderQuery, PurchaseOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new GetPurchaseOrderQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetPurchaseOrder").RequirePermission(BuyingPermissions.OrdersRead);
        po.MapPost("/", async (CreatePurchaseOrderCommand command, ICommandHandler<CreatePurchaseOrderCommand, PurchaseOrderDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreatePurchaseOrder").RequirePermission(BuyingPermissions.OrdersCreate);
        po.MapPut("/{id:guid}", async (Guid id, CreatePurchaseOrderCommand body, ICommandHandler<UpdatePurchaseOrderCommand, PurchaseOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdatePurchaseOrderCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdatePurchaseOrder").RequirePermission(BuyingPermissions.OrdersCreate);
        po.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeletePurchaseOrderCommand, PurchaseOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DeletePurchaseOrderCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeletePurchaseOrder").RequirePermission(BuyingPermissions.OrdersCreate);
        foreach (var action in Enum.GetValues<PurchaseOrderAction>())
        {
            po.MapPost($"/{{id:guid}}/{action.ToString().ToLowerInvariant()}", async (Guid id, ICommandHandler<PurchaseOrderActionCommand, PurchaseOrderDto> h, CancellationToken ct) =>
                    (await h.Handle(new PurchaseOrderActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}PurchaseOrder").RequirePermission(action == PurchaseOrderAction.Cancel ? BuyingPermissions.OrdersCancel : BuyingPermissions.OrdersSubmit);
        }

        po.MapPost("/{id:guid}/approve", async (Guid id, ICommandHandler<DecidePurchaseOrderCommand, PurchaseOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DecidePurchaseOrderCommand(id, true, null), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApprovePurchaseOrder").RequirePermission(BuyingPermissions.OrdersApprove);
        po.MapPost("/{id:guid}/reject", async (Guid id, RejectBody body, ICommandHandler<DecidePurchaseOrderCommand, PurchaseOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DecidePurchaseOrderCommand(id, false, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RejectPurchaseOrder").RequirePermission(BuyingPermissions.OrdersApprove);
        var settings = endpoints.MapGroup("/api/buying/approval-policy").WithTags("Buying");
        settings.MapGet("/", async (Guid companyId, IQueryHandler<GetApprovalPolicyQuery, ApprovalPolicyDto> h, CancellationToken ct) =>
                (await h.Handle(new GetApprovalPolicyQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetPurchaseApprovalPolicy").RequirePermission(BuyingPermissions.OrdersRead);
        settings.MapPut("/", async (SetApprovalPolicyCommand command, ICommandHandler<SetApprovalPolicyCommand, ApprovalPolicyDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetPurchaseApprovalPolicy").RequirePermission(BuyingPermissions.OrdersApprove);

        endpoints.MapGet("/api/buying/analysis", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<PurchaseAnalysisQuery, PurchaseAnalysisDto> h, CancellationToken ct) =>
                (await h.Handle(new PurchaseAnalysisQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithTags("Buying").WithName("PurchaseAnalysis").RequirePermission(BuyingPermissions.OrdersRead);

        // Requests for quotation: suppliers' quotations recorded and compared line by line, each line awarded, draft orders made.
        var rq = endpoints.MapGroup("/api/buying/rfqs").WithTags("Buying: Quotations");
        rq.MapGet("/", async (Guid companyId, IQueryHandler<ListRfqsQuery, IReadOnlyList<RfqDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListRfqsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRfqs").RequirePermission(BuyingPermissions.RfqRead);
        rq.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetRfqQuery, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(new GetRfqQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetRfq").RequirePermission(BuyingPermissions.RfqRead);
        rq.MapPost("/", async (CreateRfqCommand command, ICommandHandler<CreateRfqCommand, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateRfq").RequirePermission(BuyingPermissions.RfqCreate);
        rq.MapPut("/{id:guid}", async (Guid id, CreateRfqCommand body, ICommandHandler<UpdateRfqCommand, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateRfqCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateRfq").RequirePermission(BuyingPermissions.RfqCreate);
        rq.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteRfqCommand, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteRfqCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteRfq").RequirePermission(BuyingPermissions.RfqCreate);
        rq.MapPost("/{id:guid}/{action:regex(^(open|close|cancel)$)}", async (Guid id, string action, ICommandHandler<RfqActionCommand, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(new RfqActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RfqAction").RequirePermissionByAction(BuyingPermissions.RfqEdit, ("cancel", BuyingPermissions.RfqCancel));
        rq.MapPost("/{id:guid}/suppliers", async (Guid id, InviteBody body, ICommandHandler<InviteSupplierCommand, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(new InviteSupplierCommand(id, body.SupplierId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("InviteRfqSupplier").RequirePermission(BuyingPermissions.RfqEdit);
        rq.MapPut("/{id:guid}/quotations/{supplierId:guid}", async (Guid id, Guid supplierId, QuotationBody b, ICommandHandler<RecordQuotationCommand, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordQuotationCommand(id, supplierId, b.Reference, b.QuotedOn, b.ValidUntil, b.DeliveryDays, b.PaymentTerms, b.Prices ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordRfqQuotation").RequirePermission(BuyingPermissions.RfqEdit);
        rq.MapPost("/{id:guid}/award", async (Guid id, RfqAwardBody body, ICommandHandler<AwardRfqCommand, RfqDto> h, CancellationToken ct) =>
                (await h.Handle(new AwardRfqCommand(id, body.Choices), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AwardRfq").RequirePermission(BuyingPermissions.RfqEdit);

        var ag = endpoints.MapGroup("/api/buying/agreements").WithTags("Buying");
        ag.MapGet("/", async (Guid companyId, Guid? supplierId, IQueryHandler<ListBlanketAgreementsQuery, IReadOnlyList<BlanketAgreementDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListBlanketAgreementsQuery(companyId, supplierId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListBlanketAgreements").RequirePermission(BuyingPermissions.AgreementsRead);
        ag.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetBlanketAgreementQuery, BlanketAgreementDto> h, CancellationToken ct) =>
                (await h.Handle(new GetBlanketAgreementQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetBlanketAgreement").RequirePermission(BuyingPermissions.AgreementsRead);
        ag.MapPost("/", async (CreateBlanketAgreementCommand command, ICommandHandler<CreateBlanketAgreementCommand, BlanketAgreementDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateBlanketAgreement").RequirePermission(BuyingPermissions.AgreementsCreate);
        ag.MapPut("/{id:guid}", async (Guid id, CreateBlanketAgreementCommand body, ICommandHandler<UpdateBlanketAgreementCommand, BlanketAgreementDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateBlanketAgreementCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateBlanketAgreement").RequirePermission(BuyingPermissions.AgreementsCreate);
        ag.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteBlanketAgreementCommand, BlanketAgreementDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteBlanketAgreementCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteBlanketAgreement").RequirePermission(BuyingPermissions.AgreementsCreate);
        foreach (var action in Enum.GetValues<BlanketAgreementAction>())
        {
            ag.MapPost($"/{{id:guid}}/{action.ToString().ToLowerInvariant()}", async (Guid id, ICommandHandler<BlanketAgreementActionCommand, BlanketAgreementDto> h, CancellationToken ct) =>
                    (await h.Handle(new BlanketAgreementActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}BlanketAgreement").RequirePermission(action == BlanketAgreementAction.Cancel ? BuyingPermissions.AgreementsCancel : BuyingPermissions.AgreementsSubmit);
        }
    }
}

public sealed record LcCostBody(DateOnly Date, Gebeta.Buying.Domain.Imports.LcCostKind Kind, string? Description, decimal Amount, string? PaidFromAccountCode, string? Reference);

public sealed record CloseLcBody(Guid ReceiptId, DateOnly Date);

public sealed record BidBody(Guid SupplierId, DateOnly SubmittedOn, IReadOnlyList<decimal>? UnitPrices, Dictionary<string, string?>? OfferedSpecs);

public sealed record DestinationBody(Guid WarehouseId, decimal? DistanceKm, string Reason);

public sealed record DeliverBody(DateOnly Date, decimal? Quintals, IReadOnlyList<decimal>? DeliveredQtys);

public sealed record BillBody(Guid InvoiceId);

public sealed record DocumentSaleBody(Guid SupplierId, DateOnly Date, string? ReceiptNumber, string? AccountCode);

public sealed record ScoreBody(Dictionary<string, decimal>? Points);

public sealed record AwardBody(Guid? BidId, DateOnly? RequiredBy, Guid? WarehouseId);
public sealed record RejectBody(string? Reason);
public sealed record InviteBody(Guid SupplierId);
public sealed record QuotationBody(string? Reference, DateOnly QuotedOn, DateOnly ValidUntil, int? DeliveryDays, string? PaymentTerms, IReadOnlyList<QuotedPriceDto>? Prices);
public sealed record RfqAwardBody(IReadOnlyList<AwardChoice>? Choices);
