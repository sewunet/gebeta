using Gebeta.Application;
using Gebeta.Buying.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Agreements;
using Gebeta.Buying.Domain.Orders;
using Gebeta.Buying.Domain.Quotations;
using Gebeta.Buying.Infrastructure.Persistence;
using Gebeta.Buying.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Buying.Infrastructure;

/// <summary>
/// Buying: purchase orders to suppliers. Runs on Core alone; with Stock installed it sees the goods received against
/// each order, with Accounting the quantities billed (capabilities they provide, with empty fallbacks).
/// </summary>
public sealed class BuyingModule : IErpModule
{
    public const string Id = "buying";

    public ModuleInfo Info { get; } = new(Id, "Buying", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["stock", "accounting"];
    public IReadOnlyList<Type> PermissionNames => [typeof(BuyingPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<BuyingDbContext>((sp, options) => BuyingDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<BuyingDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, Persistence.BuyingRecordPermissions>(); // which permission guards a record, for its attachments
        services.AddScoped<IRelatedDocuments, Persistence.BuyingRelatedDocuments>(); // links in /api/documents/{id}/related
        services.AddScoped<IAlertCondition, Persistence.AgreementsExpiringCondition>(); // saved conditions for alert rules
        services.AddScoped<IAlertCondition, Persistence.AgreementsNearlyExhaustedCondition>();
        services.AddScoped<IBuyingUnitOfWork>(sp => sp.GetRequiredService<BuyingDbContext>());
        services.AddScoped<IBuyingNumbers, BuyingNumbers>();
        services.AddScoped<IPurchaseOrderRepository, PurchaseOrderRepository>();
        services.AddScoped<IBlanketAgreementRepository, BlanketAgreementRepository>();
        services.AddScoped<IModuleMigrator, BuyingMigrator>();
        services.AddOutboxDispatcher<BuyingDbContext>(Id, BuyingDbContext.SchemaName);
        context.Capabilities
            .UseWithFallback<IPurchaseReceiptLookup, NoReceipts>()
            .UseWithFallback<IPurchaseBillingLookup, NoBilling>()
            .UseWithFallback<IPurchaseBillLookup, NoBills>()
            .UseWithFallback<IMaterialRequestLookup, NoMaterialRequests>()
            .Provide<IMaterialRequestOrders, Persistence.PurchaseOrdersForRequests>()
            .Provide<IPurchaseOrderLookup, Persistence.PurchaseOrderLookup>();
        services.AddScoped<IOrderFulfilment, OrderFulfilment>();
        services.AddScoped<IMaterialRequests, Persistence.MaterialRequestsFromStock>();

        services.AddScoped<PurchaseOrderHandler>();
        services.AddScoped<ICommandHandler<DecidePurchaseOrderCommand, PurchaseOrderDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<IQueryHandler<GetApprovalPolicyQuery, ApprovalPolicyDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<ICommandHandler<SetApprovalPolicyCommand, ApprovalPolicyDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<IQueryHandler<PurchaseAnalysisQuery, PurchaseAnalysisDto>, PurchaseAnalysisHandler>();
        services.AddScoped<IRfqRepository, RfqRepository>();
        services.AddScoped<RfqHandler>();
        services.AddScoped<ICommandHandler<CreateRfqCommand, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<ICommandHandler<RfqActionCommand, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<ICommandHandler<UpdateRfqCommand, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<ICommandHandler<DeleteRfqCommand, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<ICommandHandler<InviteSupplierCommand, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<ICommandHandler<RecordQuotationCommand, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<ICommandHandler<AwardRfqCommand, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<IQueryHandler<ListRfqsQuery, IReadOnlyList<RfqDto>>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<IQueryHandler<GetRfqQuery, RfqDto>>(sp => sp.GetRequiredService<RfqHandler>());
        services.AddScoped<ICommandHandler<CreatePurchaseOrderCommand, PurchaseOrderDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<ICommandHandler<PurchaseOrderActionCommand, PurchaseOrderDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<ICommandHandler<UpdatePurchaseOrderCommand, PurchaseOrderDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<ICommandHandler<DeletePurchaseOrderCommand, PurchaseOrderDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<IQueryHandler<GetPurchaseOrderQuery, PurchaseOrderDto>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());
        services.AddScoped<IQueryHandler<ListPurchaseOrdersQuery, IReadOnlyList<PurchaseOrderDto>>>(sp => sp.GetRequiredService<PurchaseOrderHandler>());

        services.AddScoped<Gebeta.Buying.Domain.Imports.ILetterOfCreditRepository, LetterOfCreditRepository>();
        services.AddScoped<LetterOfCreditHandler>();
        services.AddScoped<ICommandHandler<OpenLetterOfCreditCommand, LetterOfCreditDto>>(sp => sp.GetRequiredService<LetterOfCreditHandler>());
        services.AddScoped<IQueryHandler<ListLettersOfCreditQuery, IReadOnlyList<LetterOfCreditDto>>>(sp => sp.GetRequiredService<LetterOfCreditHandler>());
        services.AddScoped<IQueryHandler<GetLetterOfCreditQuery, LetterOfCreditDto>>(sp => sp.GetRequiredService<LetterOfCreditHandler>());
        services.AddScoped<ICommandHandler<AddLcCostCommand, LetterOfCreditDto>>(sp => sp.GetRequiredService<LetterOfCreditHandler>());
        services.AddScoped<ICommandHandler<RemoveLcCostCommand, LetterOfCreditDto>>(sp => sp.GetRequiredService<LetterOfCreditHandler>());
        services.AddScoped<ICommandHandler<CloseLetterOfCreditCommand, LetterOfCreditDto>>(sp => sp.GetRequiredService<LetterOfCreditHandler>());
        services.AddScoped<ICommandHandler<CancelLetterOfCreditCommand, LetterOfCreditDto>>(sp => sp.GetRequiredService<LetterOfCreditHandler>());

        services.AddScoped<Gebeta.Buying.Domain.Tenders.ITenderRepository, TenderRepository>();
        services.AddScoped<Gebeta.Buying.Domain.Transport.ITransportRepository, TransportRepository>();
        services.AddScoped<TransportHandler>();
        services.AddScoped<ICommandHandler<CreateTransportOrderCommand, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ICommandHandler<UpdateTransportOrderCommand, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ICommandHandler<DeleteTransportOrderCommand, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ICommandHandler<TransportActionCommand, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ICommandHandler<ChangeDestinationCommand, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ICommandHandler<DeliverTransportCommand, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ICommandHandler<RecordTransportBillCommand, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<IQueryHandler<GetTransportOrderQuery, TransportOrderDto>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<IQueryHandler<ListTransportOrdersQuery, IReadOnlyList<TransportOrderDto>>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<IQueryHandler<ListRoutesQuery, IReadOnlyList<RouteDistanceDto>>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ICommandHandler<SetRouteCommand, IReadOnlyList<RouteDistanceDto>>>(sp => sp.GetRequiredService<TransportHandler>());
        services.AddScoped<ITransportBills, Persistence.TransportBillsFromAccounting>();
        services.AddScoped<Gebeta.Buying.Domain.Tenders.ISpecificationTemplateRepository, SpecificationTemplateRepository>();
        services.AddScoped<SpecificationTemplateHandler>();
        services.AddScoped<IQueryHandler<ListSpecificationTemplatesQuery, IReadOnlyList<SpecificationTemplateDto>>>(sp => sp.GetRequiredService<SpecificationTemplateHandler>());
        services.AddScoped<ICommandHandler<SetSpecificationTemplateCommand, IReadOnlyList<SpecificationTemplateDto>>>(sp => sp.GetRequiredService<SpecificationTemplateHandler>());
        services.AddScoped<IQueryHandler<TenderCriteriaFromTemplatesQuery, IReadOnlyList<TenderCriterionDto>>>(sp => sp.GetRequiredService<SpecificationTemplateHandler>());
        services.AddScoped<TenderHandler>();
        services.AddScoped<ICommandHandler<CreateTenderCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<ICommandHandler<UpdateTenderCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<ICommandHandler<DeleteTenderCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<IQueryHandler<ListTendersQuery, IReadOnlyList<TenderDto>>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<IQueryHandler<GetTenderQuery, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<ICommandHandler<TenderActionCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<ICommandHandler<AddBidCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<ICommandHandler<ScoreBidCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<ICommandHandler<AwardTenderCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());
        services.AddScoped<ICommandHandler<SellBidDocumentCommand, TenderDto>>(sp => sp.GetRequiredService<TenderHandler>());

        services.AddScoped<BlanketAgreementHandler>();
        services.AddScoped<ICommandHandler<CreateBlanketAgreementCommand, BlanketAgreementDto>>(sp => sp.GetRequiredService<BlanketAgreementHandler>());
        services.AddScoped<ICommandHandler<BlanketAgreementActionCommand, BlanketAgreementDto>>(sp => sp.GetRequiredService<BlanketAgreementHandler>());
        services.AddScoped<ICommandHandler<UpdateBlanketAgreementCommand, BlanketAgreementDto>>(sp => sp.GetRequiredService<BlanketAgreementHandler>());
        services.AddScoped<ICommandHandler<DeleteBlanketAgreementCommand, BlanketAgreementDto>>(sp => sp.GetRequiredService<BlanketAgreementHandler>());
        services.AddScoped<IQueryHandler<GetBlanketAgreementQuery, BlanketAgreementDto>>(sp => sp.GetRequiredService<BlanketAgreementHandler>());
        services.AddScoped<IQueryHandler<ListBlanketAgreementsQuery, IReadOnlyList<BlanketAgreementDto>>>(sp => sp.GetRequiredService<BlanketAgreementHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => BuyingEndpoints.Map(endpoints);
}
