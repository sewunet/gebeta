using Gebeta.Application;
using Gebeta.Microfinance.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Infrastructure.Persistence;
using Gebeta.Microfinance.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Microfinance.Infrastructure;

/// <summary>
/// Savings and Loans (docs/modules/savings-and-loans.md), for a SACCO's members or an MFI's clients: members, savings accounts with deposits,
/// withdrawals and interest less the tax withheld, fixed-term deposits, loans from application to the last repayment with their schedules (monthly,
/// fortnightly or weekly), penalties, rescheduling, write-off and recoveries, the portfolio at risk and the provision, members' shares and dividends,
/// balances taken on from an old system, and text-message reminders of instalments. Runs on Core alone; with Accounting installed every movement is posted to the general ledger, at the member's branch
/// (<see cref="MicrofinanceJournalRequested"/>).
/// </summary>
public sealed class MicrofinanceModule : IErpModule
{
    public const string Id = "microfinance";

    public ModuleInfo Info { get; } = new(Id, "Savings and Loans", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["accounting"];
    public IReadOnlyList<Type> PermissionNames => [typeof(MicrofinancePermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<MicrofinanceDbContext>((sp, options) =>
            MicrofinanceDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<MicrofinanceDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, MicrofinanceRecordPermissions>(); // which permission guards a member or loan, for its attachments
        services.AddScoped<IMicrofinanceUnitOfWork>(sp => sp.GetRequiredService<MicrofinanceDbContext>());
        services.AddScoped<IMicrofinanceRepository, MicrofinanceRepository>();
        services.AddScoped<IMicrofinanceNumbers, MicrofinanceNumbers>();
        services.AddScoped<IModuleMigrator, MicrofinanceMigrator>();
        services.AddOutboxDispatcher<MicrofinanceDbContext>(Id, MicrofinanceDbContext.SchemaName);

        context.Capabilities.UseWithFallback<IMicrofinanceLedger, NoLedger>();
        services.AddScoped<ILedger, MicrofinanceLedger>();

        var sms = new SmsOptions();
        context.Configuration.GetSection(SmsOptions.Section).Bind(sms);
        services.AddSingleton(sms);
        var reminders = new ReminderOptions();
        context.Configuration.GetSection(ReminderOptions.Section).Bind(reminders);
        services.AddSingleton(reminders);
        services.AddHttpClient(HttpSmsGateway.ClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<ISmsGateway, HttpSmsGateway>();
        services.AddScoped<ReminderRunner>();
        services.AddHostedService<ReminderScheduler>(); // the daily text-message reminders of instalments

        services.AddScoped<MicrofinanceSetupHandler>();
        Expose<MicrofinanceSetupHandler>(services, typeof(SaveMemberCommand), typeof(UpdateMemberCommand), typeof(ExitMemberCommand), typeof(GetMemberQuery),
            typeof(ListMembersQuery), typeof(SaveSavingsProductCommand), typeof(UpdateSavingsProductCommand), typeof(ListSavingsProductsQuery), typeof(SaveLoanProductCommand),
            typeof(UpdateLoanProductCommand), typeof(ListLoanProductsQuery), typeof(GetMicrofinanceSettingsQuery), typeof(SaveMicrofinanceSettingsCommand),
            typeof(SetUpAccountsCommand));

        services.AddScoped<SavingsHandler>();
        Expose<SavingsHandler>(services, typeof(OpenSavingsAccountCommand), typeof(ListSavingsAccountsQuery), typeof(SavingsStatementQuery), typeof(SavingsTransactionCommand),
            typeof(CloseSavingsAccountCommand), typeof(CancelSavingsTransactionCommand), typeof(PayOutFixedDepositCommand), typeof(ListSavingsTransactionsQuery), typeof(PreviewInterestQuery),
            typeof(RunInterestCommand), typeof(CancelInterestRunCommand), typeof(GetInterestRunQuery), typeof(ListInterestRunsQuery));

        services.AddScoped<LoansHandler>();
        Expose<LoansHandler>(services, typeof(ApplyLoanCommand), typeof(UpdateLoanCommand), typeof(DeleteLoanCommand), typeof(AppraiseLoanCommand), typeof(LoanEligibilityQuery), typeof(PreviewAppraisalQuery),
            typeof(ApproveLoanCommand), typeof(RejectLoanCommand), typeof(RecordLoanAgreementCommand), typeof(DisburseLoanCommand),
            typeof(CancelLoanCommand), typeof(RepayLoanCommand), typeof(CancelRepaymentCommand), typeof(WriteOffLoanCommand), typeof(GetLoanQuery), typeof(ListLoansQuery),
            typeof(ListRepaymentsQuery));

        services.AddScoped<LoanServicingHandler>();
        Expose<LoanServicingHandler>(services, typeof(RescheduleLoanCommand), typeof(RecoverLoanCommand), typeof(CancelRecoveryCommand), typeof(ListRecoveriesQuery));

        services.AddScoped<TakeOnHandler>();
        Expose<TakeOnHandler>(services, typeof(TakeOnLoanCommand), typeof(TakeOnSavingsCommand), typeof(CancelSavingsTakeOnCommand));

        services.AddScoped<SharesHandler>();
        Expose<SharesHandler>(services, typeof(ShareTransactionCommand), typeof(TakeOnSharesCommand), typeof(CancelShareTransactionCommand), typeof(ListShareTransactionsQuery),
            typeof(SharesQuery), typeof(PreviewDividendQuery), typeof(RunDividendCommand), typeof(CancelDividendRunCommand), typeof(ListDividendRunsQuery),
            typeof(GetDividendRunQuery));

        services.AddScoped<RemindersHandler>();
        services.AddScoped<CollectionsHandler>();
        Expose<CollectionsHandler>(services, typeof(RecordFollowUpCommand), typeof(UpdateFollowUpCommand), typeof(DeleteFollowUpCommand), typeof(ListFollowUpsQuery),
            typeof(CollectionsQuery));
        Expose<RemindersHandler>(services, typeof(SendRemindersCommand), typeof(ListSmsMessagesQuery));

        services.AddScoped<PortfolioHandler>();
        Expose<PortfolioHandler>(services, typeof(PortfolioQuery), typeof(DueQuery), typeof(RunProvisionCommand), typeof(CancelProvisionCommand), typeof(ListProvisionRunsQuery));
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => MicrofinanceEndpoints.Map(endpoints);

    /// <summary>Registers the handler for each command and query it answers, as <c>ICommandHandler&lt;C, R&gt;</c> or <c>IQueryHandler&lt;Q, R&gt;</c>.</summary>
    private static void Expose<THandler>(IServiceCollection services, params Type[] messages)
        where THandler : notnull
    {
        var handlerInterfaces = typeof(THandler).GetInterfaces().Where(i => i.IsGenericType).ToList();
        foreach (var message in messages)
        {
            var contract = handlerInterfaces.Single(i => i.GetGenericArguments()[0] == message
                && (i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) || i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)));
            services.AddScoped(contract, sp => sp.GetRequiredService<THandler>());
        }
    }
}

/// <summary>Asks the capability: Accounting when installed, otherwise <see cref="NoLedger"/>.</summary>
internal sealed class MicrofinanceLedger([FromKeyedServices(MicrofinanceModule.Id)] IMicrofinanceLedger ledger) : ILedger
{
    public Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        ledger.UnknownAccountAsync(companyId, codes, cancellationToken);

    public Task<IReadOnlyList<string>> AddAccountsAsync(Guid companyId, IReadOnlyList<MicrofinanceAccount> accounts, CancellationToken cancellationToken) =>
        ledger.AddAccountsAsync(companyId, accounts, cancellationToken);
}

/// <summary>Without Accounting the account codes are only noted.</summary>
internal sealed class NoLedger : IMicrofinanceLedger
{
    public Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public Task<IReadOnlyList<string>> AddAccountsAsync(Guid companyId, IReadOnlyList<MicrofinanceAccount> accounts, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([]);
}
