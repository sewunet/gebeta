using Gebeta.Application;
using Gebeta.Selling.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Guarantees;
using Gebeta.Selling.Domain.Margins;
using Gebeta.Selling.Domain.Orders;
using Gebeta.Selling.Domain.Pricing;
using Gebeta.Selling.Domain.Quotations;
using Gebeta.Selling.Infrastructure.Persistence;
using Gebeta.Selling.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Selling.Infrastructure;

/// <summary>
/// Selling: sales orders from customers. Runs on Core alone; with Stock installed it sees the goods delivered against
/// each order, with Accounting the quantities invoiced (capabilities they provide, with empty fallbacks).
/// </summary>
public sealed class SellingModule : IErpModule
{
    public const string Id = "selling";

    public ModuleInfo Info { get; } = new(Id, "Selling", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["stock", "accounting"];
    public IReadOnlyList<Type> PermissionNames => [typeof(SellingPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<SellingDbContext>((sp, options) => SellingDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<SellingDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, Persistence.SellingRecordPermissions>(); // which permission guards a record, for its attachments
        services.AddScoped<IRelatedDocuments, Persistence.SellingRelatedDocuments>(); // links in /api/documents/{id}/related
        services.AddScoped<ICustomerExposureSource, Persistence.UnbilledOrdersExposure>(); // orders not yet billed count against the credit limit
        services.AddScoped<ISellingUnitOfWork>(sp => sp.GetRequiredService<SellingDbContext>());
        services.AddScoped<ISellingNumbers, SellingNumbers>();
        services.AddScoped<ISalesOrderRepository, SalesOrderRepository>();
        services.AddScoped<IModuleMigrator, SellingMigrator>();
        services.AddOutboxDispatcher<SellingDbContext>(Id, SellingDbContext.SchemaName);
        context.Capabilities
            .UseWithFallback<ISalesDeliveryLookup, NoDeliveries>()
            .UseWithFallback<ISalesBillingLookup, NoBilling>()
            .UseWithFallback<ISalesVatRate, NoVat>()
            .UseWithFallback<ISalesStockLookup, NoStock>()
            .UseWithFallback<ISalesItemCosts, NoCosts>()
            .Provide<ISalesReservations, SalesReservations>();
        services.AddScoped<IStockAvailability, StockAvailability>();
        services.AddScoped<SalesReservations>();
        services.AddScoped<IOrderFulfilment, OrderFulfilment>();
        services.AddScoped<IOrderVat, OrderVatRate>();
        services.AddScoped<IQuotationCosts, QuotationCosts>();
        services.AddScoped<IAlertCondition, GuaranteesExpiringCondition>(); // saved condition for alert rules

        services.AddScoped<SalesOrderHandler>();
        services.AddScoped<IQueryHandler<SalesAnalysisQuery, SalesAnalysisDto>, SalesAnalysisHandler>();
        services.AddScoped<IPriceListRepository, PriceListRepository>();
        services.AddScoped<PricingHandler>();
        services.AddScoped<ICommandHandler<CreatePriceListCommand, PriceListDto>>(sp => sp.GetRequiredService<PricingHandler>());
        services.AddScoped<ICommandHandler<ChangePriceListCommand, PriceListDto>>(sp => sp.GetRequiredService<PricingHandler>());
        services.AddScoped<ICommandHandler<SetPricesCommand, PriceListDto>>(sp => sp.GetRequiredService<PricingHandler>());
        services.AddScoped<ICommandHandler<SetPriceListCustomersCommand, PriceListDto>>(sp => sp.GetRequiredService<PricingHandler>());
        services.AddScoped<IQueryHandler<ListPriceListsQuery, IReadOnlyList<PriceListDto>>>(sp => sp.GetRequiredService<PricingHandler>());
        services.AddScoped<IQueryHandler<ItemPricesQuery, IReadOnlyList<ItemPriceDto>>>(sp => sp.GetRequiredService<PricingHandler>());
        services.AddScoped<ISalesQuotationRepository, SalesQuotationRepository>();
        services.AddScoped<QuotationHandler>();
        services.AddScoped<ICommandHandler<CreateQuotationCommand, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<ICommandHandler<QuotationActionCommand, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<ICommandHandler<ReviseQuotationCommand, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<ICommandHandler<DeleteQuotationCommand, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<ICommandHandler<DecideQuotationMarginCommand, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<IMarginPolicyRepository, MarginPolicyRepository>();
        services.AddScoped<MarginPolicyHandler>();
        services.AddScoped<IQueryHandler<GetMarginPolicyQuery, MarginPolicyDto>>(sp => sp.GetRequiredService<MarginPolicyHandler>());
        services.AddScoped<ICommandHandler<SetMarginPolicyCommand, MarginPolicyDto>>(sp => sp.GetRequiredService<MarginPolicyHandler>());
        services.AddScoped<ISalesGuaranteeRepository, SalesGuaranteeRepository>();
        services.AddScoped<GuaranteeHandler>();
        services.AddScoped<IQueryHandler<ListGuaranteesQuery, IReadOnlyList<SalesGuaranteeDto>>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<CreateGuaranteeCommand, SalesGuaranteeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<GuaranteeActionCommand, SalesGuaranteeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<IQueryHandler<AvailabilityQuery, IReadOnlyList<AvailabilityDto>>, AvailabilityHandler>();
        services.AddScoped<ICommandHandler<MarkQuotationLostCommand, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<ICommandHandler<AcceptQuotationCommand, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<IQueryHandler<ListQuotationsQuery, IReadOnlyList<SalesQuotationDto>>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<IQueryHandler<GetQuotationQuery, SalesQuotationDto>>(sp => sp.GetRequiredService<QuotationHandler>());
        services.AddScoped<ICommandHandler<CreateSalesOrderCommand, SalesOrderDto>>(sp => sp.GetRequiredService<SalesOrderHandler>());
        services.AddScoped<ICommandHandler<SalesOrderActionCommand, SalesOrderDto>>(sp => sp.GetRequiredService<SalesOrderHandler>());
        services.AddScoped<ICommandHandler<UpdateSalesOrderCommand, SalesOrderDto>>(sp => sp.GetRequiredService<SalesOrderHandler>());
        services.AddScoped<ICommandHandler<DeleteSalesOrderCommand, SalesOrderDto>>(sp => sp.GetRequiredService<SalesOrderHandler>());
        services.AddScoped<IQueryHandler<GetSalesOrderQuery, SalesOrderDto>>(sp => sp.GetRequiredService<SalesOrderHandler>());
        services.AddScoped<IQueryHandler<ListSalesOrdersQuery, IReadOnlyList<SalesOrderDto>>>(sp => sp.GetRequiredService<SalesOrderHandler>());
        services.AddScoped<IQueryHandler<SalesOrderCreditQuery, CreditCheck>>(sp => sp.GetRequiredService<SalesOrderHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => SellingEndpoints.Map(endpoints);
}
