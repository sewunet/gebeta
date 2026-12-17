using Gebeta.SharedKernel;

namespace Gebeta.Application;

/// <summary>
/// What a customer owes or has committed to, as one module sees it: Accounting their unpaid sales invoices, Selling their orders not yet billed.
/// <paramref name="ByDocument"/> splits <paramref name="Amount"/> by document number where a later document can take it over (an order that an
/// invoice bills), so the amount is not counted twice; it is empty otherwise.
/// </summary>
public sealed record CreditExposure(string Source, string Label, decimal Amount, IReadOnlyDictionary<string, decimal> ByDocument);

/// <summary>
/// One module's share of what a customer owes, for the credit limit check (docs/requirements/competitive-features.md #7). Every installed module
/// that holds such amounts registers one; a module that is not installed simply adds nothing.
/// </summary>
public interface ICustomerExposureSource
{
    Task<CreditExposure> ExposureAsync(Guid companyId, Guid customerId, CancellationToken cancellationToken);
}

/// <summary>
/// A customer's credit position with one more document. <c>After</c> = <c>Exposure</c> + what <c>ThisDocument</c> adds (less the part of an order
/// it bills, already in <c>Exposure</c>). <c>Limit</c> null means no limit, and then <c>OverLimit</c> is false. <c>CanOverride</c>: the current user
/// may still submit when over.
/// </summary>
public sealed record CreditCheck(Guid CustomerId, string CustomerName, decimal? Limit, IReadOnlyList<CreditExposure> Parts, decimal Exposure, decimal ThisDocument,
    decimal After, bool OverLimit, bool CanOverride);

/// <summary>The credit limit check on sales orders and sales invoices (provided by Core, which keeps the limit on the customer).</summary>
public interface ICustomerCredit
{
    /// <summary>
    /// The position if a document of <paramref name="amount"/> is added; <paramref name="againstOrder"/> is the order it bills, if any. Null when the
    /// customer is not one of the company's.
    /// </summary>
    Task<CreditCheck?> CheckAsync(Guid companyId, Guid customerId, decimal amount, string? againstOrder, CancellationToken cancellationToken);

    /// <summary>Success unless the document takes the customer over the limit and the current user is not a credit controller.</summary>
    Task<Result> EnsureWithinLimitAsync(Guid companyId, Guid customerId, decimal amount, string? againstOrder, CancellationToken cancellationToken);
}
