namespace Gebeta.Manufacturing.Contracts;

public static class ManufacturingPermissions
{
    public const string WorkstationsRead = "manufacturing.workstations.read";
    public const string WorkstationsManage = "manufacturing.workstations.manage";
    public const string BomsRead = "manufacturing.boms.read";
    public const string BomsManage = "manufacturing.boms.manage";

    /// <summary>Submit a BOM (lock it for work orders), make it the item's default, or make it inactive.</summary>
    public const string BomsSubmit = "manufacturing.boms.submit";

    public static IReadOnlyList<string> All { get; } = [WorkstationsRead, WorkstationsManage, BomsRead, BomsManage, BomsSubmit];
}

/// <param name="Kind">Electricity, Labour, Depreciation, Maintenance, Fuel or Other.</param>
public sealed record WorkstationCostComponentDto(string Name, string Kind, decimal QuantityPerHour, decimal Rate, string? Unit, decimal CostPerHour);

/// <param name="HourRate">Per machine, in birr: the sum of the components.</param>
public sealed record WorkstationDto(Guid Id, Guid CompanyId, string Code, string Name, int Machines, bool IsActive, IReadOnlyList<WorkstationCostComponentDto> Components,
    decimal HourRate);

/// <param name="Source">Where the rate came from: SubAssembly (the material's own default BOM), Valuation (stock), Estimate (entered) or None.</param>
public sealed record BomMaterialDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal? EstimateRate, decimal Rate, decimal Amount, string Source,
    Guid? SubBomId);

public sealed record BomOperationDto(int Sequence, string Name, Guid WorkstationId, string WorkstationCode, decimal Minutes, decimal HourRate, decimal Amount);

/// <param name="Kind">ByProduct or Scrap.</param>
public sealed record BomOutputDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, string Kind, decimal Rate, decimal Amount);

/// <param name="Status">Draft, Submitted or Inactive.</param>
/// <param name="TotalCost">Materials plus operations, less by-products and scrap, for <paramref name="Quantity"/>.</param>
/// <param name="CostProblem">Why the cost could not be worked out (a BOM that contains itself), if so.</param>
public sealed record BomDto(Guid Id, Guid CompanyId, string Name, Guid ItemId, string ItemCode, string ItemName, string Uom, int Version, decimal Quantity, string Status,
    bool IsDefault, string? Remark, IReadOnlyList<BomMaterialDto> Materials, IReadOnlyList<BomOperationDto> Operations, IReadOnlyList<BomOutputDto> Outputs,
    decimal MaterialCost, decimal OperatingCost, decimal OutputCredit, decimal TotalCost, decimal UnitCost, string? CostProblem);

/// <summary>
/// The current valuation rate of items in stock (value over quantity across the company's warehouses), for BOM costing. Provided by Stock; without Stock no
/// rate is known and BOMs use their estimates.
/// </summary>
public interface IItemCostLookup
{
    Task<IReadOnlyDictionary<Guid, decimal>> ValuationRatesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}
