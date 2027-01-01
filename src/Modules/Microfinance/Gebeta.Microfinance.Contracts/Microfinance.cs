namespace Gebeta.Microfinance.Contracts;

public static class MicrofinancePermissions
{
    /// <summary>Members (a SACCO's members, an MFI's clients): creating also edits them; editing records their exit.</summary>
    public const string MembersRead = "microfinance.members.read";
    public const string MembersCreate = "microfinance.members.create";
    public const string MembersEdit = "microfinance.members.edit";

    /// <summary>Savings and loan products, their rates, limits and accounts.</summary>
    public const string ProductsRead = "microfinance.products.read";
    public const string ProductsEdit = "microfinance.products.edit";

    /// <summary>Savings accounts: open and close them, take deposits and pay withdrawals, cancel a teller's mistake, run the interest.</summary>
    public const string SavingsRead = "microfinance.savings.read";
    public const string SavingsOpen = "microfinance.savings.open";
    public const string SavingsTransact = "microfinance.savings.transact";
    public const string SavingsCancel = "microfinance.savings.cancel";
    public const string SavingsInterest = "microfinance.savings.interest";

    /// <summary>Loans: apply (also edits and deletes drafts, amends cancelled ones), approve, pay out, take repayments, cancel, write off.</summary>
    public const string LoansRead = "microfinance.loans.read";
    public const string LoansCreate = "microfinance.loans.create";

    /// <summary>Works out an application's affordability and recommends the amount; approval is a separate right.</summary>
    public const string LoansAppraise = "microfinance.loans.appraise";
    public const string CollectionsRecord = "microfinance.collections.record";
    public const string LoansApprove = "microfinance.loans.approve";
    public const string LoansDisburse = "microfinance.loans.disburse";
    public const string LoansRepay = "microfinance.loans.repay";
    public const string LoansCancel = "microfinance.loans.cancel";
    public const string LoansWriteOff = "microfinance.loans.write-off";
    public const string LoansReschedule = "microfinance.loans.reschedule";

    /// <summary>Taking on loans, savings and shares from an old system, with their history, against the take-on account.</summary>
    public const string TakeOnPost = "microfinance.take-on.post";

    /// <summary>Members' shares: buy and redeem them, cancel the latest; post and cancel the dividend the general assembly declares.</summary>
    public const string SharesTransact = "microfinance.shares.transact";
    public const string DividendsPost = "microfinance.dividends.post";

    /// <summary>Text-message reminders of instalments: send them now (they also go daily when turned on) and see what was sent.</summary>
    public const string RemindersSend = "microfinance.reminders.send";

    /// <summary>The portfolio at risk, the collection sheet and the provision; posting the provision and the class settings.</summary>
    public const string ReportsRead = "microfinance.reports.read";
    public const string ProvisionPost = "microfinance.provision.post";
    public const string SettingsEdit = "microfinance.settings.edit";
}

/// <param name="Status">Active or Exited.</param>
/// <param name="Savings">The balance of all their savings accounts.</param>
/// <param name="LoansOutstanding">Principal still owed on their loans paid out.</param>
public sealed record MemberDto(Guid Id, Guid CompanyId, string Number, string FirstName, string FatherName, string? GrandfatherName, string FullName, string Gender,
    DateOnly? DateOfBirth, string? Phone, string? NationalId, string? Address, Guid BranchId, string BranchName, DateOnly JoinedOn, string Status, DateOnly? ExitedOn,
    string? Employer, string? GroupName, string? Remark, decimal Savings, decimal LoansOutstanding, string Language, int Shares);

/// <param name="Kind">Compulsory, Voluntary or FixedTerm.</param>
public sealed record SavingsProductDto(Guid Id, Guid CompanyId, string Code, string Name, string Kind, decimal AnnualRate, decimal MinimumBalance, decimal InterestTaxRate,
    string AccountCode, string InterestExpenseAccountCode, string TaxAccountCode, bool IsActive, DateOnly? InterestPostedTo, int? TermMonths, decimal? EarlyRate);

/// <param name="Method">DecliningBalance or Flat.</param>
public sealed record LoanProductDto(Guid Id, Guid CompanyId, string Code, string Name, decimal AnnualRate, string Method, decimal MinAmount, decimal? MaxAmount, int MaxTermMonths,
    decimal ServiceFeeRate, decimal RequiredSavingsRate, int GuarantorsRequired, string PortfolioAccountCode, string InterestIncomeAccountCode, string FeeIncomeAccountCode,
    bool IsActive, string Frequency, decimal PenaltyRate, int PenaltyGraceDays, string PenaltyIncomeAccountCode, decimal? MaxDebtServiceRatio,
    int MinMembershipMonths);

