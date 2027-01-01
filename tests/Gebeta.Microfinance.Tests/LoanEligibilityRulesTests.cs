using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Tests;

/// <summary>Who may borrow, without a database: each check passed or failed, and the refusal naming every failure.</summary>
public class LoanEligibilityRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 29);

    private static Member Member(DateOnly joined, DateOnly? born = null, string? nationalId = "FAN-1", string? address = "Adama") =>
        Domain.Member.Create(Company, "MBR-00001", new MemberDetails("Almaz", "Bekele", null, "Female", born ?? new DateOnly(1990, 5, 1), "0911000000", nationalId, address,
            Guid.NewGuid(), "Adama branch", joined, null, null, null));

    private static LoanProduct Product(int months = 6) =>
        LoanProduct.Create(Company, "GEN", new LoanProductTerms("General loan", 0.12m, InterestMethod.Flat, 1_000m, null, 24, 0m, 0m, 0, null, null, null,
            MinMembershipMonths: months));

    private static readonly LoanEligibilityRules AllOn = new(RequireKyc: true, RequireMinimumShares: true, MaxDaysInArrears: 0, MaxOpenLoans: 2);

    private static List<string> Failed(IReadOnlyList<EligibilityCheck> checks) => checks.Where(c => !c.Passed).Select(c => c.Code).ToList();

    [Fact]
    public void A_member_of_long_standing_with_their_particulars_and_nothing_late_passes()
    {
        var checks = LoanEligibility.Check(Member(Today.AddYears(-3)), Product(), AllOn, 0, new MemberStanding(1, 0, null), Today);
        Assert.Empty(Failed(checks));
        Assert.DoesNotContain(checks, c => c.Code == "shares"); // no fewest shares set
    }

    [Fact]
    public void Each_failure_says_what_it_needs()
    {
        var newcomer = Member(Today.AddMonths(-2), nationalId: null, address: " ");
        var checks = LoanEligibility.Check(newcomer, Product(), AllOn, 10, new MemberStanding(2, 12, "LN-2019-00004"), Today);
        Assert.Equal(["kyc", "membership", "shares", "arrears", "loans"], Failed(checks));
        var refused = Assert.Throws<DomainException>(() => LoanEligibility.Ensure(checks));
        Assert.Equal("microfinance.eligibility.kyc", refused.Code);
        Assert.Contains("national ID, address", refused.Message, StringComparison.Ordinal);
        Assert.Contains($"may apply from {Today.AddMonths(4):yyyy-MM-dd}", refused.Message, StringComparison.Ordinal);
        Assert.Contains("buy 10 more", refused.Message, StringComparison.Ordinal);
        Assert.Contains("LN-2019-00004 is 12 days late", refused.Message, StringComparison.Ordinal);
        Assert.Contains("at most 2 at once", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_months_of_membership_are_reached_on_the_day()
    {
        var joined = Today.AddMonths(-6);
        Assert.Empty(Failed(LoanEligibility.Check(Member(joined), Product(), AllOn, 0, new MemberStanding(0, 0, null), Today)));
        Assert.Equal(["membership"], Failed(LoanEligibility.Check(Member(joined), Product(), AllOn, 0, new MemberStanding(0, 0, null), Today.AddDays(-1))));
    }

    [Fact]
    public void Days_late_within_the_allowance_pass_and_rules_switched_off_are_not_checked()
    {
        var member = Member(Today.AddYears(-1));
        Assert.Empty(Failed(LoanEligibility.Check(member, Product(), AllOn with { MaxDaysInArrears = 30 }, 0, new MemberStanding(1, 30, "LN-1"), Today)));
        var off = LoanEligibility.Check(Member(Today.AddYears(-1), nationalId: null), Product(0), new LoanEligibilityRules(false, false, null, null), 10,
            new MemberStanding(9, 400, "LN-1"), Today);
        Assert.Equal(["member"], off.Select(c => c.Code));
        Assert.Throws<DomainException>(() => new LoanEligibilityRules(true, true, -1, null).Validate());
        Assert.Throws<DomainException>(() => new LoanEligibilityRules(true, true, null, 0).Validate());
    }

    [Fact]
    public void The_standing_counts_the_other_open_loans_and_the_oldest_instalment_past_due()
    {
        var member = Member(Today.AddYears(-2));
        var product = Product(0);
        Loan Paid(DateOnly on)
        {
            var loan = Loan.Apply(member, product, on, 6_000m, 6, null, "Stock", null, null);
            loan.AssignName($"LN-{on:MMdd}");
            loan.Approve(null);
            loan.Disburse(on, null, null);
            return loan;
        }

        var older = Paid(Today.AddMonths(-3));
        var newer = Paid(Today.AddMonths(-1).AddDays(-5));
        var schedules = new[] { older, newer }
            .SelectMany(l => LoanSchedule.Build(l.Id, l.Principal, l.AnnualRate, l.TermMonths, l.Method, l.PostingDate.AddMonths(1))).ToLookup(i => i.LoanId);
        var standing = LoanEligibility.Standing([older, newer], schedules, newer.Id, Today);
        Assert.Equal((1, Today.DayNumber - Today.AddMonths(-2).DayNumber, older.Name), (standing.OpenLoans, standing.DaysInArrears, standing.LateLoan));
    }
}
