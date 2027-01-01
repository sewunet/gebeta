using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

public interface IMicrofinanceUnitOfWork : IUnitOfWork;

public interface IMicrofinanceNumbers : IDocumentNumbers;

/// <summary>The ledger capability as this module asks it: Accounting when installed, else every code is accepted.</summary>
public interface ILedger : IMicrofinanceLedger;

public interface IMicrofinanceRepository
{
    Task<Member?> GetMemberAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Member>> MembersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<Member>> ListMembersAsync(Guid companyId, string? search, Guid? branchId, MemberStatus? status, CancellationToken cancellationToken);
    Task<bool> NationalIdTakenAsync(Guid companyId, string nationalId, Guid? exceptMemberId, CancellationToken cancellationToken);
    void Add(Member member);

    Task<SavingsProduct?> GetSavingsProductAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SavingsProduct>> ListSavingsProductsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<LoanProduct?> GetLoanProductAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanProduct>> ListLoanProductsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<bool> ProductCodeTakenAsync(Guid companyId, string code, CancellationToken cancellationToken);
    void Add(SavingsProduct product);
    void Add(LoanProduct product);

    Task<MicrofinanceSettings?> GetSettingsAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(MicrofinanceSettings settings);

    Task<SavingsAccount?> GetAccountAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SavingsAccount>> ListAccountsAsync(Guid companyId, Guid? memberId, Guid? productId, Guid? branchId, SavingsAccountStatus? status,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<SavingsAccount>> AccountsOfProductAsync(Guid productId, CancellationToken cancellationToken);
    Task<bool> HasOpenAccountAsync(Guid memberId, Guid productId, CancellationToken cancellationToken);
    void Add(SavingsAccount account);

    Task<SavingsTransaction?> GetTransactionAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SavingsTransaction>> TransactionsAsync(Guid accountId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SavingsTransaction>> ListTransactionsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    Task<IReadOnlyList<(Guid AccountId, DateOnly Date, decimal Signed)>> MovementsOfProductAsync(Guid productId, DateOnly to, CancellationToken cancellationToken);
    Task<IReadOnlyList<SavingsTransaction>> TransactionsOfRunAsync(Guid runId, CancellationToken cancellationToken);
    void Add(SavingsTransaction transaction);

    Task<InterestRun?> GetInterestRunAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<InterestRun>> ListInterestRunsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<InterestRun?> LatestInterestRunAsync(Guid productId, CancellationToken cancellationToken);
    void Add(InterestRun run);

    Task<Loan?> GetLoanAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Loan>> ListLoansAsync(Guid companyId, Guid? memberId, LoanStatus? status, Guid? branchId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Loan>> OpenLoansOfMemberAsync(Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Loan>> OpenLoansGuaranteedByAsync(Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanGuarantor>> GuarantorsAsync(Guid loanId, CancellationToken cancellationToken);
    Task ReplaceGuarantorsAsync(Guid loanId, IReadOnlyList<LoanGuarantor> guarantors, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanInstallment>> InstallmentsAsync(Guid loanId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanInstallment>> InstallmentsOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken);
    void Add(IEnumerable<LoanInstallment> installments);
    void Remove(IEnumerable<LoanInstallment> installments);
    Task RemoveInstallmentsAsync(Guid loanId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, (decimal Savings, decimal Compulsory)>> SavingsByMemberAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, decimal>> OutstandingByMemberAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(Loan loan);

    Task<LoanRepayment?> GetRepaymentAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanRepayment>> RepaymentsAsync(Guid loanId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanRepayment>> RepaymentsOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanRepayment>> ListRepaymentsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    void Add(LoanRepayment repayment);

    Task<LoanRecovery?> GetRecoveryAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanRecovery>> RecoveriesAsync(Guid loanId, CancellationToken cancellationToken);
    Task<decimal> RecoveredAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken);
    void Add(LoanRecovery recovery);

    Task<ShareTransaction?> GetShareTransactionAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ShareTransaction>> ShareTransactionsAsync(Guid companyId, Guid? memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<(Guid MemberId, DateOnly Date, int Signed)>> ShareMovementsAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken);
    Task<bool> AnySharesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(ShareTransaction transaction);

    Task<DividendRun?> GetDividendRunAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<DividendRun>> ListDividendRunsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SavingsTransaction>> TransactionsOfDividendRunAsync(Guid runId, CancellationToken cancellationToken);
    void Add(DividendRun run);

    Task<IReadOnlySet<(Guid LoanId, int Installment, ReminderKind Kind)>> RemindersSentAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<SmsMessage>> ListSmsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> CompaniesWithRemindersAsync(CancellationToken cancellationToken);
    void Add(SmsMessage message);

    Task<LoanFollowUp?> GetFollowUpAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanFollowUp>> FollowUpsOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoanRecovery>> RecoveriesOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken);
    void Add(LoanFollowUp followUp);
    void Remove(LoanFollowUp followUp);

    Task<IReadOnlyList<ProvisionRun>> ListProvisionRunsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<ProvisionRun?> GetProvisionRunAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The provision booked on a date: submitted runs up to it, less loans written off up to it.</summary>
    Task<(decimal Booked, decimal WrittenOff)> BookedProvisionAsync(Guid companyId, DateOnly on, CancellationToken cancellationToken);
    void Add(ProvisionRun run);
}

/// <summary>What the module's handlers share: company access, numbering, stamping, the ledger check and the journals asked of Accounting.</summary>
public abstract class MicrofinanceHandler(ICompanyAccess access, ICurrentUser currentUser, IMicrofinanceNumbers numbers, IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger, TimeProvider clock)
{
    protected ICompanyAccess Access => access;
    protected IMicrofinanceUnitOfWork UnitOfWork => unitOfWork;
    protected ICurrentUser CurrentUser => currentUser;
    protected TimeProvider Clock => clock;
    protected ILedger Ledger => ledger;

    /// <summary>Today in Addis Ababa (UTC+3), the business day of the counter.</summary>
    protected DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime);

    protected Task<bool> CanAccessAsync(Guid companyId, CancellationToken cancellationToken) => access.CanAccessAsync(companyId, cancellationToken);

    protected async Task<T?> AccessibleAsync<T>(Task<T?> load, Func<T, Guid> company, CancellationToken cancellationToken)
        where T : class
    {
        var found = await load.ConfigureAwait(false);
        return found is not null && await access.CanAccessAsync(company(found), cancellationToken).ConfigureAwait(false) ? found : null;
    }

    protected async Task<Error?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        await ledger.UnknownAccountAsync(companyId, codes, cancellationToken).ConfigureAwait(false) is { } unknown
            ? Error.Validation($"There is no account {unknown} to post to in the chart of accounts.")
            : null;

    protected Task<string> NextNumberAsync(Guid companyId, string documentType, string pattern, DateOnly date, CancellationToken cancellationToken) =>
        numbers.NextAsync(companyId, documentType, pattern, date, cancellationToken);

    protected void Stamp(Entity entity, bool created = false)
    {
        if (created)
        {
            entity.CreatedAt = clock.GetUtcNow();
            entity.CreatedBy = currentUser.Username;
        }

        entity.ModifiedAt = clock.GetUtcNow();
        entity.ModifiedBy = currentUser.Username;
    }

    protected void PublishJournal(Guid sourceId, string number, string type, Guid companyId, DateOnly date, string remark, IReadOnlyList<JournalLine> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        unitOfWork.Publish(new MicrofinanceJournalRequested(sourceId, number, type, companyId, date, remark.Length > 500 ? remark[..500] : remark,
            lines.Select(l => new MicrofinanceJournalLine(l.AccountCode, l.Debit, l.Credit, l.BranchId)).ToList(), clock.GetUtcNow()));
    }

    protected void PublishReversal(Guid sourceId) => unitOfWork.Publish(new MicrofinanceJournalCancelled(sourceId, clock.GetUtcNow()));

    protected static Error Refused(DomainException ex) => Error.Validation(ex.Message);
}
