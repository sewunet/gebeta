using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Domain.Boms;

public enum BomStatus
{
    Draft,

    /// <summary>In use: locked; a change is made as a new version.</summary>
    Submitted,

    /// <summary>No longer used for new work orders.</summary>
    Inactive,
}

/// <summary>A material for the BOM's quantity. <see cref="Rate"/> is an estimate used when neither a sub-assembly BOM nor stock valuation gives one.</summary>
public sealed record BomMaterial(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal? Rate);

/// <summary>An operation for the BOM's quantity: <see cref="Minutes"/> on the workstation, per machine.</summary>
public sealed record BomOperation(int Sequence, string Name, Guid WorkstationId, decimal Minutes);

public enum BomOutputKind
{
    /// <summary>Has a value of its own (molasses from sugar): credited against the main product's cost.</summary>
    ByProduct,

    /// <summary>Waste or low value (filter cake); its rate, often zero, is credited the same way.</summary>
    Scrap,
}

/// <summary>A second output of the process, for the BOM's quantity, valued at <see cref="Rate"/> a unit.</summary>
public sealed record BomOutput(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, BomOutputKind Kind, decimal Rate);

/// <summary>
/// A bill of materials: what it takes to make <see cref="Quantity"/> of an item: materials (a material with a BOM of its own makes it multi-level),
/// operations on workstations, and by-products and scrap. A submitted BOM is locked; a change is a new version, and a work order keeps the version it was
/// made from. The cost of a by-product is credited against the main product (the by-product method: sugar carries the cost, molasses is valued at its rate).
/// </summary>
public sealed class Bom : Entity, IAudited
{
    private List<BomMaterial> _materials = [];
    private List<BomOperation> _operations = [];
    private List<BomOutput> _outputs = [];

    private Bom()
    {
        ItemCode = string.Empty;
        ItemName = string.Empty;
        Uom = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public string ItemCode { get; private set; }
    public string ItemName { get; private set; }
    public string Uom { get; private set; }
    public int Version { get; private set; }
    public decimal Quantity { get; private set; }
    public BomStatus Status { get; private set; }
    public bool IsDefault { get; private set; }
    public string? Remark { get; private set; }
    public IReadOnlyList<BomMaterial> Materials => _materials;
    public IReadOnlyList<BomOperation> Operations => _operations;
    public IReadOnlyList<BomOutput> Outputs => _outputs;

    public string Name => $"BOM-{ItemCode}-{Version:000}";

    public static Bom Create(Guid companyId, Guid itemId, string itemCode, string itemName, string uom, int version, decimal quantity,
        IReadOnlyList<BomMaterial> materials, IReadOnlyList<BomOperation> operations, IReadOnlyList<BomOutput> outputs, string? remark)
    {
        if (version < 1)
        {
            throw new DomainException("manufacturing.bom_version", "A BOM version starts at 1.");
        }

        var bom = new Bom { CompanyId = companyId, ItemId = itemId, ItemCode = itemCode, ItemName = itemName, Uom = uom, Version = version, Status = BomStatus.Draft };
        bom.Define(quantity, materials, operations, outputs, remark);
        return bom;
    }

    public void Define(decimal quantity, IReadOnlyList<BomMaterial> materials, IReadOnlyList<BomOperation> operations, IReadOnlyList<BomOutput> outputs, string? remark)
    {
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(outputs);
        if (Status != BomStatus.Draft)
        {
            throw new DomainException("manufacturing.bom_locked", $"{Name} is submitted; make a new version to change it.");
        }

        if (quantity <= 0m || decimal.Round(quantity, 3) != quantity)
        {
            throw new DomainException("manufacturing.bom_quantity", "The BOM's quantity must be above zero, with at most three decimals.");
        }

        if (materials.Count == 0 || materials.Any(m => m.Qty <= 0m || decimal.Round(m.Qty, 6) != m.Qty || m.Rate < 0m))
        {
            throw new DomainException("manufacturing.bom_materials", "A BOM needs at least one material, each with a quantity above zero (and a rate not below zero).");
        }

        if (materials.Any(m => m.ItemId == ItemId) || outputs.Any(o => o.ItemId == ItemId))
        {
            throw new DomainException("manufacturing.bom_self", $"{ItemCode} cannot be a material or a by-product of its own BOM.");
        }

        if (materials.GroupBy(m => m.ItemId).Any(g => g.Count() > 1) || outputs.GroupBy(o => o.ItemId).Any(g => g.Count() > 1)
            || outputs.Any(o => materials.Any(m => m.ItemId == o.ItemId)))
        {
            throw new DomainException("manufacturing.bom_twice", "Each item appears once among the materials and once among the by-products, and not in both.");
        }

        if (operations.Any(o => o.Minutes <= 0m || string.IsNullOrWhiteSpace(o.Name)) || operations.GroupBy(o => o.Sequence).Any(g => g.Count() > 1))
        {
            throw new DomainException("manufacturing.bom_operations", "Each operation needs a name, minutes above zero and a sequence number of its own.");
        }

        if (outputs.Any(o => o.Qty <= 0m || o.Rate < 0m))
        {
            throw new DomainException("manufacturing.bom_outputs", "Each by-product or scrap needs a quantity above zero and a rate not below zero.");
        }

        Quantity = quantity;
        _materials = materials.ToList();
        _operations = operations.OrderBy(o => o.Sequence).ToList();
        _outputs = outputs.ToList();
        Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
    }

    public void Submit()
    {
        if (Status != BomStatus.Draft)
        {
            throw new DomainException("manufacturing.bom_submit", $"{Name} is already submitted.");
        }

        Status = BomStatus.Submitted;
    }

    public void MakeDefault()
    {
        if (Status != BomStatus.Submitted)
        {
            throw new DomainException("manufacturing.bom_default", "Only a submitted BOM can be the item's default.");
        }

        IsDefault = true;
    }

    public void ClearDefault() => IsDefault = false;

    public void Deactivate()
    {
        if (Status != BomStatus.Submitted)
        {
            throw new DomainException("manufacturing.bom_deactivate", "Only a submitted BOM can be made inactive.");
        }

        Status = BomStatus.Inactive;
        IsDefault = false;
    }

    /// <summary>A draft copy as the next version.</summary>
    public Bom NextVersion(int version) => Create(CompanyId, ItemId, ItemCode, ItemName, Uom, version, Quantity, _materials, _operations, _outputs, Remark);
}

public enum CostSource
{
    /// <summary>The unit cost of the material's own default BOM (multi-level).</summary>
    SubAssembly,

