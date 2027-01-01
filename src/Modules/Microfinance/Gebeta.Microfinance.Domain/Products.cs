using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

/// <summary>Accounts the module posts to unless a product or the settings name others.</summary>
public static class MicrofinanceAccounts
{
    public const string CashOnHand = "1110";
    public const string LoanPortfolio = "1600";
    public const string LoanLossProvision = "1650";
    public const string VoluntarySavings = "2500";
    public const string CompulsorySavings = "2510";
    public const string WithholdingTax = "2400";
    public const string InterestIncome = "4320";
    public const string FeeIncome = "4330";
    public const string SavingsInterestExpense = "6800";
    public const string ProvisionExpense = "6850";
    public const string FixedDeposits = "2520";
    public const string RecoveryIncome = "4340";
    public const string PenaltyIncome = "4350";
    public const string ShareCapital = "3150";
    public const string RetainedEarnings = "3200";

    /// <summary>Accounting's opening balance clearing account: balances taken on from an old system are posted against it.</summary>
    public const string TakeOnClearing = "3900";

    /// <summary>What a SACCO or an MFI adds to the Ethiopian chart of accounts: code, name, kind and the group it goes under.</summary>
    public static IReadOnlyList<(string Code, string Name, string Kind, string Parent)> Standard { get; } =
    [
        (LoanPortfolio, "Loan Portfolio", "Asset", "1000"),
        (LoanLossProvision, "Provision for Loan Losses", "Asset", "1000"),
        (VoluntarySavings, "Voluntary Savings", "Liability", "2000"),
        (CompulsorySavings, "Compulsory Savings", "Liability", "2000"),
        (FixedDeposits, "Fixed-term Deposits", "Liability", "2000"),
        (ShareCapital, "Members' Share Capital", "Equity", "3000"),
        (InterestIncome, "Interest Income on Loans", "Income", "4000"),
        (FeeIncome, "Loan Service Fees", "Income", "4000"),
        (RecoveryIncome, "Recovery of Loans Written Off", "Income", "4000"),
        (PenaltyIncome, "Penalty Income on Late Repayments", "Income", "4000"),
        (SavingsInterestExpense, "Interest Expense on Savings", "Expense", "6000"),
        (ProvisionExpense, "Loan Loss Provision Expense", "Expense", "6000"),
    ];
}

public enum SavingsKind
{
    /// <summary>Saved every month as a condition of membership or of a loan; paid back only when the account is closed and no loan is open.</summary>
    Compulsory,

    /// <summary>Deposited and withdrawn at will, down to the product's minimum balance.</summary>
    Voluntary,

    /// <summary>One deposit held for a fixed term: interest at the product's rate at maturity, at its lower early rate when broken before.</summary>
    FixedTerm,
}

/// <summary>A kind of savings account, with its interest and the liability account its balances sit in.</summary>
public sealed class SavingsProduct : Entity, IAudited
{
    /// <summary>Income Tax Proclamation 979/2016, article 56: 5% withheld from interest on deposits, a final tax.</summary>
    public const decimal DefaultInterestTax = 0.05m;