/// <param name="Status">Open or Closed.</param>
public sealed record SavingsAccountDto(Guid Id, Guid CompanyId, string Number, Guid MemberId, string MemberNumber, string MemberName, Guid ProductId, string ProductCode,
    string Kind, Guid BranchId, string BranchName, string AccountCode, DateOnly OpenedOn, string Status, DateOnly? ClosedOn, decimal Balance, DateOnly? InterestPostedTo,
    int? TermMonths, decimal? FixedRate, decimal? EarlyRate, DateOnly? DepositedOn, DateOnly? MaturesOn, bool TakenOn);

/// <param name="Kind">Deposit, Withdrawal, Interest or Dividend.</param>
/// <param name="TakenOn">Entered with a balance taken on from an old system.</param>
/// <param name="TransferId">One side of a fixed-term deposit moved to another account of the member.</param>
/// <param name="Status">Submitted or Cancelled.</param>
/// <param name="BalanceAfter">In a statement: the balance after it, counting submitted transactions only.</param>
public sealed record SavingsTransactionDto(Guid Id, string? Number, Guid AccountId, string AccountNumber, string MemberName, DateOnly Date, string Kind, decimal Amount,
    decimal? GrossInterest, decimal? Tax, string? CashAccountCode, string? Reference, bool Closes, string Status, decimal? BalanceAfter, Guid? InterestRunId,
    Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById, string? AmendedByNumber, bool TakenOn, Guid? DividendRunId, Guid? TransferId);

/// <param name="PayoutToday">Fixed-term deposits: what paying it out today would pay the member (the deposit and its interest, less tax), and whether it has matured.</param>
public sealed record SavingsStatementDto(SavingsAccountDto Account, IReadOnlyList<SavingsTransactionDto> Transactions, decimal Deposits, decimal Withdrawals, decimal Interest,
    decimal Dividends, decimal? PayoutToday, bool? Matured);

public sealed record InterestLineDto(Guid AccountId, string AccountNumber, string MemberName, decimal AverageBalance, decimal Gross, decimal Tax, decimal Net);

/// <param name="Status">Submitted or Cancelled; Preview before it is posted.</param>
public sealed record InterestRunDto(Guid? Id, string? Number, Guid CompanyId, Guid ProductId, string ProductCode, DateOnly From, DateOnly To, decimal AnnualRate, int Accounts,
    decimal Gross, decimal Tax, decimal Net, string Status, IReadOnlyList<InterestLineDto> Lines);

public sealed record LoanGuarantorDto(Guid MemberId, string MemberNumber, string MemberName, decimal? Amount);

/// <param name="Status">Paid, Overdue, Due (falls due today or in the month running) or Upcoming.</param>
public sealed record LoanInstallmentDto(int Number, DateOnly DueOn, decimal Principal, decimal Interest, decimal Total, decimal PrincipalPaid, decimal InterestPaid,
    decimal InterestWaived, decimal Left, decimal BalanceAfter, string Status, decimal PenaltyPaid);

/// <param name="Status">Submitted or Cancelled.</param>
/// <param name="TakenOn">A repayment the old system took, entered with a loan taken on.</param>
public sealed record LoanRepaymentDto(Guid Id, string? Number, Guid LoanId, string LoanNumber, string MemberName, DateOnly Date, decimal Amount, decimal Principal, decimal Interest,
    string CashAccountCode, string? Reference, string Status, decimal Penalty, bool TakenOn);

/// <param name="Status">Submitted or Cancelled.</param>
public sealed record LoanRecoveryDto(Guid Id, string? Number, Guid LoanId, string LoanNumber, string MemberName, DateOnly Date, decimal Amount, string CashAccountCode,
    string IncomeAccountCode, string? Reference, string Status);

