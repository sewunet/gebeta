using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

public sealed record OpenSavingsAccountCommand(Guid MemberId, Guid ProductId, DateOnly OpenedOn) : ICommand<SavingsAccountDto>;

public sealed record ListSavingsAccountsQuery(Guid CompanyId, Guid? MemberId, Guid? ProductId, Guid? BranchId, string? Status) : IQuery<IReadOnlyList<SavingsAccountDto>>;

public sealed record SavingsStatementQuery(Guid AccountId) : IQuery<SavingsStatementDto>;

/// <param name="CashAccountCode">The cash or bank account the money came in to or went out of; cash on hand when not given.</param>
/// <param name="AmendedFromId">A cancelled transaction this one corrects.</param>
public sealed record SavingsTransactionCommand(Guid AccountId, SavingsTransactionKind Kind, DateOnly Date, decimal Amount, string? CashAccountCode, string? Reference,
    Guid? AmendedFromId = null) : ICommand<SavingsTransactionDto>;

/// <summary>Pays out the whole balance and closes the account.</summary>
public sealed record CloseSavingsAccountCommand(Guid AccountId, DateOnly Date, string? CashAccountCode, string? Reference) : ICommand<SavingsAccountDto>;

public sealed record CancelSavingsTransactionCommand(Guid Id) : ICommand<SavingsTransactionDto>;

/// <summary>Pays a fixed-term deposit out with its interest, at maturity or broken early: in cash or to another open account of the member, closing it.</summary>
/// <param name="ToAccountId">Another savings account of the member to move the money to; else it is paid out of <paramref name="CashAccountCode"/>.</param>
public sealed record PayOutFixedDepositCommand(Guid AccountId, DateOnly Date, string? CashAccountCode, Guid? ToAccountId, string? Reference) : ICommand<SavingsAccountDto>;

