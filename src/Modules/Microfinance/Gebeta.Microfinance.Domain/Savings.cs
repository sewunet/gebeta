using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

public enum SavingsAccountStatus
{
    Open,
    Closed,
}

/// <summary>
/// A member's account in one savings product. The balance is the sum of its submitted transactions; a row version keeps two tellers from changing it at
/// once. Interest runs close a period: nothing may be dated on or before the end of the last one.
/// </summary>
public sealed class SavingsAccount : Entity, IAudited
{
    private SavingsAccount()
    {
        Number = string.Empty;
        MemberNumber = string.Empty;
        MemberName = string.Empty;
        ProductCode = string.Empty;
        BranchName = string.Empty;
        AccountCode = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Number { get; private set; }
    public Guid MemberId { get; private set; }
    public string MemberNumber { get; private set; }
    public string MemberName { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductCode { get; private set; }
    public SavingsKind Kind { get; private set; }
    public Guid BranchId { get; private set; }
    public string BranchName { get; private set; }

    /// <summary>The liability account its balance sits in, from the product when opened.</summary>
    public string AccountCode { get; private set; }

    public DateOnly OpenedOn { get; private set; }
    public SavingsAccountStatus Status { get; private set; }
    public DateOnly? ClosedOn { get; private set; }
    public decimal Balance { get; private set; }

    /// <summary>The end of the last interest period posted to it; transactions must come after.</summary>
    public DateOnly? InterestPostedTo { get; private set; }

    /// <summary>Fixed-term accounts: the term, the rates fixed when it was opened, the deposit's date and when it matures.</summary>
    public int? TermMonths { get; private set; }

    public decimal? FixedRate { get; private set; }
    public decimal? EarlyRate { get; private set; }
    public DateOnly? DepositedOn { get; private set; }
    public DateOnly? MaturesOn { get; private set; }

    /// <summary>The source of the journal of a balance taken on from an old system.</summary>
    public Guid? TakeOnId { get; private set; }

    public static SavingsAccount Open(string number, Member member, SavingsProduct product, DateOnly openedOn)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(product);
        member.EnsureActive();
        if (product.CompanyId != member.CompanyId || !product.IsActive)
        {
            throw new DomainException("microfinance.product", "Choose an active savings product of the member's company.");
        }

        if (openedOn < member.JoinedOn)
        {
            throw new DomainException("microfinance.opened", "An account cannot be opened before the member joined.");
        }

        return new SavingsAccount
        {
            CompanyId = member.CompanyId, Number = Text.Required(number, 30, "the account number"), MemberId = member.Id, MemberNumber = member.Number,
            MemberName = member.FullName, ProductId = product.Id, ProductCode = product.Code, Kind = product.Kind, BranchId = member.BranchId,
            BranchName = member.BranchName, AccountCode = product.AccountCode, OpenedOn = openedOn, Status = SavingsAccountStatus.Open,
            TermMonths = product.TermMonths, FixedRate = product.Kind == SavingsKind.FixedTerm ? product.AnnualRate : null, EarlyRate = product.EarlyRate,
        };
    }

    /// <summary>A fixed-term account's one deposit: the term runs from its date.</summary>
    public void FixedDeposited(DateOnly on)
    {
        DepositedOn = on;
        MaturesOn = on.AddMonths(TermMonths ?? 0);
    }

    public void FixedDepositCancelled()
    {
        DepositedOn = null;
        MaturesOn = null;
    }

    /// <summary>
    /// A fixed-term deposit's interest when paid out on <paramref name="on"/>: at the fixed rate up to maturity once it has matured (nothing after), at the
    /// early rate up to the day when broken before; the product's tax withheld.
    /// </summary>
    public (decimal Gross, decimal Tax, bool Matured) FixedInterest(DateOnly on, decimal taxRate)
    {
        if (Kind != SavingsKind.FixedTerm || DepositedOn is not { } from || MaturesOn is not { } matures)
        {
            throw new DomainException("microfinance.not_fixed", $"{Number} holds no fixed-term deposit.");
        }

        if (on < from)
        {
            throw new DomainException("microfinance.before_deposit", $"The deposit in {Number} was made on {from:yyyy-MM-dd}.");
        }

        var matured = on >= matures;
        var days = (matured ? matures : on).DayNumber - from.DayNumber;
        var gross = Text.Money(Balance * (matured ? FixedRate ?? 0m : EarlyRate ?? 0m) * days / 365m);
        return (gross, Text.Money(gross * taxRate), matured);
    }

    /// <summary>A balance taken on from an old system: interest up to the take-on date was the old system's.</summary>
    public void TakenOn(Guid takeOnId, DateOnly on)
    {
        TakeOnId = takeOnId;
        InterestPosted(on);
    }

    public void TakeOnCancelled()
    {
        TakeOnId = null;
        InterestPostedTo = null;
    }

    /// <summary>Changes the balance by a submitted (or cancelled, with the opposite sign) transaction.</summary>
    public void Apply(SavingsTransaction transaction, bool reverse = false)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        var change = transaction.SignedAmount * (reverse ? -1 : 1);
        if (Balance + change < 0m)
        {
            throw new DomainException("microfinance.balance", $"{Number} holds {Balance:N2} birr; {(reverse ? "cancelling" : "this")} would take it below zero.");
        }

        Balance += change;
    }

