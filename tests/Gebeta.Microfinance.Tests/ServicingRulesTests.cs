using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Tests;

/// <summary>Weekly and fortnightly loans, penalties, rescheduling, recoveries, take-on, fixed-term savings, shares and dividends, and reminders.</summary>
public class ServicingRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly DateOnly Joined = new(2025, 7, 8);

    private static Member Member(string phone = "0911000000") =>
        Domain.Member.Create(Company, "MBR-00001", new MemberDetails("Almaz", "Bekele", "Tesfaye", "Female", new DateOnly(1990, 1, 1), phone, null, "Adama, kebele 04",
            Branch, "Adama branch", Joined, null, null, null));

    private static LoanProduct Flat(decimal penaltyRate = 0m, int grace = 0) =>
        LoanProduct.Create(Company, "GRP", new LoanProductTerms("Group loan", 0.12m, InterestMethod.Flat, 1_000m, 500_000m, 36, 0m, 0m, 0, null, null, null, true,
            RepaymentFrequency.Monthly, penaltyRate, grace));

    /// <summary>60,000 birr at 12% flat for 12 months, paid out on 8 July 2026: 5,000 + 600 a month from 8 August.</summary>
    private static (Loan Loan, IReadOnlyList<LoanInstallment> Schedule) PaidOut(decimal penaltyRate = 0m, int grace = 0)
    {
        var loan = Loan.Apply(Member(), Flat(penaltyRate, grace), new DateOnly(2026, 7, 1), 60_000m, 12, null, "Shop stock", null, null);
        loan.AssignName("LN-2018-00001");
        loan.Approve("committee");
        return (loan, loan.Disburse(new DateOnly(2026, 7, 8), null, new DateOnly(2026, 8, 8)));
    }

    [Fact]
    public void A_weekly_loan_has_52_instalments_a_year_a_week_apart_with_the_same_flat_interest_over_the_term()
    {
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 13_000m, 0.26m, 3, InterestMethod.Flat, new DateOnly(2026, 8, 3), RepaymentFrequency.Weekly);

        Assert.Equal(13, schedule.Count);
        Assert.All(schedule, i => Assert.Equal((1_000m, 65m), (i.Principal, i.Interest)));
        Assert.Equal(845m, schedule.Sum(i => i.Interest)); // 26% a year for a quarter of a year
        Assert.Equal(new DateOnly(2026, 8, 10), schedule[1].DueOn);
        Assert.Equal(new DateOnly(2026, 10, 26), schedule[12].DueOn);
    }

    [Fact]
    public void A_fortnightly_declining_loan_charges_a_26th_of_the_year_s_rate_each_fortnight()
    {
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 52_000m, 0.13m, 12, InterestMethod.DecliningBalance, new DateOnly(2026, 8, 3), RepaymentFrequency.Fortnightly);

        Assert.Equal(26, schedule.Count);
        Assert.Equal(52_000m, schedule.Sum(i => i.Principal));
        Assert.Equal(260m, schedule[0].Interest);
        Assert.Equal(new DateOnly(2026, 8, 17), schedule[1].DueOn);
        Assert.Equal(LoanSchedule.DefaultFirst(new DateOnly(2026, 8, 3), RepaymentFrequency.Fortnightly), new DateOnly(2026, 8, 17));
    }

    [Fact]
    public void A_late_payment_pays_the_penalty_on_what_it_pays_late_first_and_none_within_the_grace_days()
    {
        var penalty = new PenaltyTerms(0.365m, 3); // a thousandth a day
        var schedule = LoanSchedule.Build(Guid.NewGuid(), 60_000m, 0.12m, 12, InterestMethod.Flat, new DateOnly(2026, 8, 8));
        var tenDaysLate = new DateOnly(2026, 8, 18);

        Assert.Equal(39.20m, LoanSchedule.PenaltyDue(schedule, tenDaysLate, penalty)); // 5,600 for 7 days after the grace
        Assert.Equal(60_000m + 600m + 600m + 39.20m, LoanSchedule.PayoffAmount(schedule, tenDaysLate, penalty));
        Assert.Equal([new RepaymentAllocation(1, 1_386.09m, 600m, 0m, 13.91m)], LoanSchedule.Allocate(schedule, 2_000m, tenDaysLate, penalty));

        LoanSchedule.Undo(schedule, [new RepaymentAllocation(1, 1_386.09m, 600m, 0m, 13.91m)]);
        Assert.Equal(0m, schedule[0].PenaltyPaid);
        Assert.Equal([new RepaymentAllocation(1, 5_000m, 600m, 0m, 39.20m)], LoanSchedule.Allocate(schedule, 5_639.20m, tenDaysLate, penalty));

        var other = LoanSchedule.Build(Guid.NewGuid(), 60_000m, 0.12m, 12, InterestMethod.Flat, new DateOnly(2026, 8, 8));
        Assert.Equal([new RepaymentAllocation(1, 5_000m, 600m, 0m, 0m)], LoanSchedule.Allocate(other, 5_600m, new DateOnly(2026, 8, 11), penalty));
    }

    [Fact]
    public void A_repayment_with_a_penalty_posts_it_to_penalty_income()
    {
        var (loan, schedule) = PaidOut(0.365m, 3);
        var repayment = LoanRepayment.Make(loan, schedule, new DateOnly(2026, 8, 18), 5_639.20m, null, null);
        loan.Repaid(repayment);

        Assert.Equal(39.20m, repayment.Penalty);
        Assert.Equal([("1110", 5_639.20m, 0m), ("4320", 0m, 600m), ("4350", 0m, 39.20m), ("1600", 0m, 5_000m)],
            repayment.JournalLines(loan).Select(l => (l.AccountCode, l.Debit, l.Credit)));
        Assert.Equal(39.20m, loan.PenaltyRepaid);
        Assert.EndsWith(":39.20", repayment.AllocationText, StringComparison.Ordinal);
    }

    [Fact]
    public void Rescheduling_capitalises_the_interest_in_arrears_and_spreads_what_is_owed_over_a_new_term()
    {
        var (loan, schedule) = PaidOut();
        loan.Repaid(LoanRepayment.Make(loan, schedule, new DateOnly(2026, 8, 8), 5_600m, null, null));

        var (removed, added, lines) = loan.Reschedule(schedule,
            new LoanReschedule(new DateOnly(2026, 10, 15), 12, null, null, CapitaliseInterest: true, null, "Drought: the harvest failed", new DateOnly(2026, 8, 8)));

        Assert.Equal(11, removed.Count); // instalments 2 to 12, nothing paid on them
        Assert.Equal(Enumerable.Range(2, 12), added.Select(i => i.Number));
        Assert.Equal(56_200m, added.Sum(i => i.Principal)); // 55,000 owed and 1,200 of interest in arrears (instalments 2 and 3)
        Assert.All(added, i => Assert.Equal(562m, i.Interest));
        Assert.Equal(new DateOnly(2026, 11, 15), added[0].DueOn);
        Assert.Equal(56_200m, loan.Outstanding);
        Assert.Equal(1, loan.Reschedules);
        Assert.Equal([("1600", 1_200m, 0m), ("4320", 0m, 1_200m)], lines.Select(l => (l.AccountCode, l.Debit, l.Credit)));
    }

    [Fact]
    public void Rescheduling_without_capitalising_keeps_what_was_paid_and_collects_the_arrears_with_the_first_new_instalment()
    {
        var (loan, schedule) = PaidOut();
        loan.Repaid(LoanRepayment.Make(loan, schedule, new DateOnly(2026, 8, 8), 5_600m, null, null));
        loan.Repaid(LoanRepayment.Make(loan, schedule, new DateOnly(2026, 9, 10), 300m, null, null)); // part of instalment 2's interest

        var (removed, added, lines) = loan.Reschedule(schedule,
            new LoanReschedule(new DateOnly(2026, 10, 15), 12, RepaymentFrequency.Fortnightly, null, CapitaliseInterest: false, null, "Illness", new DateOnly(2026, 9, 10)));

        Assert.Equal(10, removed.Count);
        Assert.Equal((0m, 300m), (schedule[1].Principal, schedule[1].Interest)); // instalment 2 cut back to what was paid on it
        Assert.True(schedule[1].Settled);
        Assert.Equal(3, added[0].Number);
        Assert.Equal(26, added.Count);
        Assert.Equal(55_000m, added.Sum(i => i.Principal));
        Assert.Equal(Math.Round(55_000m * 0.12m * 12 / 12 / 26, 2) + 900m, added[0].Interest); // 300 left of instalment 2 and 600 of instalment 3
        Assert.Empty(lines);
        Assert.Equal(RepaymentFrequency.Fortnightly, loan.Frequency);
    }

    [Fact]
    public void A_loan_written_off_takes_recoveries_up_to_what_was_written_off()
    {
        var (loan, schedule) = PaidOut();
        Assert.Throws<DomainException>(() => loan.Recovered(1_000m, new DateOnly(2026, 12, 1)));
        loan.WriteOff(new DateOnly(2026, 12, 1), LoanSchedule.Arrears(schedule, new DateOnly(2026, 12, 1)).Days, "Board decision 12/2019", "1650");

        var recovery = LoanRecovery.Make(loan, new DateOnly(2027, 1, 10), 5_000m, null, "4340", "Receipt 22");
        Assert.Equal([("1110", 5_000m, 0m), ("4340", 0m, 5_000m)], recovery.JournalLines(loan).Select(l => (l.AccountCode, l.Debit, l.Credit)));
        Assert.Equal(5_000m, loan.RecoveredAmount);
        Assert.Throws<DomainException>(() => loan.Recovered(55_000.01m, new DateOnly(2027, 1, 11)));
        Assert.Throws<DomainException>(() => loan.Recovered(10m, new DateOnly(2026, 11, 30)));
        loan.RecoveryCancelled(5_000m);
        Assert.Equal(0m, loan.RecoveredAmount);
    }

    [Fact]
    public void A_loan_taken_on_keeps_its_old_repayments_and_posts_only_what_is_still_owed()
    {
        var member = Member();
        var (loan, schedule) = Loan.TakeOn(member, Flat(), new LoanTakeOn(new DateOnly(2026, 1, 8), 60_000m, 12, null, null, null, new DateOnly(2026, 6, 30), "OLD-77",
            null, null, null, "3900"));
        loan.AssignName("LN-2018-00002");
        for (var month = 2; month <= 6; month++)
        {
            loan.Repaid(LoanRepayment.History(loan, schedule, new DateOnly(2026, month, 8), 5_600m, null));
        }

        Assert.Equal(LoanStatus.Active, loan.Status);
        Assert.Equal(new DateOnly(2026, 2, 8), schedule[0].DueOn);
        Assert.Equal(35_000m, loan.Outstanding);
        Assert.Equal(0, LoanSchedule.Arrears(schedule, new DateOnly(2026, 6, 30)).Days);
        Assert.Equal([("1600", 35_000m, 0m), ("3900", 0m, 35_000m)], loan.TakeOnLines().Select(l => (l.AccountCode, l.Debit, l.Credit)));
        Assert.Throws<DomainException>(() => LoanRepayment.History(loan, schedule, new DateOnly(2026, 7, 8), 5_600m, null));
    }

    [Fact]
    public void A_fixed_term_deposit_takes_one_deposit_and_earns_the_full_rate_only_at_maturity()
    {
        var product = SavingsProduct.Create(Company, "FTD", new SavingsProductTerms("Fixed 12 months", SavingsKind.FixedTerm, 0.10m, 5_000m, null, null, null, null, true, 12, 0.07m));
        Assert.Equal("2520", product.AccountCode);
        Assert.Throws<DomainException>(() => SavingsProduct.Create(Company, "BAD", new SavingsProductTerms("No term", SavingsKind.FixedTerm, 0.10m, 0m, null, null, null, null)));

        var account = SavingsAccount.Open("SAV-000001", Member(), product, new DateOnly(2026, 1, 5));
        Assert.Throws<DomainException>(() => SavingsTransaction.Counter(account, product, SavingsTransactionKind.Deposit, new DateOnly(2026, 1, 5), 1_000m, null, null));
        var deposit = SavingsTransaction.Counter(account, product, SavingsTransactionKind.Deposit, new DateOnly(2026, 1, 5), 100_000m, null, null);
        account.Apply(deposit);
        account.FixedDeposited(deposit.PostingDate);

        Assert.Equal(new DateOnly(2027, 1, 5), account.MaturesOn);
        Assert.Throws<DomainException>(() => SavingsTransaction.Counter(account, product, SavingsTransactionKind.Deposit, new DateOnly(2026, 2, 5), 10_000m, null, null));
        Assert.Throws<DomainException>(() => SavingsTransaction.Counter(account, product, SavingsTransactionKind.Withdrawal, new DateOnly(2026, 2, 5), 10_000m, null, null));
        Assert.Equal((3_471.23m, 173.56m, false), account.FixedInterest(new DateOnly(2026, 7, 5), product.InterestTaxRate)); // broken after 181 days at 7%
        Assert.Equal((10_000m, 500m, true), account.FixedInterest(new DateOnly(2027, 3, 1), product.InterestTaxRate)); // no interest after maturity
    }

    [Fact]
    public void Dividends_go_by_shares_held_day_by_day()
    {
        var whole = Dividends.ShareDays([(new DateOnly(2026, 1, 1), 10)], new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var added = Dividends.ShareDays([(new DateOnly(2025, 6, 1), 10), (new DateOnly(2026, 7, 2), 10)], new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        Assert.Equal((3_650L, 10m), whole);
        Assert.Equal((5_480L, 15.01m), added); // 10 shares all year and 10 more for the last 183 days
        Assert.Equal(399.78m, Dividends.Share(1_000m, whole.ShareDays, whole.ShareDays + added.ShareDays));
    }

    [Fact]
    public void Shares_are_bought_and_redeemed_down_to_the_minimum_or_all_of_them_and_a_member_with_shares_cannot_leave()
    {
        var settings = MicrofinanceSettings.Defaults(Company);
        settings.UpdateShares(100m, 5, null, 0.10m, null, null);
        var member = Member();

        Assert.Throws<DomainException>(() => ShareTransaction.Make(member, ShareTransactionKind.Purchase, new DateOnly(2026, 1, 5), 3, settings, null, null));
        var bought = ShareTransaction.Make(member, ShareTransactionKind.Purchase, new DateOnly(2026, 1, 5), 10, settings, null, "Receipt 4");
        Assert.Equal((10, 1_000m), (member.Shares, bought.Amount));
        Assert.Equal([("1110", 1_000m, 0m), ("3150", 0m, 1_000m)], bought.JournalLines().Select(l => (l.AccountCode, l.Debit, l.Credit)));
        Assert.Throws<DomainException>(() => member.Exit(new DateOnly(2026, 6, 1)));
        Assert.Throws<DomainException>(() => ShareTransaction.Make(member, ShareTransactionKind.Redemption, new DateOnly(2026, 6, 1), 7, settings, null, null));

        var redeemed = ShareTransaction.Make(member, ShareTransactionKind.Redemption, new DateOnly(2026, 6, 1), 10, settings, null, null);
        Assert.Equal([("3150", 1_000m, 0m), ("1110", 0m, 1_000m)], redeemed.JournalLines().Select(l => (l.AccountCode, l.Debit, l.Credit)));
        member.Exit(new DateOnly(2026, 6, 1));
        Assert.Equal(MemberStatus.Exited, member.Status);
    }

    [Fact]
    public void Reminders_go_before_the_due_date_the_day_after_and_a_week_after_in_Amharic_with_the_Ethiopian_date()
    {
        var due = new DateOnly(2026, 8, 10);
        Assert.Equal(ReminderKind.DueSoon, Reminders.Due(due, new DateOnly(2026, 8, 8), 2));
        Assert.Null(Reminders.Due(due, new DateOnly(2026, 8, 7), 2));
        Assert.Equal(ReminderKind.Overdue, Reminders.Due(due, new DateOnly(2026, 8, 11), 2));
        Assert.Equal(ReminderKind.LongOverdue, Reminders.Due(due, new DateOnly(2026, 8, 17), 2));
        Assert.Null(Reminders.Due(due, new DateOnly(2026, 9, 15), 2));

        Assert.Equal("251911223344", Reminders.Msisdn("0911 22 33 44"));
        Assert.Equal("251711223344", Reminders.Msisdn("+251 711223344"));
        Assert.Null(Reminders.Msisdn("0111234567")); // a landline

        var amharic = Reminders.Text(ReminderKind.DueSoon, "am", "Almaz", "LN-2018-00001", 5_600m, due, "Abay SACCO");
        Assert.Contains("ነሐሴ 4 ቀን 2018", amharic, StringComparison.Ordinal);
        Assert.Contains("5,600.00 ብር", amharic, StringComparison.Ordinal);
        Assert.EndsWith("- Abay SACCO", amharic, StringComparison.Ordinal);
        Assert.Contains("Nehase 4, 2018", Reminders.Text(ReminderKind.Overdue, "en", "Almaz", "LN-2018-00001", 5_600m, due, null), StringComparison.Ordinal);
    }
}