public sealed record ListSavingsTransactionsQuery(Guid CompanyId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<SavingsTransactionDto>>;

public sealed record PreviewInterestQuery(Guid ProductId, DateOnly From, DateOnly To) : IQuery<InterestRunDto>;

public sealed record RunInterestCommand(Guid ProductId, DateOnly From, DateOnly To) : ICommand<InterestRunDto>;

public sealed record CancelInterestRunCommand(Guid Id) : ICommand<InterestRunDto>;

public sealed record GetInterestRunQuery(Guid Id) : IQuery<InterestRunDto>;

public sealed record ListInterestRunsQuery(Guid CompanyId) : IQuery<IReadOnlyList<InterestRunDto>>;

/// <summary>
/// Savings accounts (docs/modules/savings-and-loans.md): opened for a member in a product, deposits and withdrawals at the counter (each posted at once,
/// cancelled and re-entered when wrong), closing, and the interest run that credits interest less the tax withheld.
/// </summary>
public sealed class SavingsHandler(
    IMicrofinanceRepository repository,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<OpenSavingsAccountCommand, SavingsAccountDto>,
      IQueryHandler<ListSavingsAccountsQuery, IReadOnlyList<SavingsAccountDto>>,
      IQueryHandler<SavingsStatementQuery, SavingsStatementDto>,
      ICommandHandler<SavingsTransactionCommand, SavingsTransactionDto>,
      ICommandHandler<CloseSavingsAccountCommand, SavingsAccountDto>,
      ICommandHandler<CancelSavingsTransactionCommand, SavingsTransactionDto>,
      ICommandHandler<PayOutFixedDepositCommand, SavingsAccountDto>,
      IQueryHandler<ListSavingsTransactionsQuery, IReadOnlyList<SavingsTransactionDto>>,
      IQueryHandler<PreviewInterestQuery, InterestRunDto>,
      ICommandHandler<RunInterestCommand, InterestRunDto>,
      ICommandHandler<CancelInterestRunCommand, InterestRunDto>,
      IQueryHandler<GetInterestRunQuery, InterestRunDto>,
      IQueryHandler<ListInterestRunsQuery, IReadOnlyList<InterestRunDto>>
{
    public const string AccountPattern = "SAV-.######";
    public const string TransactionPattern = "SVT-.FY.-.######";
    public const string InterestPattern = "SIR-.FY.-.####";

    public async Task<Result<SavingsAccountDto>> Handle(OpenSavingsAccountCommand command, CancellationToken cancellationToken)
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

        if (await repository.HasOpenAccountAsync(member.Id, product.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"{member.FullName} already has an open {product.Code} account.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        SavingsAccount account;
        try
        {
            account = SavingsAccount.Open(await NextNumberAsync(member.CompanyId, "Savings Account", AccountPattern, command.OpenedOn, cancellationToken).ConfigureAwait(false),
                member, product, command.OpenedOn);
            var latest = await repository.LatestInterestRunAsync(product.Id, cancellationToken).ConfigureAwait(false);
            if (latest is not null && command.OpenedOn <= latest.To)
            {
                return Error.Validation($"Interest on {product.Code} is posted up to {latest.To:yyyy-MM-dd}; open the account after that.");
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(account, created: true);
        repository.Add(account);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(account);
    }

    public async Task<Result<IReadOnlyList<SavingsAccountDto>>> Handle(ListSavingsAccountsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        SavingsAccountStatus? status = Enum.TryParse<SavingsAccountStatus>(query.Status, true, out var s) ? s : null;
        return (await repository.ListAccountsAsync(query.CompanyId, query.MemberId, query.ProductId, query.BranchId, status, cancellationToken).ConfigureAwait(false))
            .Select(ToDto).ToList();
    }

    public async Task<Result<SavingsStatementDto>> Handle(SavingsStatementQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var account = await AccessibleAsync(repository.GetAccountAsync(query.AccountId, cancellationToken), a => a.CompanyId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Error.NotFound("Savings account", query.AccountId);
        }

        var transactions = await repository.TransactionsAsync(account.Id, cancellationToken).ConfigureAwait(false);
        var balance = 0m;
        var lines = new List<SavingsTransactionDto>();
        foreach (var t in transactions)
        {
            decimal? after = null;
            if (t.DocStatus == DocStatus.Submitted)
            {
                balance += t.SignedAmount;
                after = balance;
            }

            lines.Add(ToDto(t, after, null, null));
        }

        var live = transactions.Where(t => t.DocStatus == DocStatus.Submitted).ToList();
        decimal? payout = null;
        bool? matured = null;
        if (account is { Kind: SavingsKind.FixedTerm, Status: SavingsAccountStatus.Open, DepositedOn: { } deposited } && deposited <= Today)
        {
            var product = (await repository.GetSavingsProductAsync(account.ProductId, cancellationToken).ConfigureAwait(false))!;
            var (gross, tax, done) = account.FixedInterest(Today, product.InterestTaxRate);
            (payout, matured) = (account.Balance + gross - tax, done);
        }

        return new SavingsStatementDto(ToDto(account), lines, live.Where(t => t.Kind == SavingsTransactionKind.Deposit).Sum(t => t.Amount),
            live.Where(t => t.Kind == SavingsTransactionKind.Withdrawal).Sum(t => t.Amount), live.Where(t => t.Kind == SavingsTransactionKind.Interest).Sum(t => t.Amount),
            live.Where(t => t.Kind == SavingsTransactionKind.Dividend).Sum(t => t.Amount), payout, matured);
    }

    public async Task<Result<SavingsTransactionDto>> Handle(SavingsTransactionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = await CounterAsync(command, closes: false, cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? result.Error! : await TransactionDtoAsync(result.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Compulsory savings are paid back only on closing, and only when the member owes no loan.</summary>
    public async Task<Result<SavingsAccountDto>> Handle(CloseSavingsAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var account = await AccessibleAsync(repository.GetAccountAsync(command.AccountId, cancellationToken), a => a.CompanyId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Error.NotFound("Savings account", command.AccountId);
        }

        if (account.Kind == SavingsKind.Compulsory && await repository.OpenLoansOfMemberAsync(account.MemberId, cancellationToken).ConfigureAwait(false) is [var loan, ..])
        {
            return Error.Validation($"{account.MemberName} has loan {loan.Name} ({loan.Status}); compulsory savings stay until it is repaid.");
        }

        if (account.Balance > 0m)
        {
            var paid = await CounterAsync(new SavingsTransactionCommand(account.Id, SavingsTransactionKind.Withdrawal, command.Date, account.Balance, command.CashAccountCode,
                command.Reference), closes: true, cancellationToken).ConfigureAwait(false);
            return paid.IsFailure ? paid.Error! : ToDto((await repository.GetAccountAsync(account.Id, cancellationToken).ConfigureAwait(false))!);
        }

        try
        {
            account.EnsureOpenOn(command.Date);
            account.Close(command.Date);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(account);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(account);
    }

    public async Task<Result<SavingsTransactionDto>> Handle(CancelSavingsTransactionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await AccessibleAsync(repository.GetTransactionAsync(command.Id, cancellationToken), t => t.CompanyId, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Error.NotFound("Savings transaction", command.Id);
        }

        if (entry.Kind == SavingsTransactionKind.Interest)
        {
            return Error.Validation("Interest is taken back by cancelling its interest run.");
        }

        if (entry.Kind == SavingsTransactionKind.Dividend)
        {
            return Error.Validation("A dividend is taken back by cancelling its dividend run.");
        }

        if (entry.TakenOn)
        {
            return Error.Validation("This entry came with the balance taken on from the old system; cancel the take-on to correct it.");
        }

        if (entry.TransferId is not null)
        {
            return Error.Validation("This is one side of a fixed-term deposit moved at maturity; it stays.");
        }

        var account = (await repository.GetAccountAsync(entry.AccountId, cancellationToken).ConfigureAwait(false))!;
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (account.Status == SavingsAccountStatus.Closed)
            {
                throw new DomainException("microfinance.account_closed", $"{account.Number} is closed; its transactions stay.");
            }

            if (account.InterestPostedTo is { } closed && entry.PostingDate <= closed)
            {
                throw new DomainException("microfinance.period_closed", $"Interest is posted to {account.Number} up to {closed:yyyy-MM-dd}; this transaction is in that period.");
            }

            entry.Cancel();
            account.Apply(entry, reverse: true);
            if (account.Kind == SavingsKind.FixedTerm && entry.Kind == SavingsTransactionKind.Deposit)
            {
                account.FixedDepositCancelled();
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(entry);
        Stamp(account);
        PublishReversal(entry.Id);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await TransactionDtoAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SavingsTransactionDto>>> Handle(ListSavingsTransactionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ListTransactionsAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Select(t => ToDto(t, null, null, null)).ToList();
    }

    private async Task<Result<SavingsTransaction>> CounterAsync(SavingsTransactionCommand command, bool closes, CancellationToken cancellationToken)
    {
        var account = await AccessibleAsync(repository.GetAccountAsync(command.AccountId, cancellationToken), a => a.CompanyId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Error.NotFound("Savings account", command.AccountId);
        }

        if (command.Date > Today)
        {
            return Error.Validation("A transaction cannot be dated in the future.");
        }

        var product = (await repository.GetSavingsProductAsync(account.ProductId, cancellationToken).ConfigureAwait(false))!;
        SavingsTransaction entry;
        try
        {
            entry = SavingsTransaction.Counter(account, product, command.Kind, command.Date, command.Amount, command.CashAccountCode, command.Reference, closes);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(account.CompanyId, [entry.CashAccountCode!, account.AccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        if (command.AmendedFromId is { } amends)
        {
            var cancelled = await repository.GetTransactionAsync(amends, cancellationToken).ConfigureAwait(false);
            if (cancelled is null || cancelled.AccountId != account.Id)
            {
                return Error.NotFound("Savings transaction", amends);
            }

            if (await UnitOfWork.AmendmentOfAsync<SavingsTransaction>(amends, cancellationToken).ConfigureAwait(false) is { } already)
            {
                return Error.Validation($"{cancelled.Name} is already replaced by {already.Number}.");
            }

            try
            {
                entry.MarkAsAmendmentOf(cancelled);
            }
            catch (DomainException ex)
            {
                return Refused(ex);
            }
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        entry.AssignName(await NextNumberAsync(account.CompanyId, entry.DocumentType, TransactionPattern, entry.PostingDate, cancellationToken).ConfigureAwait(false));
        try
        {
            entry.Submit();
            account.Apply(entry);
            if (account.Kind == SavingsKind.FixedTerm && entry.Kind == SavingsTransactionKind.Deposit)
            {
                account.FixedDeposited(entry.PostingDate);
            }

            if (closes)
            {
                account.Close(command.Date);
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(entry, created: true);
        Stamp(account);
        repository.Add(entry);
        var what = entry.Kind == SavingsTransactionKind.Deposit ? "Deposit to" : closes ? "Closing payout of" : "Withdrawal from";
        PublishJournal(entry.Id, entry.Name!, entry.DocumentType, entry.CompanyId, entry.PostingDate,
            $"{what} {account.Number} ({account.ProductCode}), {account.MemberName}{(entry.Reference is { } r ? ", " + r : string.Empty)}", entry.JournalLines(account));
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entry;
    }

    /// <summary>
    /// Credits the deposit's interest (less the tax withheld) and pays the whole balance out, closing the account. Posted as two journals: the interest, and
    /// the payout to cash or to the other account.
    /// </summary>
    public async Task<Result<SavingsAccountDto>> Handle(PayOutFixedDepositCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var account = await AccessibleAsync(repository.GetAccountAsync(command.AccountId, cancellationToken), a => a.CompanyId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Error.NotFound("Savings account", command.AccountId);
        }

        if (command.Date > Today)
        {
            return Error.Validation("A deposit cannot be paid out on a future date.");
        }

        SavingsAccount? target = null;
        if (command.ToAccountId is { } toId)
        {
            target = await repository.GetAccountAsync(toId, cancellationToken).ConfigureAwait(false);
            if (target is null || target.MemberId != account.MemberId || target.Id == account.Id || target.Kind == SavingsKind.FixedTerm)
            {
                return Error.Validation("Move the deposit to another open savings account of the same member, not a fixed-term one.");
            }
        }

        var product = (await repository.GetSavingsProductAsync(account.ProductId, cancellationToken).ConfigureAwait(false))!;
        var cash = Text.Optional(command.CashAccountCode, 20) ?? MicrofinanceAccounts.CashOnHand;
        if (await UnknownAccountAsync(account.CompanyId, target is null ? [cash, .. product.Accounts] : [target.AccountCode, .. product.Accounts], cancellationToken)
                .ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        SavingsTransaction? interest = null;
        SavingsTransaction payout;
        SavingsTransaction? moved = null;
        try
        {
            var (gross, tax, matured) = account.FixedInterest(command.Date, product.InterestTaxRate);
            if (gross - tax > 0m)
            {
                interest = SavingsTransaction.FixedInterest(account, command.Date, gross, tax);
                interest.AssignName(await NextNumberAsync(account.CompanyId, interest.DocumentType, TransactionPattern, command.Date, cancellationToken).ConfigureAwait(false));
                interest.Submit();
                account.Apply(interest);
            }

            var transferId = target is null ? (Guid?)null : Guid.CreateVersion7();
            var reference = command.Reference ?? (matured ? "Matured" : "Broken before maturity");
            payout = SavingsTransaction.Payout(account, command.Date, target?.AccountCode ?? cash, reference, transferId);
            payout.AssignName(await NextNumberAsync(account.CompanyId, payout.DocumentType, TransactionPattern, command.Date, cancellationToken).ConfigureAwait(false));
            payout.Submit();
            account.Apply(payout);
            account.Close(command.Date);
            if (target is not null)
            {
                moved = SavingsTransaction.TransferIn(target, command.Date, payout.Amount, account.AccountCode, $"From {account.Number}", transferId!.Value);
                moved.AssignName(await NextNumberAsync(account.CompanyId, moved.DocumentType, TransactionPattern, command.Date, cancellationToken).ConfigureAwait(false));
                moved.Submit();
                target.Apply(moved);
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        foreach (var entry in new[] { interest, payout, moved }.OfType<SavingsTransaction>())
        {
            Stamp(entry, created: true);
            repository.Add(entry);
        }

        Stamp(account);
        if (target is not null)
        {
            Stamp(target);
        }

        if (interest is not null)
        {
            PublishJournal(interest.Id, interest.Name!, interest.DocumentType, account.CompanyId, interest.PostingDate,
                $"Interest on fixed-term deposit {account.Number}, {account.MemberName}, {interest.Reference}; tax withheld {interest.Tax:N2}",
                FixedInterestLines(account, product, interest));
        }

        PublishJournal(payout.Id, payout.Name!, payout.DocumentType, account.CompanyId, payout.PostingDate,
            target is null ? $"Fixed-term deposit {account.Number} of {account.MemberName} paid out" : $"Fixed-term deposit {account.Number} of {account.MemberName} moved to {target.Number}",
            payout.JournalLines(account));
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(account);
    }

    internal static IReadOnlyList<JournalLine> FixedInterestLines(SavingsAccount account, SavingsProduct product, SavingsTransaction interest)
    {
        var lines = new List<JournalLine> { new(product.InterestExpenseAccountCode, interest.GrossInterest ?? 0m, 0m, account.BranchId), new(account.AccountCode, 0m, interest.Amount, account.BranchId) };
        if (interest.Tax is > 0m and var tax)
        {
            lines.Add(new JournalLine(product.TaxAccountCode, 0m, tax, null));
        }

        return lines;
    }

    // ---------------------------------------------------------------- interest

    public async Task<Result<InterestRunDto>> Handle(PreviewInterestQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var product = await AccessibleAsync(repository.GetSavingsProductAsync(query.ProductId, cancellationToken), p => p.CompanyId, cancellationToken).ConfigureAwait(false);
        if (product is null)
        {
            return Error.NotFound("Savings product", query.ProductId);
        }

        var built = await BuildRunAsync(product, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return built.IsFailure ? built.Error! : RunDto(built.Value.Run, built.Value.Lines, preview: true);
    }

    /// <summary>Credits each account its interest less tax, closes the period for the product's accounts, and posts one journal.</summary>
    public async Task<Result<InterestRunDto>> Handle(RunInterestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var product = await AccessibleAsync(repository.GetSavingsProductAsync(command.ProductId, cancellationToken), p => p.CompanyId, cancellationToken).ConfigureAwait(false);
        if (product is null)
        {
            return Error.NotFound("Savings product", command.ProductId);
        }

        if (await UnknownAccountAsync(product.CompanyId, product.Accounts, cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var built = await BuildRunAsync(product, command.From, command.To, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var (run, lines, accounts) = built.Value;
        run.AssignName(await NextNumberAsync(product.CompanyId, run.DocumentType, InterestPattern, run.PostingDate, cancellationToken).ConfigureAwait(false));
        run.Submit();
        Stamp(run, created: true);
        repository.Add(run);
        var seq = 0;
        foreach (var line in lines.Where(l => l.Net > 0m))
        {
            var account = accounts.Single(a => a.Id == line.AccountId);
            var credit = SavingsTransaction.Interest(account, run, line);
            credit.AssignName($"{run.Name}/{++seq:0000}");
            credit.Submit();
            account.Apply(credit);
            Stamp(credit, created: true);
            repository.Add(credit);
        }

        foreach (var account in accounts.Where(a => a.Status == SavingsAccountStatus.Open || a.ClosedOn > run.To))
        {
            account.InterestPosted(run.To);
            Stamp(account);
        }

        PublishJournal(run.Id, run.Name!, run.DocumentType, run.CompanyId, run.PostingDate,
            $"Interest on {product.Code} savings {run.From:yyyy-MM-dd} to {run.To:yyyy-MM-dd} at {product.AnnualRate:P2}, tax withheld {run.Tax:N2}",
            InterestRun.JournalLines(product, lines));
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return RunDto(run, lines, preview: false);
    }

    /// <summary>Takes the latest run of a product back: its credits come off the accounts and the period opens again.</summary>
    public async Task<Result<InterestRunDto>> Handle(CancelInterestRunCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await AccessibleAsync(repository.GetInterestRunAsync(command.Id, cancellationToken), r => r.CompanyId, cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return Error.NotFound("Interest run", command.Id);
        }

        var latest = await repository.LatestInterestRunAsync(run.ProductId, cancellationToken).ConfigureAwait(false);
        if (latest?.Id != run.Id)
        {
            return Error.Validation(latest is null ? $"{run.Name} is {run.DocStatus}." : $"Cancel the later run {latest.Name} first.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var accounts = await repository.AccountsOfProductAsync(run.ProductId, cancellationToken).ConfigureAwait(false);
        var credits = await repository.TransactionsOfRunAsync(run.Id, cancellationToken).ConfigureAwait(false);
        try
        {
            run.Cancel();
            foreach (var credit in credits)
            {
                var account = accounts.Single(a => a.Id == credit.AccountId);
                credit.Cancel();
                account.Apply(credit, reverse: true);
                Stamp(credit);
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        foreach (var account in accounts.Where(a => a.InterestPostedTo == run.To))
        {
            account.InterestUndone(run.PreviousTo);
            Stamp(account);
        }

        Stamp(run);
        PublishReversal(run.Id);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<InterestRunDto>> Handle(GetInterestRunQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var run = await AccessibleAsync(repository.GetInterestRunAsync(query.Id, cancellationToken), r => r.CompanyId, cancellationToken).ConfigureAwait(false);
        return run is null ? Error.NotFound("Interest run", query.Id) : await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<InterestRunDto>>> Handle(ListInterestRunsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ListInterestRunsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(r => RunDto(r, [], preview: false)).ToList();
    }

    private async Task<Result<(InterestRun Run, IReadOnlyList<InterestLine> Lines, IReadOnlyList<SavingsAccount> Accounts)>> BuildRunAsync(SavingsProduct product,
        DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (product.Kind == SavingsKind.FixedTerm)
        {
            return Error.Validation($"{product.Code} holds fixed-term deposits: each earns its interest when it is paid out.");
        }

        var latest = await repository.LatestInterestRunAsync(product.Id, cancellationToken).ConfigureAwait(false);
        var accounts = await repository.AccountsOfProductAsync(product.Id, cancellationToken).ConfigureAwait(false);
        var movements = (await repository.MovementsOfProductAsync(product.Id, to, cancellationToken).ConfigureAwait(false)).ToLookup(m => m.AccountId);
        var lines = new List<InterestLine>();
        try
        {
            foreach (var account in accounts.Where(a => a.OpenedOn <= to && (a.ClosedOn is null || a.ClosedOn >= from)).OrderBy(a => a.Number))
            {
                var (average, gross, tax) = SavingsInterest.For(movements[account.Id].Select(m => (m.Date, m.Signed)), from, to, product.AnnualRate, product.InterestTaxRate);
                if (gross > 0m)
                {
                    lines.Add(new InterestLine(account.Id, account.Number, account.MemberName, account.BranchId, average, gross, tax));
                }
            }

            return (InterestRun.Create(product, from, to, Today, latest?.To, lines), lines, accounts);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }
    }

    private async Task<InterestRunDto> RunDtoAsync(InterestRun run, CancellationToken cancellationToken)
    {
        var credits = await repository.TransactionsOfRunAsync(run.Id, cancellationToken).ConfigureAwait(false);
        var lines = credits.Select(c => new InterestLine(c.AccountId, c.AccountNumber, c.MemberName, Guid.Empty, 0m, c.GrossInterest ?? 0m, c.Tax ?? 0m)).ToList();
        return RunDto(run, lines, preview: false);
    }

    private static InterestRunDto RunDto(InterestRun run, IReadOnlyList<InterestLine> lines, bool preview) =>
        new(preview ? null : run.Id, run.Name, run.CompanyId, run.ProductId, run.ProductCode, run.From, run.To, run.AnnualRate, run.Accounts, run.Gross, run.Tax, run.Net,
            preview ? "Preview" : run.DocStatus.ToString(),
            lines.Select(l => new InterestLineDto(l.AccountId, l.AccountNumber, l.MemberName, l.AverageBalance, l.Gross, l.Tax, l.Net)).ToList());

    private async Task<SavingsTransactionDto> TransactionDtoAsync(SavingsTransaction t, CancellationToken cancellationToken)
    {
        var from = t.AmendedFromId is { } id ? await UnitOfWork.DocumentAsync<SavingsTransaction>(id, cancellationToken).ConfigureAwait(false) : null;
        var by = t.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<SavingsTransaction>(t.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(t, null, from, by);
    }

    internal static SavingsTransactionDto ToDto(SavingsTransaction t, decimal? balanceAfter, DocumentLink? amendedFrom, DocumentLink? amendedBy) =>
        new(t.Id, t.Name, t.AccountId, t.AccountNumber, t.MemberName, t.PostingDate, t.Kind.ToString(), t.Amount, t.GrossInterest, t.Tax, t.CashAccountCode, t.Reference,
            t.Closes, t.DocStatus.ToString(), balanceAfter, t.InterestRunId, t.AmendedFromId, amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number, t.TakenOn, t.DividendRunId,
            t.TransferId);

    internal static SavingsAccountDto ToDto(SavingsAccount a) =>
        new(a.Id, a.CompanyId, a.Number, a.MemberId, a.MemberNumber, a.MemberName, a.ProductId, a.ProductCode, a.Kind.ToString(), a.BranchId, a.BranchName, a.AccountCode,
            a.OpenedOn, a.Status.ToString(), a.ClosedOn, a.Balance, a.InterestPostedTo, a.TermMonths, a.FixedRate, a.EarlyRate, a.DepositedOn, a.MaturesOn, a.TakeOnId is not null);
}
