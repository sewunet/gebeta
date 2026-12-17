using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Assets.Domain;

public enum DepreciationMethod
{
    /// <summary>Cost less residual value spread evenly over the useful life (IAS 16; what the books normally use).</summary>
    StraightLine,

    /// <summary>A yearly rate on the book value, charged by month (the declining-balance method of the Ethiopian income tax pools).</summary>
    DecliningBalance,
}

/// <summary>
/// The class an asset falls in for income tax depreciation (Income Tax Proclamation 979/2016 and its regulation; docs/ethiopia.md):
/// buildings 5% straight line, intangibles 10% straight line, computers and software 25% and other business assets 20% on pooled
/// written-down value. Recorded now for the tax depreciation report; the rates are to be verified.
/// </summary>
public enum TaxDepreciationClass
{
    BuildingsAndStructures,
    Intangible,
    ComputersAndSoftware,
    OtherBusinessAssets,

    /// <summary>Land and other assets that are not depreciated.</summary>
    NotDepreciable,
}

public enum DisposalMethod
{
    Sale,
    Scrap,
    Donation,
    WriteOff,
}

/// <summary>An accounting month: one of the 12 Ethiopian fiscal periods (Nehase takes Pagume) or a Gregorian month (as in Accounting).</summary>
public sealed record AssetPeriod(DateOnly Start, DateOnly End, string Label)
{
    public static AssetPeriod Containing(DateOnly date, bool ethiopian)
    {
        if (ethiopian)
        {
            var (month, from, to) = EthiopianFiscalYear.Containing(date).MonthlyPeriods().Single(p => date >= p.From && date <= p.To);
            return new AssetPeriod(from, to, $"{EthiopianMonthNames.English(month)} {EthiopianDate.FromGregorian(from).Year}");
        }

        var first = new DateOnly(date.Year, date.Month, 1);
        return new AssetPeriod(first, first.AddMonths(1).AddDays(-1), first.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture));
    }

    public AssetPeriod Next(bool ethiopian) => Containing(End.AddDays(1), ethiopian);

    /// <summary>How many months from the month containing <paramref name="from"/> to this one, counting both (1 when it is the same month).</summary>
    public int MonthNumberFrom(DateOnly from, bool ethiopian)
    {
        var period = Containing(from, ethiopian);
        var n = 1;
        while (period.End < End)
        {
            period = period.Next(ethiopian);
            n++;
        }

        return period.Start > Start ? 0 : n;
    }
}

/// <summary>A kind of asset (buildings, vehicles, plant and machinery, computers…): its accounts, its default depreciation, its tax class.</summary>
public sealed class AssetCategory : Entity, IAudited
{
    public const string DefaultAssetAccount = "1500";
    public const string DefaultAccumulatedAccount = "1590";
    public const string DefaultExpenseAccount = "6600";

    private AssetCategory()
    {
        Code = string.Empty;
        Name = string.Empty;
        AssetAccountCode = DefaultAssetAccount;
        AccumulatedDepreciationAccountCode = DefaultAccumulatedAccount;
        DepreciationExpenseAccountCode = DefaultExpenseAccount;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public string AssetAccountCode { get; private set; }
    public string AccumulatedDepreciationAccountCode { get; private set; }
    public string DepreciationExpenseAccountCode { get; private set; }
    public DepreciationMethod Method { get; private set; }

    /// <summary>Useful life for straight line, in months.</summary>
    public int UsefulLifeMonths { get; private set; }

    /// <summary>Yearly rate for declining balance, in percent.</summary>
    public decimal? DecliningRatePercent { get; private set; }

    public TaxDepreciationClass TaxClass { get; private set; }

    public static AssetCategory Create(Guid companyId, string code, string name, DepreciationMethod method, int usefulLifeMonths, decimal? decliningRatePercent,
        TaxDepreciationClass taxClass, string? assetAccount, string? accumulatedAccount, string? expenseAccount)
    {
        var category = new AssetCategory { CompanyId = companyId };
        category.Update(code, name, method, usefulLifeMonths, decliningRatePercent, taxClass, assetAccount, accumulatedAccount, expenseAccount);
        return category;
    }

    public void Update(string code, string name, DepreciationMethod method, int usefulLifeMonths, decimal? decliningRatePercent, TaxDepreciationClass taxClass,
        string? assetAccount, string? accumulatedAccount, string? expenseAccount)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("assets.category_name", "A category needs a code and a name.");
        }

