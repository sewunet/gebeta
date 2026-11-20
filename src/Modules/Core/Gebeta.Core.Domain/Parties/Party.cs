using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Core.Domain.Parties;

public enum PartyType
{
    Customer,
    Supplier,
    Both,
}

/// <summary>
/// A customer or supplier in the shared directory (docs/plugin-architecture.md). Tax invoices to and from
/// Ethiopian businesses need the TIN; VAT applies only when the party (or we) are VAT-registered.
/// </summary>
public sealed class Party : Entity, IAudited
{
    private Party()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public PartyType Type { get; private set; }
    public TaxpayerIdentificationNumber? Tin { get; private set; }
    public string? VatRegistrationNumber { get; private set; }
    public string? Phone { get; private set; }

    /// <summary>
    /// Customers only: the most this customer may owe (unpaid invoices plus orders not yet billed), in birr; null for no limit. Submitting a sales
    /// order or invoice that goes over it (and setting the limit) needs <c>core.parties.credit-control</c> (docs/requirements/competitive-features.md #7).
    /// </summary>
    public decimal? CreditLimit { get; private set; }

    public bool IsVatRegistered => VatRegistrationNumber is not null;

    internal void CopyFrom(Party other) =>
        (Name, Type, Tin, VatRegistrationNumber, Phone, CreditLimit) = (other.Name, other.Type, other.Tin, other.VatRegistrationNumber, other.Phone, other.CreditLimit);

    public static Result<Party> Create(Guid companyId, string name, PartyType type, string? tin, string? vatRegistrationNumber, string? phone,
        decimal? creditLimit = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            return Error.Validation("A name is required (at most 140 characters).");
        }

        if (creditLimit is { } limit && (limit < 0m || decimal.Round(limit, 2) != limit))
        {
            return Error.Validation("A credit limit cannot be below zero and takes at most two decimals.");
        }

        if (creditLimit is not null && type == PartyType.Supplier)
        {
            return Error.Validation("Only customers have a credit limit.");
        }

        TaxpayerIdentificationNumber? parsed = null;
        if (!string.IsNullOrWhiteSpace(tin))
        {
            var result = TaxpayerIdentificationNumber.Create(tin);
            if (result.IsFailure)
            {
                return result.Error!;
            }

            parsed = result.Value;
        }

        return new Party
        {
            CompanyId = companyId, Name = name.Trim(), Type = type, Tin = parsed,
            VatRegistrationNumber = string.IsNullOrWhiteSpace(vatRegistrationNumber) ? null : vatRegistrationNumber.Trim(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            CreditLimit = creditLimit,
        };
    }
}

public static class PartyEditing
{
    /// <summary>Changes a party's details; invoices keep the name and TIN they were issued with.</summary>
    public static Result Update(this Party party, string name, PartyType type, string? tin, string? vatRegistrationNumber, string? phone,
        decimal? creditLimit = null)
    {
        ArgumentNullException.ThrowIfNull(party);
        var check = Party.Create(party.CompanyId, name, type, tin, vatRegistrationNumber, phone, creditLimit);
        if (check.IsFailure)
        {
            return Result.Failure(check.Error!);
        }

        party.CopyFrom(check.Value);
        return Result.Success();
    }
}

public interface IPartyRepository
{
    Task<Party?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Party>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(Party party);
}

/// <summary>The credit limit rule on one more sales document (docs/requirements/competitive-features.md #7).</summary>
public static class CreditPosition
{
    /// <summary>
    /// What a document of <paramref name="amount"/> adds to what the customer already owes or has on order: all of it, except the part of an order it
    /// bills that is already counted (<paramref name="alreadyCounted"/>, the order's amount not yet billed).
    /// </summary>
    public static decimal Adds(decimal amount, decimal alreadyCounted) => Math.Max(0m, amount - Math.Max(0m, Math.Min(amount, alreadyCounted)));

    /// <summary>
    /// Over the limit when there is one, the document adds something, and the total after it is above the limit. A document that adds nothing (billing
    /// an order already counted) is never stopped, even for a customer already over.
    /// </summary>
    public static bool IsOver(decimal? limit, decimal exposure, decimal adds) => limit is { } l && adds > 0m && exposure + adds > l;
}
