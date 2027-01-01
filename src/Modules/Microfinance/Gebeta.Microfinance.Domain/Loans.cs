using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

public enum LoanStatus
{
    /// <summary>A draft application: edited or deleted freely.</summary>
    Applied,

    /// <summary>Still a draft: its affordability is worked out and an amount recommended. Editing it takes it back to <see cref="Applied"/>.</summary>
    Appraised,

    /// <summary>Submitted: the credit committee approved it; waiting to be paid out.</summary>
    Approved,

    /// <summary>Paid out, with a repayment schedule.</summary>
    Active,

    /// <summary>Repaid in full.</summary>
    Closed,

    /// <summary>Taken off the books against the provision; still owed by the member.</summary>
    WrittenOff,

    Cancelled,

    /// <summary>Turned down, with the reason; it can be amended and applied for again under a new number.</summary>
    Rejected,
}

/// <summary>
/// A loan, from application to the last repayment. Draft (applied, then appraised: income, obligations and the most that may be lent) → submitted (approved by
/// someone other than who entered or appraised it, for at most the amount recommended, after the checks on the member's savings and guarantors) or rejected →
/// the signed agreement recorded → disbursed,
/// which fixes the schedule from the day it is paid out and posts the loan less its fee → repaid → closed. An approved loan, or a disbursed one with no
/// repayment yet, can be cancelled (the disbursement reversed) and amended with a new number. A loan in arrears can be written off.
/// </summary>
public sealed class Loan : DocumentBase
{
    private Loan()
    {
        MemberNumber = string.Empty;
        MemberName = string.Empty;
        ProductCode = string.Empty;
        BranchName = string.Empty;
        Purpose = string.Empty;
        PortfolioAccountCode = string.Empty;
        InterestIncomeAccountCode = string.Empty;
        FeeIncomeAccountCode = string.Empty;
    }

    private Loan(Guid companyId, DateOnly applied)
        : base(companyId, applied)
    {
        MemberNumber = string.Empty;
        MemberName = string.Empty;
        ProductCode = string.Empty;
        BranchName = string.Empty;
        Purpose = string.Empty;
        PortfolioAccountCode = string.Empty;
        InterestIncomeAccountCode = string.Empty;
        FeeIncomeAccountCode = string.Empty;
    }

    public override string DocumentType => "Loan";

    public Guid MemberId { get; private set; }
    public string MemberNumber { get; private set; }
    public string MemberName { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductCode { get; private set; }
    public Guid BranchId { get; private set; }
    public string BranchName { get; private set; }
    public Guid? LoanOfficerId { get; private set; }
    public string? LoanOfficerName { get; private set; }
    public decimal Principal { get; private set; }
    public decimal AnnualRate { get; private set; }
    public InterestMethod Method { get; private set; }
    public int TermMonths { get; private set; }
    public string Purpose { get; private set; }
    public decimal ServiceFee { get; private set; }
    public string PortfolioAccountCode { get; private set; }
    public string InterestIncomeAccountCode { get; private set; }
    public string FeeIncomeAccountCode { get; private set; }
    public LoanStatus Status { get; private set; } = LoanStatus.Applied;
    public string? ApprovedBy { get; private set; }

    /// <summary>What the member asked for; <see cref="Principal"/> becomes the amount approved.</summary>
    public decimal RequestedAmount { get; private set; }

    public decimal? MonthlyIncome { get; private set; }

    /// <summary>The member's monthly payments outside this institution (rent, loans elsewhere), as the appraiser found them.</summary>
    public decimal? OtherObligations { get; private set; }

    /// <summary>The monthly instalments of the member's other loans here when appraised.</summary>
    public decimal? ExistingInstalments { get; private set; }

    /// <summary>All monthly payments with this loan, for the amount recommended, as a share of the income.</summary>
    public decimal? DebtServiceRatio { get; private set; }

    public decimal? MaxEligibleAmount { get; private set; }
    public decimal? RecommendedAmount { get; private set; }
    public string? AppraisalNotes { get; private set; }
    public string? AppraisedBy { get; private set; }
    public DateOnly? AppraisedOn { get; private set; }
    public DateOnly? ApprovedOn { get; private set; }

    /// <summary>The credit committee's resolution (minute number) that approved it.</summary>
    public string? CommitteeReference { get; private set; }

    public string? ApprovalNote { get; private set; }
    public string? RejectedBy { get; private set; }
    public DateOnly? RejectedOn { get; private set; }
    public string? RejectionReason { get; private set; }
    public DateOnly? AgreementSignedOn { get; private set; }

    /// <summary>The agreement's number, if the institution numbers them.</summary>
    public string? AgreementReference { get; private set; }

    public string? AgreementRecordedBy { get; private set; }
    public DateOnly? DisbursedOn { get; private set; }
    public DateOnly? FirstRepaymentOn { get; private set; }
    public string? DisbursedFromAccountCode { get; private set; }

    /// <summary>Principal repaid so far (kept with the instalments; here for lists).</summary>
    public decimal PrincipalRepaid { get; private set; }

    public decimal InterestRepaid { get; private set; }
    public DateOnly? ClosedOn { get; private set; }
    public DateOnly? WrittenOffOn { get; private set; }
    public decimal? WrittenOffAmount { get; private set; }
    public string? WriteOffReference { get; private set; }

    /// <summary>The write-off's own source for its journal: the loan's id is its payout's.</summary>
    public Guid? WriteOffId { get; private set; }

    public RepaymentFrequency Frequency { get; private set; }
    public decimal PenaltyRate { get; private set; }
    public int PenaltyGraceDays { get; private set; }
    public string PenaltyIncomeAccountCode { get; private set; } = MicrofinanceAccounts.PenaltyIncome;
    public decimal PenaltyRepaid { get; private set; }

    /// <summary>Interest in arrears added to what is owed when the loan was rescheduled.</summary>
    public decimal CapitalisedInterest { get; private set; }

    public int Reschedules { get; private set; }
    public DateOnly? RescheduledOn { get; private set; }
    public string? RescheduleReason { get; private set; }

    /// <summary>The source of the journal that capitalised interest at the last reschedule.</summary>
    public Guid? RescheduleId { get; private set; }

    /// <summary>Collected on the loan after it was written off.</summary>
    public decimal RecoveredAmount { get; private set; }

    /// <summary>Taken on from an old system: paid out there, with its repayments up to the take-on date.</summary>
    public bool TakenOn { get; private set; }

    /// <summary>The loan's number in the old system.</summary>
    public string? TakeOnReference { get; private set; }

    public DateOnly? TakenOnOn { get; private set; }

    /// <summary>What the member owes in principal: the amount lent and any interest capitalised, less what is repaid.</summary>
    public decimal Outstanding => Status is LoanStatus.Active ? Principal + CapitalisedInterest - PrincipalRepaid : 0m;

    public PenaltyTerms Penalties => new(PenaltyRate, PenaltyGraceDays);

    public static Loan Apply(Member member, LoanProduct product, DateOnly applied, decimal principal, int termMonths, decimal? annualRate, string purpose,
        Guid? loanOfficerId, string? loanOfficerName, RepaymentFrequency? frequency = null)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(product);
        member.EnsureActive();
        if (product.CompanyId != member.CompanyId || !product.IsActive)
        {
            throw new DomainException("microfinance.product", "Choose an active loan product of the member's company.");
        }

        if (principal <= 0m || Text.Money(principal) != principal || principal < product.MinAmount || (product.MaxAmount is { } max && principal > max))
        {
            throw new DomainException("microfinance.loan_amount",
                $"{product.Code} lends {product.MinAmount:N2}{(product.MaxAmount is { } m ? $" to {m:N2}" : " or more")} birr.");
        }

        if (termMonths < 1 || termMonths > product.MaxTermMonths)
        {
            throw new DomainException("microfinance.loan_term", $"{product.Code} lends for 1 to {product.MaxTermMonths} months.");
        }

        if (applied < member.JoinedOn)
        {
            throw new DomainException("microfinance.applied", "A loan cannot be applied for before the member joined.");
        }

        return new Loan(member.CompanyId, applied)
        {
            MemberId = member.Id, MemberNumber = member.Number, MemberName = member.FullName, ProductId = product.Id, ProductCode = product.Code,
            BranchId = member.BranchId, BranchName = member.BranchName, LoanOfficerId = loanOfficerId, LoanOfficerName = Text.Optional(loanOfficerName, 140),
            Principal = principal, RequestedAmount = principal, AnnualRate = SavingsProduct.Rate(annualRate ?? product.AnnualRate, 1m, "The interest rate"), Method = product.Method,
            TermMonths = termMonths, Purpose = Text.Required(purpose, 300, "the purpose of the loan"), ServiceFee = Text.Money(principal * product.ServiceFeeRate),
            PortfolioAccountCode = product.PortfolioAccountCode, InterestIncomeAccountCode = product.InterestIncomeAccountCode, FeeIncomeAccountCode = product.FeeIncomeAccountCode,
            Frequency = frequency is { } f && Enum.IsDefined(f) ? f : product.Frequency, PenaltyRate = product.PenaltyRate, PenaltyGraceDays = product.PenaltyGraceDays,
            PenaltyIncomeAccountCode = product.PenaltyIncomeAccountCode,
        };
    }