        Asset.CheckDepreciation(method, usefulLifeMonths, decliningRatePercent);
        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        Method = method;
        UsefulLifeMonths = usefulLifeMonths;
        DecliningRatePercent = method == DepreciationMethod.DecliningBalance ? decliningRatePercent : null;
        TaxClass = taxClass;
        AssetAccountCode = string.IsNullOrWhiteSpace(assetAccount) ? DefaultAssetAccount : assetAccount.Trim();
        AccumulatedDepreciationAccountCode = string.IsNullOrWhiteSpace(accumulatedAccount) ? DefaultAccumulatedAccount : accumulatedAccount.Trim();
        DepreciationExpenseAccountCode = string.IsNullOrWhiteSpace(expenseAccount) ? DefaultExpenseAccount : expenseAccount.Trim();
    }
}

/// <summary>
/// A fixed asset in the register. Registering it posts nothing: its cost reaches the asset account through the supplier's invoice (or the opening
/// balances at cut-over, with <see cref="OpeningAccumulatedDepreciation"/>). Submitting puts it in use; depreciation runs then charge it month by month
/// from <see cref="DepreciationStart"/>, and disposing of it takes it out of the books.
/// </summary>
public sealed class Asset : DocumentBase
{
    private Asset()
    {
        Description = string.Empty;
    }

    private Asset(Guid companyId, DateOnly availableForUse)
        : base(companyId, availableForUse)
    {
        Description = string.Empty;
    }

    public override string DocumentType => "Asset";

    public string Description { get; private set; }
    public Guid CategoryId { get; private set; }

    /// <summary>Tag or serial number painted or fixed on the asset.</summary>
    public string? TagNumber { get; private set; }

    public string? Location { get; private set; }

    /// <summary>The person or department holding the asset.</summary>
    public string? Custodian { get; private set; }

    /// <summary>The asset this one is part of (a sub-asset, e.g. the engine of a vehicle).</summary>
    public Guid? ParentAssetId { get; private set; }

    /// <summary>The supplier's invoice or our purchase invoice number.</summary>
    public string? PurchaseReference { get; private set; }

    public decimal Cost { get; private set; }
    public decimal ResidualValue { get; private set; }
    public DepreciationMethod Method { get; private set; }
    public int UsefulLifeMonths { get; private set; }
    public decimal? DecliningRatePercent { get; private set; }

    /// <summary>Depreciation is charged from the month containing this date.</summary>
    public DateOnly DepreciationStart { get; private set; }

    /// <summary>Depreciation charged before the company started in Gebeta (in the opening balances on the accumulated depreciation account).</summary>
    public decimal OpeningAccumulatedDepreciation { get; private set; }

    /// <summary>Opening depreciation plus every depreciation run posted.</summary>
    public decimal AccumulatedDepreciation { get; private set; }

    /// <summary>The end of the last month a run charged this asset.</summary>
    public DateOnly? DepreciatedUpTo { get; private set; }

    public DateOnly? DisposedOn { get; private set; }
    public DisposalMethod? DisposalMethod { get; private set; }
    public decimal? DisposalProceeds { get; private set; }
    public string? ProceedsAccountCode { get; private set; }
    public string? DisposalReason { get; private set; }

    /// <summary>The source id of the disposal journal.</summary>
    public Guid? DisposalId { get; private set; }

    /// <summary>The loan the asset is out on, if any (<see cref="AssetLoan"/>).</summary>
    public Guid? OnLoanId { get; private set; }

    public decimal BookValue => Cost - AccumulatedDepreciation;
    public bool IsDisposed => DisposedOn is not null;
    public bool IsFullyDepreciated => BookValue <= ResidualValue;

