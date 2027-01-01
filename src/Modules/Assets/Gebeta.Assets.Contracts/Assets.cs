namespace Gebeta.Assets.Contracts;

public static class AssetsPermissions
{
    public const string Read = "assets.assets.read";

    /// <summary>Keep categories, register, submit and cancel assets.</summary>
    public const string Create = "assets.assets.create";
    public const string Edit = "assets.assets.edit";
    public const string Submit = "assets.assets.submit";
    public const string Cancel = "assets.assets.cancel";

    /// <summary>Post and cancel depreciation runs, and dispose of assets (both post to the general ledger).</summary>
    public const string Post = "assets.depreciation.post";
    public const string DepreciationCancel = "assets.depreciation.cancel";
}

/// <param name="Method">StraightLine or DecliningBalance.</param>
/// <param name="TaxClass">BuildingsAndStructures, Intangible, ComputersAndSoftware, OtherBusinessAssets or NotDepreciable.</param>
public sealed record AssetCategoryDto(Guid Id, Guid CompanyId, string Code, string Name, string Method, int UsefulLifeMonths, decimal? DecliningRatePercent, string TaxClass,
    string AssetAccountCode, string AccumulatedDepreciationAccountCode, string DepreciationExpenseAccountCode);

/// <summary>A month of an asset's depreciation, posted or still to come.</summary>
public sealed record DepreciationScheduleRow(string Label, DateOnly End, decimal Amount, decimal AccumulatedAfter, decimal BookValueAfter, bool Posted);

/// <param name="State">Draft, InUse, FullyDepreciated, Disposed or Cancelled.</param>
/// <param name="Schedule">Posted months (from the runs) followed by the months to come; only on a single asset.</param>
public sealed record AssetDto(Guid Id, string? Number, Guid CompanyId, string Description, Guid CategoryId, string CategoryName, DateOnly AvailableForUse, string? TagNumber,
    string? Location, string? Custodian, Guid? ParentAssetId, string? ParentAssetNumber, string? PurchaseReference, decimal Cost, decimal ResidualValue, string Method,
    int UsefulLifeMonths, decimal? DecliningRatePercent, DateOnly DepreciationStart, decimal OpeningAccumulatedDepreciation, decimal AccumulatedDepreciation,
    decimal BookValue, DateOnly? DepreciatedUpTo, string Status, string State, DateOnly? DisposedOn, string? DisposalMethod, decimal? DisposalProceeds,
    string? DisposalReason, IReadOnlyList<DepreciationScheduleRow>? Schedule = null, Guid? OnLoanId = null, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record AssetTransferDto(Guid Id, DateOnly Date, string? FromLocation, string? ToLocation, string? FromCustodian, string? ToCustodian, string? Reason,
    string? By);

/// <param name="Status">OnLoan, Returned or Cancelled.</param>
/// <param name="Direction">Out (lent by the company asked about) or In (borrowed by it).</param>
public sealed record AssetLoanDto(Guid Id, string? Number, Guid CompanyId, string OwnerName, Guid AssetId, string AssetNumber, string AssetDescription,
    Guid? BorrowerCompanyId, string BorrowerName, DateOnly StartDate, DateOnly? ExpectedReturnDate, DateOnly? ReturnedOn, string Status, bool Overdue,
    string? Remark, string? CloseRemark, string Direction);

/// <summary>An asset's history of moves and loans, newest first.</summary>
public sealed record AssetMovementsDto(IReadOnlyList<AssetTransferDto> Transfers, IReadOnlyList<AssetLoanDto> Loans);

public sealed record DepreciationLineDto(Guid AssetId, string AssetNumber, string Description, decimal Amount, string ExpenseAccountCode, string AccumulatedAccountCode);

/// <param name="Status">Posted, Cancelled or Preview.</param>
public sealed record DepreciationRunDto(Guid? Id, string? Number, Guid CompanyId, string Label, DateOnly Start, DateOnly End, string Status, decimal Total,
    IReadOnlyList<DepreciationLineDto> Lines, string? CancelReason, DateTimeOffset? PostedAt, string? PostedBy);

/// <summary>The register by category: cost, accumulated depreciation and book value of the assets in use on a date.</summary>
public sealed record AssetRegisterRow(Guid CategoryId, string CategoryName, string TaxClass, int Count, decimal Cost, decimal AccumulatedDepreciation, decimal BookValue);

public sealed record AssetRegisterDto(DateOnly AsOf, IReadOnlyList<AssetRegisterRow> Rows, decimal Cost, decimal AccumulatedDepreciation, decimal BookValue);

public sealed record AssetJournalLine(string AccountCode, decimal Debit, decimal Credit);

/// <summary>A depreciation run or an asset disposal to post in the general ledger. Accounting posts it when installed (once per source).</summary>
public sealed record AssetJournalRequested(Guid SourceId, string SourceNumber, Guid CompanyId, DateOnly PostingDate, string Remark, IReadOnlyList<AssetJournalLine> Lines,
    DateTimeOffset OccurredAt);

/// <summary>A depreciation run was cancelled: Accounting reverses its journal.</summary>
public sealed record AssetJournalCancelled(Guid SourceId, DateTimeOffset OccurredAt);
