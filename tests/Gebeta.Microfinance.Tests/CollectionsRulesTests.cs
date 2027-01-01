using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Tests;

/// <summary>A follow-up's rules and its promise to pay, without a database.</summary>
public class CollectionsRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly DateOnly Paid = new(2026, 9, 1);
    private static readonly DateOnly Today = new(2026, 12, 29);

    private static Loan Loan()
    {
        var member = Member.Create(Company, "MBR-00001", new MemberDetails("Almaz", "Bekele", null, "Female", new DateOnly(1990, 1, 1), "0911000000", "FAN-1", "Hawassa",
            Guid.NewGuid(), "Hawassa", new DateOnly(2025, 1, 1), null, null, null));
        var product = LoanProduct.Create(Company, "TRD", new LoanProductTerms("Trader", 0.12m, InterestMethod.Flat, 1_000m, null, 12, 0m, 0m, 0, null, null, null));
        var loan = Domain.Loan.Apply(member, product, Paid, 12_000m, 12, null, "Stock", null, null);
        loan.AssignName("LN-2019-00001");
        loan.Approve(null);
        loan.Disburse(Paid, null, null);
        return loan;
    }

    private static FollowUpDetails Promise(DateOnly on, decimal amount, DateOnly by) => new(on, FollowUpKind.Visit, FollowUpOutcome.PromisedToPay, null, null, amount, by, null);

    [Fact]
    public void A_promise_is_kept_by_payments_from_its_day_to_the_day_promised_and_broken_once_that_day_is_gone()
    {
        var f = LoanFollowUp.Record(Loan(), Promise(Today.AddDays(-10), 1_000m, Today.AddDays(-3)), 40, 2_240m, Today);
        Assert.Equal(PromiseStatus.Broken, f.Promise([], Today));
        Assert.Equal(PromiseStatus.Broken, f.Promise([(Today.AddDays(-11), 1_000m), (Today.AddDays(-2), 1_000m)], Today)); // before the promise, after its day
        Assert.Equal(PromiseStatus.Broken, f.Promise([(Today.AddDays(-5), 600m)], Today));
        Assert.Equal(PromiseStatus.Kept, f.Promise([(Today.AddDays(-5), 600m), (Today.AddDays(-3), 400m)], Today));
        Assert.Equal(PromiseStatus.Pending, f.Promise([(Today.AddDays(-5), 600m)], Today.AddDays(-3)));
        Assert.Null(LoanFollowUp.Record(Loan(), new(Today, FollowUpKind.Call, FollowUpOutcome.Reached, null, null, null, null, null), 0, 0m, Today).Promise([], Today));
    }

    [Fact]
    public void A_follow_up_keeps_to_its_rules()
    {
        var loan = Loan();
        DomainException Refused(FollowUpDetails d) => Assert.Throws<DomainException>(() => LoanFollowUp.Record(loan, d, 0, 0m, Today));
        Assert.Equal("microfinance.follow_up_date", Refused(new(Paid.AddDays(-1), FollowUpKind.Call, FollowUpOutcome.Reached, null, null, null, null, null)).Code);
        Assert.Equal("microfinance.promise_amount", Refused(Promise(Today, 0m, Today)).Code);
        Assert.Equal("microfinance.promise_date", Refused(Promise(Today, 100m, Today.AddDays(-1))).Code);
        Assert.Equal("microfinance.promise", Refused(new(Today, FollowUpKind.Call, FollowUpOutcome.Reached, null, null, 100m, null, null)).Code);
        Assert.Equal("microfinance.next_action", Refused(new(Today, FollowUpKind.Call, FollowUpOutcome.Reached, null, null, null, null, Today.AddDays(-1))).Code);
        Assert.Equal("microfinance.follow_up_notes", Refused(new(Today, FollowUpKind.Call, FollowUpOutcome.Disputed, null, " ", null, null, null)).Code);
        var f = LoanFollowUp.Record(loan, new(Today, FollowUpKind.Employer, FollowUpOutcome.Reached, "Payroll office", "Deduction from the Tir salary", null, null,
            Today.AddDays(30)), 12, 1_120m, Today);
        Assert.Equal((12, 1_120m, loan.Id), (f.DaysLateThen, f.OverdueThen, ((IAudited)f).HistoryOwnerId));
    }
}
