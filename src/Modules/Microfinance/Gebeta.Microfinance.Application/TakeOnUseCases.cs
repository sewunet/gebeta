using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

public sealed record PastRepayment(DateOnly Date, decimal Amount, string? Reference);

/// <summary>A loan paid out by the old system, with the repayments it took up to <paramref name="TakenOnOn"/>, the day the books move over.</summary>
/// <param name="OldNumber">The loan's number in the old system, kept for reference; it gets a new number here.</param>
public sealed record TakeOnLoanCommand(Guid MemberId, Guid ProductId, DateOnly DisbursedOn, decimal Principal, int TermMonths, decimal? AnnualRate,
    RepaymentFrequency? Frequency, DateOnly? FirstRepaymentOn, DateOnly TakenOnOn, string? OldNumber, string? Purpose, Guid? LoanOfficerId,
    IReadOnlyList<PastRepayment>? History) : ICommand<LoanDto>;

public sealed record PastSavingsEntry(DateOnly Date, SavingsTransactionKind Kind, decimal Amount, string? Reference);

/// <summary>A savings account of the old system: opened here with its deposits and withdrawals up to <paramref name="TakenOnOn"/>.</summary>
public sealed record TakeOnSavingsCommand(Guid MemberId, Guid ProductId, DateOnly OpenedOn, DateOnly TakenOnOn, IReadOnlyList<PastSavingsEntry> History) : ICommand<SavingsAccountDto>;

/// <summary>Takes the balance of an account taken on back off, when nothing has been entered on it since.</summary>
public sealed record CancelSavingsTakeOnCommand(Guid AccountId) : ICommand<SavingsAccountDto>;

