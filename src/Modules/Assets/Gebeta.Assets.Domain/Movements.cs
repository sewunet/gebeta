using Gebeta.SharedKernel;

namespace Gebeta.Assets.Domain;

/// <summary>
/// A move of an asset to another location or custodian, kept as history (who held the asset where, from when). The asset shows where it is now.
/// </summary>
public sealed class AssetTransfer : Entity
{
    private AssetTransfer()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid AssetId { get; private set; }
    public DateOnly Date { get; private set; }
    public string? FromLocation { get; private set; }
    public string? ToLocation { get; private set; }
    public string? FromCustodian { get; private set; }
    public string? ToCustodian { get; private set; }
    public string? Reason { get; private set; }

    internal static AssetTransfer Of(Asset asset, DateOnly date, string? toLocation, string? toCustodian, string? reason) => new()
    {
        CompanyId = asset.CompanyId, AssetId = asset.Id, Date = date, FromLocation = asset.Location, ToLocation = toLocation, FromCustodian = asset.Custodian,
        ToCustodian = toCustodian, Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
    };
}

public enum AssetLoanStatus
{
    OnLoan,
    Returned,
    Cancelled,
}

/// <summary>
/// An asset lent to a sister company or to an outside party (replaces the custom <c>asset_borrowing</c>). Unlike the old system, the asset stays on
/// the owner's register and books and keeps depreciating there: lending does not move ownership. While on loan it cannot be transferred or disposed of.
/// </summary>
public sealed class AssetLoan : Entity, IAudited
{
    private AssetLoan()
    {
        AssetNumber = string.Empty;
        AssetDescription = string.Empty;
        BorrowerName = string.Empty;
    }

    /// <summary>The owner: the company whose asset it is.</summary>
    public Guid CompanyId { get; private set; }

    public string? Number { get; private set; }
    public Guid AssetId { get; private set; }
    public string AssetNumber { get; private set; }
    public string AssetDescription { get; private set; }

    /// <summary>The borrowing company when it is one of the group's companies in Gebeta (it then sees the loan as borrowed in).</summary>
    public Guid? BorrowerCompanyId { get; private set; }

    public string BorrowerName { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly? ExpectedReturnDate { get; private set; }
    public DateOnly? ReturnedOn { get; private set; }
    public AssetLoanStatus Status { get; private set; }
    public string? Remark { get; private set; }

    /// <summary>On return: the condition it came back in; on cancelling: why.</summary>
    public string? CloseRemark { get; private set; }

    public bool IsOverdue(DateOnly today) => Status == AssetLoanStatus.OnLoan && ExpectedReturnDate is { } due && today > due;

    /// <summary>Lends <paramref name="asset"/>: it must be in use (submitted, not disposed) and not already on loan.</summary>
    public static AssetLoan Lend(Asset asset, Guid? borrowerCompanyId, string borrowerName, DateOnly startDate, DateOnly? expectedReturnDate, string? remark)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (asset.DocStatus != DocStatus.Submitted || asset.IsDisposed)
        {
            throw new DomainException("assets.loan_not_in_use", $"{asset.Name} is not in use, so it cannot be lent.");
        }

        if (asset.OnLoanId is not null)
        {
            throw new DomainException("assets.already_on_loan", $"{asset.Name} is already on loan.");
        }

        if (borrowerCompanyId == asset.CompanyId)
        {
            throw new DomainException("assets.loan_borrower", "An asset is lent to another company or an outside party, not to its owner.");
        }

        if (string.IsNullOrWhiteSpace(borrowerName) || borrowerName.Trim().Length > 140)
        {
            throw new DomainException("assets.loan_borrower", "Name the borrower (at most 140 characters).");
        }

        if (startDate < asset.PostingDate)
        {
            throw new DomainException("assets.loan_date", $"{asset.Name} cannot be lent before it was in use.");
        }

        if (expectedReturnDate is { } due && due < startDate)
        {
            throw new DomainException("assets.loan_date", "The expected return cannot be before the loan starts.");
        }

        var loan = new AssetLoan
        {
            CompanyId = asset.CompanyId, AssetId = asset.Id, AssetNumber = asset.Name ?? string.Empty, AssetDescription = asset.Description,
            BorrowerCompanyId = borrowerCompanyId, BorrowerName = borrowerName.Trim(), StartDate = startDate, ExpectedReturnDate = expectedReturnDate,
            Status = AssetLoanStatus.OnLoan, Remark = Trim(remark),
        };
        asset.MarkOnLoan(loan.Id);
        return loan;
    }

    public void AssignNumber(string number) => Number = number;

    /// <summary>The asset comes back on <paramref name="date"/>, with a note of its condition.</summary>
    public void Return(Asset asset, DateOnly date, string? condition)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (Status != AssetLoanStatus.OnLoan)
        {
            throw new DomainException("assets.loan_closed", $"{Number} is not on loan.");
        }

        if (date < StartDate)
        {
            throw new DomainException("assets.loan_date", "The return cannot be before the loan started.");
        }

        Status = AssetLoanStatus.Returned;
        ReturnedOn = date;
        CloseRemark = Trim(condition);
        asset.MarkReturned(Id);
    }

    /// <summary>A loan entered by mistake: the asset is back as if never lent.</summary>
    public void Cancel(Asset asset, string reason)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (Status != AssetLoanStatus.OnLoan)
        {
            throw new DomainException("assets.loan_closed", $"{Number} is not on loan.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("assets.loan_cancel", "Say why the loan is cancelled.");
        }

        Status = AssetLoanStatus.Cancelled;
        CloseRemark = reason.Trim();
        asset.MarkReturned(Id);
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
