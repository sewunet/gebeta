using Gebeta.SharedKernel;

namespace Gebeta.Application;

/// <summary>The few company facts every module needs (provided by Core).</summary>
public sealed record CompanyInfo(Guid Id, string Name, string Abbreviation, string DefaultCurrency, bool UsesEthiopianFiscalYear, string Tin = "", bool IsVatRegistered = false,
    bool ChargesTurnoverTax = false, bool TotServicesAtLowerRate = false, bool IsImporter = false);

public interface ICompanyDirectory
{
    Task<CompanyInfo?> GetAsync(Guid companyId, CancellationToken cancellationToken);
}

/// <summary>
/// The document number pattern configured for a company and document type, e.g. "PCR-.FY.-.#####".
/// Null when nothing is configured; the module then uses its own default pattern. Provided by Core.
/// </summary>
public interface INamingSeriesSettings
{
    Task<string?> GetPatternAsync(Guid companyId, string documentType, CancellationToken cancellationToken);
}

/// <summary>The employee facts every module needs (provided by Core).</summary>
public sealed record EmployeeInfo(
    Guid Id,
    Guid CompanyId,
    string Number,
    string FullName,
    string Status,
    DateOnly DateOfJoining,
    DateOnly? DateOfLeaving,
    string? Tin);

public interface IEmployeeDirectory
{
    Task<EmployeeInfo?> GetAsync(Guid employeeId, CancellationToken cancellationToken);
}

/// <summary>Employees of a company, for bulk work such as a payroll run (provided by Core).</summary>
public interface IEmployeeList
{
    Task<IReadOnlyList<EmployeeInfo>> ListAsync(Guid companyId, CancellationToken cancellationToken);
}

/// <summary>A customer or supplier as other modules need it (provided by Core).</summary>
/// <param name="CreditLimit">Customers: the most they may owe, in birr; null for no limit.</param>
public sealed record PartyInfo(Guid Id, Guid CompanyId, string Name, string Type, string? Tin, bool IsVatRegistered, decimal? CreditLimit = null,
    bool IsSubjectToWithholding = true);

public interface IPartyDirectory
{
    Task<PartyInfo?> GetAsync(Guid partyId, CancellationToken cancellationToken);
}

/// <summary>The item facts every module needs (provided by Core). <paramref name="Group"/> is the item group (Selling's product line).</summary>
/// <param name="Units">Other units the item is bought or sold in, besides the stock unit <paramref name="Uom"/>.</param>
public sealed record ItemInfo(Guid Id, Guid CompanyId, string Code, string Name, string Uom, bool IsStockItem, bool IsActive, string? Group = null,
    IReadOnlyList<ItemUnit>? Units = null, bool TracksBatches = false, int? ShelfLifeDays = null, bool TracksSerials = false, int? WarrantyDays = null)
{
    /// <summary>A line as typed, in the stock unit or in <paramref name="unit"/> (then the rate is for one of that unit), brought to the stock unit.</summary>
    public Result<WrittenQty> Read(string? unit, decimal qty, decimal rate = 0m)
    {
        var name = unit?.Trim();
        if (string.IsNullOrEmpty(name) || string.Equals(name, Uom, StringComparison.OrdinalIgnoreCase))
        {
            return new WrittenQty(qty, rate, null);
        }

        return (Units ?? []).FirstOrDefault(u => string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase)) is { } known
            ? WrittenQty.From(new PackedQty(known.Name, known.Size, qty, rate), Code)
            : Error.Validation($"{Code} has no unit {name}; add it on the item, or use {Uom}.");
    }
}

public interface IItemDirectory
{
    Task<ItemInfo?> GetAsync(Guid itemId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ItemInfo>> ListAsync(Guid companyId, CancellationToken cancellationToken);
}

/// <summary>A cost centre as other modules see it (provided by Core).</summary>
public sealed record CostCenterInfo(Guid Id, Guid CompanyId, string Code, string Name, bool IsMain, bool IsActive);

/// <summary>Cost centres of a company: Accounting checks the ones postings name, Payroll and Cash keep defaults (provided by Core).</summary>
public interface ICostCenterDirectory
{
    Task<CostCenterInfo?> GetAsync(Guid costCenterId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CostCenterInfo>> ListAsync(Guid companyId, CancellationToken cancellationToken);
}


/// <summary>
/// Public holidays (fixed, Orthodox Easter, and the Islamic ones announced each year) and the company's own days off, between two dates. Provided by Core.
/// </summary>
public interface IHolidayCalendar
{
    Task<IReadOnlySet<DateOnly>> HolidaysAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <summary>A user who may work in a company, as other modules need them (provided by Core).</summary>
public sealed record CompanyUser(Guid Id, string Username, string Name);

/// <summary>The people a document can be sent to (provided by Core).</summary>
public interface ICompanyUsers
{
    /// <summary>The user making the request; null when not signed in or inactive.</summary>
    Task<CompanyUser?> CurrentAsync(CancellationToken cancellationToken);

    /// <summary>Active users who may work in the company and hold the permission, by name: whoever is offered can also open what they are sent.</summary>
    Task<IReadOnlyList<CompanyUser>> ListAsync(Guid companyId, string permission, CancellationToken cancellationToken);
}

/// <summary>A department with the users who lead it: the manager, and the deputy who stands in. Null when nobody is named.</summary>
public sealed record DepartmentInfo(Guid Id, Guid CompanyId, string Code, string Name, string? NameAmharic, Guid? ManagerId, Guid? DeputyId, bool IsActive)
{
    public bool IsLedBy(Guid userId) => ManagerId == userId || DeputyId == userId;
}

/// <summary>The departments of a company (provided by Core).</summary>
public interface IDepartmentDirectory
{
    Task<IReadOnlyList<DepartmentInfo>> ListAsync(Guid companyId, CancellationToken cancellationToken);
}
