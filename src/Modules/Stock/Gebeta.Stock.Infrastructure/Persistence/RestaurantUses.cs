using Gebeta.Manufacturing.Contracts;
using Gebeta.Restaurant.Contracts;
using Gebeta.SharedKernel;
using Gebeta.Stock.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Stock.Infrastructure.Persistence;

internal sealed class RestaurantUseConfiguration : IEntityTypeConfiguration<RestaurantUse>
{
    public void Configure(EntityTypeBuilder<RestaurantUse> builder)
    {
        builder.ToTable("restaurant_use");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.HasIndex(u => new { u.OutletId, u.Date });
        builder.Property(u => u.Reference).HasMaxLength(60).IsRequired();
        builder.Property(u => u.CreatedBy).HasMaxLength(140);
        builder.Property(u => u.ModifiedBy).HasMaxLength(140);
        builder.Ignore(u => u.DomainEvents);
    }
}

internal sealed class RestaurantShortageConfiguration : IEntityTypeConfiguration<RestaurantShortage>
{
    public void Configure(EntityTypeBuilder<RestaurantShortage> builder)
    {
        builder.ToTable("restaurant_shortage");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => new { s.OutletId, s.WarehouseId, s.ItemId, s.IsWaste }).IsUnique();
        builder.Property(s => s.ItemName).HasMaxLength(300).IsRequired();
        builder.Property(s => s.Uom).HasMaxLength(40).IsRequired();
        builder.Property(s => s.LastReference).HasMaxLength(60).IsRequired();
        builder.Property(s => s.Quantity).HasPrecision(18, 3);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class RestaurantUseRepository(StockDbContext db) : IRestaurantUseRepository
{
    public Task<bool> ExistsAsync(Guid useId, CancellationToken cancellationToken) => db.Set<RestaurantUse>().AnyAsync(u => u.Id == useId, cancellationToken);

    public Task<RestaurantShortage?> ShortageAsync(Guid outletId, Guid warehouseId, Guid itemId, bool isWaste, CancellationToken cancellationToken) =>
        db.Set<RestaurantShortage>().FirstOrDefaultAsync(s => s.OutletId == outletId && s.WarehouseId == warehouseId && s.ItemId == itemId && s.IsWaste == isWaste, cancellationToken);

    public Task<bool> CountedSinceAsync(Guid itemId, Guid warehouseId, long ledgerMark, CancellationToken cancellationToken) =>
        db.Ledger.AnyAsync(e => e.ItemId == itemId && e.WarehouseId == warehouseId && e.Kind == MovementKind.Reconciliation && !e.IsCancelled && e.Sequence > ledgerMark, cancellationToken);

    public async Task<long> LedgerMarkAsync(Guid itemId, Guid warehouseId, CancellationToken cancellationToken) =>
        await db.Ledger.Where(e => e.ItemId == itemId && e.WarehouseId == warehouseId).MaxAsync(e => (long?)e.Sequence, cancellationToken).ConfigureAwait(false) ?? 0L;

    public void Add(RestaurantUse use) => db.Add(use);

    public void Add(RestaurantShortage shortage) => db.Add(shortage);
}

/// <summary>What Restaurant asks Stock: its stores, what ingredients cost, and what an outlet used.</summary>
internal sealed class StockForRestaurant(StockDbContext db, IStockRepository stock, TimeProvider clock) : IRestaurantStock
{
    private readonly StockItemCosts _costs = new(stock, clock);

    public async Task<IReadOnlyList<RestaurantWarehouse>> WarehousesAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await stock.ListWarehousesAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(w => !w.IsTransit).Select(w => new RestaurantWarehouse(w.Id, w.Code, w.Name)).ToList();

    public Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        _costs.ValuationRatesAsync(companyId, itemIds, cancellationToken);

    public async Task<RestaurantStockSummary> SummaryAsync(Guid companyId, Guid outletId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        // From the ledger, so that a later correction of a purchase price is in it.
        var values = await db.Set<RestaurantUse>().Where(u => u.CompanyId == companyId && u.OutletId == outletId && u.Date >= from && u.Date <= to)
            .Join(db.Ledger.Where(e => !e.IsCancelled), u => u.EntryId, e => (Guid?)e.VoucherId, (u, e) => new { u.IsWaste, e.ValueChange })
            .GroupBy(x => x.IsWaste).Select(g => new { IsWaste = g.Key, Value = -g.Sum(x => x.ValueChange) }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var open = await db.Set<RestaurantShortage>().AsNoTracking().Where(s => s.CompanyId == companyId && s.OutletId == outletId && s.Quantity > 0m
                && !db.Ledger.Any(e => e.ItemId == s.ItemId && e.WarehouseId == s.WarehouseId && e.Kind == MovementKind.Reconciliation && !e.IsCancelled && e.Sequence > s.LedgerMark))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new RestaurantStockSummary(values.FirstOrDefault(v => !v.IsWaste)?.Value ?? 0m, values.FirstOrDefault(v => v.IsWaste)?.Value ?? 0m,
            open.GroupBy(s => s.ItemId).Select(g => new RestaurantShortageDto(g.First().ItemName, g.First().Uom, g.Sum(s => s.Quantity), g.MaxBy(s => s.LedgerMark)!.LastReference))
                .OrderBy(s => s.ItemName, StringComparer.Ordinal).ToList());
    }
}