/// <param name="Status">Applied, Appraised, Approved, Active, Closed, WrittenOff, Cancelled or Rejected.</param>
/// <param name="Classification">Pass, SpecialMention, Substandard, Doubtful or Loss, for a loan paid out and not repaid.</param>
/// <param name="Schedule">Paid out: the instalments; before: the schedule it would have if paid out on its application date.</param>
public sealed record LoanDto(Guid Id, string? Number, Guid CompanyId, Guid MemberId, string MemberNumber, string MemberName, Guid ProductId, string ProductCode, Guid BranchId,
    string BranchName, Guid? LoanOfficerId, string? LoanOfficerName, DateOnly AppliedOn, decimal Principal, decimal AnnualRate, string Method, int TermMonths, string Purpose,
    decimal ServiceFee, string Status, string DocStatus, string? ApprovedBy, DateOnly? DisbursedOn, DateOnly? FirstRepaymentOn, string? DisbursedFromAccountCode,
    decimal PrincipalRepaid, decimal InterestRepaid, decimal Outstanding, int DaysInArrears, decimal Overdue, string? Classification, decimal? PayoffToday,
    DateOnly? ClosedOn, DateOnly? WrittenOffOn, decimal? WrittenOffAmount, string? WriteOffReference, IReadOnlyList<LoanGuarantorDto> Guarantors,
    IReadOnlyList<LoanInstallmentDto> Schedule, IReadOnlyList<LoanRepaymentDto> Repayments, Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById,
    string? AmendedByNumber, string Frequency, int Instalments, decimal PenaltyRate, int PenaltyGraceDays, decimal PenaltyRepaid, decimal PenaltyToday,
    decimal CapitalisedInterest, int Reschedules, DateOnly? RescheduledOn, string? RescheduleReason, decimal RecoveredAmount, bool TakenOn, string? TakeOnReference,
    DateOnly? TakenOnOn, IReadOnlyList<LoanRecoveryDto> Recoveries, decimal RequestedAmount, LoanAppraisalDto? Appraisal, DateOnly? ApprovedOn, string? CommitteeReference,
    string? ApprovalNote, string? RejectedBy, DateOnly? RejectedOn, string? RejectionReason, DateOnly? AgreementSignedOn, string? AgreementReference, string? EnteredBy,
    LoanRulesDto Rules);

/// <summary>A loan's appraisal as recorded: in birr a month, the ratio a share of the income.</summary>
public sealed record LoanAppraisalDto(decimal MonthlyIncome, decimal OtherObligations, decimal ExistingInstalments, decimal DebtServiceRatio, decimal MaxEligibleAmount,
    decimal RecommendedAmount, string? Notes, string? AppraisedBy, DateOnly AppraisedOn);

/// <summary>The rules that apply to a loan's decision, so the loan page shows the next step.</summary>
public sealed record LoanRulesDto(bool RequireAppraisal, bool AllowSelfApproval, decimal? CommitteeThreshold, bool RequireSignedAgreement);

/// <summary>What an appraisal works out for an income and an amount, before it is recorded (see the Domain's AppraisalFigures).</summary>
public sealed record AppraisalPreviewDto(decimal MonthlyIncome, decimal OtherObligations, decimal ExistingInstalments, decimal Amount, decimal ProposedInstalment,
    decimal DebtServiceRatio, decimal? MaxDebtServiceRatio, decimal? AffordableInstalment, decimal? MaxByAffordability, decimal? MaxBySavings, decimal? MaxByProduct,
    decimal MaxEligible, decimal CompulsorySavings, IReadOnlyList<ExistingLoanDto> OtherLoans);

/// <summary>Another loan of the member's counted in an appraisal, with its regular instalment a month.</summary>
/// <summary>Whether a member may borrow from a product: each check the institution makes, passed or not.</summary>
public sealed record EligibilityDto(Guid MemberId, Guid ProductId, DateOnly On, bool Eligible, IReadOnlyList<EligibilityCheckDto> Checks);

/// <param name="Code">member, kyc, membership, shares, arrears or loans.</param>
public sealed record EligibilityCheckDto(string Code, bool Passed, string Message);

public sealed record ExistingLoanDto(Guid Id, string? Number, string ProductCode, string Status, decimal Outstanding, decimal MonthlyInstalment);

public sealed record PortfolioRowDto(Guid LoanId, string Number, Guid MemberId, string MemberName, string BranchName, string? LoanOfficerName, string ProductCode,
    DateOnly DisbursedOn, decimal Principal, decimal Outstanding, decimal Overdue, int DaysInArrears, string Classification, decimal ProvisionRate, decimal Provision,
    int Reschedules);

public sealed record PortfolioClassDto(string Classification, int FromDays, int Loans, decimal Outstanding, decimal Rate, decimal Provision);