    /// <summary>
    /// A loan paid out by an old system, taken on as it stands: active from its payout date with the schedule it was given, and no approval or fee. Its past
    /// repayments are applied by the handler (<see cref="LoanRepayment.History"/>); what is still owed is posted against the take-on account on the take-on date.
    /// </summary>
    public static (Loan Loan, IReadOnlyList<LoanInstallment> Schedule) TakeOn(Member member, LoanProduct product, LoanTakeOn t)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(t);
        if (product.CompanyId != member.CompanyId)
        {
            throw new DomainException("microfinance.product", "Choose a loan product of the member's company.");
        }

        if (t.Principal <= 0m || Text.Money(t.Principal) != t.Principal)
        {
            throw new DomainException("microfinance.loan_amount", "Give the amount lent, in birr and cents.");
        }

        if (t.TermMonths is < 1 or > 360)
        {
            throw new DomainException("microfinance.loan_term", "A loan runs for 1 to 360 months.");
        }

        if (t.DisbursedOn < member.JoinedOn || t.DisbursedOn > t.TakenOnOn)
        {
            throw new DomainException("microfinance.disbursed", "The loan was paid out after the member joined and before the take-on date.");
        }

        var frequency = t.Frequency is { } f && Enum.IsDefined(f) ? f : product.Frequency;
        var first = t.FirstRepaymentOn ?? LoanSchedule.DefaultFirst(t.DisbursedOn, frequency);
        if (first <= t.DisbursedOn)
        {
            throw new DomainException("microfinance.first_repayment", "The first repayment falls after the payout.");
        }

        var loan = new Loan(member.CompanyId, t.DisbursedOn)
        {
            MemberId = member.Id, MemberNumber = member.Number, MemberName = member.FullName, ProductId = product.Id, ProductCode = product.Code,
            BranchId = member.BranchId, BranchName = member.BranchName, LoanOfficerId = t.LoanOfficerId, LoanOfficerName = Text.Optional(t.LoanOfficerName, 140),
            Principal = t.Principal, RequestedAmount = t.Principal, AnnualRate = SavingsProduct.Rate(t.AnnualRate ?? product.AnnualRate, 1m, "The interest rate"),
            Method = product.Method, TermMonths = t.TermMonths, Purpose = Text.Optional(t.Purpose, 300) ?? "Taken on from the old system",
            PortfolioAccountCode = product.PortfolioAccountCode, InterestIncomeAccountCode = product.InterestIncomeAccountCode, FeeIncomeAccountCode = product.FeeIncomeAccountCode,
            Frequency = frequency, PenaltyRate = product.PenaltyRate, PenaltyGraceDays = product.PenaltyGraceDays, PenaltyIncomeAccountCode = product.PenaltyIncomeAccountCode,
            Status = LoanStatus.Active, ApprovedBy = "Taken on", DisbursedOn = t.DisbursedOn, FirstRepaymentOn = first,
            DisbursedFromAccountCode = Text.Required(t.TakeOnAccountCode, 20, "the take-on account"), TakenOn = true,
            TakeOnReference = Text.Optional(t.OldNumber, 60), TakenOnOn = t.TakenOnOn,
        };
        if (loan.DisbursedFromAccountCode == loan.PortfolioAccountCode)
        {
            throw new DomainException("microfinance.accounts", "Take loans on against a clearing account, not the loans account.");
        }

