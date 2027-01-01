using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Domain;

/// <summary>
/// How a loan application is decided (docs/modules/savings-and-loans.md, "Appraisal and approval").
/// </summary>
/// <param name="RequireAppraisal">An application is appraised before it is approved.</param>
/// <param name="AllowSelfApproval">Whoever entered or appraised an application may approve it too; off, another person decides (maker-checker).</param>
/// <param name="CommitteeThreshold">From this amount (birr) the approval names the credit committee's resolution; none: never asked.</param>
/// <param name="RequireSignedAgreement">The signed loan agreement is recorded before the loan is paid out.</param>
public sealed record LoanApprovalRules(bool RequireAppraisal, bool AllowSelfApproval, decimal? CommitteeThreshold, bool RequireSignedAgreement)
{
    public void Validate()
    {
        if (CommitteeThreshold is { } t && (t <= 0m || Text.Money(t) != t))
        {
            throw new DomainException("microfinance.committee_threshold", "The amount from which the committee decides is above zero, in birr and cents.");
        }
    }
}

/// <summary>What an appraisal works out, in birr a month whatever the loan's frequency.</summary>
/// <param name="ExistingInstalments">The member's other loans with this institution, paid out or approved: their regular instalment, a month.</param>
/// <param name="ProposedInstalment">The new loan's instalment, a month, for the amount appraised.</param>
/// <param name="DebtServiceRatio">All the monthly payments with the new loan, as a share of the monthly income.</param>
/// <param name="MaxDebtServiceRatio">The product's limit; none: affordability is shown but does not limit the amount.</param>
/// <param name="AffordableInstalment">What is left for the new loan's instalment under the limit.</param>
/// <param name="MaxByAffordability">The amount that instalment repays over the term at the loan's rate.</param>
/// <param name="MaxBySavings">The amount the member's compulsory savings cover at the product's share.</param>
/// <param name="MaxByProduct">The product's largest loan.</param>
/// <param name="MaxEligible">The smallest of the limits, in whole birr; the requested amount when none applies.</param>
public sealed record AppraisalFigures(decimal MonthlyIncome, decimal OtherObligations, decimal ExistingInstalments, decimal Amount, decimal ProposedInstalment,
    decimal DebtServiceRatio, decimal? MaxDebtServiceRatio, decimal? AffordableInstalment, decimal? MaxByAffordability, decimal? MaxBySavings, decimal? MaxByProduct,
    decimal MaxEligible, decimal CompulsorySavings);

public static class LoanAppraisal
{
    /// <summary>The regular instalment of a schedule (its first), as a monthly amount.</summary>
    public static decimal Monthly(decimal instalment, RepaymentFrequency frequency) => Text.Money(instalment * LoanSchedule.PeriodsPerYear(frequency) / 12m);

    /// <summary>
    /// Works out the member's capacity for <paramref name="amount"/> on <paramref name="loan"/>'s terms (rate, method, term and frequency): the monthly payments
    /// with and without it, the debt-service ratio, and the most that may be lent under each limit.
    /// </summary>
    public static AppraisalFigures Work(Loan loan, LoanProduct product, decimal monthlyIncome, decimal otherObligations, decimal existingInstalments, decimal compulsorySavings,
        decimal amount)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(product);
        if (monthlyIncome <= 0m || Text.Money(monthlyIncome) != monthlyIncome)
        {
            throw new DomainException("microfinance.income", "Give the member's monthly income, above zero, in birr and cents.");
        }

        if (otherObligations < 0m || Text.Money(otherObligations) != otherObligations)
        {
            throw new DomainException("microfinance.obligations", "Give the member's other monthly payments (rent, loans elsewhere), zero or more, in birr and cents.");
        }

        if (amount <= 0m || Text.Money(amount) != amount)
        {
            throw new DomainException("microfinance.loan_amount", "Appraise an amount above zero, in birr and cents.");
        }

        var proposed = Monthly(FirstInstalment(loan, amount), loan.Frequency);
        var ratio = Math.Round((existingInstalments + otherObligations + proposed) / monthlyIncome, 4, MidpointRounding.AwayFromZero);
        decimal? affordable = null, byAffordability = null;
        if (product.MaxDebtServiceRatio is { } limit)
        {
            affordable = Math.Max(0m, Text.Money(monthlyIncome * limit) - existingInstalments - otherObligations);
            byAffordability = Math.Floor(PrincipalFor(affordable.Value, loan));
        }

        decimal? bySavings = product.RequiredSavingsRate > 0m ? Math.Floor(compulsorySavings / product.RequiredSavingsRate) : null;
        var limits = new[] { byAffordability, bySavings, product.MaxAmount }.Where(x => x is not null).Select(x => x!.Value).ToList();
        var eligible = limits.Count > 0 ? Math.Max(0m, limits.Min()) : loan.RequestedAmount;
        return new AppraisalFigures(monthlyIncome, otherObligations, existingInstalments, amount, proposed, ratio, product.MaxDebtServiceRatio, affordable, byAffordability,
            bySavings, product.MaxAmount, eligible, compulsorySavings);
    }

    /// <summary>The first instalment of <paramref name="amount"/> lent on the loan's terms: the regular one (equal on the declining balance, the same each time flat).</summary>
    public static decimal FirstInstalment(Loan loan, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(loan);
        var first = LoanSchedule.Build(loan.Id, amount, loan.AnnualRate, loan.TermMonths, loan.Method, loan.PostingDate.AddMonths(1), loan.Frequency)[0];
        return first.Principal + first.Interest;
    }

    /// <summary>The principal a monthly instalment of <paramref name="monthly"/> repays over the loan's term at its rate, method and frequency.</summary>
    public static decimal PrincipalFor(decimal monthly, Loan loan)
    {
        ArgumentNullException.ThrowIfNull(loan);
        if (monthly <= 0m)
        {
            return 0m;
        }

        var perYear = LoanSchedule.PeriodsPerYear(loan.Frequency);
        var payment = monthly * 12m / perYear;
        var count = LoanSchedule.Instalments(loan.TermMonths, loan.Frequency);
        if (loan.Method == InterestMethod.Flat)
        {
            // Each instalment repays principal / n and interest principal × rate × months / 12 / n.
            return payment * count / (1m + loan.AnnualRate * loan.TermMonths / 12m);
        }

        var periodic = (double)(loan.AnnualRate / perYear);
        return periodic == 0d ? payment * count : payment * (decimal)((1d - Math.Pow(1d + periodic, -count)) / periodic);
    }
}