    /// <summary>The material's current valuation rate in stock.</summary>
    Valuation,

    /// <summary>The estimate entered on the BOM line.</summary>
    Estimate,

    /// <summary>No cost known.</summary>
    None,
}

public sealed record MaterialCost(Guid ItemId, string ItemCode, decimal Qty, decimal Rate, decimal Amount, CostSource Source);

public sealed record OperationCost(int Sequence, string Name, Guid WorkstationId, decimal Minutes, decimal HourRate, decimal Amount);

public sealed record OutputCredit(Guid ItemId, string ItemCode, BomOutputKind Kind, decimal Qty, decimal Rate, decimal Amount);

/// <summary>The cost of a BOM's quantity: materials plus operations, less by-products and scrap; and per unit of the item.</summary>
public sealed record BomCost(IReadOnlyList<MaterialCost> Materials, IReadOnlyList<OperationCost> Operations, IReadOnlyList<OutputCredit> Outputs)
{
    public decimal MaterialTotal => Materials.Sum(m => m.Amount);
    public decimal OperatingTotal => Operations.Sum(o => o.Amount);
    public decimal OutputCreditTotal => Outputs.Sum(o => o.Amount);
    public decimal Total => MaterialTotal + OperatingTotal - OutputCreditTotal;
}

/// <summary>Rolls a BOM's cost up through the default BOMs of its materials (multi-level), refusing a BOM that, through them, contains itself.</summary>
public static class BomCosting
{
    public static BomCost Roll(Bom bom, Func<Guid, Bom?> defaultBomOf, Func<Guid, decimal?> valuationRate, Func<Guid, decimal> hourRateOf) =>
        Roll(bom, defaultBomOf, valuationRate, hourRateOf, [bom.ItemId]);

    /// <summary>The cost of one unit of the BOM's item.</summary>
    public static decimal UnitCost(Bom bom, BomCost cost) => Math.Round(cost.Total / bom.Quantity, 4);

    private static BomCost Roll(Bom bom, Func<Guid, Bom?> defaultBomOf, Func<Guid, decimal?> valuationRate, Func<Guid, decimal> hourRateOf, HashSet<Guid> path)
    {
        var materials = new List<MaterialCost>();
        foreach (var m in bom.Materials)
        {
            decimal rate;
            CostSource source;
            if (defaultBomOf(m.ItemId) is { } sub)
            {
                if (!path.Add(m.ItemId))
                {
                    throw new DomainException("manufacturing.bom_cycle", $"{bom.Name} contains {m.ItemCode}, whose BOM in turn contains {bom.ItemCode}: a BOM cannot contain itself.");
                }

                rate = UnitCost(sub, Roll(sub, defaultBomOf, valuationRate, hourRateOf, path));
                path.Remove(m.ItemId);
                source = CostSource.SubAssembly;
            }
            else if (valuationRate(m.ItemId) is { } valued and > 0m)
            {
                (rate, source) = (valued, CostSource.Valuation);
            }
            else if (m.Rate is { } estimate)
            {
                (rate, source) = (estimate, CostSource.Estimate);
            }
            else
            {
                (rate, source) = (0m, CostSource.None);
            }

            materials.Add(new MaterialCost(m.ItemId, m.ItemCode, m.Qty, rate, Rounding.ToCurrency(m.Qty * rate), source));
        }

        var operations = bom.Operations.Select(o =>
        {
            var hour = hourRateOf(o.WorkstationId);
            return new OperationCost(o.Sequence, o.Name, o.WorkstationId, o.Minutes, hour, Rounding.ToCurrency(o.Minutes / 60m * hour));
        }).ToList();
        var outputs = bom.Outputs.Select(o => new OutputCredit(o.ItemId, o.ItemCode, o.Kind, o.Qty, o.Rate, Rounding.ToCurrency(o.Qty * o.Rate))).ToList();
        return new BomCost(materials, operations, outputs);
    }
}

public interface IBomRepository
{
    Task<Bom?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The company's BOMs, of one item when <paramref name="itemId"/> is given.</summary>
    Task<IReadOnlyList<Bom>> ListAsync(Guid companyId, Guid? itemId, CancellationToken cancellationToken);

    void Add(Bom bom);
    void Remove(Bom bom);
}