        loan.Submit();
        return (loan, LoanSchedule.Build(loan.Id, loan.Principal, loan.AnnualRate, loan.TermMonths, loan.Method, first, frequency));
    }

    /// <summary>The take-on journal: what is still owed to the loans account, against the take-on account.</summary>
    public IReadOnlyList<JournalLine> TakeOnLines() =>
        Outstanding > 0m ? [new(PortfolioAccountCode, Outstanding, 0m, BranchId), new(DisbursedFromAccountCode!, 0m, Outstanding, BranchId)] : [];

    /// <summary>The checks before approval: the borrower's compulsory savings against the product's share, and enough guarantors who are members in good standing.</summary>
    public void CheckForApproval(LoanProduct product, decimal compulsorySavings, IReadOnlyCollection<LoanGuarantor> guarantors, IReadOnlyCollection<Member> guarantorMembers)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(guarantors);
        ArgumentNullException.ThrowIfNull(guarantorMembers);
        var needed = Text.Money(Principal * product.RequiredSavingsRate);
        if (compulsorySavings < needed)
        {
            throw new DomainException("microfinance.savings_cover",
                $"{product.Code} needs compulsory savings of {needed:N2} birr ({product.RequiredSavingsRate:P0} of the loan); {MemberName} has {compulsorySavings:N2}.");
        }

        if (guarantors.Count < product.GuarantorsRequired)
        {
            throw new DomainException("microfinance.guarantors", $"{product.Code} needs {product.GuarantorsRequired} guarantor(s); {guarantors.Count} given.");
        }

        if (guarantorMembers.FirstOrDefault(m => m.Status != MemberStatus.Active) is { } gone)
        {
            throw new DomainException("microfinance.guarantor_left", $"Guarantor {gone.FullName} has left.");
        }
    }

    /// <summary>
    /// Records the appraisal of a draft application: the figures worked out and the amount recommended, at most the requested amount and the most the member
    /// may borrow, and at least the product's smallest loan. An application can be appraised again until it is decided.
    /// </summary>
    public void Appraise(AppraisalFigures figures, LoanProduct product, decimal? recommended, string? notes, string? by, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(figures);
        ArgumentNullException.ThrowIfNull(product);
        EnsureUndecided();
        var amount = recommended ?? Math.Min(RequestedAmount, figures.MaxEligible);
        if (figures.MaxEligible < product.MinAmount)
        {
            throw new DomainException("microfinance.not_eligible",
                $"{MemberName} can borrow at most {figures.MaxEligible:N2} birr, less than the {product.MinAmount:N2} {product.Code} lends: reject the application.");
        }

        if (amount <= 0m || Text.Money(amount) != amount || amount < product.MinAmount || amount > RequestedAmount || amount > figures.MaxEligible)
        {
            throw new DomainException("microfinance.recommended",
                $"Recommend {product.MinAmount:N2} to {Math.Min(RequestedAmount, figures.MaxEligible):N2} birr: no more than asked for ({RequestedAmount:N2}) and the most {MemberName} can borrow ({figures.MaxEligible:N2}).");
        }

        if (on < PostingDate)
        {
            throw new DomainException("microfinance.appraised_on", "An application is appraised on or after the day it was made.");
        }

        (MonthlyIncome, OtherObligations, ExistingInstalments, MaxEligibleAmount) = (figures.MonthlyIncome, figures.OtherObligations, figures.ExistingInstalments, figures.MaxEligible);
        DebtServiceRatio = amount == figures.Amount ? figures.DebtServiceRatio
            : Math.Round((figures.ExistingInstalments + figures.OtherObligations + LoanAppraisal.Monthly(LoanAppraisal.FirstInstalment(this, amount), Frequency)) / figures.MonthlyIncome,
                4, MidpointRounding.AwayFromZero);
        RecommendedAmount = amount;
        AppraisalNotes = Text.Optional(notes, 500);
        AppraisedBy = by;
        AppraisedOn = on;
        Status = LoanStatus.Appraised;
    }

    /// <summary>
    /// The rules of the decision, checked before <see cref="Approve"/>: the appraisal when required, a decider other than who entered or appraised it, the amount
    /// (at most the one recommended, or asked for), the rate, and the committee's resolution from the threshold. Sets the amount and rate approved, and the fee
    /// on that amount.
    /// </summary>
    public void Decide(LoanApprovalRules rules, LoanProduct product, string? by, decimal? amount, decimal? annualRate, string? committeeReference)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(product);
        EnsureUndecided();
        if (rules.RequireAppraisal && Status != LoanStatus.Appraised)
        {
            throw new DomainException("microfinance.appraise_first", $"{Name} is not appraised yet: appraise the member's income and obligations first.");
        }

        if (!rules.AllowSelfApproval && by is not null)
        {
            if (string.Equals(by, CreatedBy, StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException("microfinance.self_approval", $"You entered {Name}; another person approves it.");
            }

            if (string.Equals(by, AppraisedBy, StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException("microfinance.self_approval", $"You appraised {Name}; another person approves it.");
            }
        }

        var ceiling = RecommendedAmount ?? RequestedAmount;
        var approved = amount ?? ceiling;
        if (approved <= 0m || Text.Money(approved) != approved || approved < product.MinAmount || approved > ceiling)
        {
            throw new DomainException("microfinance.approved_amount",
                $"Approve {product.MinAmount:N2} to {ceiling:N2} birr: no more than {(RecommendedAmount is null ? "asked for" : "the appraisal recommends")}.");
        }

        var reference = Text.Optional(committeeReference, 120);
        if (rules.CommitteeThreshold is { } threshold && approved >= threshold && reference is null)
        {
            throw new DomainException("microfinance.committee",
                $"Loans of {threshold:N2} birr or more are decided by the credit committee: give the resolution's reference.");
        }

        CommitteeReference = reference;
        AnnualRate = SavingsProduct.Rate(annualRate ?? AnnualRate, 1m, "The interest rate");
        if (approved != Principal)
        {
            Principal = approved;
            ServiceFee = Text.Money(approved * product.ServiceFeeRate);
        }
    }

    public void Approve(string? by, DateOnly? on = null, string? note = null)
    {
        if (on is { } day && (day < PostingDate || (AppraisedOn is { } appraised && day < appraised)))
        {
            throw new DomainException("microfinance.approved_on", $"{Name} is approved on or after it was applied for and appraised ({AppraisedOn ?? PostingDate:yyyy-MM-dd}).");
        }

        Submit();
        Status = LoanStatus.Approved;
        ApprovedBy = by;
        ApprovedOn = on;
        ApprovalNote = Text.Optional(note, 500);
    }

    /// <summary>Turns a draft application down: it is closed with the reason, and can be amended and applied for again.</summary>
    public void Reject(string reason, string? by, DateOnly on)
    {
        EnsureUndecided();
        if (on < PostingDate)
        {
            throw new DomainException("microfinance.rejected_on", $"{Name} is rejected on or after it was applied for ({PostingDate:yyyy-MM-dd}).");
        }

        RejectionReason = Text.Required(reason, 500, "why the application is rejected");
        Submit();
        Cancel();
        Status = LoanStatus.Rejected;
        RejectedBy = by;
        RejectedOn = on;
    }

    /// <summary>The loan agreement the member (and the guarantors) signed, on or after the approval and not in the future.</summary>
    public void AgreementSigned(DateOnly on, string? reference, string? by, DateOnly today)
    {
        if (Status != LoanStatus.Approved)
        {
            throw new DomainException("microfinance.agreement_status", $"{Name} is {Status}: the agreement is signed after the loan is approved and before it is paid out.");
        }

        if (on > today || on < (ApprovedOn ?? PostingDate))
        {
            throw new DomainException("microfinance.agreement_date", $"The agreement is signed on or after the approval ({ApprovedOn ?? PostingDate:yyyy-MM-dd}) and not in the future.");
        }

        AgreementSignedOn = on;
        AgreementReference = Text.Optional(reference, 60);
        AgreementRecordedBy = by;
    }

    private void EnsureUndecided()
    {
        if (DocStatus != DocStatus.Draft || Status is not (LoanStatus.Applied or LoanStatus.Appraised))
        {
            throw new DomainException("microfinance.decided", $"{Name} is {Status}: only an application not yet decided is appraised, approved or rejected.");
        }
    }

    /// <summary>Pays the loan out: the schedule runs from <paramref name="firstRepayment"/> (a month after by default), and the fee is kept back.</summary>
    public IReadOnlyList<LoanInstallment> Disburse(DateOnly on, string? fromAccountCode, DateOnly? firstRepayment, bool agreementRequired = false)
    {
        if (Status != LoanStatus.Approved)
        {
            throw new DomainException("microfinance.not_approved", $"Only an approved loan is paid out; {Name} is {Status}.");
        }

        if (agreementRequired && AgreementSignedOn is null)
        {
            throw new DomainException("microfinance.agreement_missing", $"Record the loan agreement {MemberName} signed before {Name} is paid out.");
        }

        if (AgreementSignedOn is { } signed && on < signed)
        {
            throw new DomainException("microfinance.disbursed", $"{Name} is paid out on or after its agreement was signed ({signed:yyyy-MM-dd}).");
        }

        if (on < PostingDate)
        {
            throw new DomainException("microfinance.disbursed", "A loan is paid out on or after the day it was applied for.");
        }

        var first = firstRepayment ?? LoanSchedule.DefaultFirst(on, Frequency);
        if (first <= on || first > on.AddMonths(3))
        {
            throw new DomainException("microfinance.first_repayment", "The first repayment falls after the payout and within three months of it.");
        }

        DisbursedFromAccountCode = Text.Optional(fromAccountCode, 20) ?? MicrofinanceAccounts.CashOnHand;
        if (DisbursedFromAccountCode == PortfolioAccountCode)
        {
            throw new DomainException("microfinance.accounts", "Pay the loan out of a cash or bank account.");
        }

        DisbursedOn = on;
        FirstRepaymentOn = first;
        Status = LoanStatus.Active;
        return LoanSchedule.Build(Id, Principal, AnnualRate, TermMonths, Method, first, Frequency);
    }

    /// <summary>The loan to the member's account at the branch, paid out less the fee, which is income.</summary>
    public IReadOnlyList<JournalLine> DisbursementLines()
    {
        var lines = new List<JournalLine> { new(PortfolioAccountCode, Principal, 0m, BranchId), new(DisbursedFromAccountCode!, 0m, Principal - ServiceFee, BranchId) };
        if (ServiceFee > 0m)
        {
            lines.Add(new JournalLine(FeeIncomeAccountCode, 0m, ServiceFee, BranchId));
        }

        return lines;
    }

    /// <summary>A repayment applied to the schedule; the loan closes when the last of the principal is in.</summary>
    public void Repaid(LoanRepayment repayment)
    {
        ArgumentNullException.ThrowIfNull(repayment);
        PrincipalRepaid += repayment.Principal;
        InterestRepaid += repayment.Interest;
        PenaltyRepaid += repayment.Penalty;
        if (PrincipalRepaid == Principal + CapitalisedInterest)
        {
            Status = LoanStatus.Closed;
            ClosedOn = repayment.PostingDate;
        }
    }

    public void RepaymentCancelled(LoanRepayment repayment)
    {
        ArgumentNullException.ThrowIfNull(repayment);
        if (Status == LoanStatus.WrittenOff)
        {
            throw new DomainException("microfinance.written_off", $"{Name} is written off; its repayments stay.");
        }

        PrincipalRepaid -= repayment.Principal;
        InterestRepaid -= repayment.Interest;
        PenaltyRepaid -= repayment.Penalty;
        Status = LoanStatus.Active;
        ClosedOn = null;
    }

    public void EnsureActive()
    {
        if (Status != LoanStatus.Active)
        {
            throw new DomainException("microfinance.loan_not_active", $"{Name} is {Status}: only a loan paid out and not yet repaid takes repayments.");
        }
    }

    /// <summary>Writes off what is still owed against the provision; the member still owes it.</summary>
    public IReadOnlyList<JournalLine> WriteOff(DateOnly on, int daysInArrears, string reference, string provisionAccountCode)
    {
        EnsureActive();
        if (daysInArrears <= 0)
        {
            throw new DomainException("microfinance.write_off_current", $"{Name} is not in arrears; only an overdue loan is written off.");
        }

        if (on < DisbursedOn)
        {
            throw new DomainException("microfinance.write_off_date", "A loan is written off after it was paid out.");
        }

        WrittenOffAmount = Outstanding;
        WriteOffReference = Text.Required(reference, 120, "the board decision that writes it off");
        WrittenOffOn = on;
        WriteOffId = Guid.CreateVersion7();
        Status = LoanStatus.WrittenOff;
        return [new JournalLine(provisionAccountCode, WrittenOffAmount.Value, 0m, BranchId), new JournalLine(PortfolioAccountCode, 0m, WrittenOffAmount.Value, BranchId)];
    }

    /// <summary>
    /// Reschedules what is still owed from <paramref name="on"/>: the instalments not paid are cut back to what was paid on them (those with nothing paid go),
    /// and the principal left, with the interest in arrears when it is capitalised, is spread over a new term from the next instalment number. Interest in
    /// arrears not capitalised is due with the first new instalment; penalties of the old instalments are not charged. Returns the instalments to remove,
    /// the new ones, and the journal that capitalises interest (none otherwise).
    /// </summary>
    public (IReadOnlyList<LoanInstallment> Removed, IReadOnlyList<LoanInstallment> Added, IReadOnlyList<JournalLine> Lines) Reschedule(IReadOnlyList<LoanInstallment> schedule,
        LoanReschedule r)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(r);
        EnsureActive();
        if (r.On < DisbursedOn || (r.LastRepaymentOn is { } last && r.On < last) || (RescheduledOn is { } before && r.On < before))
        {
            throw new DomainException("microfinance.reschedule_date", $"Reschedule {Name} on or after its payout, its last repayment and its last reschedule.");
        }

        if (r.TermMonths is < 1 or > 360)
        {
            throw new DomainException("microfinance.loan_term", "Reschedule over 1 to 360 months.");
        }

        var principalLeft = schedule.Sum(i => i.PrincipalLeft);
        if (principalLeft <= 0m)
        {
            throw new DomainException("microfinance.nothing_owed", $"No principal is owed on {Name}.");
        }

        var arrearsInterest = schedule.Where(i => i.DueOn <= r.On).Sum(i => i.InterestLeft);
        var frequency = r.Frequency is { } f && Enum.IsDefined(f) ? f : Frequency;
        var rate = SavingsProduct.Rate(r.AnnualRate ?? AnnualRate, 1m, "The interest rate");
        var first = r.FirstRepaymentOn ?? LoanSchedule.DefaultFirst(r.On, frequency);
        if (first <= r.On || first > r.On.AddMonths(3))
        {
            throw new DomainException("microfinance.first_repayment", "The first new instalment falls after the reschedule and within three months of it.");
        }

        var removed = new List<LoanInstallment>();
        foreach (var row in schedule.Where(i => !i.Settled))
        {
            row.CutToPaid();
            if (row.Principal == 0m && row.Interest == 0m)
            {
                removed.Add(row);
            }
        }

        var capitalised = r.CapitaliseInterest ? arrearsInterest : 0m;
        var next = schedule.Except(removed).Select(i => i.Number).DefaultIfEmpty(0).Max() + 1;
        var added = LoanSchedule.Build(Id, principalLeft + capitalised, rate, r.TermMonths, Method, first, frequency, next);
        if (!r.CapitaliseInterest && arrearsInterest > 0m)
        {
            added[0].AddInterest(arrearsInterest);
        }

        CapitalisedInterest += capitalised;
        AnnualRate = rate;
        Frequency = frequency;
        TermMonths = r.TermMonths;
        Reschedules++;
        RescheduledOn = r.On;
        RescheduleReason = Text.Required(r.Reason, 300, "why the loan is rescheduled");
        RescheduleId = capitalised > 0m ? Guid.CreateVersion7() : null;
        IReadOnlyList<JournalLine> lines = capitalised > 0m
            ? [new(PortfolioAccountCode, capitalised, 0m, BranchId), new(InterestIncomeAccountCode, 0m, capitalised, BranchId)]
            : [];
        return (removed, added, lines);
    }

    /// <summary>Money collected on the loan after it was written off: no more than what was written off and not yet recovered.</summary>
    public void Recovered(decimal amount, DateOnly on)
    {
        if (Status != LoanStatus.WrittenOff)
        {
            throw new DomainException("microfinance.not_written_off", $"{Name} is {Status}: recoveries are taken on loans written off; take a repayment instead.");
        }

        if (on < WrittenOffOn)
        {
            throw new DomainException("microfinance.recovery_date", $"{Name} was written off on {WrittenOffOn:yyyy-MM-dd}.");
        }

        var left = (WrittenOffAmount ?? 0m) - RecoveredAmount;
        if (amount <= 0m || Text.Money(amount) != amount || amount > left)
        {
            throw new DomainException("microfinance.recovery_amount", $"{left:N2} birr of {Name} is still to be recovered.");
        }

        RecoveredAmount += amount;
    }

    public void RecoveryCancelled(decimal amount) => RecoveredAmount -= amount;

    /// <summary>Cancels an approved loan, or a disbursed one nothing was repaid on (the handler checks): its schedule goes and its payout is reversed.</summary>
    public bool CancelLoan()
    {
        if (Status is not (LoanStatus.Approved or LoanStatus.Active) || PrincipalRepaid != 0m || InterestRepaid != 0m)
        {
            throw new DomainException("microfinance.cancel_loan",
                $"{Name} is {Status}{(PrincipalRepaid + InterestRepaid > 0m ? " with repayments" : string.Empty)}: only an approved loan, or one paid out with no repayment, is cancelled.");
        }

        var wasPaidOut = Status == LoanStatus.Active;
        Cancel();
        Status = LoanStatus.Cancelled;
        return wasPaidOut;
    }
}

