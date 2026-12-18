using Gebeta.SharedKernel;

namespace Gebeta.Stock.Domain.Ledger;

/// <summary>Ingredients a restaurant used for a bill or wasted, and the stock entry that took them. Kept so that the same message is dealt with once.</summary>
public sealed class RestaurantUse : Entity
{
    private RestaurantUse() => Reference = string.Empty;

    public Guid CompanyId { get; private set; }
    public Guid OutletId { get; private set; }
    public bool IsWaste { get; private set; }
    public string Reference { get; private set; }
    public DateOnly Date { get; private set; }

    /// <summary>None when the store had nothing of it.</summary>
    public Guid? EntryId { get; private set; }

    public static RestaurantUse Create(Guid id, Guid companyId, Guid outletId, bool isWaste, string reference, DateOnly date, Guid? entryId) =>
        new() { Id = id, CompanyId = companyId, OutletId = outletId, IsWaste = isWaste, Reference = reference, Date = date, EntryId = entryId };
}

/// <summary>
/// What a restaurant used of an item beyond what the store showed, usually because goods received were not entered yet. It is taken with the next use once
/// the stock is there. A stock count makes up for it: what was really used is missing from the shelf, so it is in the count.
/// </summary>
public sealed class RestaurantShortage : Entity
{
    private RestaurantShortage() => (ItemName, Uom, LastReference) = (string.Empty, string.Empty, string.Empty);

    public Guid CompanyId { get; private set; }
    public Guid OutletId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid ItemId { get; private set; }
    public bool IsWaste { get; private set; }
    public string ItemName { get; private set; }
    public string Uom { get; private set; }
    public decimal Quantity { get; private set; }

    /// <summary>The last bill or order that missed some.</summary>
    public string LastReference { get; private set; }

    /// <summary>The place in the stock ledger up to which counts came before this shortage.</summary>
    public long LedgerMark { get; private set; }

    public static RestaurantShortage Create(Guid companyId, Guid outletId, Guid warehouseId, Guid itemId, bool isWaste) =>
        new() { CompanyId = companyId, OutletId = outletId, WarehouseId = warehouseId, ItemId = itemId, IsWaste = isWaste };

    /// <summary>The stock was counted since: nothing is owed to the store any more.</summary>
    public void Counted() => Quantity = 0m;

    public void Add(decimal quantity, string itemName, string uom, string reference, long ledgerMark) =>
        (Quantity, ItemName, Uom, LastReference, LedgerMark) = (Quantity + quantity, itemName, uom, reference, ledgerMark);

    /// <summary>Takes as much of it as the store has left; gives how much that is.</summary>
    public decimal CatchUp(decimal available)
    {
        var taken = Math.Clamp(available, 0m, Quantity);
        Quantity -= taken;
        return taken;
    }
}

public interface IRestaurantUseRepository
{
    Task<bool> ExistsAsync(Guid useId, CancellationToken cancellationToken);
    Task<RestaurantShortage?> ShortageAsync(Guid outletId, Guid warehouseId, Guid itemId, bool isWaste, CancellationToken cancellationToken);

    /// <summary>Whether the item was counted in the warehouse after this place in the ledger.</summary>
    Task<bool> CountedSinceAsync(Guid itemId, Guid warehouseId, long ledgerMark, CancellationToken cancellationToken);

    Task<long> LedgerMarkAsync(Guid itemId, Guid warehouseId, CancellationToken cancellationToken);
    void Add(RestaurantUse use);
    void Add(RestaurantShortage shortage);
}