    public void EnsureOpenOn(DateOnly date)
    {
        if (Status != SavingsAccountStatus.Open)
        {
            throw new DomainException("microfinance.account_closed", $"{Number} is closed.");
        }

        if (date < OpenedOn)
        {
            throw new DomainException("microfinance.before_opening", $"{Number} was opened on {OpenedOn:yyyy-MM-dd}.");
        }

        if (InterestPostedTo is { } closed && date <= closed)
        {
            throw new DomainException("microfinance.period_closed", $"Interest is posted to {Number} up to {closed:yyyy-MM-dd}; date the transaction after that.");
        }
    }

    public void InterestPosted(DateOnly to) => InterestPostedTo = InterestPostedTo is { } before && before > to ? before : to;

    public void InterestUndone(DateOnly? previousTo) => InterestPostedTo = previousTo;

    public void Close(DateOnly on)
    {
        if (Balance != 0m)
        {
            throw new DomainException("microfinance.close_balance", $"Pay out the {Balance:N2} birr in {Number} before closing it.");
        }

        Status = SavingsAccountStatus.Closed;
        ClosedOn = on;
    }
}

public enum SavingsTransactionKind
{
    Deposit,
    Withdrawal,

    /// <summary>Interest credited by an interest run, or a fixed-term deposit's at maturity, after the tax withheld.</summary>
    Interest,

    /// <summary>A member's dividend on their shares, after the tax withheld, credited by a dividend run.</summary>
    Dividend,
}

/// <summary>
/// A deposit or withdrawal at the counter (or from payroll, for a SACCO), or the interest an interest run credits. Saved and submitted in one step, as a
/// teller works; a mistake is cancelled (its journal reversed) and entered again, with the cancelled one named as what it amends.
/// </summary>
public sealed class SavingsTransaction : DocumentBase
{
    private SavingsTransaction()
    {
        AccountNumber = string.Empty;
        MemberName = string.Empty;
    }

    private SavingsTransaction(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        AccountNumber = string.Empty;
        MemberName = string.Empty;
    }

    public override string DocumentType => "Savings Transaction";

    public Guid AccountId { get; private set; }
    public string AccountNumber { get; private set; }
    public string MemberName { get; private set; }
    public SavingsTransactionKind Kind { get; private set; }

    /// <summary>What reaches the account: for interest, the gross less the tax.</summary>
    public decimal Amount { get; private set; }

    public decimal? GrossInterest { get; private set; }
    public decimal? Tax { get; private set; }

    /// <summary>Deposits and withdrawals: the cash or bank account the money came in to or went out of.</summary>
    public string? CashAccountCode { get; private set; }

    /// <summary>The receipt or voucher number, or the payroll month for a deduction from salary.</summary>
    public string? Reference { get; private set; }

    public Guid? InterestRunId { get; private set; }

    /// <summary>A withdrawal that empties and closes the account.</summary>
    public bool Closes { get; private set; }

    /// <summary>Entered with a balance taken on from an old system: posted in one journal with the rest of the take-on.</summary>
    public bool TakenOn { get; private set; }

    public Guid? DividendRunId { get; private set; }

    /// <summary>Both sides of a fixed-term deposit moved to another account of the member at maturity; they stand or go together.</summary>
    public Guid? TransferId { get; private set; }