/// <summary>A member who stands surety for a loan, for the amount given (the whole loan when none).</summary>
public sealed class LoanGuarantor : Entity
{
    private LoanGuarantor()
    {
        MemberNumber = string.Empty;
        MemberName = string.Empty;
    }

    public Guid LoanId { get; private set; }
    public Guid MemberId { get; private set; }
    public string MemberNumber { get; private set; }
    public string MemberName { get; private set; }
    public decimal? Amount { get; private set; }

    public static LoanGuarantor For(Loan loan, Member member, decimal? amount)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(member);
        if (member.Id == loan.MemberId)
        {
            throw new DomainException("microfinance.own_guarantor", "A borrower cannot guarantee their own loan.");
        }

        if (member.CompanyId != loan.CompanyId)
        {
            throw new DomainException("microfinance.guarantor_company", "A guarantor is a member of the same institution.");
        }

        member.EnsureActive();
        if (amount is { } a && (a <= 0m || a > loan.Principal))
        {
            throw new DomainException("microfinance.guarantee", "A guarantee is above zero and no more than the loan.");
        }

        return new LoanGuarantor { LoanId = loan.Id, MemberId = member.Id, MemberNumber = member.Number, MemberName = member.FullName, Amount = amount };
    }

    /// <summary>The same guarantee, for the loan that is kept when a draft is edited.</summary>
    public static LoanGuarantor ForLoan(Guid loanId, LoanGuarantor checkedOne)
    {
        ArgumentNullException.ThrowIfNull(checkedOne);
        return new LoanGuarantor
        {
            LoanId = loanId, MemberId = checkedOne.MemberId, MemberNumber = checkedOne.MemberNumber, MemberName = checkedOne.MemberName, Amount = checkedOne.Amount,
        };
    }
}

