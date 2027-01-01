using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

public enum ShareTransactionKind
{
    Purchase,

    /// <summary>Shares paid back: down to the society's minimum while a member, all of them on leaving.</summary>
    Redemption,
}

/// <summary>
/// A member buying shares in the society, or being paid them back (Cooperative Societies Proclamation 985/2016: members' share capital). Each share is
/// worth the value set in the settings when bought. Saved and submitted in one step: cash against share capital. Only a member's latest share transaction
/// can be cancelled, and not one in a period a dividend was paid for.
/// </summary>
public sealed class ShareTransaction : DocumentBase
{
    private ShareTransaction()
    {
        MemberNumber = string.Empty;
        MemberName = string.Empty;
        CashAccountCode = string.Empty;
        ShareCapitalAccountCode = string.Empty;
    }

    private ShareTransaction(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        MemberNumber = string.Empty;
        MemberName = string.Empty;
        CashAccountCode = string.Empty;
        ShareCapitalAccountCode = string.Empty;
    }

    public override string DocumentType => "Share Transaction";

    public Guid MemberId { get; private set; }
    public string MemberNumber { get; private set; }
    public string MemberName { get; private set; }
    public Guid BranchId { get; private set; }
    public ShareTransactionKind Kind { get; private set; }
    public int Shares { get; private set; }
    public decimal ShareValue { get; private set; }
    public decimal Amount { get; private set; }
    public string CashAccountCode { get; private set; }
    public string ShareCapitalAccountCode { get; private set; }
    public string? Reference { get; private set; }

    /// <summary>Shares held in an old system, taken on against the take-on account.</summary>
    public bool TakenOn { get; private set; }

    public int SignedShares => Kind == ShareTransactionKind.Redemption ? -Shares : Shares;

    public static ShareTransaction Make(Member member, ShareTransactionKind kind, DateOnly date, int shares, MicrofinanceSettings settings, string? cashAccountCode,
        string? reference, bool takenOn = false)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(settings);
        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("microfinance.share_kind", "Shares are bought or redeemed.");
        }

        if (shares is <= 0 or > 1_000_000)
        {
            throw new DomainException("microfinance.shares", "Give the number of shares, one or more.");
        }

        if (date < member.JoinedOn)
        {
            throw new DomainException("microfinance.shares_date", $"{member.FullName} joined on {member.JoinedOn:yyyy-MM-dd}.");
        }

        if (kind == ShareTransactionKind.Purchase)
        {
            member.EnsureActive();
        }
        else
        {
            var left = member.Shares - shares;
            if (left < 0)
            {
                throw new DomainException("microfinance.shares_held", $"{member.FullName} holds {member.Shares} shares.");
            }

            if (left > 0 && left < settings.MinimumShares)
            {
                throw new DomainException("microfinance.minimum_shares",
                    $"A member keeps at least {settings.MinimumShares} shares; redeem them all only when {member.FullName} leaves.");
            }
        }

        var transaction = new ShareTransaction(member.CompanyId, date)
        {
            MemberId = member.Id, MemberNumber = member.Number, MemberName = member.FullName, BranchId = member.BranchId, Kind = kind, Shares = shares,
            ShareValue = settings.ShareValue, Amount = Text.Money(shares * settings.ShareValue),
            CashAccountCode = takenOn ? settings.TakeOnAccountCode : Text.Optional(cashAccountCode, 20) ?? MicrofinanceAccounts.CashOnHand,
            ShareCapitalAccountCode = settings.ShareCapitalAccountCode, Reference = Text.Optional(reference, 60), TakenOn = takenOn,
        };
        if (transaction.CashAccountCode == transaction.ShareCapitalAccountCode)
        {
            throw new DomainException("microfinance.accounts", "Shares are paid in cash or through a bank account.");
        }

        if (member.Shares + transaction.SignedShares < settings.MinimumShares && kind == ShareTransactionKind.Purchase)
        {
            throw new DomainException("microfinance.minimum_shares", $"A member holds at least {settings.MinimumShares} shares; buy {settings.MinimumShares - member.Shares} or more.");
        }

        transaction.Submit();
        member.SharesChanged(transaction.SignedShares);
        return transaction;
    }

    public IReadOnlyList<JournalLine> JournalLines() => Kind == ShareTransactionKind.Purchase
        ? [new(CashAccountCode, Amount, 0m, BranchId), new(ShareCapitalAccountCode, 0m, Amount, BranchId)]
        : [new(ShareCapitalAccountCode, Amount, 0m, BranchId), new(CashAccountCode, 0m, Amount, BranchId)];
}

/// <summary>One member's dividend: their share-days in the period, their part of what was declared, the tax withheld and what is credited.</summary>
public sealed record DividendLine(Guid MemberId, string MemberNumber, string MemberName, Guid BranchId, long ShareDays, decimal AverageShares, decimal Gross, decimal Tax)
{
    public decimal Net => Gross - Tax;
}

