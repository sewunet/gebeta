using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

/// <summary>How the institution followed up a late loan.</summary>
public enum FollowUpKind
{
    Call,
    Visit,
    Sms,

    /// <summary>One of the loan's guarantors was asked to help or to pay.</summary>
    Guarantor,

    /// <summary>The employer was asked to deduct the instalment from the salary.</summary>
    Employer,

    /// <summary>A written demand for payment was delivered.</summary>
    DemandLetter,
    Other,
}

public enum FollowUpOutcome
{
    Reached,
    NotReached,
    PromisedToPay,
    Refused,

    /// <summary>The member says the amount is wrong, or already paid; to be looked into.</summary>
    Disputed,
}

/// <summary>A promise to pay, as the repayments since show it: still to come, kept (paid in full by the day promised) or broken.</summary>
public enum PromiseStatus
{
    Pending,
    Kept,
    Broken,
}

/// <param name="Contact">Who was spoken to: the member, a guarantor by name, the employer's payroll office and so on.</param>
/// <param name="NextActionOn">When the loan officer follows up next.</param>
public sealed record FollowUpDetails(DateOnly Date, FollowUpKind Kind, FollowUpOutcome Outcome, string? Contact, string? Notes, decimal? PromisedAmount,
    DateOnly? PromisedOn, DateOnly? NextActionOn);

/// <summary>
/// One step in collecting a late loan (docs/modules/savings-and-loans.md, "Collections follow-up"): a call, a visit, a word with a guarantor or the employer, a
/// demand letter; what came of it, a promise to pay if one was made, and when to follow up next. It is a note, not a posting: it is corrected or deleted freely,
/// and its changes appear in the loan's history.
/// </summary>
public sealed class LoanFollowUp : Entity, IAudited
{
    /// <summary>The longest a promise to pay may run from the day it is made.</summary>
    public const int MaxPromiseDays = 90;

    private LoanFollowUp()
    {
        LoanNumber = string.Empty;
        MemberName = string.Empty;
        BranchName = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid LoanId { get; private set; }
    public string LoanNumber { get; private set; }
    public Guid MemberId { get; private set; }
    public string MemberName { get; private set; }
    public Guid BranchId { get; private set; }
    public string BranchName { get; private set; }
    public DateOnly Date { get; private set; }
    public FollowUpKind Kind { get; private set; }
    public FollowUpOutcome Outcome { get; private set; }
    public string? Contact { get; private set; }
    public string? Notes { get; private set; }
    public decimal? PromisedAmount { get; private set; }
    public DateOnly? PromisedOn { get; private set; }
    public DateOnly? NextActionOn { get; private set; }

    /// <summary>How late the loan was, and what was overdue, when it was recorded.</summary>
    public int DaysLateThen { get; private set; }

    public decimal OverdueThen { get; private set; }

    Guid? IAudited.HistoryOwnerId => LoanId;

    public static LoanFollowUp Record(Loan loan, FollowUpDetails details, int daysLate, decimal overdue, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(loan);
        var followUp = new LoanFollowUp
        {
            CompanyId = loan.CompanyId, LoanId = loan.Id, LoanNumber = loan.Name ?? string.Empty, MemberId = loan.MemberId,
            MemberName = loan.MemberName, BranchId = loan.BranchId, BranchName = loan.BranchName, DaysLateThen = Math.Max(0, daysLate), OverdueThen = Math.Max(0m, overdue),
        };
        followUp.Apply(loan, details, today);
        return followUp;
    }

    public void Update(Loan loan, FollowUpDetails details, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(loan);
        Apply(loan, details, today);
    }

    private void Apply(Loan loan, FollowUpDetails d, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (loan.Status is not (LoanStatus.Active or LoanStatus.WrittenOff or LoanStatus.Closed))
        {
            throw new DomainException("microfinance.follow_up_loan", $"{loan.Name} is {loan.Status}: a loan is followed up once it is paid out.");
        }

        if (d.Date > today || (loan.DisbursedOn is { } paid && d.Date < paid))
        {
            throw new DomainException("microfinance.follow_up_date", "A follow-up is dated on or after the payout and not in the future.");
        }

        if (!Enum.IsDefined(d.Kind) || !Enum.IsDefined(d.Outcome))
        {
            throw new DomainException("microfinance.follow_up_kind", "Say how the member was followed up and what came of it.");
        }

        if (d.Outcome == FollowUpOutcome.PromisedToPay)
        {
            if (d.PromisedAmount is not > 0m || Text.Money(d.PromisedAmount.Value) != d.PromisedAmount)
            {
                throw new DomainException("microfinance.promise_amount", "Give the amount promised.");
            }

            if (d.PromisedOn is not { } by || by < d.Date || by > d.Date.AddDays(MaxPromiseDays))
            {
                throw new DomainException("microfinance.promise_date", $"Give the day the member promised to pay, within {MaxPromiseDays} days.");
            }
        }
        else if (d.PromisedAmount is not null || d.PromisedOn is not null)
        {
            throw new DomainException("microfinance.promise", "Only a promise to pay has an amount and a day promised.");
        }

        if (d.NextActionOn is { } next && (next < d.Date || next > d.Date.AddDays(365)))
        {
            throw new DomainException("microfinance.next_action", "The next follow-up falls on or after this one, within a year.");
        }

        if (d.Outcome is FollowUpOutcome.Refused or FollowUpOutcome.Disputed && string.IsNullOrWhiteSpace(d.Notes))
        {
            throw new DomainException("microfinance.follow_up_notes", "Note what the member said.");
        }

        (Date, Kind, Outcome) = (d.Date, d.Kind, d.Outcome);
        Contact = Text.Optional(d.Contact, 140);
        Notes = Text.Optional(d.Notes, 1000);
        PromisedAmount = d.PromisedAmount;
        PromisedOn = d.PromisedOn;
        NextActionOn = d.NextActionOn;
    }

    /// <summary>
    /// Whether the promise was kept: what the member paid from the day of the promise to the day promised (repayments, or recoveries on a loan written off)
    /// against the amount. Paid in full: kept, even before the day; the day gone and not paid in full: broken.
    /// </summary>
    public PromiseStatus? Promise(IEnumerable<(DateOnly Date, decimal Amount)> payments, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(payments);
        if (PromisedAmount is not { } amount || PromisedOn is not { } by)
        {
            return null;
        }

        var paid = PaidTowards(payments);
        return paid >= amount ? PromiseStatus.Kept : by < today ? PromiseStatus.Broken : PromiseStatus.Pending;
    }

    public decimal PaidTowards(IEnumerable<(DateOnly Date, decimal Amount)> payments)
    {
        ArgumentNullException.ThrowIfNull(payments);
        return PromisedOn is { } by ? payments.Where(p => p.Date >= Date && p.Date <= by).Sum(p => p.Amount) : 0m;
    }
}