    public decimal SignedAmount => Kind == SavingsTransactionKind.Withdrawal ? -Amount : Amount;

    public static SavingsTransaction Counter(SavingsAccount account, SavingsProduct product, SavingsTransactionKind kind, DateOnly date, decimal amount, string? cashAccountCode,
        string? reference, bool closes = false)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(product);
        if (kind is SavingsTransactionKind.Interest or SavingsTransactionKind.Dividend)
        {
            throw new DomainException("microfinance.interest_by_run", "Interest and dividends are credited by their runs.");
        }

        account.EnsureOpenOn(date);
        if (account.Kind == SavingsKind.FixedTerm)
        {
            if (kind == SavingsTransactionKind.Withdrawal)
            {
                throw new DomainException("microfinance.fixed_withdrawal", $"{account.Number} is a fixed-term deposit: it is paid out at maturity, or broken early.");
            }

            if (account.DepositedOn is not null || account.Balance != 0m)
            {
                throw new DomainException("microfinance.fixed_deposit", $"{account.Number} is a fixed-term deposit and already holds its deposit; open another account for more.");
            }

            if (amount < product.MinimumBalance)
            {
                throw new DomainException("microfinance.minimum", $"{product.Code} takes deposits of {product.MinimumBalance:N2} birr or more.");
            }
        }

        if (amount <= 0m || Text.Money(amount) != amount)
        {
            throw new DomainException("microfinance.amount", "Give an amount above zero, in birr and cents.");
        }

        if (kind == SavingsTransactionKind.Withdrawal)
        {
            var left = account.Balance - amount;
            if (left < 0m)
            {
                throw new DomainException("microfinance.balance", $"{account.Number} holds {account.Balance:N2} birr.");
            }

            if (closes && left != 0m)
            {
                throw new DomainException("microfinance.close_balance", "Closing pays out the whole balance.");
            }

            if (!closes && account.Kind == SavingsKind.Compulsory)
            {
                throw new DomainException("microfinance.compulsory", "Compulsory savings are paid back only when the account is closed.");
            }

            if (!closes && left < product.MinimumBalance)
            {
                throw new DomainException("microfinance.minimum", $"{account.Number} must keep at least {product.MinimumBalance:N2} birr; {account.Balance - product.MinimumBalance:N2} can be withdrawn.");
            }
        }

