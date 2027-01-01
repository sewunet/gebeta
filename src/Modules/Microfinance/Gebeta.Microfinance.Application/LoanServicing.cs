using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

/// <param name="CapitaliseInterest">Add the interest in arrears to what is owed (and to income now) instead of collecting it with the first new instalment.</param>
/// <param name="FirstRepaymentOn">Left out: a period after <paramref name="On"/>.</param>
public sealed record RescheduleLoanCommand(Guid Id, DateOnly On, int TermMonths, RepaymentFrequency? Frequency, decimal? AnnualRate, bool CapitaliseInterest,
    DateOnly? FirstRepaymentOn, string Reason) : ICommand<LoanDto>;

public sealed record RecoverLoanCommand(Guid LoanId, DateOnly On, decimal Amount, string? CashAccountCode, string? Reference) : ICommand<LoanRecoveryDto>;

public sealed record CancelRecoveryCommand(Guid Id) : ICommand<LoanRecoveryDto>;

public sealed record ListRecoveriesQuery(Guid CompanyId) : IQuery<IReadOnlyList<LoanRecoveryDto>>;

/// <summary>
/// After the payout (docs/modules/savings-and-loans.md): rescheduling a loan the member cannot keep up with, and money recovered on a loan written off.
/// </summary>
public sealed class LoanServicingHandler(
    IMicrofinanceRepository repository,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<RescheduleLoanCommand, LoanDto>,
      ICommandHandler<RecoverLoanCommand, LoanRecoveryDto>,
      ICommandHandler<CancelRecoveryCommand, LoanRecoveryDto>,
      IQueryHandler<ListRecoveriesQuery, IReadOnlyList<LoanRecoveryDto>>
{
    public const string RecoveryPattern = "LRC-.FY.-.#####";

    /// <summary>A reschedule stands: repayments before it can no longer be cancelled, and it is not undone (reschedule again to change it).</summary>
    public async Task<Result<LoanDto>> Handle(RescheduleLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        if (command.On > Today)
        {
            return Error.Validation("A loan is rescheduled today or on a past date.");
        }

        var repayments = (await repository.RepaymentsAsync(loan.Id, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var schedule = await repository.InstallmentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        (IReadOnlyList<LoanInstallment> Removed, IReadOnlyList<LoanInstallment> Added, IReadOnlyList<JournalLine> Lines) changed;
        try
        {
            changed = loan.Reschedule(schedule, new LoanReschedule(command.On, command.TermMonths, command.Frequency, command.AnnualRate, command.CapitaliseInterest,
                command.FirstRepaymentOn, command.Reason, repayments.Count > 0 ? repayments.Max(r => r.PostingDate) : null));
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(loan);
        repository.Remove(changed.Removed);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false); // the new instalments may take the numbers of those removed
        foreach (var row in schedule.Except(changed.Removed))
        {
            Stamp(row);
        }

        foreach (var row in changed.Added)
        {
            Stamp(row, created: true);
        }

        repository.Add(changed.Added);
        if (changed.Lines.Count > 0)
        {
            PublishJournal(loan.RescheduleId!.Value, loan.Name!, "Loan Reschedule", loan.CompanyId, command.On,
                $"{loan.Name} of {loan.MemberName} rescheduled: interest in arrears of {changed.Lines[0].Debit:N2} capitalised ({loan.RescheduleReason})", changed.Lines);
        }

        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await LoansHandler.LoanView(repository, UnitOfWork, loan, Today, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoanRecoveryDto>> Handle(RecoverLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.LoanId, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.LoanId);
        }

        if (command.On > Today)
        {
            return Error.Validation("A recovery cannot be dated in the future.");
        }

        var latest = (await repository.RecoveriesAsync(loan.Id, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        if (latest.Count > 0 && command.On < latest.Max(r => r.PostingDate))
        {
            return Error.Validation($"{loan.Name} has a recovery on {latest.Max(r => r.PostingDate):yyyy-MM-dd}; enter recoveries in date order.");
        }

        var settings = await repository.GetSettingsAsync(loan.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(loan.CompanyId);
        LoanRecovery recovery;
        try
        {
            recovery = LoanRecovery.Make(loan, command.On, command.Amount, command.CashAccountCode, settings.RecoveryIncomeAccountCode, command.Reference);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(loan.CompanyId, [recovery.CashAccountCode, recovery.IncomeAccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        recovery.AssignName(await NextNumberAsync(loan.CompanyId, recovery.DocumentType, RecoveryPattern, recovery.PostingDate, cancellationToken).ConfigureAwait(false));
        Stamp(recovery, created: true);
        Stamp(loan);
        repository.Add(recovery);
        PublishJournal(recovery.Id, recovery.Name!, recovery.DocumentType, loan.CompanyId, recovery.PostingDate,
            $"Recovered on {loan.Name} of {loan.MemberName}, written off on {loan.WrittenOffOn:yyyy-MM-dd}{(recovery.Reference is { } r ? ", " + r : string.Empty)}",
            recovery.JournalLines(loan));
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return LoansHandler.ToDto(recovery);
    }

    public async Task<Result<LoanRecoveryDto>> Handle(CancelRecoveryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var recovery = await AccessibleAsync(repository.GetRecoveryAsync(command.Id, cancellationToken), r => r.CompanyId, cancellationToken).ConfigureAwait(false);
        if (recovery is null)
        {
            return Error.NotFound("Loan recovery", command.Id);
        }

        var latest = (await repository.RecoveriesAsync(recovery.LoanId, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted)
            .OrderBy(r => r.PostingDate).ThenBy(r => r.CreatedAt).LastOrDefault();
        if (latest?.Id != recovery.Id)
        {
            return Error.Validation(latest is null ? $"{recovery.Name} is {recovery.DocStatus}." : $"Cancel the later recovery {latest.Name} first.");
        }

        var loan = (await repository.GetLoanAsync(recovery.LoanId, cancellationToken).ConfigureAwait(false))!;
        try
        {
            recovery.Cancel();
            loan.RecoveryCancelled(recovery.Amount);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(recovery);
        Stamp(loan);
        PublishReversal(recovery.Id);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LoansHandler.ToDto(recovery);
    }

    public async Task<Result<IReadOnlyList<LoanRecoveryDto>>> Handle(ListRecoveriesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var loans = await repository.ListLoansAsync(query.CompanyId, null, LoanStatus.WrittenOff, null, cancellationToken).ConfigureAwait(false);
        var all = new List<LoanRecoveryDto>();
        foreach (var loan in loans)
        {
            all.AddRange((await repository.RecoveriesAsync(loan.Id, cancellationToken).ConfigureAwait(false)).Select(LoansHandler.ToDto));
        }

        return all.OrderByDescending(r => r.Date).ThenByDescending(r => r.Number, StringComparer.Ordinal).ToList();
    }
}