/// <summary>One month's instalment of a disbursed loan: what is due and what has been paid against it; interest waived when the loan is paid off early.</summary>
public sealed class LoanInstallment : Entity
{
    private LoanInstallment()
    {
    }

    internal LoanInstallment(Guid loanId, int number, DateOnly dueOn, decimal principal, decimal interest)
    {
        LoanId = loanId;
        Number = number;
        DueOn = dueOn;
        Principal = principal;
        Interest = interest;
    }

    public Guid LoanId { get; private set; }
    public int Number { get; private set; }
    public DateOnly DueOn { get; private set; }
    public decimal Principal { get; private set; }
    public decimal Interest { get; private set; }
    public decimal PrincipalPaid { get; private set; }
    public decimal InterestPaid { get; private set; }
    public decimal InterestWaived { get; private set; }
    public decimal PenaltyPaid { get; private set; }

    public decimal PrincipalLeft => Principal - PrincipalPaid;
    public decimal InterestLeft => Interest - InterestPaid - InterestWaived;
    public decimal Left => PrincipalLeft + InterestLeft;
    public bool Settled => Left == 0m;

    internal void Pay(decimal principal, decimal interest, decimal waived, decimal penalty = 0m)
    {
        PrincipalPaid += principal;
        InterestPaid += interest;
        InterestWaived += waived;
        PenaltyPaid += penalty;
        if (PrincipalLeft < 0m || InterestLeft < 0m)
        {
            throw new DomainException("microfinance.overpaid", $"Instalment {Number} would be paid more than is due.");
        }
    }

    /// <summary>A reschedule leaves only what was paid on the instalment.</summary>
    internal void CutToPaid()
    {
        Principal = PrincipalPaid;
        Interest = InterestPaid + InterestWaived;
    }

    internal void AddInterest(decimal interest) => Interest += interest;
}

/// <summary>A product's penalty on late instalments: a rate a year on what is paid late, for each day past the grace days.</summary>
public sealed record PenaltyTerms(decimal Rate, int GraceDays)
{
    public static PenaltyTerms None { get; } = new(0m, 0);