        return new SavingsTransaction(account.CompanyId, date)
        {
            AccountId = account.Id, AccountNumber = account.Number, MemberName = account.MemberName, Kind = kind, Amount = amount,
            CashAccountCode = Text.Optional(cashAccountCode, 20) ?? MicrofinanceAccounts.CashOnHand, Reference = Text.Optional(reference, 60), Closes = closes,
        };
    }

    /// <summary>A fixed-term deposit's interest, credited when it is paid out.</summary>
    public static SavingsTransaction FixedInterest(SavingsAccount account, DateOnly on, decimal gross, decimal tax)
    {
        ArgumentNullException.ThrowIfNull(account);
        account.EnsureOpenOn(on);
        return new SavingsTransaction(account.CompanyId, on)
        {
            AccountId = account.Id, AccountNumber = account.Number, MemberName = account.MemberName, Kind = SavingsTransactionKind.Interest, Amount = gross - tax,
            GrossInterest = gross, Tax = tax, Reference = account.MaturesOn <= on ? "At maturity" : "Broken before maturity",
        };
    }

    /// <summary>The whole balance of a fixed-term deposit paid out, in cash or to another account of the member, closing the account.</summary>
    public static SavingsTransaction Payout(SavingsAccount account, DateOnly on, string toAccountCode, string? reference, Guid? transferId)
    {
        ArgumentNullException.ThrowIfNull(account);
        account.EnsureOpenOn(on);
        return new SavingsTransaction(account.CompanyId, on)
        {
            AccountId = account.Id, AccountNumber = account.Number, MemberName = account.MemberName, Kind = SavingsTransactionKind.Withdrawal, Amount = account.Balance,
            CashAccountCode = Text.Required(toAccountCode, 20, "the account paid to"), Reference = Text.Optional(reference, 60), Closes = true, TransferId = transferId,
        };
    }

    /// <summary>The other side of a transfer: money moved in from another account of the member (posted with the side that pays it out).</summary>
    public static SavingsTransaction TransferIn(SavingsAccount account, DateOnly on, decimal amount, string fromAccountCode, string? reference, Guid transferId)
    {
        ArgumentNullException.ThrowIfNull(account);
        account.EnsureOpenOn(on);
        return new SavingsTransaction(account.CompanyId, on)
        {
            AccountId = account.Id, AccountNumber = account.Number, MemberName = account.MemberName, Kind = SavingsTransactionKind.Deposit, Amount = amount,
            CashAccountCode = fromAccountCode, Reference = Text.Optional(reference, 60), TransferId = transferId,
        };
    }

    /// <summary>An entry of a balance taken on from an old system, against the take-on account.</summary>
    public static SavingsTransaction TakeOn(SavingsAccount account, SavingsTransactionKind kind, DateOnly date, decimal amount, string takeOnAccountCode, string? reference)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (kind is not (SavingsTransactionKind.Deposit or SavingsTransactionKind.Withdrawal))
        {
            throw new DomainException("microfinance.history", "A past entry is a deposit or a withdrawal.");
        }

        if (amount <= 0m || Text.Money(amount) != amount)
        {
            throw new DomainException("microfinance.amount", "Give each past amount above zero, in birr and cents.");
        }

        if (date < account.OpenedOn)
        {
            throw new DomainException("microfinance.before_opening", $"{account.Number} was opened on {account.OpenedOn:yyyy-MM-dd}.");
        }

        return new SavingsTransaction(account.CompanyId, date)
        {
            AccountId = account.Id, AccountNumber = account.Number, MemberName = account.MemberName, Kind = kind, Amount = amount,
            CashAccountCode = Text.Required(takeOnAccountCode, 20, "the take-on account"), Reference = Text.Optional(reference, 60) ?? "Old system", TakenOn = true,
        };
    }

    public static SavingsTransaction Dividend(SavingsAccount account, DividendRun run, DividendLine line)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(line);
        account.EnsureOpenOn(run.PostingDate);
        return new SavingsTransaction(account.CompanyId, run.PostingDate)
        {
            AccountId = account.Id, AccountNumber = account.Number, MemberName = account.MemberName, Kind = SavingsTransactionKind.Dividend, Amount = line.Net,
            GrossInterest = line.Gross, Tax = line.Tax, DividendRunId = run.Id, Reference = $"Dividend {run.From:yyyy-MM-dd} to {run.To:yyyy-MM-dd}",
        };
    }

    public static SavingsTransaction Interest(SavingsAccount account, InterestRun run, InterestLine line)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(line);
        return new SavingsTransaction(account.CompanyId, run.PostingDate)
        {
            AccountId = account.Id, AccountNumber = account.Number, MemberName = account.MemberName, Kind = SavingsTransactionKind.Interest, Amount = line.Net,
            GrossInterest = line.Gross, Tax = line.Tax, InterestRunId = run.Id,
        };
    }

    /// <summary>The journal: cash against the savings liability, at the member's branch. Interest is posted by its run, as one journal.</summary>
    public IReadOnlyList<JournalLine> JournalLines(SavingsAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return Kind switch
        {
            SavingsTransactionKind.Deposit => [new(CashAccountCode!, Amount, 0m, account.BranchId), new(account.AccountCode, 0m, Amount, account.BranchId)],
            SavingsTransactionKind.Withdrawal => [new(account.AccountCode, Amount, 0m, account.BranchId), new(CashAccountCode!, 0m, Amount, account.BranchId)],
            _ => [],
        };
    }
}

/// <summary>A line of a journal the module asks Accounting to post; <paramref name="BranchId"/> is the Core cost centre.</summary>
public sealed record JournalLine(string AccountCode, decimal Debit, decimal Credit, Guid? BranchId);

/// <summary>One account's interest for a period: the average daily balance, the gross interest, the tax withheld and what is credited.</summary>
public sealed record InterestLine(Guid AccountId, string AccountNumber, string MemberName, Guid BranchId, decimal AverageBalance, decimal Gross, decimal Tax)
{
    public decimal Net => Gross - Tax;
}

