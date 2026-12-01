using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Domain.Salary;

public enum DistributionStatus
{
    Draft,
    Approved,
    Rejected,
    Cancelled,
}

/// <summary>
/// An employee paid by bank transfer asks to take <see cref="CashAmount"/> of each month's net pay in cash from <see cref="EffectiveFrom"/> to
/// <see cref="EffectiveTo"/> (open-ended when none); the rest still goes to the bank (replaces <c>salary_payment_distribution_request</c>). Draft → approved or
/// rejected; an approved one is cancelled to stop it. One live request per employee for any period.
/// </summary>
public sealed class SalaryPaymentDistribution : Entity, IAudited
{
    private SalaryPaymentDistribution()
    {
        Number = string.Empty;
        EmployeeName = string.Empty;
    }

    public const string DocumentType = "Salary Payment Distribution";

    public Guid CompanyId { get; private set; }
    public string Number { get; private set; }
    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public decimal CashAmount { get; private set; }
    public string? Reason { get; private set; }
    public DistributionStatus Status { get; private set; }
    public string? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? RejectionReason { get; private set; }

    /// <summary>Still holds its period: not rejected or cancelled (a draft holds it too, so two cannot be waiting for the same months).</summary>
    public bool IsLive => Status is DistributionStatus.Draft or DistributionStatus.Approved;

    public bool Overlaps(DateOnly from, DateOnly? to) => EffectiveFrom <= (to ?? DateOnly.MaxValue) && from <= (EffectiveTo ?? DateOnly.MaxValue);

    /// <summary>Whether an approved request applies to a slip for the period.</summary>
    public bool AppliesTo(DateOnly periodStart, DateOnly periodEnd) => Status == DistributionStatus.Approved && Overlaps(periodStart, periodEnd);

    public static SalaryPaymentDistribution Create(Guid companyId, string number, Guid employeeId, string employeeName, DateOnly from, DateOnly? to, decimal cashAmount,
        string? reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        if (cashAmount <= 0m)
        {
            throw new DomainException("payroll.distribution_amount", "The cash amount must be more than zero.");
        }

        if (to < from)
        {
            throw new DomainException("payroll.distribution_period", "The request cannot end before it starts.");
        }

        if (reason?.Trim().Length > 500)
        {
            throw new DomainException("payroll.distribution_reason", "The reason is at most 500 characters.");
        }

        return new SalaryPaymentDistribution
        {
            CompanyId = companyId, Number = number, EmployeeId = employeeId, EmployeeName = employeeName, EffectiveFrom = from, EffectiveTo = to,
            CashAmount = Rounding.ToCurrency(cashAmount), Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(), Status = DistributionStatus.Draft,
        };
    }

    public void Approve(string by, DateTimeOffset at)
    {
        EnsureStatus(DistributionStatus.Draft, "approved");
        (Status, DecidedBy, DecidedAt) = (DistributionStatus.Approved, by, at);
    }

    public void Reject(string by, DateTimeOffset at, string reason)
    {
        EnsureStatus(DistributionStatus.Draft, "rejected");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new DomainException("payroll.distribution_reason", "Say why it is rejected (at most 500 characters).");
        }

        (Status, DecidedBy, DecidedAt, RejectionReason) = (DistributionStatus.Rejected, by, at, reason.Trim());
    }

    /// <summary>Stops a request: a draft withdrawn or an approved one no longer wanted. Slips already paid keep the split they had.</summary>
    public void Cancel()
    {
        if (!IsLive)
        {
            throw new DomainException("payroll.distribution_status", $"{Number} is {Status} and cannot be cancelled.");
        }

        Status = DistributionStatus.Cancelled;
    }

    private void EnsureStatus(DistributionStatus expected, string action)
    {
        if (Status != expected)
        {
            throw new DomainException("payroll.distribution_status", $"Only a {expected.ToString().ToLowerInvariant()} request can be {action}; {Number} is {Status}.");
        }
    }
}

public interface ISalaryPaymentDistributionRepository
{
    Task<SalaryPaymentDistribution?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SalaryPaymentDistribution>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SalaryPaymentDistribution>> OfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken);
    void Add(SalaryPaymentDistribution distribution);
}