    public int DaysLate(DateOnly dueOn, DateOnly paidOn) => Math.Max(0, paidOn.DayNumber - dueOn.DayNumber - GraceDays);

    /// <summary>The penalty on an amount paid <paramref name="paidOn"/> of an instalment due <paramref name="dueOn"/>.</summary>
    public decimal On(decimal amount, DateOnly dueOn, DateOnly paidOn) => Rate == 0m ? 0m : Text.Money(amount * Rate * DaysLate(dueOn, paidOn) / 365m);

    /// <summary>What one birr paid late costs with its penalty.</summary>
    public decimal Factor(DateOnly dueOn, DateOnly paidOn) => 1m + Rate * DaysLate(dueOn, paidOn) / 365m;
}

/// <param name="TakeOnAccountCode">The clearing account the outstanding balance is posted against.</param>
public sealed record LoanTakeOn(DateOnly DisbursedOn, decimal Principal, int TermMonths, decimal? AnnualRate, RepaymentFrequency? Frequency, DateOnly? FirstRepaymentOn,
    DateOnly TakenOnOn, string? OldNumber, string? Purpose, Guid? LoanOfficerId, string? LoanOfficerName, string TakeOnAccountCode);

public sealed record LoanReschedule(DateOnly On, int TermMonths, RepaymentFrequency? Frequency, decimal? AnnualRate, bool CapitaliseInterest, DateOnly? FirstRepaymentOn,
    string Reason, DateOnly? LastRepaymentOn);

/// <summary>The repayment schedule of a loan: monthly, fortnightly or weekly instalments from the first repayment date.</summary>
public static class LoanSchedule
{
    /// <summary>How many instalments a term of <paramref name="months"/> has: 26 a year fortnightly, 52 weekly.</summary>
    public static int Instalments(int months, RepaymentFrequency frequency) => frequency switch
    {
        RepaymentFrequency.Weekly => Math.Max(1, (int)Math.Round(months * 52m / 12m, MidpointRounding.AwayFromZero)),
        RepaymentFrequency.Fortnightly => Math.Max(1, (int)Math.Round(months * 26m / 12m, MidpointRounding.AwayFromZero)),
        _ => months,
    };

    public static int PeriodsPerYear(RepaymentFrequency frequency) => frequency switch
    {
        RepaymentFrequency.Weekly => 52,
        RepaymentFrequency.Fortnightly => 26,
        _ => 12,
    };

    /// <summary>The first instalment when none is given: a period after the payout.</summary>
    public static DateOnly DefaultFirst(DateOnly paidOut, RepaymentFrequency frequency) => frequency switch
    {
        RepaymentFrequency.Weekly => paidOut.AddDays(7),
        RepaymentFrequency.Fortnightly => paidOut.AddDays(14),
        _ => paidOut.AddMonths(1),
    };

    public static DateOnly DueOn(DateOnly firstDue, int index, RepaymentFrequency frequency) => frequency switch
    {
        RepaymentFrequency.Weekly => firstDue.AddDays(7 * index),
        RepaymentFrequency.Fortnightly => firstDue.AddDays(14 * index),
        _ => firstDue.AddMonths(index),
    };

    /// <param name="firstNumber">The number of the first instalment: 1, or the next one when a loan is rescheduled.</param>
    public static IReadOnlyList<LoanInstallment> Build(Guid loanId, decimal principal, decimal annualRate, int months, InterestMethod method, DateOnly firstDue,
        RepaymentFrequency frequency = RepaymentFrequency.Monthly, int firstNumber = 1)
    {
        if (principal <= 0m || months < 1)
        {
            throw new DomainException("microfinance.schedule", "A schedule needs an amount and a term.");
        }

        var count = Instalments(months, frequency);
        var periodic = annualRate / PeriodsPerYear(frequency);
        var rows = new List<LoanInstallment>(count);
        var balance = principal;
        if (method == InterestMethod.Flat)
        {
            // The same interest on the amount lent over the term, in equal parts: a year's rate for each year of the term.
            var interest = Text.Money(principal * annualRate * months / 12m / count);
            var part = Text.Money(principal / count);
            for (var k = 1; k <= count; k++)
            {
                var p = k == count ? balance : part;
                rows.Add(new LoanInstallment(loanId, firstNumber + k - 1, DueOn(firstDue, k - 1, frequency), p, interest));
                balance -= p;
            }

            return rows;
        }

        var payment = periodic == 0m ? Text.Money(principal / count) : Text.Money(principal * periodic / (1m - (decimal)Math.Pow(1d + (double)periodic, -count)));
        for (var k = 1; k <= count; k++)
        {
            var interest = Text.Money(balance * periodic);
            var p = k == count ? balance : Math.Min(balance, payment - interest);
            rows.Add(new LoanInstallment(loanId, firstNumber + k - 1, DueOn(firstDue, k - 1, frequency), p, interest));
            balance -= p;
        }

        return rows;
    }

