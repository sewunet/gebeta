using Gebeta.Application;
using Gebeta.Microfinance.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Microfinance.Presentation;

public static class MicrofinanceEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var m = endpoints.MapGroup("/api/microfinance").WithTags("Savings and Loans");

        // Members
        m.MapGet("/members", async (Guid companyId, string? search, Guid? branchId, string? status, IQueryHandler<ListMembersQuery, IReadOnlyList<MemberDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListMembersQuery(companyId, search, branchId, status), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMembers").RequirePermission(MicrofinancePermissions.MembersRead);
        m.MapGet("/members/{id:guid}", async (Guid id, IQueryHandler<GetMemberQuery, MemberDto> h, CancellationToken ct) =>
                (await h.Handle(new GetMemberQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetMember").RequirePermission(MicrofinancePermissions.MembersRead);
        m.MapPost("/members", async (SaveMemberCommand command, ICommandHandler<SaveMemberCommand, MemberDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), d => $"/api/microfinance/members/{d.Id}"))
            .WithName("CreateMember").RequirePermission(MicrofinancePermissions.MembersCreate);
        m.MapPut("/members/{id:guid}", async (Guid id, SaveMemberCommand body, ICommandHandler<UpdateMemberCommand, MemberDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateMemberCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateMember").RequirePermission(MicrofinancePermissions.MembersCreate);
        m.MapPost("/members/{id:guid}/exit", async (Guid id, DateBody b, ICommandHandler<ExitMemberCommand, MemberDto> h, CancellationToken ct) =>
                (await h.Handle(new ExitMemberCommand(id, b.On), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ExitMember").RequirePermission(MicrofinancePermissions.MembersEdit);

        // Products and settings
        m.MapGet("/savings-products", async (Guid companyId, IQueryHandler<ListSavingsProductsQuery, IReadOnlyList<SavingsProductDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSavingsProductsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSavingsProducts").RequirePermission(MicrofinancePermissions.ProductsRead);
        m.MapPost("/savings-products", async (SaveSavingsProductCommand command, ICommandHandler<SaveSavingsProductCommand, SavingsProductDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), d => $"/api/microfinance/savings-products/{d.Id}"))
            .WithName("CreateSavingsProduct").RequirePermission(MicrofinancePermissions.ProductsEdit);
        m.MapPut("/savings-products/{id:guid}", async (Guid id, SaveSavingsProductCommand body, ICommandHandler<UpdateSavingsProductCommand, SavingsProductDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateSavingsProductCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSavingsProduct").RequirePermission(MicrofinancePermissions.ProductsEdit);
        m.MapGet("/loan-products", async (Guid companyId, IQueryHandler<ListLoanProductsQuery, IReadOnlyList<LoanProductDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLoanProductsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListLoanProducts").RequirePermission(MicrofinancePermissions.ProductsRead);
        m.MapPost("/loan-products", async (SaveLoanProductCommand command, ICommandHandler<SaveLoanProductCommand, LoanProductDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), d => $"/api/microfinance/loan-products/{d.Id}"))
            .WithName("CreateLoanProduct").RequirePermission(MicrofinancePermissions.ProductsEdit);
        m.MapPut("/loan-products/{id:guid}", async (Guid id, SaveLoanProductCommand body, ICommandHandler<UpdateLoanProductCommand, LoanProductDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateLoanProductCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateLoanProduct").RequirePermission(MicrofinancePermissions.ProductsEdit);
        m.MapPost("/companies/{companyId:guid}/accounts", async (Guid companyId, ICommandHandler<SetUpAccountsCommand, IReadOnlyList<string>> h, CancellationToken ct) =>
                (await h.Handle(new SetUpAccountsCommand(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetUpMicrofinanceAccounts").RequirePermission(MicrofinancePermissions.ProductsEdit);
        m.MapGet("/settings", async (Guid companyId, IQueryHandler<GetMicrofinanceSettingsQuery, MicrofinanceSettingsDto> h, CancellationToken ct) =>
                (await h.Handle(new GetMicrofinanceSettingsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetMicrofinanceSettings").RequirePermission(MicrofinancePermissions.ReportsRead);
        m.MapPut("/settings", async (SaveMicrofinanceSettingsCommand command, ICommandHandler<SaveMicrofinanceSettingsCommand, MicrofinanceSettingsDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SaveMicrofinanceSettings").RequirePermission(MicrofinancePermissions.SettingsEdit);

        // Savings accounts and the counter
        m.MapGet("/savings-accounts", async (Guid companyId, Guid? memberId, Guid? productId, Guid? branchId, string? status,
                IQueryHandler<ListSavingsAccountsQuery, IReadOnlyList<SavingsAccountDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSavingsAccountsQuery(companyId, memberId, productId, branchId, status), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSavingsAccounts").RequirePermission(MicrofinancePermissions.SavingsRead);
        m.MapGet("/savings-accounts/{id:guid}", async (Guid id, IQueryHandler<SavingsStatementQuery, SavingsStatementDto> h, CancellationToken ct) =>
                (await h.Handle(new SavingsStatementQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SavingsStatement").RequirePermission(MicrofinancePermissions.SavingsRead);
        m.MapPost("/savings-accounts", async (OpenSavingsAccountCommand command, ICommandHandler<OpenSavingsAccountCommand, SavingsAccountDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), d => $"/api/microfinance/savings-accounts/{d.Id}"))
            .WithName("OpenSavingsAccount").RequirePermission(MicrofinancePermissions.SavingsOpen);
        m.MapPost("/savings-accounts/{id:guid}/close", async (Guid id, CloseBody b, ICommandHandler<CloseSavingsAccountCommand, SavingsAccountDto> h, CancellationToken ct) =>
                (await h.Handle(new CloseSavingsAccountCommand(id, b.Date, b.CashAccountCode, b.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CloseSavingsAccount").RequirePermission(MicrofinancePermissions.SavingsOpen);
        m.MapGet("/savings-transactions", async (Guid companyId, DateOnly? from, DateOnly? to, IQueryHandler<ListSavingsTransactionsQuery, IReadOnlyList<SavingsTransactionDto>> h,
                CancellationToken ct) =>
                (await h.Handle(new ListSavingsTransactionsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSavingsTransactions").RequirePermission(MicrofinancePermissions.SavingsRead);
        m.MapPost("/savings-transactions", async (SavingsTransactionCommand command, ICommandHandler<SavingsTransactionCommand, SavingsTransactionDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SavingsTransaction").RequirePermission(MicrofinancePermissions.SavingsTransact);
        m.MapPost("/savings-transactions/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelSavingsTransactionCommand, SavingsTransactionDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelSavingsTransactionCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSavingsTransaction").RequirePermission(MicrofinancePermissions.SavingsCancel);
        m.MapPost("/savings-accounts/{id:guid}/pay-out", async (Guid id, PayOutBody b, ICommandHandler<PayOutFixedDepositCommand, SavingsAccountDto> h, CancellationToken ct) =>
                (await h.Handle(new PayOutFixedDepositCommand(id, b.Date, b.CashAccountCode, b.ToAccountId, b.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PayOutFixedDeposit").RequirePermission(MicrofinancePermissions.SavingsTransact);

        // Savings interest
        m.MapGet("/interest-runs", async (Guid companyId, IQueryHandler<ListInterestRunsQuery, IReadOnlyList<InterestRunDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListInterestRunsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListInterestRuns").RequirePermission(MicrofinancePermissions.SavingsRead);
        m.MapGet("/interest-runs/preview", async (Guid productId, DateOnly from, DateOnly to, IQueryHandler<PreviewInterestQuery, InterestRunDto> h, CancellationToken ct) =>
                (await h.Handle(new PreviewInterestQuery(productId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewInterestRun").RequirePermission(MicrofinancePermissions.SavingsRead);
        m.MapGet("/interest-runs/{id:guid}", async (Guid id, IQueryHandler<GetInterestRunQuery, InterestRunDto> h, CancellationToken ct) =>
                (await h.Handle(new GetInterestRunQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetInterestRun").RequirePermission(MicrofinancePermissions.SavingsRead);
        m.MapPost("/interest-runs", async (RunInterestCommand command, ICommandHandler<RunInterestCommand, InterestRunDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RunInterest").RequirePermission(MicrofinancePermissions.SavingsInterest);
        m.MapPost("/interest-runs/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelInterestRunCommand, InterestRunDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelInterestRunCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelInterestRun").RequirePermission(MicrofinancePermissions.SavingsInterest);

        // Loans: drafts edited or deleted by whoever may apply; approved, paid out, repaid, cancelled, amended (apply with amendedFromId), written off.
        m.MapGet("/loans", async (Guid companyId, Guid? memberId, string? status, Guid? branchId, IQueryHandler<ListLoansQuery, IReadOnlyList<LoanDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLoansQuery(companyId, memberId, status, branchId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListLoans").RequirePermission(MicrofinancePermissions.LoansRead);
        m.MapGet("/loans/{id:guid}", async (Guid id, IQueryHandler<GetLoanQuery, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new GetLoanQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetLoan").RequirePermission(MicrofinancePermissions.LoansRead);
        m.MapPost("/loans", async (ApplyLoanCommand command, ICommandHandler<ApplyLoanCommand, LoanDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), d => $"/api/microfinance/loans/{d.Id}"))
            .WithName("ApplyLoan").RequirePermission(MicrofinancePermissions.LoansCreate);
        m.MapPut("/loans/{id:guid}", async (Guid id, ApplyLoanCommand body, ICommandHandler<UpdateLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateLoanCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateLoan").RequirePermission(MicrofinancePermissions.LoansCreate);
        m.MapDelete("/loans/{id:guid}", async (Guid id, ICommandHandler<DeleteLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteLoanCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteLoan").RequirePermission(MicrofinancePermissions.LoansCreate);
        // Appraisal and decision: the appraisal (previewed as the figures are typed), approval by someone else for at most the amount recommended, rejection,
        // and the signed agreement before the payout (docs/modules/savings-and-loans.md, "Appraisal and approval").
        // Who may borrow: each check on the member and the product, for the application form (docs/modules/savings-and-loans.md, "Who may borrow").
        m.MapGet("/members/{id:guid}/eligibility", async (Guid id, Guid productId, DateOnly? on, Guid? loanId, IQueryHandler<LoanEligibilityQuery, EligibilityDto> h,
                CancellationToken ct) => (await h.Handle(new LoanEligibilityQuery(id, productId, on, loanId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LoanEligibility").RequirePermission(MicrofinancePermissions.LoansRead);
        m.MapGet("/loans/{id:guid}/appraisal", async (Guid id, decimal income, decimal? obligations, decimal? amount, IQueryHandler<PreviewAppraisalQuery, AppraisalPreviewDto> h,
                CancellationToken ct) => (await h.Handle(new PreviewAppraisalQuery(id, income, obligations ?? 0m, amount), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewLoanAppraisal").RequirePermission(MicrofinancePermissions.LoansAppraise);
        m.MapPost("/loans/{id:guid}/appraise", async (Guid id, AppraiseBody b, ICommandHandler<AppraiseLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new AppraiseLoanCommand(id, b.MonthlyIncome, b.OtherObligations ?? 0m, b.RecommendedAmount, b.Notes, b.On), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AppraiseLoan").RequirePermission(MicrofinancePermissions.LoansAppraise);
        m.MapPost("/loans/{id:guid}/approve", async (Guid id, ApproveBody? b, ICommandHandler<ApproveLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new ApproveLoanCommand(id, b?.Amount, b?.AnnualRate, b?.CommitteeReference, b?.Note, b?.On), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApproveLoan").RequirePermission(MicrofinancePermissions.LoansApprove);
        m.MapPost("/loans/{id:guid}/reject", async (Guid id, RejectBody b, ICommandHandler<RejectLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new RejectLoanCommand(id, b.Reason, b.On), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RejectLoan").RequirePermission(MicrofinancePermissions.LoansApprove);
        m.MapPost("/loans/{id:guid}/agreement", async (Guid id, AgreementBody b, ICommandHandler<RecordLoanAgreementCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordLoanAgreementCommand(id, b.SignedOn, b.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordLoanAgreement").RequirePermission(MicrofinancePermissions.LoansCreate);
        m.MapPost("/loans/{id:guid}/disburse", async (Guid id, DisburseBody b, ICommandHandler<DisburseLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new DisburseLoanCommand(id, b.On, b.FromAccountCode, b.FirstRepaymentOn), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DisburseLoan").RequirePermission(MicrofinancePermissions.LoansDisburse);
        m.MapPost("/loans/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelLoanCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelLoan").RequirePermission(MicrofinancePermissions.LoansCancel);
        m.MapPost("/loans/{id:guid}/write-off", async (Guid id, WriteOffBody b, ICommandHandler<WriteOffLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new WriteOffLoanCommand(id, b.On, b.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("WriteOffLoan").RequirePermission(MicrofinancePermissions.LoansWriteOff);
        m.MapPost("/loans/{id:guid}/repayments", async (Guid id, RepayBody b, ICommandHandler<RepayLoanCommand, LoanRepaymentDto> h, CancellationToken ct) =>
                (await h.Handle(new RepayLoanCommand(id, b.On, b.Amount, b.CashAccountCode, b.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RepayLoan").RequirePermission(MicrofinancePermissions.LoansRepay);
        m.MapGet("/repayments", async (Guid companyId, DateOnly? from, DateOnly? to, IQueryHandler<ListRepaymentsQuery, IReadOnlyList<LoanRepaymentDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListRepaymentsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRepayments").RequirePermission(MicrofinancePermissions.LoansRead);
        m.MapPost("/repayments/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelRepaymentCommand, LoanRepaymentDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelRepaymentCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelRepayment").RequirePermission(MicrofinancePermissions.LoansCancel);
        m.MapPost("/loans/{id:guid}/reschedule", async (Guid id, RescheduleBody b, ICommandHandler<RescheduleLoanCommand, LoanDto> h, CancellationToken ct) =>
                (await h.Handle(new RescheduleLoanCommand(id, b.On, b.TermMonths, b.Frequency, b.AnnualRate, b.CapitaliseInterest, b.FirstRepaymentOn, b.Reason), ct)
                    .ConfigureAwait(false)).ToHttp())
            .WithName("RescheduleLoan").RequirePermission(MicrofinancePermissions.LoansReschedule);
        m.MapPost("/loans/{id:guid}/recoveries", async (Guid id, RepayBody b, ICommandHandler<RecoverLoanCommand, LoanRecoveryDto> h, CancellationToken ct) =>
                (await h.Handle(new RecoverLoanCommand(id, b.On, b.Amount, b.CashAccountCode, b.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecoverLoan").RequirePermission(MicrofinancePermissions.LoansRepay);
        m.MapGet("/recoveries", async (Guid companyId, IQueryHandler<ListRecoveriesQuery, IReadOnlyList<LoanRecoveryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListRecoveriesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRecoveries").RequirePermission(MicrofinancePermissions.LoansRead);
        m.MapPost("/recoveries/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelRecoveryCommand, LoanRecoveryDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelRecoveryCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelRecovery").RequirePermission(MicrofinancePermissions.LoansCancel);

        // Taking on an old system's balances, with their history
        m.MapPost("/take-on/loans", async (TakeOnLoanCommand command, ICommandHandler<TakeOnLoanCommand, LoanDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), d => $"/api/microfinance/loans/{d.Id}"))
            .WithName("TakeOnLoan").RequirePermission(MicrofinancePermissions.TakeOnPost);
        m.MapPost("/take-on/savings", async (TakeOnSavingsCommand command, ICommandHandler<TakeOnSavingsCommand, SavingsAccountDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), d => $"/api/microfinance/savings-accounts/{d.Id}"))
            .WithName("TakeOnSavings").RequirePermission(MicrofinancePermissions.TakeOnPost);
        m.MapPost("/take-on/savings/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelSavingsTakeOnCommand, SavingsAccountDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelSavingsTakeOnCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSavingsTakeOn").RequirePermission(MicrofinancePermissions.TakeOnPost);
        m.MapPost("/take-on/shares", async (TakeOnSharesCommand command, ICommandHandler<TakeOnSharesCommand, ShareTransactionDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("TakeOnShares").RequirePermission(MicrofinancePermissions.TakeOnPost);

        // Members' shares and dividends
        m.MapGet("/shares", async (Guid companyId, IQueryHandler<SharesQuery, SharesDto> h, CancellationToken ct) =>
                (await h.Handle(new SharesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("Shares").RequirePermission(MicrofinancePermissions.MembersRead);
        m.MapGet("/share-transactions", async (Guid companyId, Guid? memberId, IQueryHandler<ListShareTransactionsQuery, IReadOnlyList<ShareTransactionDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListShareTransactionsQuery(companyId, memberId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListShareTransactions").RequirePermission(MicrofinancePermissions.MembersRead);
        m.MapPost("/share-transactions", async (ShareTransactionCommand command, ICommandHandler<ShareTransactionCommand, ShareTransactionDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ShareTransaction").RequirePermission(MicrofinancePermissions.SharesTransact);
        m.MapPost("/share-transactions/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelShareTransactionCommand, ShareTransactionDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelShareTransactionCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelShareTransaction").RequirePermission(MicrofinancePermissions.SharesTransact);
        m.MapGet("/dividend-runs", async (Guid companyId, IQueryHandler<ListDividendRunsQuery, IReadOnlyList<DividendRunDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListDividendRunsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListDividendRuns").RequirePermission(MicrofinancePermissions.ReportsRead);
        m.MapGet("/dividend-runs/preview", async (Guid companyId, DateOnly from, DateOnly to, DateOnly paidOn, decimal declared, Guid savingsProductId,
                IQueryHandler<PreviewDividendQuery, DividendRunDto> h, CancellationToken ct) =>
                (await h.Handle(new PreviewDividendQuery(companyId, from, to, paidOn, declared, savingsProductId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewDividendRun").RequirePermission(MicrofinancePermissions.ReportsRead);
        m.MapGet("/dividend-runs/{id:guid}", async (Guid id, IQueryHandler<GetDividendRunQuery, DividendRunDto> h, CancellationToken ct) =>
                (await h.Handle(new GetDividendRunQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetDividendRun").RequirePermission(MicrofinancePermissions.ReportsRead);
        m.MapPost("/dividend-runs", async (RunDividendCommand command, ICommandHandler<RunDividendCommand, DividendRunDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RunDividend").RequirePermission(MicrofinancePermissions.DividendsPost);
        m.MapPost("/dividend-runs/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelDividendRunCommand, DividendRunDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelDividendRunCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelDividendRun").RequirePermission(MicrofinancePermissions.DividendsPost);

        // Text-message reminders of instalments
        m.MapGet("/sms-messages", async (Guid companyId, DateOnly? from, DateOnly? to, IQueryHandler<ListSmsMessagesQuery, IReadOnlyList<SmsMessageDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSmsMessagesQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSmsMessages").RequirePermission(MicrofinancePermissions.ReportsRead);
        m.MapPost("/reminders/send", async (CompanyBody b, ICommandHandler<SendRemindersCommand, ReminderRunDto> h, CancellationToken ct) =>
                (await h.Handle(new SendRemindersCommand(b.CompanyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SendReminders").RequirePermission(MicrofinancePermissions.RemindersSend);

        // The loan book
        m.MapGet("/portfolio", async (Guid companyId, DateOnly? asOf, Guid? branchId, IQueryHandler<PortfolioQuery, PortfolioDto> h, CancellationToken ct) =>
                (await h.Handle(new PortfolioQuery(companyId, asOf, branchId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LoanPortfolio").RequirePermission(MicrofinancePermissions.ReportsRead);
        // Collections follow-up: each step in collecting a late loan, and the worklist of whom to follow up today (docs/modules/savings-and-loans.md).
        m.MapGet("/collections", async (Guid companyId, Guid? branchId, Guid? loanOfficerId, IQueryHandler<CollectionsQuery, CollectionsDto> h, CancellationToken ct) =>
                (await h.Handle(new CollectionsQuery(companyId, branchId, loanOfficerId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("Collections").RequirePermission(MicrofinancePermissions.LoansRead);
        m.MapGet("/loans/{id:guid}/follow-ups", async (Guid id, IQueryHandler<ListFollowUpsQuery, IReadOnlyList<LoanFollowUpDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListFollowUpsQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LoanFollowUps").RequirePermission(MicrofinancePermissions.LoansRead);
        m.MapPost("/loans/{id:guid}/follow-ups", async (Guid id, FollowUpBody b, ICommandHandler<RecordFollowUpCommand, LoanFollowUpDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordFollowUpCommand(id, b), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordFollowUp").RequirePermission(MicrofinancePermissions.CollectionsRecord);
        m.MapPut("/follow-ups/{id:guid}", async (Guid id, FollowUpBody b, ICommandHandler<UpdateFollowUpCommand, LoanFollowUpDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateFollowUpCommand(id, b), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateFollowUp").RequirePermission(MicrofinancePermissions.CollectionsRecord);
        m.MapDelete("/follow-ups/{id:guid}", async (Guid id, ICommandHandler<DeleteFollowUpCommand, bool> h, CancellationToken ct) =>
                (await h.Handle(new DeleteFollowUpCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteFollowUp").RequirePermission(MicrofinancePermissions.CollectionsRecord);
        m.MapGet("/due", async (Guid companyId, DateOnly from, DateOnly to, Guid? branchId, Guid? loanOfficerId, IQueryHandler<DueQuery, IReadOnlyList<DueRowDto>> h,
                CancellationToken ct) =>
                (await h.Handle(new DueQuery(companyId, from, to, branchId, loanOfficerId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LoansDue").RequirePermission(MicrofinancePermissions.ReportsRead);
        m.MapGet("/provisions", async (Guid companyId, IQueryHandler<ListProvisionRunsQuery, IReadOnlyList<ProvisionRunDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListProvisionRunsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListProvisionRuns").RequirePermission(MicrofinancePermissions.ReportsRead);
        m.MapPost("/provisions", async (RunProvisionCommand command, ICommandHandler<RunProvisionCommand, ProvisionRunDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RunProvision").RequirePermission(MicrofinancePermissions.ProvisionPost);
        m.MapPost("/provisions/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelProvisionCommand, ProvisionRunDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelProvisionCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelProvisionRun").RequirePermission(MicrofinancePermissions.ProvisionPost);
    }

    private static IResult Created<T>(Gebeta.SharedKernel.Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? Results.Created(location(result.Value), result.Value) : result.ToHttp();
}

public sealed record DateBody(DateOnly On);

public sealed record CloseBody(DateOnly Date, string? CashAccountCode, string? Reference);

public sealed record DisburseBody(DateOnly On, string? FromAccountCode, DateOnly? FirstRepaymentOn);

public sealed record AppraiseBody(decimal MonthlyIncome, decimal? OtherObligations, decimal? RecommendedAmount, string? Notes, DateOnly? On);

public sealed record ApproveBody(decimal? Amount, decimal? AnnualRate, string? CommitteeReference, string? Note, DateOnly? On);

public sealed record RejectBody(string Reason, DateOnly? On);

public sealed record AgreementBody(DateOnly SignedOn, string? Reference);

public sealed record RepayBody(DateOnly On, decimal Amount, string? CashAccountCode, string? Reference);

public sealed record WriteOffBody(DateOnly On, string Reference);

public sealed record PayOutBody(DateOnly Date, string? CashAccountCode, Guid? ToAccountId, string? Reference);

public sealed record RescheduleBody(DateOnly On, int TermMonths, Gebeta.Microfinance.Domain.RepaymentFrequency? Frequency, decimal? AnnualRate, bool CapitaliseInterest,
    DateOnly? FirstRepaymentOn, string Reason);

public sealed record CompanyBody(Guid CompanyId);