    private SavingsProduct()
    {
        Code = string.Empty;
        Name = string.Empty;
        AccountCode = string.Empty;
        InterestExpenseAccountCode = string.Empty;
        TaxAccountCode = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public SavingsKind Kind { get; private set; }

    /// <summary>A year, e.g. 0.07 for 7% (the National Bank's minimum on savings is 7%).</summary>
    public decimal AnnualRate { get; private set; }

    public decimal MinimumBalance { get; private set; }

    /// <summary>The share of interest withheld as tax (0.05); 0 where the institution's members are exempt.</summary>
    public decimal InterestTaxRate { get; private set; }

    public string AccountCode { get; private set; }
    public string InterestExpenseAccountCode { get; private set; }
    public string TaxAccountCode { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>Fixed-term products: how long a deposit is held.</summary>
    public int? TermMonths { get; private set; }

    /// <summary>Fixed-term products: the rate a deposit broken before maturity earns instead (0 when it earns nothing).</summary>
    public decimal? EarlyRate { get; private set; }

    public static SavingsProduct Create(Guid companyId, string code, SavingsProductTerms terms)
    {
        var product = new SavingsProduct { CompanyId = companyId, Code = Text.Required(code, 20, "the product code").ToUpperInvariant() };
        product.Apply(terms);
        return product;
    }

    public void Update(SavingsProductTerms terms) => Apply(terms);

    private void Apply(SavingsProductTerms t)
    {
        ArgumentNullException.ThrowIfNull(t);
        Name = Text.Required(t.Name, 140, "the product name");
        Kind = t.Kind;
        AnnualRate = Rate(t.AnnualRate, 0.5m, "The interest rate");
        MinimumBalance = t.MinimumBalance >= 0m ? Text.Money(t.MinimumBalance) : throw new DomainException("microfinance.minimum", "The minimum balance cannot be negative.");
        InterestTaxRate = Rate(t.InterestTaxRate ?? DefaultInterestTax, 1m, "The tax on interest");
        AccountCode = Text.Optional(t.AccountCode, 20) ?? t.Kind switch
        {
            SavingsKind.Compulsory => MicrofinanceAccounts.CompulsorySavings,
            SavingsKind.FixedTerm => MicrofinanceAccounts.FixedDeposits,
            _ => MicrofinanceAccounts.VoluntarySavings,
        };
        if (t.Kind == SavingsKind.FixedTerm)
        {
            TermMonths = t.TermMonths is >= 1 and <= 120 ? t.TermMonths : throw new DomainException("microfinance.fixed_term", "A fixed-term product holds deposits for 1 to 120 months.");
            EarlyRate = Rate(t.EarlyRate ?? 0m, AnnualRate, "The early-withdrawal rate");
        }
        else
        {
            TermMonths = null;
            EarlyRate = null;
        }

        InterestExpenseAccountCode = Text.Optional(t.InterestExpenseAccountCode, 20) ?? MicrofinanceAccounts.SavingsInterestExpense;
        TaxAccountCode = Text.Optional(t.TaxAccountCode, 20) ?? MicrofinanceAccounts.WithholdingTax;
        if (AccountCode == InterestExpenseAccountCode)
        {
            throw new DomainException("microfinance.accounts", "Savings and their interest expense need different accounts.");
        }

        IsActive = t.IsActive;
    }

    internal static decimal Rate(decimal rate, decimal max, string what) =>
        rate >= 0m && rate <= max ? rate : throw new DomainException("microfinance.rate", $"{what} is a share between 0 and {max:0.##} (0.07 for 7%).");

    public IReadOnlyList<string> Accounts => [AccountCode, InterestExpenseAccountCode, TaxAccountCode];
}

/// <param name="MinimumBalance">Fixed-term products: the smallest deposit.</param>
public sealed record SavingsProductTerms(string Name, SavingsKind Kind, decimal AnnualRate, decimal MinimumBalance, decimal? InterestTaxRate, string? AccountCode,
    string? InterestExpenseAccountCode, string? TaxAccountCode, bool IsActive = true, int? TermMonths = null, decimal? EarlyRate = null);

public enum InterestMethod
{
    /// <summary>Interest on the declining balance, with equal monthly instalments (an annuity): what the National Bank asks lenders to quote.</summary>
    DecliningBalance,

    /// <summary>Interest on the amount lent for the whole term, the same every month; principal in equal parts.</summary>
    Flat,
}

/// <summary>How often a loan is repaid. The term is still given in months; weekly and fortnightly loans have 52 or 26 instalments a year.</summary>
public enum RepaymentFrequency
{
    Monthly,
    Fortnightly,
    Weekly,
}

/// <summary>A kind of loan: its rate, limits, fee, the savings and guarantors it needs, and the accounts it posts to.</summary>
public sealed class LoanProduct : Entity, IAudited
{
    private LoanProduct()
    {
        Code = string.Empty;
        Name = string.Empty;
        PortfolioAccountCode = string.Empty;
        InterestIncomeAccountCode = string.Empty;
        FeeIncomeAccountCode = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public decimal AnnualRate { get; private set; }
    public InterestMethod Method { get; private set; }
    public decimal MinAmount { get; private set; }
    public decimal? MaxAmount { get; private set; }
    public int MaxTermMonths { get; private set; }

    /// <summary>Taken from the amount lent at disbursement, e.g. 0.02.</summary>
    public decimal ServiceFeeRate { get; private set; }

    /// <summary>The borrower's compulsory savings must be at least this share of the loan when it is approved, e.g. 0.25 (a loan up to four times the savings).</summary>
    public decimal RequiredSavingsRate { get; private set; }

    public int GuarantorsRequired { get; private set; }
    public string PortfolioAccountCode { get; private set; }
    public string InterestIncomeAccountCode { get; private set; }
    public string FeeIncomeAccountCode { get; private set; }
    public bool IsActive { get; private set; } = true;
    public RepaymentFrequency Frequency { get; private set; }

    /// <summary>A year, on what is paid late, for each day after the grace days (e.g. 0.24); 0 for no penalty.</summary>
    public decimal PenaltyRate { get; private set; }

    public int PenaltyGraceDays { get; private set; }
    public string PenaltyIncomeAccountCode { get; private set; } = MicrofinanceAccounts.PenaltyIncome;

    /// <summary>
    /// The most of a member's monthly income all their loan instalments and other obligations may take (for example 0.40); none: the appraisal shows the
    /// ratio but does not limit the amount by it.
    /// </summary>
    public decimal? MaxDebtServiceRatio { get; private set; }

    /// <summary>How long someone is a member before they may apply for this product, in months; 0: from the day they join.</summary>
    public int MinMembershipMonths { get; private set; }

    public static LoanProduct Create(Guid companyId, string code, LoanProductTerms terms)
    {
        var product = new LoanProduct { CompanyId = companyId, Code = Text.Required(code, 20, "the product code").ToUpperInvariant() };
        product.Apply(terms);
        return product;
    }

    public void Update(LoanProductTerms terms) => Apply(terms);

    public IReadOnlyList<string> Accounts => PenaltyRate > 0m
        ? [PortfolioAccountCode, InterestIncomeAccountCode, FeeIncomeAccountCode, PenaltyIncomeAccountCode]
        : [PortfolioAccountCode, InterestIncomeAccountCode, FeeIncomeAccountCode];

    private void Apply(LoanProductTerms t)
    {
        ArgumentNullException.ThrowIfNull(t);
        Name = Text.Required(t.Name, 140, "the product name");
        AnnualRate = SavingsProduct.Rate(t.AnnualRate, 1m, "The interest rate");
        Method = t.Method;
        if (t.MinAmount < 0m || t.MaxAmount is <= 0m || (t.MaxAmount is { } max && max < t.MinAmount))
        {
            throw new DomainException("microfinance.limits", "The smallest loan must be 0 or more and the largest above it.");
        }

        MinAmount = Text.Money(t.MinAmount);
        MaxAmount = t.MaxAmount is { } m ? Text.Money(m) : null;
        MaxTermMonths = t.MaxTermMonths is > 0 and <= 360 ? t.MaxTermMonths : throw new DomainException("microfinance.term", "The longest term is 1 to 360 months.");
        ServiceFeeRate = SavingsProduct.Rate(t.ServiceFeeRate, 0.2m, "The service fee");
        RequiredSavingsRate = SavingsProduct.Rate(t.RequiredSavingsRate, 1m, "The savings required");
        GuarantorsRequired = t.GuarantorsRequired is >= 0 and <= 10 ? t.GuarantorsRequired : throw new DomainException("microfinance.guarantors", "Ask for 0 to 10 guarantors.");
        PortfolioAccountCode = Text.Optional(t.PortfolioAccountCode, 20) ?? MicrofinanceAccounts.LoanPortfolio;
        InterestIncomeAccountCode = Text.Optional(t.InterestIncomeAccountCode, 20) ?? MicrofinanceAccounts.InterestIncome;
        FeeIncomeAccountCode = Text.Optional(t.FeeIncomeAccountCode, 20) ?? MicrofinanceAccounts.FeeIncome;
        Frequency = Enum.IsDefined(t.Frequency) ? t.Frequency : throw new DomainException("microfinance.frequency", "Repayments are monthly, fortnightly or weekly.");
        PenaltyRate = SavingsProduct.Rate(t.PenaltyRate, 1m, "The penalty rate");
        PenaltyGraceDays = t.PenaltyGraceDays is >= 0 and <= 90 ? t.PenaltyGraceDays : throw new DomainException("microfinance.grace", "Give 0 to 90 days of grace.");
        PenaltyIncomeAccountCode = Text.Optional(t.PenaltyIncomeAccountCode, 20) ?? MicrofinanceAccounts.PenaltyIncome;
        MaxDebtServiceRatio = t.MaxDebtServiceRatio is { } dsr
            ? dsr is > 0m and <= 1m ? dsr : throw new DomainException("microfinance.dsr", "The largest share of income for repayments is above 0 and at most 100%.")
            : null;
        MinMembershipMonths = t.MinMembershipMonths is >= 0 and <= 120
            ? t.MinMembershipMonths
            : throw new DomainException("microfinance.membership_months", "Ask for 0 to 120 months of membership.");
        if (PortfolioAccountCode == InterestIncomeAccountCode || PortfolioAccountCode == FeeIncomeAccountCode || PortfolioAccountCode == PenaltyIncomeAccountCode)
        {
            throw new DomainException("microfinance.accounts", "The loans account must differ from the income accounts.");
        }

        IsActive = t.IsActive;
    }
}

/// <param name="PenaltyRate">A year, charged on what is paid late for each day past the grace days.</param>
public sealed record LoanProductTerms(string Name, decimal AnnualRate, InterestMethod Method, decimal MinAmount, decimal? MaxAmount, int MaxTermMonths, decimal ServiceFeeRate,
    decimal RequiredSavingsRate, int GuarantorsRequired, string? PortfolioAccountCode, string? InterestIncomeAccountCode, string? FeeIncomeAccountCode, bool IsActive = true,
    RepaymentFrequency Frequency = RepaymentFrequency.Monthly, decimal PenaltyRate = 0m, int PenaltyGraceDays = 0, string? PenaltyIncomeAccountCode = null,
    decimal? MaxDebtServiceRatio = null, int MinMembershipMonths = 0);

public enum LoanClass
{
    Pass,
    SpecialMention,
    Substandard,
    Doubtful,
    Loss,
}

/// <summary>
/// How loans are classed by days in arrears and what share of each class is provided for. The defaults are the National Bank's classes for banks
/// (Directive SBB/43/2008: 30, 90, 180 and 360 days; 1%, 3%, 20%, 50% and 100%); an MFI or a SACCO sets the ones its regulator applies.
/// </summary>
public sealed class MicrofinanceSettings : Entity, IAudited
{
    /// <summary>Income Tax Proclamation 979/2016, article 55: 10% withheld from dividends; 0 where the society's members are exempt.</summary>
    public const decimal DefaultDividendTax = 0.10m;

    private MicrofinanceSettings()
    {
        ProvisionAccountCode = MicrofinanceAccounts.LoanLossProvision;
        ProvisionExpenseAccountCode = MicrofinanceAccounts.ProvisionExpense;
        RecoveryIncomeAccountCode = MicrofinanceAccounts.RecoveryIncome;
        TakeOnAccountCode = MicrofinanceAccounts.TakeOnClearing;
        ShareCapitalAccountCode = MicrofinanceAccounts.ShareCapital;
        DividendTaxAccountCode = MicrofinanceAccounts.WithholdingTax;
        DividendSourceAccountCode = MicrofinanceAccounts.RetainedEarnings;
    }

    public Guid CompanyId { get; private set; }
    public int SpecialMentionDays { get; private set; } = 30;
    public int SubstandardDays { get; private set; } = 90;
    public int DoubtfulDays { get; private set; } = 180;
    public int LossDays { get; private set; } = 360;
    public decimal PassRate { get; private set; } = 0.01m;
    public decimal SpecialMentionRate { get; private set; } = 0.03m;
    public decimal SubstandardRate { get; private set; } = 0.20m;
    public decimal DoubtfulRate { get; private set; } = 0.50m;
    public decimal LossRate { get; private set; } = 1m;
    public string ProvisionAccountCode { get; private set; }
    public string ProvisionExpenseAccountCode { get; private set; }

    /// <summary>Income from money collected on loans already written off.</summary>
    public string RecoveryIncomeAccountCode { get; private set; }

    /// <summary>Loans and savings taken on from an old system are posted against it (Accounting's opening balance clearing account).</summary>
    public string TakeOnAccountCode { get; private set; }

    /// <summary>The value of one share (birr).</summary>
    public decimal ShareValue { get; private set; } = 100m;

    /// <summary>The fewest shares a member keeps while a member; on leaving all are redeemed.</summary>
    public int MinimumShares { get; private set; }

    public string ShareCapitalAccountCode { get; private set; }
    public decimal DividendTaxRate { get; private set; } = DefaultDividendTax;
    public string DividendTaxAccountCode { get; private set; }

    /// <summary>What a dividend is paid out of: the surplus the general assembly shares out (retained earnings).</summary>
    public string DividendSourceAccountCode { get; private set; }

    public bool RemindersEnabled { get; private set; }

    /// <summary>How many days before an instalment falls due the reminder is sent.</summary>
    public int ReminderDaysBefore { get; private set; } = 2;

    /// <summary>The institution's name at the end of each text message, e.g. "Abay SACCO".</summary>
    public string? SmsSignature { get; private set; }

    public bool RequireAppraisal { get; private set; } = true;

    /// <summary>Off by default: whoever entered or appraised an application does not approve it.</summary>
    public bool AllowSelfApproval { get; private set; }

    public decimal? CommitteeThreshold { get; private set; }
    public bool RequireSignedAgreement { get; private set; } = true;

    public LoanApprovalRules ApprovalRules => new(RequireAppraisal, AllowSelfApproval, CommitteeThreshold, RequireSignedAgreement);

    public bool RequireKyc { get; private set; } = true;
    public bool RequireMinimumShares { get; private set; } = true;

    /// <summary>0 by default: a member with an instalment past due on another loan does not borrow again until it is paid.</summary>
    public int? MaxDaysInArrears { get; private set; } = 0;

    public int? MaxOpenLoans { get; private set; }

    public LoanEligibilityRules EligibilityRules => new(RequireKyc, RequireMinimumShares, MaxDaysInArrears, MaxOpenLoans);

    public static MicrofinanceSettings Defaults(Guid companyId) => new() { CompanyId = companyId };

    public void Update(int specialMentionDays, int substandardDays, int doubtfulDays, int lossDays, decimal passRate, decimal specialMentionRate, decimal substandardRate,
        decimal doubtfulRate, decimal lossRate, string? provisionAccountCode, string? provisionExpenseAccountCode)
    {
        if (!(specialMentionDays > 0 && substandardDays > specialMentionDays && doubtfulDays > substandardDays && lossDays > doubtfulDays))
        {
            throw new DomainException("microfinance.classes", "Each class starts at more days in arrears than the one before (e.g. 30, 90, 180, 360).");
        }

        var rates = new[] { passRate, specialMentionRate, substandardRate, doubtfulRate, lossRate };
        if (rates.Any(r => r is < 0m or > 1m) || rates.Zip(rates.Skip(1)).Any(p => p.Second < p.First))
        {
            throw new DomainException("microfinance.provision_rates", "Provision rates are shares between 0 and 1 that do not fall from one class to the next.");
        }

        (SpecialMentionDays, SubstandardDays, DoubtfulDays, LossDays) = (specialMentionDays, substandardDays, doubtfulDays, lossDays);
        (PassRate, SpecialMentionRate, SubstandardRate, DoubtfulRate, LossRate) = (passRate, specialMentionRate, substandardRate, doubtfulRate, lossRate);
        ProvisionAccountCode = Text.Optional(provisionAccountCode, 20) ?? MicrofinanceAccounts.LoanLossProvision;
        ProvisionExpenseAccountCode = Text.Optional(provisionExpenseAccountCode, 20) ?? MicrofinanceAccounts.ProvisionExpense;
        if (ProvisionAccountCode == ProvisionExpenseAccountCode)
        {
            throw new DomainException("microfinance.accounts", "The provision and its expense need different accounts.");
        }
    }

    public void UpdateAccounts(string? recoveryIncomeAccountCode, string? takeOnAccountCode)
    {
        RecoveryIncomeAccountCode = Text.Optional(recoveryIncomeAccountCode, 20) ?? MicrofinanceAccounts.RecoveryIncome;
        TakeOnAccountCode = Text.Optional(takeOnAccountCode, 20) ?? MicrofinanceAccounts.TakeOnClearing;
    }

    public void UpdateShares(decimal shareValue, int minimumShares, string? shareCapitalAccountCode, decimal dividendTaxRate, string? dividendTaxAccountCode,
        string? dividendSourceAccountCode)
    {
        if (shareValue <= 0m || Text.Money(shareValue) != shareValue)
        {
            throw new DomainException("microfinance.share_value", "A share is worth more than zero birr, in birr and cents.");
        }

        if (minimumShares is < 0 or > 100_000)
        {
            throw new DomainException("microfinance.minimum_shares", "The fewest shares a member keeps is 0 or more.");
        }

        ShareValue = shareValue;
        MinimumShares = minimumShares;
        ShareCapitalAccountCode = Text.Optional(shareCapitalAccountCode, 20) ?? MicrofinanceAccounts.ShareCapital;
        DividendTaxRate = SavingsProduct.Rate(dividendTaxRate, 0.5m, "The tax on dividends");
        DividendTaxAccountCode = Text.Optional(dividendTaxAccountCode, 20) ?? MicrofinanceAccounts.WithholdingTax;
        DividendSourceAccountCode = Text.Optional(dividendSourceAccountCode, 20) ?? MicrofinanceAccounts.RetainedEarnings;
        if (ShareCapitalAccountCode == DividendSourceAccountCode)
        {
            throw new DomainException("microfinance.accounts", "Share capital and the surplus dividends are paid from need different accounts.");
        }
    }

    public void UpdateReminders(bool enabled, int daysBefore, string? signature)
    {
        RemindersEnabled = enabled;
        ReminderDaysBefore = daysBefore is >= 1 and <= 14 ? daysBefore : throw new DomainException("microfinance.reminder_days", "Remind 1 to 14 days before an instalment falls due.");
        SmsSignature = Text.Optional(signature, 40);
    }

    public void UpdateApproval(LoanApprovalRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        (RequireAppraisal, AllowSelfApproval, CommitteeThreshold, RequireSignedAgreement) =
            (rules.RequireAppraisal, rules.AllowSelfApproval, rules.CommitteeThreshold, rules.RequireSignedAgreement);
    }

    public void UpdateEligibility(LoanEligibilityRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        (RequireKyc, RequireMinimumShares, MaxDaysInArrears, MaxOpenLoans) = (rules.RequireKyc, rules.RequireMinimumShares, rules.MaxDaysInArrears, rules.MaxOpenLoans);
    }

    public LoanClass Classify(int daysInArrears) =>
        daysInArrears >= LossDays ? LoanClass.Loss
        : daysInArrears >= DoubtfulDays ? LoanClass.Doubtful
        : daysInArrears >= SubstandardDays ? LoanClass.Substandard
        : daysInArrears >= SpecialMentionDays ? LoanClass.SpecialMention
        : LoanClass.Pass;

    public decimal RateOf(LoanClass loanClass) => loanClass switch
    {
        LoanClass.Pass => PassRate,
        LoanClass.SpecialMention => SpecialMentionRate,
        LoanClass.Substandard => SubstandardRate,
        LoanClass.Doubtful => DoubtfulRate,
        _ => LossRate,
    };
}
