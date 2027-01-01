using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Accounting.Infrastructure.Persistence;
using Gebeta.Accounting.Presentation;
using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Gebeta.Payroll.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Accounting.Infrastructure;

/// <summary>
/// Accounting (docs/modules/accounting.md): chart of accounts, journal entries, append-only general ledger
/// and trial balance. Runs on Core alone; with Payroll installed, every submitted salary slip arrives over
/// RabbitMQ and becomes a payroll journal (and a cancelled slip reverses it).
/// </summary>
public sealed class AccountingModule : IErpModule
{
    public const string Id = "accounting";

    public ModuleInfo Info { get; } = new(Id, "Accounting", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["payroll", "hr", "cash", "stock", "buying", "selling", "manufacturing"];
    public IReadOnlyList<Type> PermissionNames => [typeof(AccountingPermissions), typeof(InvoicingPermissions), typeof(BankingPermissions), typeof(BudgetPermissions), typeof(RecurringPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<AccountingDbContext>((sp, options) => AccountingDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<AccountingDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, Persistence.AccountingRecordPermissions>(); // which permission guards a record, for its attachments
        services.AddScoped<IRelatedDocuments, Persistence.AccountingRelatedDocuments>(); // links in /api/documents/{id}/related
        services.AddScoped<IAlertCondition, Persistence.OverdueSalesInvoicesCondition>(); // saved conditions for alert rules
        services.AddScoped<IAlertCondition, Persistence.OverduePurchaseInvoicesCondition>();
        services.AddScoped<IAlertCondition, Persistence.RecurringDueCondition>();
        services.AddScoped<IAccountingUnitOfWork>(sp => sp.GetRequiredService<AccountingDbContext>());
        services.AddScoped<IAccountingNumbers, AccountingNumbers>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IJournalRepository, JournalRepository>();
        services.AddScoped<IModuleMigrator, AccountingMigrator>();
        services.AddScoped<ChartSetup>();
        services.AddScoped<ModuleJournalPoster>();
        services.AddScoped<ICustomerExposureSource, Persistence.UnpaidInvoicesExposure>(); // unpaid sales invoices count against the credit limit
        context.Capabilities.Provide<Gebeta.Buying.Contracts.IPurchaseBillingLookup, AccountingPurchaseBilling>()
            .Provide<Gebeta.Buying.Contracts.IPurchaseBillLookup, AccountingPurchaseBills>()
            .Provide<Gebeta.Selling.Contracts.ISalesBillingLookup, AccountingSalesBilling>()
            .Provide<Gebeta.Restaurant.Contracts.IRestaurantLedger, AccountingRestaurantLedger>()
            .Provide<Gebeta.Sugar.Contracts.ISugarLedger, AccountingSugarLedger>()
            .Provide<Gebeta.Microfinance.Contracts.IMicrofinanceLedger, AccountingMicrofinanceLedger>()
            .Provide<Gebeta.Selling.Contracts.ISalesVatRate, AccountingSalesVatRate>()
            .UseWithFallback<Gebeta.Buying.Contracts.IPurchaseOrderLookup, NoPurchaseOrders>();
        services.AddScoped<IPurchaseOrders, PurchaseOrdersFromBuying>();
        services.AddScoped<InvoiceMatcher>();
        services.AddScoped<IQueryHandler<GetInvoiceMatchQuery, InvoiceMatchDto>>(sp => sp.GetRequiredService<InvoiceMatcher>());
        var accountingOptions = new AccountingOptions();
        context.Configuration.GetSection(AccountingOptions.Section).Bind(accountingOptions);
        services.AddSingleton(accountingOptions);
        services.AddScoped<Gebeta.Accounting.Domain.Invoicing.IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<InvoicingHandler>();
        services.AddScoped<Gebeta.Accounting.Domain.Invoicing.ICustomerAdvanceRepository, CustomerAdvanceRepository>();
        services.AddScoped<AdvanceHandler>();
        services.AddScoped<ICommandHandler<ReceiveAdvanceCommand, CustomerAdvanceDto>>(sp => sp.GetRequiredService<AdvanceHandler>());
        services.AddScoped<ICommandHandler<ApplyAdvanceCommand, CustomerAdvanceDto>>(sp => sp.GetRequiredService<AdvanceHandler>());
        services.AddScoped<ICommandHandler<CancelAdvanceCommand, CustomerAdvanceDto>>(sp => sp.GetRequiredService<AdvanceHandler>());
        services.AddScoped<IQueryHandler<ListAdvancesQuery, IReadOnlyList<CustomerAdvanceDto>>>(sp => sp.GetRequiredService<AdvanceHandler>());
        // HR's employee advances, when HR is installed: supplier invoices an employee paid with their advance are paid from 1400.
        context.Capabilities.UseWithFallback<Gebeta.Hr.Contracts.IEmployeeAdvanceLookup, NoEmployeeAdvances>();
        services.AddScoped<IEmployeeAdvances, AccountingEmployeeAdvances>();
        services.AddScoped<Gebeta.Accounting.Domain.Invoicing.IVatClosingRepository, VatClosingRepository>();
        services.AddScoped<VatClosingHandler>();
        services.AddScoped<IQueryHandler<PreviewVatClosingQuery, VatClosingDto>>(sp => sp.GetRequiredService<VatClosingHandler>());
        services.AddScoped<ICommandHandler<CloseVatCommand, VatClosingDto>>(sp => sp.GetRequiredService<VatClosingHandler>());
        services.AddScoped<ICommandHandler<PayVatCommand, VatClosingDto>>(sp => sp.GetRequiredService<VatClosingHandler>());
        services.AddScoped<ICommandHandler<CancelVatClosingCommand, VatClosingDto>>(sp => sp.GetRequiredService<VatClosingHandler>());
        services.AddScoped<IQueryHandler<ListVatClosingsQuery, IReadOnlyList<VatClosingDto>>>(sp => sp.GetRequiredService<VatClosingHandler>());
        services.AddScoped<IQueryHandler<GetVatClosingQuery, VatClosingDto>>(sp => sp.GetRequiredService<VatClosingHandler>());
        services.AddScoped<Gebeta.Accounting.Domain.Budgets.IBudgetRepository, BudgetRepository>();
        services.AddScoped<BudgetHandler>();
        services.AddScoped<ICommandHandler<CreateBudgetCommand, BudgetDto>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<ICommandHandler<SetBudgetLinesCommand, BudgetDto>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<ICommandHandler<ApproveBudgetCommand, BudgetDto>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<ICommandHandler<ReopenBudgetCommand, BudgetDto>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<ICommandHandler<DeleteBudgetCommand, BudgetDto>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<IQueryHandler<GetBudgetQuery, BudgetDto>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<IQueryHandler<ListBudgetsQuery, IReadOnlyList<BudgetDto>>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<IQueryHandler<BudgetReportQuery, BudgetReportDto>>(sp => sp.GetRequiredService<BudgetHandler>());
        services.AddScoped<Gebeta.Accounting.Domain.Recurring.IRecurringDocumentRepository, RecurringDocumentRepository>();
        services.AddScoped<RecurringHandler>();
        services.AddScoped<ICommandHandler<CreateRecurringCommand, RecurringDocumentDto>>(sp => sp.GetRequiredService<RecurringHandler>());
        services.AddScoped<ICommandHandler<UpdateRecurringCommand, RecurringDocumentDto>>(sp => sp.GetRequiredService<RecurringHandler>());
        services.AddScoped<ICommandHandler<SetRecurringActiveCommand, RecurringDocumentDto>>(sp => sp.GetRequiredService<RecurringHandler>());
        services.AddScoped<ICommandHandler<DeleteRecurringCommand, RecurringDocumentDto>>(sp => sp.GetRequiredService<RecurringHandler>());
        services.AddScoped<IQueryHandler<ListRecurringQuery, IReadOnlyList<RecurringDocumentDto>>>(sp => sp.GetRequiredService<RecurringHandler>());
        services.AddScoped<IQueryHandler<GetRecurringQuery, RecurringDocumentDto>>(sp => sp.GetRequiredService<RecurringHandler>());
        services.AddScoped<ICommandHandler<GenerateRecurringCommand, RecurringRunDto>>(sp => sp.GetRequiredService<RecurringHandler>());
        services.AddScoped<IPeriodClosingRepository, PeriodClosingRepository>();
        services.AddScoped<PeriodsAndReportsHandler>();
        services.AddScoped<OpeningAndYearEndHandler>();
        services.AddScoped<Gebeta.Accounting.Domain.Banking.IBankRepository, BankRepository>();
        services.AddScoped<BankingHandler>();
        services.AddScoped<IQueryHandler<ListBankAccountsQuery, IReadOnlyList<BankAccountDto>>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<ICommandHandler<CreateBankAccountCommand, BankAccountDto>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<ICommandHandler<ImportStatementCommand, ImportResultDto>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<IQueryHandler<ReconciliationQuery, ReconciliationDto>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<ICommandHandler<MatchStatementLineCommand, ReconciliationDto>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<ICommandHandler<UnmatchStatementLineCommand, int>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<IQueryHandler<BankUnmatchLogQuery, IReadOnlyList<BankUnmatchLogDto>>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<ICommandHandler<AutoMatchCommand, int>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<ICommandHandler<PostStatementLineCommand, JournalEntryDto>>(sp => sp.GetRequiredService<BankingHandler>());
        services.AddScoped<ICommandHandler<PostOpeningBalancesCommand, JournalEntryDto>>(sp => sp.GetRequiredService<OpeningAndYearEndHandler>());
        services.AddScoped<ICommandHandler<CloseYearCommand, JournalEntryDto>>(sp => sp.GetRequiredService<OpeningAndYearEndHandler>());
        services.AddScoped<ICommandHandler<ClosePeriodCommand, PeriodClosingDto>>(sp => sp.GetRequiredService<PeriodsAndReportsHandler>());
        services.AddScoped<ICommandHandler<ReopenPeriodCommand, PeriodClosingDto>>(sp => sp.GetRequiredService<PeriodsAndReportsHandler>());
        services.AddScoped<IQueryHandler<ListPeriodClosingsQuery, PeriodClosingsDto>>(sp => sp.GetRequiredService<PeriodsAndReportsHandler>());
        services.AddScoped<IQueryHandler<ProfitAndLossQuery, ProfitAndLossDto>>(sp => sp.GetRequiredService<PeriodsAndReportsHandler>());
        services.AddScoped<ComparativeReportsHandler>();
        services.AddScoped<IQueryHandler<PartyStatementQuery, PartyStatementDto>, PartyStatementHandler>();
        services.AddScoped<IQueryHandler<ComparativeProfitAndLossQuery, ComparativeReportDto>>(sp => sp.GetRequiredService<ComparativeReportsHandler>());
        services.AddScoped<IQueryHandler<ComparativeBalanceSheetQuery, ComparativeReportDto>>(sp => sp.GetRequiredService<ComparativeReportsHandler>());
        services.AddScoped<IQueryHandler<BalanceSheetQuery, BalanceSheetDto>>(sp => sp.GetRequiredService<PeriodsAndReportsHandler>());
        services.AddScoped<IQueryHandler<GeneralLedgerQuery, GeneralLedgerDto>>(sp => sp.GetRequiredService<PeriodsAndReportsHandler>());
        services.AddScoped<ICommandHandler<CreateInvoiceCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<UpdateInvoiceCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<DeleteInvoiceCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<PreviewInvoiceTotalsQuery, InvoiceTotalsDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<SetSupplierInvoiceNumberCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<SetVoucherSellerCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<SubmitInvoiceCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<CancelInvoiceCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<GetInvoiceQuery, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<ListInvoicesQuery, IReadOnlyList<InvoiceDto>>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<CreatePaymentCommand, PaymentDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<VatReportQuery, VatReportDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<WithholdingReportQuery, WithholdingReportDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<TurnoverTaxReportQuery, TurnoverTaxReportDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<CreateReturnCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<CreateOpeningInvoiceCommand, InvoiceDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<ListInvoicePaymentsQuery, IReadOnlyList<PaymentDto>>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<GetPaymentQuery, PaymentDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<CancelPaymentCommand, PaymentDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<AgeingReportQuery, AgeingReportDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<PaymentProposalQuery, PaymentProposalDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<ICommandHandler<PayProposalCommand, PaymentRunDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddScoped<IQueryHandler<GetWithholdingReceiptQuery, WithholdingReceiptDto>>(sp => sp.GetRequiredService<InvoicingHandler>());
        services.AddOutboxDispatcher<AccountingDbContext>(Id, AccountingDbContext.SchemaName);

        // Events from other modules (received only when those modules are installed).
        services.AddIntegrationEventConsumer<CompanyCreated, CompanyCreatedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<SalarySlipSubmitted, SalarySlipSubmittedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<SalarySlipCancelled, SalarySlipCancelledConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Cash.Contracts.JournalRequested, CashJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Stock.Contracts.StockJournalRequested, StockJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Stock.Contracts.StockEntryCancelled, StockEntryCancelledConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Stock.Contracts.StockJournalAdjusted, StockJournalAdjustedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Manufacturing.Contracts.ManufacturingJournalRequested, ManufacturingJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Assets.Contracts.AssetJournalRequested, AssetJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Assets.Contracts.AssetJournalCancelled, AssetJournalCancelledConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Hr.Contracts.HrJournalRequested, HrJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Buying.Contracts.BuyingJournalRequested, BuyingJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Buying.Contracts.BuyingJournalCancelled, BuyingJournalCancelledConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Hr.Contracts.HrJournalCancelled, HrJournalCancelledConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Fleet.Contracts.FleetJournalRequested, FleetJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Fleet.Contracts.FleetJournalCancelled, FleetJournalCancelledConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Microfinance.Contracts.MicrofinanceJournalRequested, MicrofinanceJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Microfinance.Contracts.MicrofinanceJournalCancelled, MicrofinanceJournalCancelledConsumer, AccountingDbContext>(Id);

        services.AddIntegrationEventConsumer<Gebeta.Restaurant.Contracts.RestaurantShiftClosed, RestaurantShiftClosedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Sugar.Contracts.SugarJournalRequested, SugarJournalRequestedConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Sugar.Contracts.SugarJournalCancelled, SugarJournalCancelledConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Sugar.Contracts.SugarSaleMade, SugarSaleMadeConsumer, AccountingDbContext>(Id);
        services.AddIntegrationEventConsumer<Gebeta.Sugar.Contracts.SugarSaleCancelled, SugarSaleCancelledConsumer, AccountingDbContext>(Id);

        services.AddScoped<JournalHandler>();
        services.AddScoped<IQueryHandler<ListAccountsQuery, IReadOnlyList<AccountDto>>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<ICommandHandler<SetUpChartCommand, IReadOnlyList<AccountDto>>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<ICommandHandler<CreateAccountCommand, AccountDto>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<ICommandHandler<CreateJournalCommand, JournalEntryDto>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<ICommandHandler<UpdateJournalCommand, JournalEntryDto>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<ICommandHandler<DeleteJournalCommand, JournalEntryDto>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<ICommandHandler<SubmitJournalCommand, JournalEntryDto>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<ICommandHandler<CancelJournalCommand, JournalEntryDto>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<IQueryHandler<GetJournalQuery, JournalEntryDto>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<IQueryHandler<ListJournalsQuery, IReadOnlyList<JournalEntryDto>>>(sp => sp.GetRequiredService<JournalHandler>());
        services.AddScoped<IQueryHandler<TrialBalanceQuery, TrialBalanceDto>>(sp => sp.GetRequiredService<JournalHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => AccountingEndpoints.Map(endpoints);
}

/// <summary>Asks the employee-advances capability (HR when installed, otherwise none).</summary>
internal sealed class AccountingEmployeeAdvances([FromKeyedServices(AccountingModule.Id)] Gebeta.Hr.Contracts.IEmployeeAdvanceLookup lookup) : IEmployeeAdvances
{
    public Task<Gebeta.Hr.Contracts.EmployeeAdvanceInfo?> GetAsync(Guid advanceId, CancellationToken cancellationToken) => lookup.GetAsync(advanceId, cancellationToken);
}

/// <summary>Without HR there are no employee advances.</summary>
internal sealed class NoEmployeeAdvances : Gebeta.Hr.Contracts.IEmployeeAdvanceLookup
{
    public Task<Gebeta.Hr.Contracts.EmployeeAdvanceInfo?> GetAsync(Guid advanceId, CancellationToken cancellationToken) =>
        Task.FromResult<Gebeta.Hr.Contracts.EmployeeAdvanceInfo?>(null);

    public Task<IReadOnlyList<Gebeta.Hr.Contracts.EmployeeAdvanceInfo>> OpenAsync(Guid companyId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Gebeta.Hr.Contracts.EmployeeAdvanceInfo>>([]);
}
