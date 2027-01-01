using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Tests;

/// <summary>The arithmetic of an appraisal and the rules of the decision, without a database.</summary>
public class LoanAppraisalRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly DateOnly Joined = new(2025, 7, 8);

    private static Member Member() =>
        Domain.Member.Create(Company, "MBR-00001", new MemberDetails("Almaz", "Bekele", "Tesfaye", "Female", new DateOnly(1990, 1, 1), "0911000000", null, "Adama",
            Guid.NewGuid(), "Adama branch", Joined, null, null, null));

    private static LoanProduct Product(InterestMethod method, decimal? dsr = 0.40m, RepaymentFrequency frequency = RepaymentFrequency.Monthly) =>
        LoanProduct.Create(Company, "GEN", new LoanProductTerms("General loan", 0.18m, method, 1_000m, 500_000m, 36, 0.02m, 0.25m, 0, null, null, null,
            Frequency: frequency, MaxDebtServiceRatio: dsr));

    private static Loan Apply(LoanProduct product, decimal amount, int months, string by = "officer")
    {
        var loan = Loan.Apply(Member(), product, Joined.AddMonths(6), amount, months, null, "Shop stock", null, null);
        loan.AssignName("LN-2019-00001");
        loan.CreatedBy = by;
        return loan;
    }

    [Theory]
    [InlineData(InterestMethod.DecliningBalance, RepaymentFrequency.Monthly)]
    [InlineData(InterestMethod.Flat, RepaymentFrequency.Monthly)]
    [InlineData(InterestMethod.DecliningBalance, RepaymentFrequency.Weekly)]
    public void The_most_that_may_be_lent_is_what_the_affordable_instalment_repays(InterestMethod method, RepaymentFrequency frequency)
    {
        var product = Product(method, frequency: frequency);
        var loan = Apply(product, 100_000m, 24);
        var f = LoanAppraisal.Work(loan, product, 20_000m, 2_000m, 1_000m, 200_000m, 100_000m);
        Assert.Equal(5_000m, f.AffordableInstalment); // 40% of 20,000 less 2,000 of rent and 1,000 of another loan
        Assert.Equal(800_000m, f.MaxBySavings);       // a quarter of the loan in savings
        Assert.Equal(f.MaxByAffordability, f.MaxEligible);

        // Lent that much, the instalment is the affordable one, to the birr.
        var monthly = LoanAppraisal.Monthly(LoanAppraisal.FirstInstalment(loan, f.MaxEligible), loan.Frequency);
        Assert.InRange(monthly, 4_995m, 5_000.5m);
    }

    [Fact]
    public void Without_a_limit_on_the_ratio_only_savings_and_the_product_limit_the_amount()
    {
        var product = Product(InterestMethod.DecliningBalance, dsr: null);
        var loan = Apply(product, 100_000m, 12);
        var f = LoanAppraisal.Work(loan, product, 10_000m, 0m, 0m, 20_000m, 100_000m);
        Assert.Equal((null, null, 80_000m, 80_000m), (f.AffordableInstalment, f.MaxByAffordability, f.MaxBySavings, f.MaxEligible));
        Assert.True(f.DebtServiceRatio > 0.9m, "the ratio is still shown");
    }

    [Fact]
    public void The_decision_keeps_to_the_rules()
    {
        var product = Product(InterestMethod.DecliningBalance);
        var rules = new LoanApprovalRules(RequireAppraisal: true, AllowSelfApproval: false, CommitteeThreshold: 50_000m, RequireSignedAgreement: true);
        var loan = Apply(product, 60_000m, 24);
        Assert.Equal("microfinance.appraise_first", Assert.Throws<DomainException>(() => loan.Decide(rules, product, "manager", null, null, null)).Code);

        var f = LoanAppraisal.Work(loan, product, 30_000m, 0m, 0m, 100_000m, 60_000m);
        loan.Appraise(f, product, 55_000m, "Payslip seen", "appraiser", Joined.AddMonths(6));
        Assert.Equal((LoanStatus.Appraised, 55_000m), (loan.Status, loan.RecommendedAmount));
        Assert.Equal("microfinance.self_approval", Assert.Throws<DomainException>(() => loan.Decide(rules, product, "officer", null, null, null)).Code);
        Assert.Equal("microfinance.self_approval", Assert.Throws<DomainException>(() => loan.Decide(rules, product, "APPRAISER", null, null, null)).Code);
        Assert.Equal("microfinance.approved_amount", Assert.Throws<DomainException>(() => loan.Decide(rules, product, "manager", 56_000m, null, null)).Code);
        Assert.Equal("microfinance.committee", Assert.Throws<DomainException>(() => loan.Decide(rules, product, "manager", null, null, null)).Code);

        loan.Decide(rules, product, "manager", 45_000m, 0.16m, null); // under the threshold: no resolution needed
        loan.Approve("manager", Joined.AddMonths(6));
        Assert.Equal((45_000m, 900m, 0.16m, 60_000m), (loan.Principal, loan.ServiceFee, loan.AnnualRate, loan.RequestedAmount));
        Assert.Equal("microfinance.agreement_missing", Assert.Throws<DomainException>(() => loan.Disburse(Joined.AddMonths(6), null, null, agreementRequired: true)).Code);
        loan.AgreementSigned(Joined.AddMonths(6).AddDays(1), "AGR-7", "officer", Joined.AddMonths(7));
        Assert.Equal("microfinance.disbursed", Assert.Throws<DomainException>(() => loan.Disburse(Joined.AddMonths(6), null, null, agreementRequired: true)).Code);
        loan.Disburse(Joined.AddMonths(6).AddDays(1), null, null, agreementRequired: true);
        Assert.Equal(LoanStatus.Active, loan.Status);
    }

    [Fact]
    public void A_rejected_application_is_closed_with_its_reason()
    {
        var loan = Apply(Product(InterestMethod.Flat), 10_000m, 12);
        Assert.Throws<DomainException>(() => loan.Reject("", "manager", Joined.AddMonths(6)));
        loan.Reject("Too little savings", "manager", Joined.AddMonths(6));
        Assert.Equal((LoanStatus.Rejected, DocStatus.Cancelled, "Too little savings"), (loan.Status, loan.DocStatus, loan.RejectionReason));
        Assert.Equal("microfinance.decided", Assert.Throws<DomainException>(() => loan.Reject("again", "manager", Joined.AddMonths(6))).Code);
    }

    [Fact]
    public void A_committee_threshold_is_an_amount_above_zero()
    {
        Assert.Throws<DomainException>(() => new LoanApprovalRules(true, false, 0m, true).Validate());
        Assert.Throws<DomainException>(() => new LoanApprovalRules(true, false, 10.001m, true).Validate());
        new LoanApprovalRules(true, false, null, true).Validate();
    }
}
