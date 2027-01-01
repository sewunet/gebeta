using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Tests;

public class MicrofinanceRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly DateOnly Joined = new(2025, 7, 8);

    private static Member Member(string number, string name = "Almaz") =>
        Domain.Member.Create(Company, number, new MemberDetails(name, "Bekele", "Tesfaye", "Female", new DateOnly(1990, 1, 1), "0911000000", null, "Adama, kebele 04",
            Branch, "Adama branch", Joined, null, null, null));

    private static LoanProduct Product(InterestMethod method = InterestMethod.DecliningBalance, decimal savings = 0.25m, int guarantors = 2) =>
        LoanProduct.Create(Company, "GEN", new LoanProductTerms("General loan", 0.18m, method, 1_000m, 500_000m, 36, 0.02m, savings, guarantors, null, null, null));

    private static SavingsProduct Savings(SavingsKind kind, decimal minimum = 0m) =>
        SavingsProduct.Create(Company, kind == SavingsKind.Compulsory ? "CMP" : "VOL", new SavingsProductTerms("Savings", kind, 0.07m, minimum, null, null, null, null));

    [Fact]
    public void A_declining_balance_loan_has_equal_instalments_that_repay_it_exactly()
    {
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 100_000m, 0.18m, 12, InterestMethod.DecliningBalance, new DateOnly(2026, 8, 8));

        Assert.Equal(12, schedule.Count);
        Assert.Equal(100_000m, schedule.Sum(i => i.Principal));
        Assert.Equal(1_500m, schedule[0].Interest); // 1.5% of 100,000 in the first month
        Assert.Equal(9_168m, schedule[0].Principal + schedule[0].Interest);
        Assert.All(schedule.Take(11), i => Assert.Equal(9_168m, i.Principal + i.Interest));
        Assert.InRange(schedule[11].Principal + schedule[11].Interest, 9_160m, 9_175m);
        Assert.Equal(new DateOnly(2027, 7, 8), schedule[11].DueOn);
        Assert.True(schedule.Zip(schedule.Skip(1)).All(p => p.Second.Interest < p.First.Interest), "interest falls as the balance does");
    }

    [Fact]
    public void A_flat_loan_charges_the_same_interest_every_month()
    {
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 60_000m, 0.12m, 12, InterestMethod.Flat, new DateOnly(2026, 8, 8));

        Assert.All(schedule, i => Assert.Equal((5_000m, 600m), (i.Principal, i.Interest)));
        Assert.Equal(7_200m, schedule.Sum(i => i.Interest));
    }

    [Fact]
    public void A_payment_settles_interest_before_principal_and_a_member_paying_early_settles_the_next_instalment()
    {
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 60_000m, 0.12m, 12, InterestMethod.Flat, new DateOnly(2026, 8, 8));

        var part = LoanSchedule.Allocate(schedule, 400m, new DateOnly(2026, 8, 8));
        Assert.Equal([new RepaymentAllocation(1, 0m, 400m, 0m)], part);

        var early = LoanSchedule.Allocate(schedule, 5_200m + 5_600m, new DateOnly(2026, 9, 1)); // the rest of the first and all of the second, a week early
        Assert.Equal([new RepaymentAllocation(1, 5_000m, 200m, 0m), new RepaymentAllocation(2, 5_000m, 600m, 0m)], early);
        Assert.True(schedule[0].Settled && schedule[1].Settled && !schedule[2].Settled);
    }

    [Fact]
    public void Paying_a_loan_off_waives_the_interest_of_later_months_and_more_than_that_is_refused()
    {
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 60_000m, 0.12m, 12, InterestMethod.Flat, new DateOnly(2026, 8, 8));
        LoanSchedule.Allocate(schedule, 5_600m, new DateOnly(2026, 8, 8));

        var on = new DateOnly(2026, 8, 20);
        var payoff = LoanSchedule.PayoffAmount(schedule, on);
        Assert.Equal(55_000m + 600m, payoff); // the principal left and the month running's interest

        Assert.Throws<DomainException>(() => LoanSchedule.Allocate(schedule, payoff + 0.01m, on));
        var paid = LoanSchedule.Allocate(schedule, payoff, on);
        Assert.Equal(55_000m, paid.Sum(a => a.Principal));
        Assert.Equal(600m, paid.Sum(a => a.Interest));
        Assert.Equal(600m * 10, paid.Sum(a => a.InterestWaived));
        Assert.All(schedule, i => Assert.True(i.Settled));

        LoanSchedule.Undo(schedule, paid);
        Assert.Equal(55_000m, schedule.Sum(i => i.PrincipalLeft));
        Assert.Equal(6_600m, schedule.Sum(i => i.InterestLeft));
    }

    [Fact]
    public void Arrears_count_from_the_oldest_unpaid_instalment_and_a_past_date_ignores_later_repayments()
    {
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 60_000m, 0.12m, 12, InterestMethod.Flat, new DateOnly(2026, 8, 8));
        var monthEnd = new DateOnly(2026, 10, 10);
        Assert.Equal((63, 15_000m, 1_800m), LoanSchedule.Arrears(schedule, monthEnd)); // the instalments of 8 August, September and October unpaid

        var late = LoanSchedule.Allocate(schedule, 16_800m, new DateOnly(2026, 10, 20));
        Assert.Equal(0, LoanSchedule.Arrears(schedule, new DateOnly(2026, 10, 20)).Days);

        var then = LoanPosition.On(schedule, [], monthEnd);
        Assert.Equal((60_000m, 63, 15_000m, 1_800m), (then.Outstanding, then.DaysInArrears, then.PrincipalOverdue, then.InterestOverdue));
        var after = LoanPosition.On(schedule, late, new DateOnly(2026, 10, 20));
        Assert.Equal((45_000m, 0), (after.Outstanding, after.DaysInArrears));
    }

    [Fact]
    public void Savings_interest_counts_each_days_balance_and_withholds_five_percent()
    {
        var from = new DateOnly(2026, 9, 11);
        var to = new DateOnly(2026, 10, 10); // 30 days
        var moves = new[] { (new DateOnly(2026, 8, 1), 10_000m), (new DateOnly(2026, 9, 26), 7_300m) };

        var (average, gross, tax) = SavingsInterest.For(moves, from, to, 0.07m, SavingsProduct.DefaultInterestTax);

        // 10,000 for 15 days and 17,300 for 15 days at 7% over 365
        Assert.Equal(Math.Round((10_000m * 15 + 17_300m * 15) * 0.07m / 365m, 2), gross);
        Assert.Equal(13_650m, average);
        Assert.Equal(Math.Round(gross * 0.05m, 2), tax);
    }

    [Fact]
    public void Compulsory_savings_are_paid_back_only_on_closing_and_voluntary_ones_keep_the_minimum()
    {
        var member = Member("MBR-00001");
        var compulsory = Savings(SavingsKind.Compulsory);
        var account = SavingsAccount.Open("SAV-1", member, compulsory, Joined);
        var deposit = SavingsTransaction.Counter(account, compulsory, SavingsTransactionKind.Deposit, Joined.AddDays(1), 2_000m, null, "R-1");
        deposit.Submit();
        account.Apply(deposit);

        Assert.Throws<DomainException>(() => SavingsTransaction.Counter(account, compulsory, SavingsTransactionKind.Withdrawal, Joined.AddDays(2), 500m, null, null));
        Assert.Throws<DomainException>(() => SavingsTransaction.Counter(account, compulsory, SavingsTransactionKind.Withdrawal, Joined.AddDays(2), 1_000m, null, null, closes: true));
        Assert.Equal(SavingsTransactionKind.Withdrawal, SavingsTransaction.Counter(account, compulsory, SavingsTransactionKind.Withdrawal, Joined.AddDays(2), 2_000m, null, null, closes: true).Kind);

        var voluntary = Savings(SavingsKind.Voluntary, minimum: 50m);
        var own = SavingsAccount.Open("SAV-2", member, voluntary, Joined);
        var put = SavingsTransaction.Counter(own, voluntary, SavingsTransactionKind.Deposit, Joined.AddDays(1), 1_000m, null, null);
        put.Submit();
        own.Apply(put);
        Assert.Throws<DomainException>(() => SavingsTransaction.Counter(own, voluntary, SavingsTransactionKind.Withdrawal, Joined.AddDays(2), 960m, null, null));
        Assert.Equal(950m, SavingsTransaction.Counter(own, voluntary, SavingsTransactionKind.Withdrawal, Joined.AddDays(2), 950m, null, null).Amount);

        own.InterestPosted(Joined.AddDays(30));
        Assert.Throws<DomainException>(() => SavingsTransaction.Counter(own, voluntary, SavingsTransactionKind.Deposit, Joined.AddDays(30), 10m, null, null));
    }

    [Fact]
    public void A_loan_is_approved_only_with_enough_compulsory_savings_and_guarantors_and_never_guaranteed_by_its_borrower()
    {
        var borrower = Member("MBR-00001");
        var g1 = Member("MBR-00002", "Hana");
        var g2 = Member("MBR-00003", "Tsehay");
        var product = Product();
        var loan = Loan.Apply(borrower, product, Joined.AddMonths(6), 40_000m, 12, null, "Shop stock", null, null);
        Assert.Equal(800m, loan.ServiceFee);

        Assert.Throws<DomainException>(() => LoanGuarantor.For(loan, borrower, null));
        var guarantors = new[] { LoanGuarantor.For(loan, g1, null), LoanGuarantor.For(loan, g2, 20_000m) };
        var low = Assert.Throws<DomainException>(() => loan.CheckForApproval(product, 9_999m, guarantors, [g1, g2]));
        Assert.Contains("10,000.00", low.Message, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => loan.CheckForApproval(product, 10_000m, guarantors.Take(1).ToList(), [g1]));

        loan.CheckForApproval(product, 10_000m, guarantors, [g1, g2]);
        loan.AssignName("LN-2019-00001");
        loan.Approve("credit.committee");
        var schedule = loan.Disburse(Joined.AddMonths(6).AddDays(3), "1121", null);
        Assert.Equal(LoanStatus.Active, loan.Status);
        Assert.Equal(12, schedule.Count);
        Assert.Equal([("1600", 40_000m, 0m), ("1121", 0m, 39_200m), ("4330", 0m, 800m)], loan.DisbursementLines().Select(l => (l.AccountCode, l.Debit, l.Credit)));
    }

    [Fact]
    public void A_repayment_posts_cash_against_interest_and_principal_and_the_last_one_closes_the_loan()
    {
        var loan = Loan.Apply(Member("MBR-00001"), Product(InterestMethod.Flat, 0m, 0), Joined.AddMonths(1), 12_000m, 2, null, "Seed and fertiliser", null, null);
        loan.AssignName("LN-2019-00002");
        loan.Approve(null);
        var schedule = loan.Disburse(Joined.AddMonths(1), null, null);

        var first = LoanRepayment.Make(loan, schedule, Joined.AddMonths(2), 6_180m, null, "R-11");
        loan.Repaid(first);
        Assert.Equal([("1110", 6_180m, 0m), ("4320", 0m, 180m), ("1600", 0m, 6_000m)], first.JournalLines(loan).Select(l => (l.AccountCode, l.Debit, l.Credit)));
        Assert.Equal(LoanStatus.Active, loan.Status);

        var last = LoanRepayment.Make(loan, schedule, Joined.AddMonths(3), 6_180m, null, "R-12");
        loan.Repaid(last);
        Assert.Equal((LoanStatus.Closed, 0m), (loan.Status, loan.Outstanding));
        Assert.Equal("2:6000:180.00:0", last.AllocationText);
    }

    [Fact]
    public void Loans_are_classed_by_days_in_arrears_and_the_provision_posts_only_the_difference()
    {
        var settings = MicrofinanceSettings.Defaults(Company);
        Assert.Equal([LoanClass.Pass, LoanClass.SpecialMention, LoanClass.Substandard, LoanClass.Doubtful, LoanClass.Loss],
            new[] { 29, 30, 90, 180, 360 }.Select(settings.Classify));
        Assert.Throws<DomainException>(() => settings.Update(30, 20, 180, 360, 0.01m, 0.03m, 0.2m, 0.5m, 1m, null, null));
        Assert.Throws<DomainException>(() => settings.Update(30, 90, 180, 360, 0.05m, 0.03m, 0.2m, 0.5m, 1m, null, null));

        var raise = ProvisionRun.Create(Company, new DateOnly(2026, 10, 10), 1_000_000m, 25_000m, 10_000m);
        Assert.Equal([("6850", 15_000m, 0m), ("1650", 0m, 15_000m)], raise.JournalLines(settings).Select(l => (l.AccountCode, l.Debit, l.Credit)));
        var release = ProvisionRun.Create(Company, new DateOnly(2026, 11, 9), 1_000_000m, 8_000m, 25_000m);
        Assert.Equal([("1650", 17_000m, 0m), ("6850", 0m, 17_000m)], release.JournalLines(settings).Select(l => (l.AccountCode, l.Debit, l.Credit)));
        Assert.Throws<DomainException>(() => ProvisionRun.Create(Company, new DateOnly(2026, 12, 9), 1m, 8_000m, 8_000m));
    }

    [Fact]
    public void A_member_must_be_an_adult_with_a_branch()
    {
        Assert.Throws<DomainException>(() => Domain.Member.Create(Company, "MBR-9", new MemberDetails("Abel", "Girma", null, "Male", new DateOnly(2010, 1, 1), null, null, null,
            Branch, "Adama branch", Joined, null, null, null)));
        Assert.Throws<DomainException>(() => Domain.Member.Create(Company, "MBR-9", new MemberDetails("Abel", "Girma", null, "Male", null, null, null, null,
            Guid.Empty, "?", Joined, null, null, null)));
        Assert.Equal("Almaz Bekele Tesfaye", Member("MBR-1").FullName);
    }
}
