using Gebeta.Application;
using Gebeta.Selling.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Selling.Presentation;

public static class SellingEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var po = endpoints.MapGroup("/api/selling/sales-orders").WithTags("Selling");

        po.MapGet("/", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListSalesOrdersQuery, IReadOnlyList<SalesOrderDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSalesOrdersQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSalesOrders").RequirePermission(SellingPermissions.OrdersRead);
        po.MapGet("/credit-check", async (Guid companyId, Guid customerId, decimal netAmount, IQueryHandler<SalesOrderCreditQuery, CreditCheck> h, CancellationToken ct) =>
                (await h.Handle(new SalesOrderCreditQuery(companyId, customerId, netAmount), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SalesOrderCreditCheck").RequirePermission(SellingPermissions.OrdersRead);
        po.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetSalesOrderQuery, SalesOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new GetSalesOrderQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSalesOrder").RequirePermission(SellingPermissions.OrdersRead);
        po.MapPost("/", async (CreateSalesOrderCommand command, ICommandHandler<CreateSalesOrderCommand, SalesOrderDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSalesOrder").RequirePermission(SellingPermissions.OrdersCreate);
        po.MapPut("/{id:guid}", async (Guid id, CreateSalesOrderCommand body, ICommandHandler<UpdateSalesOrderCommand, SalesOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateSalesOrderCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSalesOrder").RequirePermission(SellingPermissions.OrdersCreate);
        po.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteSalesOrderCommand, SalesOrderDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteSalesOrderCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSalesOrder").RequirePermission(SellingPermissions.OrdersCreate);
        foreach (var action in Enum.GetValues<SalesOrderAction>())
        {
            po.MapPost($"/{{id:guid}}/{action.ToString().ToLowerInvariant()}", async (Guid id, ICommandHandler<SalesOrderActionCommand, SalesOrderDto> h, CancellationToken ct) =>
                    (await h.Handle(new SalesOrderActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{action}SalesOrder").RequirePermission(action == SalesOrderAction.Cancel ? SellingPermissions.OrdersCancel : SellingPermissions.OrdersSubmit);
        }

        // Quotations (pro-forma invoices): sent, accepted into a sales order at the quoted net prices, or lost.
        var qt = endpoints.MapGroup("/api/selling/quotations").WithTags("Selling");
        qt.MapGet("/", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListQuotationsQuery, IReadOnlyList<SalesQuotationDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListQuotationsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListQuotations").RequirePermission(SellingPermissions.QuotationsRead);
        qt.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetQuotationQuery, SalesQuotationDto> h, CancellationToken ct) =>
                (await h.Handle(new GetQuotationQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetQuotation").RequirePermission(SellingPermissions.QuotationsRead);
        qt.MapPost("/", async (CreateQuotationCommand command, ICommandHandler<CreateQuotationCommand, SalesQuotationDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateQuotation").RequirePermission(SellingPermissions.QuotationsCreate);
        qt.MapPut("/{id:guid}", async (Guid id, ReviseQuotationBody b, ICommandHandler<ReviseQuotationCommand, SalesQuotationDto> h, CancellationToken ct) =>
                (await h.Handle(new ReviseQuotationCommand(id, b.ValidUntil, b.Lines ?? [], b.DeliveryTerms, b.PaymentTerms, b.Remark, b.TenderReference, b.TenderClosingDate,
                    b.ProductLine, b.BidBondRequired), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReviseQuotation").RequirePermission(SellingPermissions.QuotationsEdit);
        qt.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteQuotationCommand, SalesQuotationDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteQuotationCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteQuotation").RequirePermission(SellingPermissions.QuotationsCreate);
        qt.MapPost("/{id:guid}/{action:regex(^(approve|reject)$)}", async (Guid id, string action, DecisionBody body, ICommandHandler<DecideQuotationMarginCommand, SalesQuotationDto> h,
                CancellationToken ct) =>
                (await h.Handle(new DecideQuotationMarginCommand(id, action == "approve", body.Comment), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DecideQuotationMargin").RequirePermission(SellingPermissions.MarginsApprove);
        qt.MapPost("/{id:guid}/{action:regex(^(send|cancel|request-approval)$)}", async (Guid id, string action, ICommandHandler<QuotationActionCommand, SalesQuotationDto> h, CancellationToken ct) =>
                (await h.Handle(new QuotationActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
            .WithName("QuotationAction").RequirePermissionByAction(SellingPermissions.QuotationsEdit, ("cancel", SellingPermissions.QuotationsCancel));
        qt.MapPost("/{id:guid}/lost", async (Guid id, LostBody body, ICommandHandler<MarkQuotationLostCommand, SalesQuotationDto> h, CancellationToken ct) =>
                (await h.Handle(new MarkQuotationLostCommand(id, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MarkQuotationLost").RequirePermission(SellingPermissions.QuotationsEdit);
        qt.MapPost("/{id:guid}/accept", async (Guid id, AcceptBody body, ICommandHandler<AcceptQuotationCommand, SalesQuotationDto> h, CancellationToken ct) =>
                (await h.Handle(new AcceptQuotationCommand(id, body.CustomerId, body.DeliveryDate), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AcceptQuotation").RequirePermission(SellingPermissions.OrdersCreate);

        // Live stock while pricing; the company's minimum margins; bid bonds and performance guarantees.
        endpoints.MapGet("/api/selling/availability", async (Guid companyId, string? itemIds, IQueryHandler<AvailabilityQuery, IReadOnlyList<AvailabilityDto>> h, CancellationToken ct) =>
                (await h.Handle(new AvailabilityQuery(companyId, (itemIds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList()), ct).ConfigureAwait(false)).ToHttp())
            .WithTags("Selling").WithName("SalesAvailability").RequirePermission(SellingPermissions.QuotationsRead);
        var mp = endpoints.MapGroup("/api/selling/margin-policy").WithTags("Selling");
        mp.MapGet("/", async (Guid companyId, IQueryHandler<GetMarginPolicyQuery, MarginPolicyDto> h, CancellationToken ct) =>
                (await h.Handle(new GetMarginPolicyQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetMarginPolicy").RequirePermission(SellingPermissions.QuotationsRead);
        mp.MapPut("/", async (SetMarginPolicyCommand command, ICommandHandler<SetMarginPolicyCommand, MarginPolicyDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetMarginPolicy").RequirePermission(SellingPermissions.MarginsEdit);
        var bg = endpoints.MapGroup("/api/selling/guarantees").WithTags("Selling");
        bg.MapGet("/", async (Guid companyId, IQueryHandler<ListGuaranteesQuery, IReadOnlyList<SalesGuaranteeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListGuaranteesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSalesGuarantees").RequirePermission(SellingPermissions.GuaranteesRead);
        bg.MapPost("/", async (CreateGuaranteeCommand command, ICommandHandler<CreateGuaranteeCommand, SalesGuaranteeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSalesGuarantee").RequirePermission(SellingPermissions.GuaranteesCreate);
        bg.MapPost("/{id:guid}/{action:regex(^(extend|return|forfeit|cancel)$)}", async (Guid id, string action, GuaranteeActionBody body,
                ICommandHandler<GuaranteeActionCommand, SalesGuaranteeDto> h, CancellationToken ct) =>
                (await h.Handle(new GuaranteeActionCommand(id, action, body.Date, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SalesGuaranteeAction").RequirePermission(SellingPermissions.GuaranteesEdit);

        endpoints.MapGet("/api/selling/analysis", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<SalesAnalysisQuery, SalesAnalysisDto> h, CancellationToken ct) =>
                (await h.Handle(new SalesAnalysisQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithTags("Selling").WithName("SalesAnalysis").RequirePermission(SellingPermissions.OrdersRead);

        // Price lists: the default list and others (agents, wholesale), prices by quantity and date, customers on each; the lookup orders and quotations use.
        var pl = endpoints.MapGroup("/api/selling/price-lists").WithTags("Selling");
        pl.MapGet("/", async (Guid companyId, IQueryHandler<ListPriceListsQuery, IReadOnlyList<PriceListDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListPriceListsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListPriceLists").RequirePermission(SellingPermissions.PricesRead);
        pl.MapPost("/", async (CreatePriceListCommand command, ICommandHandler<CreatePriceListCommand, PriceListDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreatePriceList").RequirePermission(SellingPermissions.PricesCreate);
        pl.MapPut("/{id:guid}", async (Guid id, PriceListBody b, ICommandHandler<ChangePriceListCommand, PriceListDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangePriceListCommand(id, b.Name ?? string.Empty, b.IsDefault, b.IsActive), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangePriceList").RequirePermission(SellingPermissions.PricesEdit);
        pl.MapPut("/{id:guid}/prices", async (Guid id, IReadOnlyList<PriceRuleDto> rules, ICommandHandler<SetPricesCommand, PriceListDto> h, CancellationToken ct) =>
                (await h.Handle(new SetPricesCommand(id, rules), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetPrices").RequirePermission(SellingPermissions.PricesEdit);
        pl.MapPut("/{id:guid}/customers", async (Guid id, IReadOnlyList<Guid> customerIds, ICommandHandler<SetPriceListCustomersCommand, PriceListDto> h, CancellationToken ct) =>
                (await h.Handle(new SetPriceListCustomersCommand(id, customerIds), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetPriceListCustomers").RequirePermission(SellingPermissions.PricesEdit);
        endpoints.MapPost("/api/selling/prices", async (PriceLookupBody b, IQueryHandler<ItemPricesQuery, IReadOnlyList<ItemPriceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ItemPricesQuery(b.CompanyId, b.CustomerId, (b.Items ?? []).Select(i => (i.ItemId, i.Qty)).ToList(), b.On), ct).ConfigureAwait(false)).ToHttp())
            .WithTags("Selling").WithName("ItemPrices").RequirePermission(SellingPermissions.OrdersRead);
    }
}

public sealed record PriceListBody(string? Name, bool IsDefault, bool IsActive);

public sealed record PriceLookupItem(Guid ItemId, decimal Qty);

public sealed record PriceLookupBody(Guid CompanyId, Guid? CustomerId, IReadOnlyList<PriceLookupItem>? Items, DateOnly? On);

public sealed record LostBody(string? Reason);

public sealed record AcceptBody(Guid? CustomerId, DateOnly? DeliveryDate);

public sealed record DecisionBody(string? Comment);

public sealed record GuaranteeActionBody(DateOnly? Date, string? Remark);

public sealed record ReviseQuotationBody(DateOnly? ValidUntil, IReadOnlyList<QuotationLineInput>? Lines, string? DeliveryTerms, string? PaymentTerms, string? Remark,
    string? TenderReference, DateOnly? TenderClosingDate, string? ProductLine, decimal? BidBondRequired);
