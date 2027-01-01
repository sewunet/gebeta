using Gebeta.SharedKernel;

namespace Gebeta.Selling.Domain.Guarantees;

/// <summary>What the guarantee secures: the bid (bid bond, bid security), performing the contract once won, or an advance the customer paid.</summary>
public enum GuaranteeKind
{
    BidBond,
    Performance,
    AdvancePayment,
}

/// <summary>How it was given: a CPO (certified payment order, the commonest in Ethiopia), a bank guarantee, an insurance company's bond, or cash.</summary>
public enum GuaranteeForm
{
    Cpo,
    BankGuarantee,
    InsuranceBond,
    Cash,
}

public enum GuaranteeState
{
    Active,

    /// <summary>The buyer gave it back (bid lost, or the contract performed).</summary>
    Returned,

    /// <summary>The buyer kept or claimed it (bid withdrawn after closing, a winner who would not sign, a contract not performed).</summary>
    Forfeited,

    /// <summary>Recorded in error and cancelled; it may be amended into a correct one under a new number.</summary>
    Cancelled,
}

/// <summary>
/// A guarantee we give a buyer (bid bonds and performance guarantees on tenders): the amount, the bank or insurer and its number, and when it expires.
/// Active until the buyer returns it or keeps it; an expiry before the matter is settled must be extended with the issuer, so active ones are watched for
/// expiry (alert <c>selling.guarantees-expiring</c>). A bid bond names the tender bid it was given for; a tender asking for one is submitted only with it.
/// </summary>
public sealed class SalesGuarantee : DocumentBase
{
    private SalesGuarantee()
    {
    }

    private SalesGuarantee(Guid companyId, DateOnly issued)
        : base(companyId, issued)
    {
    }

    public override string DocumentType => "Sales Guarantee";

    public GuaranteeKind Kind { get; private set; }
    public GuaranteeForm Form { get; private set; }
    public Guid? QuotationId { get; private set; }
    public string? QuotationNumber { get; private set; }

    /// <summary>The buyer it is given to: the customer, or the prospect named on the bid.</summary>
    public string Beneficiary { get; private set; } = string.Empty;

    public decimal Amount { get; private set; }
    public string Issuer { get; private set; } = string.Empty;
    public string? Reference { get; private set; }
    public DateOnly ExpiryDate { get; private set; }
    public GuaranteeState State { get; private set; } = GuaranteeState.Active;
    public DateOnly? SettledOn { get; private set; }
    public string? Remark { get; private set; }

    /// <param name="submit">False to mark it first as the amendment of a cancelled one (<see cref="DocumentBase.MarkAsAmendmentOf"/>), then submit it.</param>
    public static SalesGuarantee Create(Guid companyId, GuaranteeKind kind, GuaranteeForm form, Guid? quotationId, string? quotationNumber, string beneficiary, decimal amount,
        string issuer, string? reference, DateOnly issued, DateOnly expiry, string? remark, bool submit = true)
    {
        if (string.IsNullOrWhiteSpace(beneficiary))
        {
            throw new DomainException("selling.guarantee_beneficiary", "Name the buyer the guarantee is given to.");
        }

        if (amount <= 0m)
        {
            throw new DomainException("selling.guarantee_amount", "A guarantee is for an amount above zero.");
        }

        if (string.IsNullOrWhiteSpace(issuer))
        {
            throw new DomainException("selling.guarantee_issuer", "Name the bank or insurer that issued it.");
        }

        if (expiry < issued)
        {
            throw new DomainException("selling.guarantee_expiry", "A guarantee expires on or after the day it is issued.");
        }

        var g = new SalesGuarantee(companyId, issued)
        {
            Kind = kind, Form = form, QuotationId = quotationId, QuotationNumber = quotationNumber, Beneficiary = Clean(beneficiary, 140)!, Amount = Rounding.ToCurrency(amount),
            Issuer = Clean(issuer, 140)!, Reference = Clean(reference, 60), ExpiryDate = expiry, Remark = Clean(remark, 500),
        };
        if (submit)
        {
            g.Submit();
        }

        return g;
    }

    public bool IsExpired(DateOnly today) => State == GuaranteeState.Active && ExpiryDate < today;

    /// <summary>Held for a bid: active, and not expiring before the tender closes.</summary>
    public bool Covers(DateOnly closing) => State == GuaranteeState.Active && ExpiryDate >= closing;

    /// <summary>The issuer extended it: a later expiry date.</summary>
    public void Extend(DateOnly newExpiry)
    {
        EnsureActive();
        if (newExpiry <= ExpiryDate)
        {
            throw new DomainException("selling.guarantee_extend", $"An extension expires after {ExpiryDate:yyyy-MM-dd}.");
        }

        ExpiryDate = newExpiry;
    }

    /// <summary>The buyer gave it back (Returned) or kept it (Forfeited, with the reason), on a day not before it was issued.</summary>
    public void Settle(GuaranteeState outcome, DateOnly on, string? remark)
    {
        EnsureActive();
        if (outcome == GuaranteeState.Active || on < PostingDate)
        {
            throw new DomainException("selling.guarantee_settle", "A guarantee is returned or forfeited, on or after the day it was issued.");
        }

        if (outcome == GuaranteeState.Forfeited && string.IsNullOrWhiteSpace(remark))
        {
            throw new DomainException("selling.guarantee_reason", "Say why the buyer kept the guarantee.");
        }

        (State, SettledOn) = (outcome, on);
        Remark = Clean(remark, 500) ?? Remark;
    }

    /// <summary>Cancels a guarantee recorded in error, while it is still active (it posts nothing, so nothing is reversed).</summary>
    public void Withdraw()
    {
        EnsureActive();
        Cancel();
        State = GuaranteeState.Cancelled;
    }

    private void EnsureActive()
    {
        if (State != GuaranteeState.Active)
        {
            throw new DomainException("selling.guarantee_state", $"{Name} is {State}.");
        }
    }

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}

public interface ISalesGuaranteeRepository
{
    Task<SalesGuarantee?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SalesGuarantee>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SalesGuarantee>> ForQuotationAsync(Guid quotationId, CancellationToken cancellationToken);
    void Add(SalesGuarantee guarantee);
}