    public static Asset Create(Guid companyId, string description, AssetCategory category, DateOnly availableForUse, decimal cost, decimal residualValue,
        DepreciationMethod? method, int? usefulLifeMonths, decimal? decliningRatePercent, DateOnly? depreciationStart, decimal openingAccumulatedDepreciation,
        string? tagNumber, string? location, string? custodian, Guid? parentAssetId, string? purchaseReference)
    {
        ArgumentNullException.ThrowIfNull(category);
        if (string.IsNullOrWhiteSpace(description))
        {
            throw new DomainException("assets.description", "Describe the asset.");
        }

        if (cost <= 0m || residualValue < 0m || residualValue >= cost || Rounding.ToCurrency(cost) != cost || Rounding.ToCurrency(residualValue) != residualValue)
        {
            throw new DomainException("assets.cost", "The cost must be positive and the residual value below it (birr and cents).");
        }

        if (openingAccumulatedDepreciation < 0m || openingAccumulatedDepreciation > cost - residualValue)
        {
            throw new DomainException("assets.opening", "Depreciation brought in cannot be negative or more than the cost less the residual value.");
        }

        var m = method ?? category.Method;
        var life = usefulLifeMonths ?? category.UsefulLifeMonths;
        var rate = m == DepreciationMethod.DecliningBalance ? decliningRatePercent ?? category.DecliningRatePercent : null;
        CheckDepreciation(m, life, rate);
        var start = depreciationStart ?? availableForUse;
        if (start < availableForUse)
        {
            throw new DomainException("assets.start", "Depreciation cannot start before the asset is available for use.");
        }

        return new Asset(companyId, availableForUse)
        {
            Description = description.Trim(), CategoryId = category.Id, Cost = cost, ResidualValue = residualValue, Method = m, UsefulLifeMonths = life,
            DecliningRatePercent = rate, DepreciationStart = start, OpeningAccumulatedDepreciation = openingAccumulatedDepreciation,
            AccumulatedDepreciation = openingAccumulatedDepreciation, TagNumber = Trim(tagNumber), Location = Trim(location), Custodian = Trim(custodian),
            ParentAssetId = parentAssetId, PurchaseReference = Trim(purchaseReference),
        };
    }

    internal static void CheckDepreciation(DepreciationMethod method, int usefulLifeMonths, decimal? decliningRatePercent)
    {
        if (method == DepreciationMethod.StraightLine && usefulLifeMonths is < 1 or > 1200)
        {
            throw new DomainException("assets.life", "Straight line needs a useful life of 1 to 1,200 months.");
        }

        if (method == DepreciationMethod.DecliningBalance && decliningRatePercent is not (> 0m and <= 100m))
        {
            throw new DomainException("assets.rate", "Declining balance needs a yearly rate above 0% and up to 100%.");
        }
    }

    /// <summary>
    /// The depreciation of <paramref name="period"/>, or zero when none is due (not in use, not started, disposed, or fully depreciated).
    /// Straight line spreads what is left over the months left of the life, so the last month brings it exactly to the residual value and depreciation
    /// brought in at cut-over is taken into account; declining balance charges a twelfth of the yearly rate on the book value.
    /// </summary>
    public decimal ChargeFor(AssetPeriod period, bool ethiopian)
    {
        ArgumentNullException.ThrowIfNull(period);
        if (DocStatus != DocStatus.Submitted || IsDisposed || period.End < DepreciationStart || DepreciatedUpTo is { } done && period.End <= done)
        {
            return 0m;
        }

        var left = BookValue - ResidualValue;
        if (left <= 0m)
        {
            return 0m;
        }

        if (Method == DepreciationMethod.DecliningBalance)
        {
            return Math.Min(Rounding.ToCurrency(BookValue * DecliningRatePercent!.Value / 100m / 12m), left);
        }

        var monthNumber = period.MonthNumberFrom(DepreciationStart, ethiopian);
        var monthsLeft = UsefulLifeMonths - monthNumber + 1;
        return monthsLeft <= 1 ? left : Rounding.ToCurrency(left / monthsLeft);
    }

    /// <summary>A depreciation run charged this asset for the month ending <paramref name="periodEnd"/>.</summary>
    public void Depreciate(decimal amount, DateOnly periodEnd)
    {
        if (amount <= 0m || amount > BookValue - ResidualValue)
        {
            throw new DomainException("assets.charge", $"{Name}: a charge of {amount} does not fit its book value {BookValue}.");
        }

        AccumulatedDepreciation += amount;
        DepreciatedUpTo = periodEnd;
    }

    /// <summary>The run that charged <paramref name="amount"/> was cancelled; depreciation goes back to the month before.</summary>
    public void UndoDepreciation(decimal amount, DateOnly? previousPeriodEnd)
    {
        if (IsDisposed)
        {
            throw new DomainException("assets.disposed", $"{Name} is disposed of; its depreciation cannot be undone.");
        }

        AccumulatedDepreciation -= amount;
        DepreciatedUpTo = previousPeriodEnd;
    }