/// <param name="AtRisk30">Principal outstanding on loans 30 days or more in arrears (PAR 30).</param>
public sealed record PortfolioBranchDto(Guid BranchId, string BranchName, int Loans, decimal Outstanding, decimal AtRisk30, decimal Par30, decimal Provision);

/// <param name="Booked">The provision booked by earlier runs less write-offs; <paramref name="Adjustment"/> is what a run on this date would post.</param>
/// <param name="Rescheduled">Principal outstanding on loans that were rescheduled.</param>
public sealed record PortfolioDto(DateOnly AsOf, IReadOnlyList<PortfolioRowDto> Loans, IReadOnlyList<PortfolioClassDto> Classes, IReadOnlyList<PortfolioBranchDto> Branches,
    int Count, decimal Outstanding, decimal AtRisk30, decimal Par30, decimal Required, decimal Booked, decimal Adjustment, decimal WrittenOff, decimal Rescheduled,
    decimal Recovered);

public sealed record DueRowDto(Guid LoanId, string LoanNumber, Guid MemberId, string MemberName, string? Phone, string BranchName, string? LoanOfficerName, int Installment,
    DateOnly DueOn, decimal Principal, decimal Interest, decimal Left, int DaysLate, decimal Penalty);

public sealed record ProvisionRunDto(Guid Id, string? Number, DateOnly Date, decimal Portfolio, decimal Required, decimal BookedBefore, decimal Adjustment, string Status);

public sealed record MicrofinanceSettingsDto(Guid CompanyId, int SpecialMentionDays, int SubstandardDays, int DoubtfulDays, int LossDays, decimal PassRate,
    decimal SpecialMentionRate, decimal SubstandardRate, decimal DoubtfulRate, decimal LossRate, string ProvisionAccountCode, string ProvisionExpenseAccountCode,
    string RecoveryIncomeAccountCode, string TakeOnAccountCode, decimal ShareValue, int MinimumShares, string ShareCapitalAccountCode, decimal DividendTaxRate,
    string DividendTaxAccountCode, string DividendSourceAccountCode, bool RemindersEnabled, int ReminderDaysBefore, string? SmsSignature, bool SmsGateway,
    bool RequireAppraisal, bool AllowSelfApproval, decimal? CommitteeThreshold, bool RequireSignedAgreement, bool RequireKyc, bool RequireMinimumShares,
    int? MaxDaysInArrears, int? MaxOpenLoans);

/// <param name="Kind">Purchase or Redemption.</param>
/// <param name="Status">Submitted or Cancelled.</param>
public sealed record ShareTransactionDto(Guid Id, string? Number, Guid MemberId, string MemberNumber, string MemberName, DateOnly Date, string Kind, int Shares,
    decimal ShareValue, decimal Amount, string CashAccountCode, string? Reference, bool TakenOn, string Status);

public sealed record ShareholderDto(Guid MemberId, string MemberNumber, string MemberName, string BranchName, string Status, int Shares, decimal Value);

public sealed record SharesDto(decimal ShareValue, int MinimumShares, int Members, int Shares, decimal Capital, IReadOnlyList<ShareholderDto> Holders);

public sealed record DividendLineDto(Guid MemberId, string MemberNumber, string MemberName, long ShareDays, decimal AverageShares, decimal Gross, decimal Tax, decimal Net);

/// <param name="Status">Submitted or Cancelled; Preview before it is posted.</param>
public sealed record DividendRunDto(Guid? Id, string? Number, Guid CompanyId, DateOnly From, DateOnly To, DateOnly PaidOn, decimal Declared, decimal Gross, decimal Tax,
    decimal Net, decimal TaxRate, int Members, string Reference, Guid SavingsProductId, string SavingsProductCode, string Status, IReadOnlyList<DividendLineDto> Lines);

/// <param name="Kind">DueSoon, Overdue or LongOverdue.</param>
/// <param name="Status">Sent, Failed or NotSent (no gateway set up).</param>
public sealed record SmsMessageDto(Guid Id, Guid MemberId, string MemberName, string Phone, Guid LoanId, string LoanNumber, int InstallmentNumber, DateOnly DueOn,
    decimal Amount, string Kind, string Language, string Text, string Status, string? Error, DateTimeOffset? SentAt);

