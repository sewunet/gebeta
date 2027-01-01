using System.Globalization;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

/// <summary>
/// Who may borrow, as the institution's by-laws say (docs/modules/savings-and-loans.md, "Who may borrow"). Each rule can be switched off; the months of
/// membership are set on each product (<see cref="LoanProduct.MinMembershipMonths"/>).
/// </summary>
/// <param name="RequireKyc">The member's national ID (Fayda or kebele ID), phone, address and date of birth are recorded (a member is 18 or older on joining).</param>
/// <param name="RequireMinimumShares">The member holds the fewest shares a member keeps (<see cref="MicrofinanceSettings.MinimumShares"/>), when that is set.</param>
/// <param name="MaxDaysInArrears">No other loan of the member is more days late than this; 0: none late at all; none: not checked.</param>
/// <param name="MaxOpenLoans">The most loans a member has at once, applications not yet decided included; none: no limit.</param>
public sealed record LoanEligibilityRules(bool RequireKyc, bool RequireMinimumShares, int? MaxDaysInArrears, int? MaxOpenLoans)
{
    public void Validate()
    {
        if (MaxDaysInArrears is < 0 or > 365)
        {
            throw new DomainException("microfinance.arrears_limit", "Allow 0 to 365 days late on another loan, or leave it empty for no check.");
        }

        if (MaxOpenLoans is < 1 or > 20)
        {
            throw new DomainException("microfinance.open_loans", "Allow 1 to 20 loans at once, or leave it empty for no limit.");
        }
    }
}

/// <summary>The member's other loans as they stand: how many are open (applied, appraised, approved or paid out) and the latest of them.</summary>
public sealed record MemberStanding(int OpenLoans, int DaysInArrears, string? LateLoan);

/// <summary>One check on an application: passed or not, and in words what was found.</summary>
public sealed record EligibilityCheck(string Code, bool Passed, string Message);

public static class LoanEligibility
{
    /// <summary>Every check that applies to the member borrowing from <paramref name="product"/>, applying on <paramref name="on"/>, passed or not.</summary>
    public static IReadOnlyList<EligibilityCheck> Check(Member member, LoanProduct product, LoanEligibilityRules rules, int minimumShares, MemberStanding standing,
        DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(standing);
        var c = CultureInfo.InvariantCulture;
        var name = member.FullName;
        var checks = new List<EligibilityCheck>
        {
            new("member", member.Status == MemberStatus.Active,
                member.Status == MemberStatus.Active ? $"{name} is an active member." : $"{name} has left the institution."),
        };

        if (rules.RequireKyc)
        {
            var missing = new[]
            {
                (string.IsNullOrWhiteSpace(member.NationalId), "national ID"), (string.IsNullOrWhiteSpace(member.Phone), "phone"),
                (string.IsNullOrWhiteSpace(member.Address), "address"), (member.DateOfBirth is null, "date of birth"),
            }.Where(x => x.Item1).Select(x => x.Item2).ToList();
            checks.Add(new("kyc", missing.Count == 0, missing.Count == 0
                ? $"{name}'s national ID, phone, address and date of birth are recorded."
                : $"Record {name}'s {string.Join(", ", missing)} on the member's page before a loan."));
        }

        if (product.MinMembershipMonths > 0)
        {
            var from = member.JoinedOn.AddMonths(product.MinMembershipMonths);
            checks.Add(new("membership", on >= from, on >= from
                ? $"{name} joined on {member.JoinedOn.ToString("yyyy-MM-dd", c)}, {product.MinMembershipMonths} months or more ago."
                : $"{product.Code} lends to members of {product.MinMembershipMonths} months; {name} joined on {member.JoinedOn.ToString("yyyy-MM-dd", c)} and may apply from {from.ToString("yyyy-MM-dd", c)}."));
        }

        if (rules.RequireMinimumShares && minimumShares > 0)
        {
            checks.Add(new("shares", member.Shares >= minimumShares, member.Shares >= minimumShares
                ? $"{name} holds {member.Shares} shares; the least is {minimumShares}."
                : $"{name} holds {member.Shares} shares: buy {minimumShares - member.Shares} more to hold the {minimumShares} a member keeps."));
        }

        if (rules.MaxDaysInArrears is { } days)
        {
            var ok = standing.DaysInArrears <= days;
            checks.Add(new("arrears", ok, standing.DaysInArrears == 0
                ? $"{name} has no loan in arrears."
                : ok
                    ? $"{standing.LateLoan} is {standing.DaysInArrears} days late, within the {days} allowed."
                    : $"{standing.LateLoan} is {standing.DaysInArrears} days late: {name} brings it up to date before another loan{(days > 0 ? $" (up to {days} days late is allowed)" : "")}."));
        }

        if (rules.MaxOpenLoans is { } most)
        {
            checks.Add(new("loans", standing.OpenLoans < most, standing.OpenLoans < most
                ? $"{name} has {standing.OpenLoans} other loan(s); up to {most} at once."
                : $"{name} already has {standing.OpenLoans} loan(s) open, applications included: a member has at most {most} at once."));
        }

        return checks;
    }

    /// <summary>Refuses an application, or its approval, that fails a check, saying what each failure needs.</summary>
    public static void Ensure(IReadOnlyList<EligibilityCheck> checks)
    {
        ArgumentNullException.ThrowIfNull(checks);
        var failed = checks.Where(x => !x.Passed).ToList();
        if (failed.Count > 0)
        {
            throw new DomainException($"microfinance.eligibility.{failed[0].Code}", string.Join(" ", failed.Select(x => x.Message)));
        }
    }

    /// <summary>The member's open loans other than <paramref name="except"/>, and the most days late of those paid out (an unsettled instalment past due).</summary>
    public static MemberStanding Standing(IEnumerable<Loan> openLoans, ILookup<Guid, LoanInstallment> schedules, Guid? except, DateOnly on)
    {
        ArgumentNullException.ThrowIfNull(openLoans);
        ArgumentNullException.ThrowIfNull(schedules);
        var others = openLoans.Where(l => l.Id != except).ToList();
        var late = others.Where(l => l.Status == LoanStatus.Active)
            .Select(l => (Loan: l, Due: schedules[l.Id].Where(i => !i.Settled && i.DueOn < on).Select(i => (DateOnly?)i.DueOn).Min()))
            .Where(x => x.Due is not null).Select(x => (x.Loan, Days: on.DayNumber - x.Due!.Value.DayNumber)).OrderByDescending(x => x.Days).FirstOrDefault();
        return new MemberStanding(others.Count, late.Loan is null ? 0 : late.Days, late.Loan?.Name);
    }
}