/// <summary>
/// Savings interest for a period: each day's closing balance times the annual rate over 365, summed and rounded to the cent; the product's tax on
/// interest withheld from it.
/// </summary>
public static class SavingsInterest
{
    /// <param name="movements">The account's submitted transactions dated up to <paramref name="to"/>, in any order.</param>
    public static (decimal AverageBalance, decimal Gross, decimal Tax) For(IEnumerable<(DateOnly Date, decimal Signed)> movements, DateOnly from, DateOnly to,
        decimal annualRate, decimal taxRate)
    {
        ArgumentNullException.ThrowIfNull(movements);
        if (to < from)
        {
            throw new DomainException("microfinance.period", "The period ends before it starts.");
        }

        var list = movements.Where(m => m.Date <= to).OrderBy(m => m.Date).ToList();
        var balance = list.Where(m => m.Date < from).Sum(m => m.Signed);
        var byDay = list.Where(m => m.Date >= from).GroupBy(m => m.Date).ToDictionary(g => g.Key, g => g.Sum(m => m.Signed));
        decimal balanceDays = 0m;
        var days = 0;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            balance += byDay.GetValueOrDefault(day);
            balanceDays += Math.Max(balance, 0m);
            days++;
        }

        var gross = Text.Money(balanceDays * annualRate / 365m);
        return (Text.Money(balanceDays / days), gross, Text.Money(gross * taxRate));
    }
}

/// <summary>
/// The interest of one savings product for a period, credited to every account that held money in it, and posted as one journal (interest expense against
/// the savings, less the tax withheld, which is owed to the Ministry of Revenue). Only the latest run of a product can be cancelled.
/// </summary>
public sealed class InterestRun : DocumentBase
{
    private InterestRun()
    {
        ProductCode = string.Empty;
    }

    private InterestRun(Guid companyId, DateOnly to)
        : base(companyId, to)
    {
        ProductCode = string.Empty;
    }

    public override string DocumentType => "Savings Interest Run";

    public Guid ProductId { get; private set; }
    public string ProductCode { get; private set; }
    public DateOnly From { get; private set; }
    public DateOnly To => PostingDate;
    public decimal AnnualRate { get; private set; }
    public int Accounts { get; private set; }
    public decimal Gross { get; private set; }
    public decimal Tax { get; private set; }
    public decimal Net => Gross - Tax;

    /// <summary>Where the product's accounts were posted to before this run, restored if it is cancelled.</summary>
    public DateOnly? PreviousTo { get; private set; }

    public static InterestRun Create(SavingsProduct product, DateOnly from, DateOnly to, DateOnly today, DateOnly? previousTo, IReadOnlyCollection<InterestLine> lines)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(lines);
        if (to < from || to > today)
        {
            throw new DomainException("microfinance.period", "Choose a period that has ended: from a date to a later one, no later than today.");
        }

        if (previousTo is { } before && from <= before)
        {
            throw new DomainException("microfinance.period_overlap", $"Interest on {product.Code} is posted up to {before:yyyy-MM-dd}; start the period after that.");
        }

        if (lines.Count == 0 || lines.Sum(l => l.Gross) == 0m)
        {
            throw new DomainException("microfinance.no_interest", $"No account in {product.Code} earned interest in this period.");
        }

        return new InterestRun(product.CompanyId, to)
        {
            ProductId = product.Id, ProductCode = product.Code, From = from, AnnualRate = product.AnnualRate, Accounts = lines.Count,
            Gross = lines.Sum(l => l.Gross), Tax = lines.Sum(l => l.Tax), PreviousTo = previousTo,
        };
    }

    /// <summary>Interest expense against each branch's savings, and the tax withheld owed in one line.</summary>
    public static IReadOnlyList<JournalLine> JournalLines(SavingsProduct product, IReadOnlyCollection<InterestLine> lines)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(lines);
        var result = new List<JournalLine>();
        foreach (var branch in lines.GroupBy(l => l.BranchId).OrderBy(g => g.Key))
        {
            result.Add(new JournalLine(product.InterestExpenseAccountCode, branch.Sum(l => l.Gross), 0m, branch.Key));
            if (branch.Sum(l => l.Net) is > 0m and var net)
            {
                result.Add(new JournalLine(product.AccountCode, 0m, net, branch.Key));
            }
        }

        if (lines.Sum(l => l.Tax) is > 0m and var tax)
        {
            result.Add(new JournalLine(product.TaxAccountCode, 0m, tax, null));
        }

        return result;
    }
}