/// <summary>
/// Taking on the balances of an old system (docs/modules/savings-and-loans.md): loans with their schedules and past repayments, savings accounts with
/// their past entries, and members' shares. What is owed and held is posted against the take-on account on the take-on date, so the general ledger's
/// opening balances for loans, savings and share capital are these, not a lump sum.
/// </summary>
public sealed class TakeOnHandler(
    IMicrofinanceRepository repository,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<TakeOnLoanCommand, LoanDto>,
      ICommandHandler<TakeOnSavingsCommand, SavingsAccountDto>,
      ICommandHandler<CancelSavingsTakeOnCommand, SavingsAccountDto>
{
    public async Task<Result<LoanDto>> Handle(TakeOnLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var member = await AccessibleAsync(repository.GetMemberAsync(command.MemberId, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return Error.NotFound("Member", command.MemberId);
        }

        var product = await repository.GetLoanProductAsync(command.ProductId, cancellationToken).ConfigureAwait(false);
        if (product is null || product.CompanyId != member.CompanyId)
        {
            return Error.NotFound("Loan product", command.ProductId);
        }

        if (command.TakenOnOn > Today)
        {
            return Error.Validation("The take-on date is today or a past date.");
        }

        string? officer = null;
        if (command.LoanOfficerId is { } officerId)
        {
            var employee = await employees.GetAsync(officerId, cancellationToken).ConfigureAwait(false);
            if (employee is null || employee.CompanyId != member.CompanyId)
            {
                return Error.Validation("Choose a loan officer who is an employee of this company.");
            }

            officer = employee.FullName;
        }

        var settings = await repository.GetSettingsAsync(member.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(member.CompanyId);
        if (await UnknownAccountAsync(member.CompanyId, [product.PortfolioAccountCode, settings.TakeOnAccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        Loan loan;
        IReadOnlyList<LoanInstallment> schedule;
        var history = new List<LoanRepayment>();
        try
        {
            (loan, schedule) = Loan.TakeOn(member, product, new LoanTakeOn(command.DisbursedOn, command.Principal, command.TermMonths, command.AnnualRate, command.Frequency,
                command.FirstRepaymentOn, command.TakenOnOn, command.OldNumber, command.Purpose, command.LoanOfficerId, officer, settings.TakeOnAccountCode));
            loan.AssignName(await NextNumberAsync(loan.CompanyId, loan.DocumentType, LoansHandler.LoanPattern, loan.PostingDate, cancellationToken).ConfigureAwait(false));
            foreach (var past in (command.History ?? []).OrderBy(h => h.Date))
            {
                var repayment = LoanRepayment.History(loan, schedule, past.Date, past.Amount, past.Reference);
                loan.Repaid(repayment);
                repayment.AssignName(await NextNumberAsync(loan.CompanyId, repayment.DocumentType, LoansHandler.RepaymentPattern, repayment.PostingDate, cancellationToken)
                    .ConfigureAwait(false));
                history.Add(repayment);
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(loan, created: true);
        repository.Add(loan);
        foreach (var row in schedule)
        {
            Stamp(row, created: true);
        }

        repository.Add(schedule);
        foreach (var repayment in history)
        {
            Stamp(repayment, created: true);
            repository.Add(repayment);
        }

        PublishJournal(loan.Id, loan.Name!, "Loan Take-on", loan.CompanyId, command.TakenOnOn,
            $"{loan.ProductCode} loan {loan.Name}{(loan.TakeOnReference is { } old ? $" (old {old})" : string.Empty)} of {loan.MemberName} taken on: {loan.Outstanding:N2} owed of {loan.Principal:N2} lent",
            loan.TakeOnLines());
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await LoansHandler.LoanView(repository, UnitOfWork, loan, Today, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SavingsAccountDto>> Handle(TakeOnSavingsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var member = await AccessibleAsync(repository.GetMemberAsync(command.MemberId, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return Error.NotFound("Member", command.MemberId);
        }

        var product = await repository.GetSavingsProductAsync(command.ProductId, cancellationToken).ConfigureAwait(false);
        if (product is null || product.CompanyId != member.CompanyId)
        {
            return Error.NotFound("Savings product", command.ProductId);
        }

        if (command.TakenOnOn > Today || command.TakenOnOn < command.OpenedOn)
        {
            return Error.Validation("The take-on date is on or after the account was opened, and no later than today.");
        }

        if ((command.History ?? []).Any(h => h.Date > command.TakenOnOn))
        {
            return Error.Validation("Past entries are dated up to the take-on date.");
        }

        if (product.Kind == SavingsKind.FixedTerm && (command.History is not [{ Kind: SavingsTransactionKind.Deposit }]))
        {
            return Error.Validation("A fixed-term account is taken on with its one deposit.");
        }

        if (await repository.HasOpenAccountAsync(member.Id, product.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"{member.FullName} already has an open {product.Code} account.");
        }

        var latest = await repository.LatestInterestRunAsync(product.Id, cancellationToken).ConfigureAwait(false);
        if (latest is not null && command.TakenOnOn < latest.To)
        {
            return Error.Validation($"Interest on {product.Code} is posted up to {latest.To:yyyy-MM-dd}; take the account on as it stood on that day or later.");
        }

        var settings = await repository.GetSettingsAsync(member.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(member.CompanyId);
        if (await UnknownAccountAsync(member.CompanyId, [product.AccountCode, settings.TakeOnAccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        SavingsAccount account;
        var entries = new List<SavingsTransaction>();
        var takeOnId = Guid.CreateVersion7();
        try
        {
            account = SavingsAccount.Open(await NextNumberAsync(member.CompanyId, "Savings Account", SavingsHandler.AccountPattern, command.OpenedOn, cancellationToken)
                .ConfigureAwait(false), member, product, command.OpenedOn);
            foreach (var past in (command.History ?? []).OrderBy(h => h.Date).ThenBy(h => h.Kind))
            {
                var entry = SavingsTransaction.TakeOn(account, past.Kind, past.Date, past.Amount, settings.TakeOnAccountCode, past.Reference);
                entry.AssignName(await NextNumberAsync(member.CompanyId, entry.DocumentType, SavingsHandler.TransactionPattern, entry.PostingDate, cancellationToken).ConfigureAwait(false));
                entry.Submit();
                account.Apply(entry);
                if (product.Kind == SavingsKind.FixedTerm)
                {
                    account.FixedDeposited(entry.PostingDate);
                }

                entries.Add(entry);
            }

            account.TakenOn(takeOnId, command.TakenOnOn);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(account, created: true);
        repository.Add(account);
        foreach (var entry in entries)
        {
            Stamp(entry, created: true);
            repository.Add(entry);
        }

        if (account.Balance > 0m)
        {
            PublishJournal(takeOnId, account.Number, "Savings Take-on", account.CompanyId, command.TakenOnOn,
                $"{account.ProductCode} savings {account.Number} of {account.MemberName} taken on: {account.Balance:N2} held",
                [new(settings.TakeOnAccountCode, account.Balance, 0m, account.BranchId), new(account.AccountCode, 0m, account.Balance, account.BranchId)]);
        }

        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return SavingsHandler.ToDto(account);
    }

    public async Task<Result<SavingsAccountDto>> Handle(CancelSavingsTakeOnCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var account = await AccessibleAsync(repository.GetAccountAsync(command.AccountId, cancellationToken), a => a.CompanyId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Error.NotFound("Savings account", command.AccountId);
        }

        if (account.TakeOnId is not { } takeOnId)
        {
            return Error.Validation($"{account.Number} was not taken on from an old system.");
        }

        var entries = await repository.TransactionsAsync(account.Id, cancellationToken).ConfigureAwait(false);
        if (account.Status != SavingsAccountStatus.Open || entries.Any(t => t.DocStatus == DocStatus.Submitted && !t.TakenOn))
        {
            return Error.Validation($"{account.Number} has entries since it was taken on; it stays.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var past in entries.Where(t => t.DocStatus == DocStatus.Submitted).Reverse())
            {
                var tracked = (await repository.GetTransactionAsync(past.Id, cancellationToken).ConfigureAwait(false))!;
                tracked.Cancel();
                account.Apply(tracked, reverse: true);
                Stamp(tracked);
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (account.Kind == SavingsKind.FixedTerm)
        {
            account.FixedDepositCancelled();
        }

        account.TakeOnCancelled();
        Stamp(account);
        PublishReversal(takeOnId);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return SavingsHandler.ToDto(account);
    }
}