/// <summary>
/// Dividends shared by shares held over the period: each member's shares counted day by day (a share bought half-way through the year earns half a
/// year's dividend), the amount the general assembly declared split in proportion, rounded to the cent, and the tax withheld.
/// </summary>
public static class Dividends
{
    /// <param name="movements">A member's submitted share transactions: date and signed shares.</param>
    public static (long ShareDays, decimal AverageShares) ShareDays(IEnumerable<(DateOnly Date, int Signed)> movements, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var list = movements.Where(m => m.Date <= to).ToList();
        long held = list.Where(m => m.Date < from).Sum(m => m.Signed);
        var byDay = list.Where(m => m.Date >= from).GroupBy(m => m.Date).ToDictionary(g => g.Key, g => g.Sum(m => m.Signed));
        long total = 0;
        var days = 0;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            held += byDay.GetValueOrDefault(day);
            total += Math.Max(held, 0);
            days++;
        }

        return (total, days == 0 ? 0m : Math.Round((decimal)total / days, 2));
    }

    public static decimal Share(decimal declared, long shareDays, long allShareDays) =>
        allShareDays == 0 ? 0m : Text.Money(declared * shareDays / allShareDays);
}

/// <summary>
/// The dividend the general assembly declared on members' shares for a period, credited to each member's savings account (opened when they have none) after
/// the tax withheld, and posted as one journal: the surplus against the savings and the tax owed. Only the latest run can be cancelled.
/// </summary>
public sealed class DividendRun : DocumentBase
{
    private DividendRun()
    {
        Reference = string.Empty;
        SavingsProductCode = string.Empty;
    }

    private DividendRun(Guid companyId, DateOnly paidOn)
        : base(companyId, paidOn)
    {
        Reference = string.Empty;
        SavingsProductCode = string.Empty;
    }

    public override string DocumentType => "Dividend Run";

    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }

    /// <summary>What the general assembly declared for the period.</summary>
    public decimal Declared { get; private set; }

    public decimal Gross { get; private set; }
    public decimal Tax { get; private set; }
    public decimal Net => Gross - Tax;
    public decimal TaxRate { get; private set; }
    public int Members { get; private set; }

    /// <summary>The general assembly's decision.</summary>
    public string Reference { get; private set; }

    public Guid SavingsProductId { get; private set; }
    public string SavingsProductCode { get; private set; }

    public static DividendRun Create(Guid companyId, DateOnly from, DateOnly to, DateOnly paidOn, DateOnly today, DateOnly? previousTo, decimal declared, decimal taxRate,
        string reference, SavingsProduct product, IReadOnlyCollection<DividendLine> lines)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(lines);
        if (to < from || paidOn < to || paidOn > today)
        {
            throw new DomainException("microfinance.period", "Choose a period that has ended, paid on or after its last day and no later than today.");
        }

        if (previousTo is { } before && from <= before)
        {
            throw new DomainException("microfinance.period_overlap", $"Dividends are paid up to {before:yyyy-MM-dd}; start the period after that.");
        }

        if (declared <= 0m || Text.Money(declared) != declared)
        {
            throw new DomainException("microfinance.declared", "Give the dividend the general assembly declared, in birr and cents.");
        }

        if (product.Kind != SavingsKind.Voluntary || !product.IsActive)
        {
            throw new DomainException("microfinance.dividend_product", "Credit dividends to an active voluntary savings product.");
        }

        if (lines.Count == 0 || lines.Sum(l => l.Gross) == 0m)
        {
            throw new DomainException("microfinance.no_shares", "No member held shares in the period.");
        }

        return new DividendRun(companyId, paidOn)
        {
            From = from, To = to, Declared = declared, Gross = lines.Sum(l => l.Gross), Tax = lines.Sum(l => l.Tax), TaxRate = taxRate, Members = lines.Count,
            Reference = Text.Required(reference, 120, "the general assembly's decision"), SavingsProductId = product.Id, SavingsProductCode = product.Code,
        };
    }

    /// <summary>The surplus against each branch's savings, and the tax withheld owed in one line.</summary>
    public static IReadOnlyList<JournalLine> JournalLines(MicrofinanceSettings settings, SavingsProduct product, IReadOnlyCollection<DividendLine> lines)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(lines);
        var result = new List<JournalLine>();
        foreach (var branch in lines.GroupBy(l => l.BranchId).OrderBy(g => g.Key))
        {
            result.Add(new JournalLine(settings.DividendSourceAccountCode, branch.Sum(l => l.Gross), 0m, branch.Key));
            if (branch.Sum(l => l.Net) is > 0m and var net)
            {
                result.Add(new JournalLine(product.AccountCode, 0m, net, branch.Key));
            }
        }

        if (lines.Sum(l => l.Tax) is > 0m and var tax)
        {
            result.Add(new JournalLine(settings.DividendTaxAccountCode, 0m, tax, null));
        }

        return result;
    }
}
