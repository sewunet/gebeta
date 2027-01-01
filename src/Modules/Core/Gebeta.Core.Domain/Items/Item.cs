using Gebeta.SharedKernel;

namespace Gebeta.Core.Domain.Items;

/// <summary>
/// A product or service the company buys, sells, stocks or uses (docs/modules/stock.md: Core keeps the item,
/// Stock adds its own settings such as the valuation method). Codes are unique per company.
/// </summary>
public sealed class Item : Entity, IAudited
{
    private List<ItemUnit> _units = [];

    private Item()
    {
        Code = string.Empty;
        Name = string.Empty;
        Uom = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }

    /// <summary>Unit of measure stock is kept in, e.g. pcs, kg, quintal, litre.</summary>
    public string Uom { get; private set; }

    /// <summary>Other units the item is bought or sold in (a carton of 24 pcs). Documents keep the size they were written with.</summary>
    public IReadOnlyList<ItemUnit> Units => _units;

    /// <summary>The unit a new purchase line starts in; null for the stock unit.</summary>
    public string? BuyingUnit { get; private set; }

    /// <summary>The unit a new sales line starts in; null for the stock unit.</summary>
    public string? SellingUnit { get; private set; }

    public string? Group { get; private set; }

    /// <summary>Stock items are counted in warehouses; services and other non-stock items are not.</summary>
    public bool IsStockItem { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>Stock of the item is kept in batches, each with its number and expiry date: received into one, taken out of the one that expires first.</summary>
    public bool TracksBatches { get; private set; }

    /// <summary>How many days a batch keeps from the day it was made or received, when no expiry date is given (production batches always take it).</summary>
    public int? ShelfLifeDays { get; private set; }

    /// <summary>Turns batches on or off. Stock there before is "no batch" until someone assigns it; turning off leaves the batches as they were.</summary>
    public Result SetBatches(bool tracks, int? shelfLifeDays)
    {
        if (shelfLifeDays is <= 0 or > 36_500)
        {
            return Result.Failure(Error.Validation("A shelf life is a number of days, from 1 to 36,500."));
        }

        if (tracks && !IsStockItem)
        {
            return Result.Failure(Error.Validation("Only an item kept in stock is kept in batches."));
        }

        if (tracks && TracksSerials)
        {
            return Result.Failure(Error.Validation("An item is kept either in batches or by serial number; turn serial numbers off first."));
        }

        (TracksBatches, ShelfLifeDays) = (tracks, shelfLifeDays);
        return Result.Success();
    }

    /// <summary>Each unit of the item has its own serial number, followed from receipt to the customer it was delivered to.</summary>
    public bool TracksSerials { get; private set; }

    /// <summary>How many days the warranty runs from the day a serial number is delivered to the customer; none when the item has no warranty.</summary>
    public int? WarrantyDays { get; private set; }

    /// <summary>
    /// Turns serial numbers on or off. Stock there before is "no serial" until it goes out; turning off leaves the serial numbers as they were.
    /// An item is kept either in batches or by serial number, not both.
    /// </summary>
    public Result SetSerials(bool tracks, int? warrantyDays)
    {
        if (warrantyDays is <= 0 or > 36_500)
        {
            return Result.Failure(Error.Validation("A warranty is a number of days, from 1 to 36,500."));
        }

        if (tracks && !IsStockItem)
        {
            return Result.Failure(Error.Validation("Only an item kept in stock has serial numbers."));
        }

        if (tracks && TracksBatches)
        {
            return Result.Failure(Error.Validation("An item is kept either in batches or by serial number; turn batches off first."));
        }

        (TracksSerials, WarrantyDays) = (tracks, warrantyDays);
        return Result.Success();
    }

    public static Result<Item> Create(Guid companyId, string code, string name, string uom, string? group, bool isStockItem)
    {
        var item = new Item { CompanyId = companyId };
        var set = item.Set(code, name, uom, group, isStockItem, true);
        return set.IsFailure ? set.Error! : item;
    }

    /// <summary>Changes the item; whether it is a stock item cannot change once it has stock movements (checked by the caller).</summary>
    public Result Update(string name, string uom, string? group, bool isStockItem, bool isActive) => Set(Code, name, uom, group, isStockItem, isActive);

    /// <summary>Sets the other units and which of them buying and selling start in. Names are compared without regard to case.</summary>
    public Result SetUnits(IReadOnlyList<ItemUnit> units, string? buyingUnit, string? sellingUnit)
    {
        ArgumentNullException.ThrowIfNull(units);
        var list = units.Select(u => new ItemUnit((u.Name ?? string.Empty).Trim(), u.Size)).ToList();
        if (list.Count > 20 || list.Any(u => u.Name.Length is < 1 or > 20))
        {
            return Result.Failure(Error.Validation("A unit has a name of at most 20 characters, and an item at most 20 units."));
        }

        if (list.FirstOrDefault(u => u.Size <= 0m || u.Size == 1m || u.Size > 1_000_000m || decimal.Round(u.Size, 6) != u.Size) is { } wrong)
        {
            return Result.Failure(Error.Validation($"Say how many {Uom} one {wrong.Name} holds: more than zero, not one, at most six decimals."));
        }

        if (list.Select(u => u.Name).Append(Uom).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            return Result.Failure(Error.Validation($"The unit {twice.Key} is there twice."));
        }

        string? Known(string? name) => list.FirstOrDefault(u => string.Equals(u.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase))?.Name;
        foreach (var name in new[] { buyingUnit, sellingUnit })
        {
            if (!string.IsNullOrWhiteSpace(name) && !string.Equals(name.Trim(), Uom, StringComparison.OrdinalIgnoreCase) && Known(name) is null)
            {
                return Result.Failure(Error.Validation($"{name.Trim()} is not one of the item's units."));
            }
        }

        (_units, BuyingUnit, SellingUnit) = (list, Known(buyingUnit), Known(sellingUnit));
        return Result.Success();
    }

    private Result Set(string code, string name, string uom, string? group, bool isStockItem, bool isActive)
    {
        code = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (code.Length is < 1 or > 40 || code.Any(char.IsWhiteSpace))
        {
            return Result.Failure(Error.Validation("An item code is 1 to 40 characters without spaces."));
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            return Result.Failure(Error.Validation("An item needs a name (at most 140 characters)."));
        }

        if (string.IsNullOrWhiteSpace(uom) || uom.Trim().Length > 20)
        {
            return Result.Failure(Error.Validation("An item needs a unit of measure (at most 20 characters)."));
        }

        if (_units.Count > 0 && !string.Equals(Uom, uom.Trim(), StringComparison.Ordinal))
        {
            return Result.Failure(Error.Validation($"The other units say how many {Uom} they hold; remove them before changing the stock unit."));
        }

        TracksBatches &= isStockItem;
        TracksSerials &= isStockItem;
        (Code, Name, Uom, Group, IsStockItem, IsActive) = (code, name.Trim(), uom.Trim(), string.IsNullOrWhiteSpace(group) ? null : group.Trim(), isStockItem, isActive);
        return Result.Success();
    }
}

public interface IItemRepository
{
    Task<Item?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Item>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken);
    void Add(Item item);
}