    /// <summary>
    /// Takes the asset out of use on <paramref name="date"/> (sale, scrap, donation or write-off). Depreciation must be charged up to the month before;
    /// the caller posts the journal that removes the cost and the accumulated depreciation and books the gain or loss.
    /// </summary>
    public void Dispose(DateOnly date, DisposalMethod method, decimal proceeds, string? proceedsAccountCode, string? reason, AssetPeriod periodOfDisposal, bool depreciationDue)
    {
        ArgumentNullException.ThrowIfNull(periodOfDisposal);
        if (DocStatus != DocStatus.Submitted || IsDisposed)
        {
            throw new DomainException("assets.not_in_use", $"{Name} is not in use.");
        }

        if (OnLoanId is not null)
        {
            throw new DomainException("assets.on_loan", $"{Name} is on loan: record its return before disposing of it.");
        }

        if (date < PostingDate || DepreciatedUpTo is { } done && date <= done)
        {
            throw new DomainException("assets.disposal_date", $"{Name} cannot be disposed of before it was in use or within a month already depreciated.");
        }

        if (depreciationDue)
        {
            throw new DomainException("assets.depreciation_due", $"Post depreciation up to {periodOfDisposal.Start.AddDays(-1):yyyy-MM-dd} before disposing of {Name}.");
        }

        if (proceeds < 0m || proceeds > 0m && string.IsNullOrWhiteSpace(proceedsAccountCode))
        {
            throw new DomainException("assets.proceeds", "Proceeds cannot be negative, and need the account they were received in (bank or receivable).");
        }

        if (method != Domain.DisposalMethod.Sale && proceeds > 0m)
        {
            throw new DomainException("assets.proceeds", "Only a sale brings proceeds.");
        }

        DisposedOn = date;
        DisposalMethod = method;
        DisposalProceeds = proceeds;
        ProceedsAccountCode = proceeds > 0m ? proceedsAccountCode!.Trim() : null;
        DisposalReason = Trim(reason);
        DisposalId = Guid.CreateVersion7();
    }