    /// <summary>The penalty owed if everything late were paid on <paramref name="on"/>.</summary>
    public static decimal PenaltyDue(IReadOnlyList<LoanInstallment> schedule, DateOnly on, PenaltyTerms penalty)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(penalty);
        return schedule.Where(i => !i.Settled && i.DueOn < on).Sum(i => penalty.On(i.Left, i.DueOn, on));
    }

    /// <summary>
    /// Pays a loan off on <paramref name="on"/>: all the principal still owed, the interest of instalments due by then, the interest of the period
    /// running (the next instalment's), and the penalty on what is late; the interest of later periods is waived.
    /// </summary>
    public static decimal PayoffAmount(IReadOnlyList<LoanInstallment> schedule, DateOnly on, PenaltyTerms? penalty = null)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var current = schedule.Where(i => i.DueOn > on).OrderBy(i => i.Number).FirstOrDefault();
        return schedule.Sum(i => i.PrincipalLeft) + schedule.Where(i => i.DueOn <= on || i == current).Sum(i => i.InterestLeft)
            + PenaltyDue(schedule, on, penalty ?? PenaltyTerms.None);
    }

    /// <summary>
    /// Applies a payment to the schedule in order, oldest instalment first: for each, the penalty on what of it is paid late, then interest, then
    /// principal, so a member paying early settles the next instalment whole. A payment of the payoff amount closes the loan and waives the later periods'
    /// interest; more than that is refused.
    /// </summary>
    public static IReadOnlyList<RepaymentAllocation> Allocate(IReadOnlyList<LoanInstallment> schedule, decimal amount, DateOnly on, PenaltyTerms? penalty = null)
    {
        penalty ??= PenaltyTerms.None;
        ArgumentNullException.ThrowIfNull(schedule);
        if (amount <= 0m || Text.Money(amount) != amount)
        {
            throw new DomainException("microfinance.amount", "Give an amount above zero, in birr and cents.");
        }

        var payoff = PayoffAmount(schedule, on, penalty);
        if (amount > payoff)
        {
            throw new DomainException("microfinance.overpayment", $"Paying the loan off on {on:yyyy-MM-dd} takes {payoff:N2} birr; {amount:N2} is more.");
        }

        var paysOff = amount == payoff;
        var current = schedule.Where(i => i.DueOn > on).OrderBy(i => i.Number).FirstOrDefault();
        var left = amount;
        var allocations = new List<RepaymentAllocation>();
        foreach (var row in schedule.OrderBy(i => i.Number).Where(i => !i.Settled))
        {
            var waive = paysOff && current is not null && row.Number > current.Number ? row.InterestLeft : 0m;
            var owed = row.InterestLeft - waive + row.PrincipalLeft;
            var fine = 0m;
            if (penalty.DaysLate(row.DueOn, on) > 0 && penalty.Rate > 0m && owed > 0m)
            {
                var full = penalty.On(owed, row.DueOn, on);
                var paid = left >= owed + full ? owed : Math.Min(owed, Math.Round(left / penalty.Factor(row.DueOn, on), 2, MidpointRounding.ToZero));
                fine = paid == owed ? full : left - paid;
                left -= fine;
            }

            var interest = Math.Min(left, row.InterestLeft - waive);
            left -= interest;
            var principal = Math.Min(left, row.PrincipalLeft);
            left -= principal;
            if (interest + principal + waive + fine > 0m)
            {
                row.Pay(principal, interest, waive, fine);
                allocations.Add(new RepaymentAllocation(row.Number, principal, interest, waive, fine));
            }

            if (left == 0m && !paysOff)
            {
                break;
            }
        }

        return allocations;
    }

    /// <summary>Takes a cancelled repayment back off the instalments it paid.</summary>
    public static void Undo(IReadOnlyList<LoanInstallment> schedule, IEnumerable<RepaymentAllocation> allocations)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(allocations);
        foreach (var a in allocations)
        {
            var row = schedule.Single(i => i.Number == a.InstallmentNumber);
            row.Pay(-a.Principal, -a.Interest, -a.InterestWaived, -a.Penalty);
        }
    }

    /// <summary>How late the loan is on <paramref name="on"/>: days since the oldest instalment that fell due before then and is not paid, and what is overdue.</summary>
    public static (int Days, decimal PrincipalOverdue, decimal InterestOverdue) Arrears(IReadOnlyList<LoanInstallment> schedule, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var overdue = schedule.Where(i => i.DueOn < on && !i.Settled).ToList();
        return overdue.Count == 0 ? (0, 0m, 0m) : (on.DayNumber - overdue.Min(i => i.DueOn).DayNumber, overdue.Sum(i => i.PrincipalLeft), overdue.Sum(i => i.InterestLeft));
    }
}

/// <summary>
/// A loan as it stood at the end of a day, from its schedule and the repayments dated up to then: what was still owed, and how late it was. The portfolio
/// and the provision use it, so a month-end report run days later shows the month end.
/// </summary>
public sealed record LoanPosition(decimal Outstanding, int DaysInArrears, decimal PrincipalOverdue, decimal InterestOverdue)
{
    public static LoanPosition On(IReadOnlyList<LoanInstallment> schedule, IEnumerable<RepaymentAllocation> paidByThen, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(paidByThen);
        var paid = paidByThen.GroupBy(a => a.InstallmentNumber)
            .ToDictionary(g => g.Key, g => (Principal: g.Sum(a => a.Principal), Interest: g.Sum(a => a.Interest + a.InterestWaived)));
        decimal outstanding = 0m, principalOverdue = 0m, interestOverdue = 0m;
        DateOnly? oldest = null;
        foreach (var row in schedule.OrderBy(i => i.Number))
        {
            var (p, i) = paid.GetValueOrDefault(row.Number);
            var principalLeft = row.Principal - p;
            var interestLeft = row.Interest - i;
            outstanding += principalLeft;
            if (row.DueOn < on && principalLeft + interestLeft > 0m)
            {
                oldest ??= row.DueOn;
                principalOverdue += principalLeft;
                interestOverdue += interestLeft;
            }
        }

        return new LoanPosition(outstanding, oldest is { } d ? on.DayNumber - d.DayNumber : 0, principalOverdue, interestOverdue);
    }
}

/// <summary>What a repayment paid on one instalment, with the penalty for paying it late.</summary>
public sealed record RepaymentAllocation(int InstallmentNumber, decimal Principal, decimal Interest, decimal InterestWaived, decimal Penalty = 0m);

/// <summary>
/// Money paid on a loan at the counter or deducted from salary: allocated to the schedule (interest first, oldest instalment first) and posted as cash
/// against interest income and the loan. Saved and submitted in one step; only a loan's latest repayment can be cancelled, which undoes its allocation.
/// </summary>
public sealed class LoanRepayment : DocumentBase
{
    private readonly List<RepaymentAllocation> _allocations = [];

    private LoanRepayment()
    {
        LoanNumber = string.Empty;
        MemberName = string.Empty;
        CashAccountCode = string.Empty;
    }

    private LoanRepayment(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        LoanNumber = string.Empty;
        MemberName = string.Empty;
        CashAccountCode = string.Empty;
    }

    public override string DocumentType => "Loan Repayment";

    public Guid LoanId { get; private set; }
    public string LoanNumber { get; private set; }
    public string MemberName { get; private set; }
    public decimal Amount { get; private set; }
    public decimal Principal { get; private set; }
    public decimal Interest { get; private set; }
    public decimal Penalty { get; private set; }
    public string CashAccountCode { get; private set; }
    public string? Reference { get; private set; }

    /// <summary>A repayment the old system took, entered with a loan taken on: it has no journal of its own.</summary>
    public bool TakenOn { get; private set; }

    /// <summary>How many times the loan had been rescheduled when it was paid: a repayment before a reschedule stays.</summary>
    public int ScheduleVersion { get; private set; }

    public IReadOnlyList<RepaymentAllocation> Allocations => _allocations;

