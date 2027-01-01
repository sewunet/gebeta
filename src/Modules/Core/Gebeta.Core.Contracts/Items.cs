namespace Gebeta.Core.Contracts;

public sealed record ItemDto(Guid Id, Guid CompanyId, string Code, string Name, string Uom, string? Group, bool IsStockItem, bool IsActive,
    IReadOnlyList<ItemUnitDto>? Units = null, string? BuyingUnit = null, string? SellingUnit = null, bool TracksBatches = false, int? ShelfLifeDays = null,
    bool TracksSerials = false, int? WarrantyDays = null);

/// <summary>Another unit of an item; <paramref name="Size"/> is how much of the stock unit one of it holds.</summary>
public sealed record ItemUnitDto(string Name, decimal Size);

/// <summary>A cost centre. The Main one takes every profit and loss posting that names no other.</summary>
public sealed record CostCenterDto(Guid Id, Guid CompanyId, string Code, string Name, bool IsMain, bool IsActive);

/// <summary>A file attached to a record.</summary>
public sealed record AttachmentDto(Guid Id, Guid CompanyId, Guid EntityId, string FileName, string ContentType, long Size, DateTimeOffset UploadedAt, string? UploadedBy);

/// <summary>A department and the users who lead it.</summary>
public sealed record DepartmentDto(Guid Id, Guid CompanyId, string Code, string Name, string? NameAmharic, Guid? ManagerId, string? ManagerName, Guid? DeputyId, string? DeputyName,
    bool IsActive);