    /// <summary>The disposal journal: accumulated depreciation and proceeds against the cost; the difference is a gain (credit) or a loss (debit).</summary>
    public IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit)> DisposalLines(AssetCategory category, string gainAccount, string lossAccount)
    {
        ArgumentNullException.ThrowIfNull(category);
        var lines = new List<(string, decimal, decimal)>();
        if (AccumulatedDepreciation > 0m)
        {
            lines.Add((category.AccumulatedDepreciationAccountCode, AccumulatedDepreciation, 0m));
        }

        if (DisposalProceeds is > 0m)
        {
            lines.Add((ProceedsAccountCode!, DisposalProceeds.Value, 0m));
        }

        lines.Add((category.AssetAccountCode, 0m, Cost));
        var result = (DisposalProceeds ?? 0m) - BookValue;
        if (result > 0m)
        {
            lines.Add((gainAccount, 0m, result));
        }
        else if (result < 0m)
        {
            lines.Add((lossAccount, -result, 0m));
        }

        return lines;
    }

    /// <summary>Moves the asset to another location or custodian on <paramref name="date"/>; the move is kept as history.</summary>
    public AssetTransfer Transfer(DateOnly date, string? location, string? custodian, string? reason)
    {
        if (DocStatus != DocStatus.Submitted || IsDisposed)
        {
            throw new DomainException("assets.not_in_use", $"{Name} is not in use.");
        }

        if (OnLoanId is not null)
        {
            throw new DomainException("assets.on_loan", $"{Name} is on loan: record its return before moving it.");
        }

        if (date < PostingDate)
        {
            throw new DomainException("assets.transfer_date", $"{Name} cannot be moved before it was in use.");
        }

        var (toLocation, toCustodian) = (Trim(location), Trim(custodian));
        if (toLocation == Location && toCustodian == Custodian)
        {
            throw new DomainException("assets.transfer_same", "Give a new location or custodian.");
        }

        if (toLocation?.Length > 140 || toCustodian?.Length > 140)
        {
            throw new DomainException("assets.transfer_length", "Location and custodian take at most 140 characters.");
        }

        var transfer = AssetTransfer.Of(this, date, toLocation, toCustodian, reason);
        (Location, Custodian) = (toLocation, toCustodian);
        return transfer;
    }

    internal void MarkOnLoan(Guid loanId) => OnLoanId = loanId;

    internal void MarkReturned(Guid loanId)
    {
        if (OnLoanId != loanId)
        {
            throw new DomainException("assets.loan_mismatch", $"{Name} is not out on this loan.");
        }

        OnLoanId = null;
    }

    protected override void OnCancel()
    {
        if (OnLoanId is not null)
        {
            throw new DomainException("assets.on_loan", $"{Name} is on loan.");
        }

        if (AccumulatedDepreciation != OpeningAccumulatedDepreciation || IsDisposed)
        {
            throw new DomainException("assets.cancel", $"{Name} has been depreciated or disposed of; dispose of it (write-off) instead.");
        }
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>One asset's charge in a depreciation run.</summary>
public sealed record DepreciationLine(Guid AssetId, string AssetNumber, string Description, Guid CategoryId, decimal Amount, string ExpenseAccountCode, string AccumulatedAccountCode);

public enum DepreciationRunStatus
{
    Posted,
    Cancelled,
}

/// <summary>
/// The depreciation of one month for a company: a line per asset charged and one journal (expense against accumulated depreciation, per account).
/// Months are posted in order; only the latest can be cancelled.
/// </summary>
public sealed class DepreciationRun : Entity, IAudited
{
    private List<DepreciationLine> _lines = [];

    private DepreciationRun()
    {
        Label = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string? Number { get; private set; }
    public string Label { get; private set; }
    public DateOnly Start { get; private set; }
    public DateOnly End { get; private set; }
    public DepreciationRunStatus Status { get; private set; }
    public IReadOnlyList<DepreciationLine> Lines => _lines;
    public decimal Total => _lines.Sum(l => l.Amount);
    public string? CancelReason { get; private set; }

    /// <param name="lastPostedEnd">End of the latest run still posted, if any.</param>
    public static DepreciationRun Create(Guid companyId, AssetPeriod period, IReadOnlyList<DepreciationLine> lines, DateOnly? lastPostedEnd)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(lines);
        if (lastPostedEnd is { } last && period.End <= last)
        {
            throw new DomainException("assets.run_exists", $"Depreciation for {period.Label} is already posted.");
        }

        if (lastPostedEnd is { } previous && period.Start != previous.AddDays(1))
        {
            throw new DomainException("assets.run_order", $"Depreciation is posted month by month; post the month after {previous:yyyy-MM-dd} first.");
        }

        if (lines.Count == 0)
        {
            throw new DomainException("assets.run_empty", $"No asset has depreciation due for {period.Label}.");
        }

        return new DepreciationRun { CompanyId = companyId, Label = period.Label, Start = period.Start, End = period.End, Status = DepreciationRunStatus.Posted, _lines = lines.ToList() };
    }

    public void AssignNumber(string number) => Number = number;

    /// <summary>Expense debited and accumulated depreciation credited, summed by account.</summary>
    public IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit)> JournalLines() =>
        _lines.GroupBy(l => l.ExpenseAccountCode).Select(g => (g.Key, g.Sum(l => l.Amount), 0m))
            .Concat(_lines.GroupBy(l => l.AccumulatedAccountCode).Select(g => (g.Key, 0m, g.Sum(l => l.Amount))))
            .ToList();

    public void Cancel(string reason)
    {
        if (Status != DepreciationRunStatus.Posted)
        {
            throw new DomainException("assets.run_cancelled", $"Depreciation for {Label} is already cancelled.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("assets.run_reason", "Give a reason for cancelling the depreciation.");
        }

        Status = DepreciationRunStatus.Cancelled;
        CancelReason = reason.Trim();
    }
}

public interface IAssetRepository
{
    Task<AssetCategory?> GetCategoryAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<AssetCategory>> ListCategoriesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(AssetCategory category);

    Task<Asset?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Asset>> ListAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>The company's assets in use (submitted, not disposed), tracked, for a depreciation run.</summary>
    Task<IReadOnlyList<Asset>> InUseAsync(Guid companyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Asset>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    void Add(Asset asset);

    Task<DepreciationRun?> GetRunAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The latest posted run, locked until the transaction ends (two runs for one company wait for each other).</summary>
    Task<DepreciationRun?> LatestPostedRunAsync(Guid companyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DepreciationRun>> ListRunsAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(DepreciationRun run);

    Task<IReadOnlyList<AssetTransfer>> TransfersAsync(Guid assetId, CancellationToken cancellationToken);
    void Add(AssetTransfer transfer);

    Task<AssetLoan?> GetLoanAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Loans the company made (lent out) and, when <paramref name="includeBorrowed"/>, loans to it (borrowed in).</summary>
    Task<IReadOnlyList<AssetLoan>> ListLoansAsync(Guid companyId, bool includeBorrowed, CancellationToken cancellationToken);

    Task<IReadOnlyList<AssetLoan>> LoansOfAssetAsync(Guid assetId, CancellationToken cancellationToken);
    void Add(AssetLoan loan);
}