    /// <summary>The allocation, stored with the repayment so a cancellation can undo it exactly.</summary>
    public string AllocationText
    {
        get => string.Join(';', _allocations.Select(a => a.Penalty == 0m
            ? FormattableString.Invariant($"{a.InstallmentNumber}:{a.Principal}:{a.Interest}:{a.InterestWaived}")
            : FormattableString.Invariant($"{a.InstallmentNumber}:{a.Principal}:{a.Interest}:{a.InterestWaived}:{a.Penalty}")));
        private set
        {
            _allocations.Clear();
            foreach (var part in (value ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split(':');
                _allocations.Add(new RepaymentAllocation(int.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture),
                    decimal.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture),
                    decimal.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture),
                    f.Length > 4 ? decimal.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture) : 0m));
            }
        }
    }

    public static LoanRepayment Make(Loan loan, IReadOnlyList<LoanInstallment> schedule, DateOnly on, decimal amount, string? cashAccountCode, string? reference)
    {
        ArgumentNullException.ThrowIfNull(loan);
        loan.EnsureActive();
        if (on < loan.DisbursedOn)
        {
            throw new DomainException("microfinance.repaid_before", $"{loan.Name} was paid out on {loan.DisbursedOn:yyyy-MM-dd}.");
        }

        var repayment = new LoanRepayment(loan.CompanyId, on)
        {
            LoanId = loan.Id, LoanNumber = loan.Name!, MemberName = loan.MemberName, Amount = amount,
            CashAccountCode = Text.Optional(cashAccountCode, 20) ?? MicrofinanceAccounts.CashOnHand, Reference = Text.Optional(reference, 60),
        };
        if (repayment.CashAccountCode == loan.PortfolioAccountCode)
        {
            throw new DomainException("microfinance.accounts", "A repayment comes into a cash or bank account.");
        }

        repayment._allocations.AddRange(LoanSchedule.Allocate(schedule, amount, on, loan.Penalties));
        repayment.Principal = repayment._allocations.Sum(a => a.Principal);
        repayment.Interest = repayment._allocations.Sum(a => a.Interest);
        repayment.Penalty = repayment._allocations.Sum(a => a.Penalty);
        repayment.ScheduleVersion = loan.Reschedules;
        repayment.Submit();
        return repayment;
    }

    /// <summary>A repayment of a loan taken on, as the old system took it: applied to the schedule without a penalty, and without a journal.</summary>
    public static LoanRepayment History(Loan loan, IReadOnlyList<LoanInstallment> schedule, DateOnly on, decimal amount, string? reference)
    {
        ArgumentNullException.ThrowIfNull(loan);
        if (!loan.TakenOn || on < loan.DisbursedOn || on > loan.TakenOnOn)
        {
            throw new DomainException("microfinance.history", $"A past repayment of {loan.Name} falls between its payout and the take-on date.");
        }

        var repayment = new LoanRepayment(loan.CompanyId, on)
        {
            LoanId = loan.Id, LoanNumber = loan.Name!, MemberName = loan.MemberName, Amount = amount, CashAccountCode = loan.DisbursedFromAccountCode!,
            Reference = Text.Optional(reference, 60) ?? "Old system", TakenOn = true,
        };
        repayment._allocations.AddRange(LoanSchedule.Allocate(schedule, amount, on));
        repayment.Principal = repayment._allocations.Sum(a => a.Principal);
        repayment.Interest = repayment._allocations.Sum(a => a.Interest);
        repayment.Submit();
        return repayment;
    }

    public IReadOnlyList<JournalLine> JournalLines(Loan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);
        var lines = new List<JournalLine> { new(CashAccountCode, Amount, 0m, loan.BranchId) };
        if (Interest > 0m)
        {
            lines.Add(new JournalLine(loan.InterestIncomeAccountCode, 0m, Interest, loan.BranchId));
        }

        if (Penalty > 0m)
        {
            lines.Add(new JournalLine(loan.PenaltyIncomeAccountCode, 0m, Penalty, loan.BranchId));
        }

        if (Principal > 0m)
        {
            lines.Add(new JournalLine(loan.PortfolioAccountCode, 0m, Principal, loan.BranchId));
        }

        return lines;
    }
}

/// <summary>
/// Money collected on a loan after it was written off: cash against recovery income (the loan is no longer on the books). Saved and submitted in one step;
/// only a loan's latest recovery can be cancelled.
/// </summary>
public sealed class LoanRecovery : DocumentBase
{
    private LoanRecovery()
    {
        LoanNumber = string.Empty;
        MemberName = string.Empty;
        CashAccountCode = string.Empty;
        IncomeAccountCode = string.Empty;
    }

    private LoanRecovery(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        LoanNumber = string.Empty;
        MemberName = string.Empty;
        CashAccountCode = string.Empty;
        IncomeAccountCode = string.Empty;
    }

    public override string DocumentType => "Loan Recovery";

    public Guid LoanId { get; private set; }
    public string LoanNumber { get; private set; }
    public string MemberName { get; private set; }
    public decimal Amount { get; private set; }
    public string CashAccountCode { get; private set; }
    public string IncomeAccountCode { get; private set; }
    public string? Reference { get; private set; }

    public static LoanRecovery Make(Loan loan, DateOnly on, decimal amount, string? cashAccountCode, string incomeAccountCode, string? reference)
    {
        ArgumentNullException.ThrowIfNull(loan);
        loan.Recovered(amount, on);
        var recovery = new LoanRecovery(loan.CompanyId, on)
        {
            LoanId = loan.Id, LoanNumber = loan.Name!, MemberName = loan.MemberName, Amount = amount,
            CashAccountCode = Text.Optional(cashAccountCode, 20) ?? MicrofinanceAccounts.CashOnHand, IncomeAccountCode = Text.Required(incomeAccountCode, 20, "the recovery income account"),
            Reference = Text.Optional(reference, 60),
        };
        if (recovery.CashAccountCode == recovery.IncomeAccountCode || recovery.CashAccountCode == loan.PortfolioAccountCode)
        {
            throw new DomainException("microfinance.accounts", "A recovery comes into a cash or bank account.");
        }

        recovery.Submit();
        return recovery;
    }

    public IReadOnlyList<JournalLine> JournalLines(Loan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);
        return [new(CashAccountCode, Amount, 0m, loan.BranchId), new(IncomeAccountCode, 0m, Amount, loan.BranchId)];
    }
}

/// <summary>
/// The provision for loan losses brought to what the loans' classes require on a date: the difference from what is booked (earlier runs less write-offs)
/// is posted as an expense, or released. Only the latest run can be cancelled.
/// </summary>
public sealed class ProvisionRun : DocumentBase
{
    private ProvisionRun()
    {
    }

    private ProvisionRun(Guid companyId, DateOnly on)
        : base(companyId, on)
    {
    }

    public override string DocumentType => "Loan Loss Provision";

    public decimal Portfolio { get; private set; }
    public decimal Required { get; private set; }
    public decimal BookedBefore { get; private set; }
    public decimal Adjustment => Required - BookedBefore;

    public static ProvisionRun Create(Guid companyId, DateOnly on, decimal portfolio, decimal required, decimal bookedBefore)
    {
        if (required == bookedBefore)
        {
            throw new DomainException("microfinance.provision_unchanged", $"The provision booked, {bookedBefore:N2} birr, is already what the loans require.");
        }

        var run = new ProvisionRun(companyId, on) { Portfolio = portfolio, Required = required, BookedBefore = bookedBefore };
        run.Submit();
        return run;
    }

    public IReadOnlyList<JournalLine> JournalLines(MicrofinanceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var amount = Math.Abs(Adjustment);
        return Adjustment > 0m
            ? [new(settings.ProvisionExpenseAccountCode, amount, 0m, null), new(settings.ProvisionAccountCode, 0m, amount, null)]
            : [new(settings.ProvisionAccountCode, amount, 0m, null), new(settings.ProvisionExpenseAccountCode, 0m, amount, null)];
    }
}