/// <param name="NoPhone">Instalments due for a reminder whose member has no mobile number.</param>
public sealed record ReminderRunDto(DateOnly Date, int Sent, int Failed, int NotSent, int NoPhone, IReadOnlyList<SmsMessageDto> Messages);

/// <summary>A line of a journal Savings and Loans asks Accounting to post; <paramref name="CostCenterId"/> is the member's branch.</summary>
public sealed record MicrofinanceJournalLine(string AccountCode, decimal Debit, decimal Credit, Guid? CostCenterId);

/// <summary>
/// Savings and Loans asks for a journal: a deposit or withdrawal, a loan paid out, a repayment, a write-off, a recovery, a reschedule that capitalises
/// interest, a take-on, a share purchase or redemption, a savings interest or dividend run, or a provision
/// (docs/modules/savings-and-loans.md). Accounting posts it when installed; without it the module's own records still hold every movement.
/// </summary>
public sealed record MicrofinanceJournalRequested(Guid SourceId, string SourceNumber, string SourceType, Guid CompanyId, DateOnly PostingDate, string Remark,
    IReadOnlyList<MicrofinanceJournalLine> Lines, DateTimeOffset OccurredAt);

/// <summary>The record that requested a journal was cancelled: Accounting reverses it.</summary>
public sealed record MicrofinanceJournalCancelled(Guid SourceId, DateTimeOffset OccurredAt);

/// <summary>Whether account codes can be posted to: Accounting when installed; without it any code is noted.</summary>
public interface IMicrofinanceLedger
{
    /// <summary>The first code that is not an account one can post to; null when all are.</summary>
    Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    /// <summary>Adds the accounts the company's chart lacks; returns the codes added (none without Accounting).</summary>
    Task<IReadOnlyList<string>> AddAccountsAsync(Guid companyId, IReadOnlyList<MicrofinanceAccount> accounts, CancellationToken cancellationToken);
}

/// <param name="Kind">Asset, Liability, Equity, Income or Expense.</param>
/// <param name="ParentCode">The group it goes under in the Ethiopian chart (1000, 2000, 4000, 6000).</param>
public sealed record MicrofinanceAccount(string Code, string Name, string Kind, string ParentCode);

/// <summary>One step in collecting a late loan, with its promise to pay as the repayments since show it.</summary>
/// <param name="Kind">Call, Visit, Sms, Guarantor, Employer, DemandLetter or Other.</param>
/// <param name="Outcome">Reached, NotReached, PromisedToPay, Refused or Disputed.</param>
/// <param name="PromiseStatus">Pending, Kept or Broken; none when nothing was promised.</param>
public sealed record LoanFollowUpDto(Guid Id, Guid LoanId, string LoanNumber, Guid MemberId, string MemberName, string BranchName, DateOnly Date, string Kind,
    string Outcome, string? Contact, string? Notes, decimal? PromisedAmount, DateOnly? PromisedOn, string? PromiseStatus, decimal PaidTowardsPromise,
    DateOnly? NextActionOn, int DaysLateThen, decimal OverdueThen, string? RecordedBy, DateTimeOffset RecordedAt);

/// <summary>A loan to follow up, with where its collection stands.</summary>
/// <param name="Reason">Why it is on the list: Broken (a promise not kept), PromiseDue (the day promised is today or gone), NextDue (a follow-up planned for
/// today or before), NoFollowUp (late and not followed up since), Promised (a promise still to come), Planned (a follow-up planned later) or FollowedUp (still late,
/// followed up since it fell behind, nothing planned).</param>
/// <param name="Due">To be followed up today: Broken, PromiseDue, NextDue or NoFollowUp.</param>
public sealed record CollectionRowDto(Guid LoanId, string Number, Guid MemberId, string MemberName, string? Phone, string BranchName, string? LoanOfficerName,
    string Status, int DaysInArrears, decimal Overdue, decimal Outstanding, string? Classification, int FollowUps, DateOnly? LastFollowUpOn, string? LastKind,
    string? LastOutcome, decimal? PromisedAmount, DateOnly? PromisedOn, string? PromiseStatus, DateOnly? NextActionOn, string Reason, bool Due);

/// <summary>The collections worklist on a day, and its counts.</summary>
public sealed record CollectionsDto(DateOnly AsOf, int Loans, int Due, decimal Overdue, int BrokenPromises, int PromisesDue, int NotFollowedUp, int PromisesKept,
    IReadOnlyList<CollectionRowDto> Rows);
