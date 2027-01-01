using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.Stock.Application;
using Gebeta.Stock.Domain.Ledger;
using Gebeta.Stock.Domain.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Stock.Infrastructure.Persistence;

/// <summary>Stock's database: PostgreSQL schema <c>stock</c>, with its own migration history.</summary>
public sealed class StockDbContext(DbContextOptions<StockDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IStockUnitOfWork
{
    public const string SchemaName = "stock";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<StockItemSetting> ItemSettings => Set<StockItemSetting>();
    public DbSet<StockEntry> Entries => Set<StockEntry>();
    public DbSet<StockLedgerEntry> Ledger => Set<StockLedgerEntry>();
    public DbSet<LandedCost> LandedCosts => Set<LandedCost>();
    public DbSet<ReorderLevel> ReorderLevels => Set<ReorderLevel>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<BatchMovement> BatchMovements => Set<BatchMovement>();
    public DbSet<SerialNo> Serials => Set<SerialNo>();
    public DbSet<SerialMovement> SerialMovements => Set<SerialMovement>();

    // New ledger rows in the order the domain added them; numbered in that order on save (see AssignSequence).
    private readonly List<StockLedgerEntry> _newLedgerRows = [];

    internal void AddLedgerRows(IEnumerable<StockLedgerEntry> rows)
    {
        var list = rows.ToList();
        _newLedgerRows.AddRange(list);
        Ledger.AddRange(list);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var unnumbered = _newLedgerRows.Where(r => r.Sequence == 0).ToList();
        if (unnumbered.Count > 0)
        {
            // One round trip: the column's own sequence, so numbers stay unique with rows numbered by the database.
            var numbers = (await Database.SqlQueryRaw<long>(
                    "SELECT nextval(pg_get_serial_sequence('stock.stock_ledger_entry', 'sequence')) AS \"Value\" FROM generate_series(1, {0})", unnumbered.Count)
                .ToListAsync(cancellationToken).ConfigureAwait(false)).Order().ToList();
            for (var i = 0; i < unnumbered.Count; i++)
            {
                unnumbered[i].AssignSequence(numbers[i]);
            }
        }

        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
        _newLedgerRows.Clear();
        return saved;
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("warehouse");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.Property(w => w.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(w => new { w.CompanyId, w.Code }).IsUnique();
        builder.Property(w => w.Name).HasMaxLength(140).IsRequired();
        builder.Property(w => w.StockAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(w => w.IsTransit);
        builder.Property(w => w.CreatedBy).HasMaxLength(140);
        builder.Property(w => w.ModifiedBy).HasMaxLength(140);
        builder.Ignore(w => w.DomainEvents);
    }
}

internal sealed class StockItemSettingConfiguration : IEntityTypeConfiguration<StockItemSetting>
{
    public void Configure(EntityTypeBuilder<StockItemSetting> builder)
    {
        builder.ToTable("item_setting");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => new { s.CompanyId, s.ItemId }).IsUnique();
        builder.Property(s => s.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class ReorderLevelConfiguration : IEntityTypeConfiguration<ReorderLevel>
{
    public void Configure(EntityTypeBuilder<ReorderLevel> builder)
    {
        builder.ToTable("reorder_level");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasIndex(l => new { l.CompanyId, l.ItemId, l.WarehouseId }).IsUnique();
        builder.Property(l => l.Level).HasPrecision(18, 3);
        builder.Property(l => l.ReorderQty).HasPrecision(18, 3);
        builder.Property(l => l.CreatedBy).HasMaxLength(140);
        builder.Property(l => l.ModifiedBy).HasMaxLength(140);
        builder.Ignore(l => l.DomainEvents);
    }
}

internal sealed class StockEntryConfiguration : IEntityTypeConfiguration<StockEntry>
{
    public void Configure(EntityTypeBuilder<StockEntry> builder)
    {
        builder.ToTable("stock_entry");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Name).HasMaxLength(60);
        builder.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique();
        builder.HasIndex(e => new { e.CompanyId, e.PostingDate });
        builder.Property(e => e.Purpose).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.CounterAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Remark).HasMaxLength(300);
        builder.Property(e => e.PartyName).HasMaxLength(140);
        builder.Property(e => e.Reference).HasMaxLength(60);
        builder.HasIndex(e => e.PartyId).HasFilter("party_id IS NOT NULL");
        builder.HasIndex(e => e.MaterialRequestId).HasFilter("material_request_id IS NOT NULL");
        builder.HasIndex(e => new { e.CompanyId, e.ViaTransit }).HasFilter("via_transit");
        builder.HasIndex(e => e.TransferReceiptId).HasFilter("transfer_receipt_id IS NOT NULL");
        builder.Property<List<StockEntryLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(e => e.Lines);
        builder.Ignore(e => e.TotalValue);
        builder.Ignore(e => e.DocumentType);
        builder.Property(e => e.CreatedBy).HasMaxLength(140);
        builder.Property(e => e.ModifiedBy).HasMaxLength(140);
        builder.Ignore(e => e.DomainEvents);
    }
}

internal sealed class LandedCostConfiguration : IEntityTypeConfiguration<LandedCost>
{
    public void Configure(EntityTypeBuilder<LandedCost> builder)
    {
        builder.ToTable("landed_cost");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Name).HasMaxLength(60);
        builder.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique();
        builder.HasIndex(e => e.ReceiptId);
        builder.Property(e => e.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.ReceiptNumber).HasMaxLength(60).IsRequired();
        builder.Property(e => e.Remark).HasMaxLength(300);
        builder.Property<List<LandedCharge>>("_charges").HasColumnName("charges").IsJsonList();
        builder.Property<List<LandedCostLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(e => e.Charges);
        builder.Ignore(e => e.Lines);
        builder.Ignore(e => e.TotalCharges);
        builder.Ignore(e => e.DocumentType);
        builder.Property(e => e.CreatedBy).HasMaxLength(140);
        builder.Property(e => e.ModifiedBy).HasMaxLength(140);
        builder.Ignore(e => e.DomainEvents);
    }
}

internal sealed class BatchConfiguration : IEntityTypeConfiguration<Batch>
{
    public void Configure(EntityTypeBuilder<Batch> builder)
    {
        builder.ToTable("batch");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Number).HasMaxLength(40).IsRequired();
        builder.HasIndex(b => new { b.CompanyId, b.ItemId, b.Number }).IsUnique();
        builder.HasIndex(b => new { b.CompanyId, b.ExpiryDate });
        builder.Property(b => b.PartyName).HasMaxLength(140);
        builder.Property(b => b.Source).HasMaxLength(60);
        builder.Property(b => b.CreatedBy).HasMaxLength(140);
        builder.Property(b => b.ModifiedBy).HasMaxLength(140);
        builder.Ignore(b => b.DomainEvents);
    }
}

internal sealed class SerialNoConfiguration : IEntityTypeConfiguration<SerialNo>
{
    public void Configure(EntityTypeBuilder<SerialNo> builder)
    {
        builder.ToTable("serial_no");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Number).HasMaxLength(60).IsRequired();
        builder.HasIndex(s => new { s.CompanyId, s.ItemId, s.Number }).IsUnique();
        builder.HasIndex(s => new { s.CompanyId, s.Number });
        builder.HasIndex(s => new { s.CompanyId, s.ItemId, s.WarehouseId }).HasFilter("warehouse_id IS NOT NULL");
        builder.Property(s => s.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.PartyName).HasMaxLength(140);
        builder.Property(s => s.Source).HasMaxLength(60);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class SerialMovementConfiguration : IEntityTypeConfiguration<SerialMovement>
{
    public void Configure(EntityTypeBuilder<SerialMovement> builder)
    {
        builder.ToTable("serial_movement");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasIndex(m => m.SerialId);
        builder.HasIndex(m => m.VoucherId);
        builder.Property(m => m.StateBefore).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.StateAfter).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.PartyNameBefore).HasMaxLength(140);
        builder.Property(m => m.CreatedBy).HasMaxLength(140);
        builder.Property(m => m.ModifiedBy).HasMaxLength(140);
        builder.Ignore(m => m.DomainEvents);
    }
}

internal sealed class BatchMovementConfiguration : IEntityTypeConfiguration<BatchMovement>
{
    public void Configure(EntityTypeBuilder<BatchMovement> builder)
    {
        builder.ToTable("batch_movement");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Qty).HasPrecision(18, 3);
        builder.HasIndex(m => new { m.CompanyId, m.ItemId, m.WarehouseId });
        builder.HasIndex(m => m.BatchId);
        builder.HasIndex(m => m.VoucherId).HasFilter("voucher_id IS NOT NULL");
        builder.Property(m => m.CreatedBy).HasMaxLength(140);
        builder.Property(m => m.ModifiedBy).HasMaxLength(140);
        builder.Ignore(m => m.DomainEvents);
    }
}

internal sealed class StockLedgerEntryConfiguration : IEntityTypeConfiguration<StockLedgerEntry>
{
    public void Configure(EntityTypeBuilder<StockLedgerEntry> builder)
    {
        builder.ToTable("stock_ledger_entry");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Sequence).UseIdentityByDefaultColumn(); // numbered by the application in posting order (StockDbContext.SaveChangesAsync)
        builder.HasIndex(e => new { e.ItemId, e.WarehouseId, e.Sequence });
        builder.HasIndex(e => new { e.CompanyId, e.PostingDate });
        builder.HasIndex(e => e.VoucherId);
        builder.Property(e => e.ActualQty).HasPrecision(18, 3);
        builder.Property(e => e.QtyAfter).HasPrecision(18, 3);
        builder.Property(e => e.ValueChange).HasPrecision(21, 2);
        builder.Property(e => e.ValueAfter).HasPrecision(21, 2);
        builder.Property(e => e.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(e => new { e.ItemId, e.WarehouseId, e.PostingDate, e.Sequence });
        builder.Property(e => e.VoucherNumber).HasMaxLength(60).IsRequired();
        builder.Property<List<FifoLayer>>("_queue").HasColumnName("fifo_queue").IsJsonList();
        builder.Ignore(e => e.Queue);
        builder.Ignore(e => e.Rate);
        builder.Ignore(e => e.State);
        builder.Property(e => e.CreatedBy).HasMaxLength(140);
        builder.Property(e => e.ModifiedBy).HasMaxLength(140);
        builder.Ignore(e => e.DomainEvents);
    }
}

internal sealed class StockRepository(StockDbContext db) : IStockRepository
{
    public async Task<IReadOnlyList<Warehouse>> ListWarehousesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Warehouses.AsNoTracking().Where(w => w.CompanyId == companyId).OrderBy(w => w.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Warehouse?> GetWarehouseAsync(Guid id, CancellationToken cancellationToken) => db.Warehouses.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public void Add(Warehouse warehouse) => db.Warehouses.Add(warehouse);

    public async Task<IReadOnlyDictionary<Guid, StockItemSetting>> SettingsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.ItemSettings.Where(s => s.CompanyId == companyId).ToDictionaryAsync(s => s.ItemId, cancellationToken).ConfigureAwait(false);

    public void Add(StockItemSetting setting) => db.ItemSettings.Add(setting);

    public async Task LockAsync(IEnumerable<(Guid Item, Guid Warehouse)> pairs, CancellationToken cancellationToken)
    {
        // Advisory locks held until the transaction ends; taken in a fixed order so two postings cannot deadlock.
        foreach (var key in pairs.Select(p => LockKey(p.Item, p.Warehouse)).Distinct().Order())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken).ConfigureAwait(false);
        }
    }

    private static long LockKey(Guid item, Guid warehouse)
    {
        var a = item.ToByteArray();
        var b = warehouse.ToByteArray();
        return BitConverter.ToInt64(a, 8) ^ BitConverter.ToInt64(b, 8) ^ 0x5374_6f63_6b00_0000; // "Stock"
    }

    public Task<StockLedgerEntry?> LastAtOrBeforeAsync(Guid itemId, Guid warehouseId, DateOnly date, long sequence, CancellationToken cancellationToken) =>
        db.Ledger.Where(e => e.ItemId == itemId && e.WarehouseId == warehouseId && !e.IsCancelled
                && (e.PostingDate < date || (e.PostingDate == date && e.Sequence <= sequence)))
            .OrderByDescending(e => e.PostingDate).ThenByDescending(e => e.Sequence).FirstOrDefaultAsync(cancellationToken);

    public async Task<List<StockLedgerEntry>> RowsAfterAsync(Guid itemId, Guid warehouseId, DateOnly date, long sequence, CancellationToken cancellationToken) =>
        await db.Ledger.Where(e => e.ItemId == itemId && e.WarehouseId == warehouseId && !e.IsCancelled
                && (e.PostingDate > date || (e.PostingDate == date && e.Sequence > sequence)))
            .OrderBy(e => e.PostingDate).ThenBy(e => e.Sequence).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<StockLedgerEntry?> TransferInAsync(Guid voucherId, int lineIndex, CancellationToken cancellationToken) =>
        db.Ledger.FirstOrDefaultAsync(e => e.VoucherId == voucherId && e.LineIndex == lineIndex && e.Kind == MovementKind.TransferIn && !e.IsCancelled, cancellationToken);

    public async Task<IReadOnlyList<StockEntry>> GetEntriesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.ToList();
        return await db.Entries.Where(e => wanted.Contains(e.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> HasMovementsAsync(Guid itemId, CancellationToken cancellationToken) => db.Ledger.AnyAsync(e => e.ItemId == itemId && !e.IsCancelled, cancellationToken);

    public async Task<IReadOnlyList<StockLedgerEntry>> RowsForVoucherAsync(Guid voucherId, CancellationToken cancellationToken) =>
        await db.Ledger.Where(e => e.VoucherId == voucherId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StockLedgerEntry>> BalancesAsync(Guid companyId, DateOnly asOf, CancellationToken cancellationToken) =>
        await db.Ledger.AsNoTracking()
            .Where(e => e.CompanyId == companyId && !e.IsCancelled && e.PostingDate <= asOf)
            .GroupBy(e => new { e.ItemId, e.WarehouseId })
            .Select(g => g.OrderByDescending(e => e.PostingDate).ThenByDescending(e => e.Sequence).First())
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StockLedgerEntry>> LedgerAsync(Guid companyId, Guid itemId, Guid? warehouseId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Ledger.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.ItemId == itemId && !e.IsCancelled && e.PostingDate >= from && e.PostingDate <= to
                && (warehouseId == null || e.WarehouseId == warehouseId))
            .OrderBy(e => e.PostingDate).ThenBy(e => e.Sequence).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(IEnumerable<StockLedgerEntry> rows) => db.AddLedgerRows(rows);

    public async Task<IReadOnlyList<Batch>> BatchesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        await db.Batches.Where(b => b.CompanyId == companyId && itemIds.Contains(b.ItemId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Batch?> GetBatchAsync(Guid id, CancellationToken cancellationToken) => db.Batches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<(Guid BatchId, Guid WarehouseId, decimal Qty)>> BatchBalancesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        (await db.BatchMovements.AsNoTracking().Where(m => m.CompanyId == companyId && itemIds.Contains(m.ItemId) && !m.IsCancelled)
            .GroupBy(m => new { m.BatchId, m.WarehouseId }).Select(g => new { g.Key.BatchId, g.Key.WarehouseId, Qty = g.Sum(m => m.Qty) })
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Select(b => (b.BatchId, b.WarehouseId, b.Qty)).ToList();

    public async Task<IReadOnlyList<BatchMovement>> BatchMovementsForVoucherAsync(Guid voucherId, CancellationToken cancellationToken) =>
        await db.BatchMovements.Where(m => m.VoucherId == voucherId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SerialNo>> SerialsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, IReadOnlyCollection<string> numbers,
        IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken)
    {
        var upper = numbers.Select(n => n.Trim().ToUpperInvariant()).Distinct().ToList();
#pragma warning disable CA1304, CA1311 // translated to SQL upper(), which is what the numbers were brought to
        return await db.Serials.Where(s => s.CompanyId == companyId && itemIds.Contains(s.ItemId)
                && (upper.Contains(s.Number.ToUpper()) || (s.State == SerialState.InStock && s.WarehouseId != null && warehouseIds.Contains(s.WarehouseId.Value))))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore CA1304, CA1311
    }

    public async Task<IReadOnlyList<SerialNo>> SerialsByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Serials.Where(s => ids.Contains(s.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SerialMovement>> SerialMovementsForVoucherAsync(Guid voucherId, CancellationToken cancellationToken) =>
        await db.SerialMovements.Where(m => m.VoucherId == voucherId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SerialNo>> SearchSerialsAsync(Guid companyId, Guid? itemId, Guid? warehouseId, SerialState? state, string? search, int limit,
        CancellationToken cancellationToken)
    {
        var query = db.Serials.AsNoTracking().Where(s => s.CompanyId == companyId);
        if (itemId is { } item)
        {
            query = query.Where(s => s.ItemId == item);
        }

        if (warehouseId is { } warehouse)
        {
            query = query.Where(s => s.WarehouseId == warehouse);
        }

        if (state is { } st)
        {
            query = query.Where(s => s.State == st);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            query = query.Where(s => EF.Functions.ILike(s.Number, pattern, "\\"));
        }

        return await query.OrderBy(s => s.Number).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<SerialNo?> GetSerialAsync(Guid id, CancellationToken cancellationToken) => db.Serials.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SerialMovement>> SerialHistoryAsync(Guid serialId, CancellationToken cancellationToken) =>
        await db.SerialMovements.AsNoTracking().Where(m => m.SerialId == serialId).OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(IEnumerable<SerialNo> serials) => db.Serials.AddRange(serials);

    public void Add(IEnumerable<SerialMovement> movements) => db.SerialMovements.AddRange(movements);

    public void Remove(SerialNo serial) => db.Serials.Remove(serial);

    public void Add(IEnumerable<Batch> batches) => db.Batches.AddRange(batches);

    public void Add(IEnumerable<BatchMovement> movements) => db.BatchMovements.AddRange(movements);

    public Task<StockEntry?> GetEntryAsync(Guid id, CancellationToken cancellationToken) => db.Entries.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StockEntry>> ListEntriesAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Entries.AsNoTracking().Where(e => e.CompanyId == companyId && e.PostingDate >= from && e.PostingDate <= to)
            .OrderBy(e => e.PostingDate).ThenBy(e => e.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StockEntry>> EntriesForRequestsAsync(IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken)
    {
        var ids = requestIds.ToList();
        return await db.Entries.AsNoTracking()
            .Where(e => e.MaterialRequestId != null && ids.Contains(e.MaterialRequestId.Value) && e.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted)
            .OrderBy(e => e.PostingDate).ThenBy(e => e.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(StockEntry entry) => db.Entries.Add(entry);

    public void RemoveDraft(StockEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.DocStatus != Gebeta.SharedKernel.DocStatus.Draft)
        {
            throw new InvalidOperationException("Only a draft stock entry can be removed.");
        }

        db.Entries.Remove(entry);
    }

    public async Task<IReadOnlyList<StockEntry>> SubmittedByReferenceAsync(Guid companyId, string reference, CancellationToken cancellationToken) =>
        await db.Entries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.Reference == reference && e.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted
                && (e.Purpose == StockEntryPurpose.Receipt || e.Purpose == StockEntryPurpose.Issue))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StockEntry>> EntriesByReferenceAsync(Guid companyId, string reference, string counterAccount, CancellationToken cancellationToken) =>
        await db.Entries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.Reference == reference && e.CounterAccountCode == counterAccount && e.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> HasLiveTransferReceiptAsync(Guid dispatchId, CancellationToken cancellationToken) =>
        db.Set<TransferReceipt>().AnyAsync(r => r.DispatchId == dispatchId && r.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted, cancellationToken);

    public Task<TransferReceipt?> GetTransferReceiptAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<TransferReceipt>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TransferReceipt>> ListTransferReceiptsAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<TransferReceipt>().AsNoTracking().Where(r => r.CompanyId == companyId && r.PostingDate >= from && r.PostingDate <= to)
            .OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StockEntry>> InTransitAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Entries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.ViaTransit && e.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted
                && !db.Set<TransferReceipt>().Any(r => r.DispatchId == e.Id && r.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted))
            .OrderBy(e => e.PostingDate).ThenBy(e => e.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task LockDispatchAsync(Guid dispatchId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM stock.stock_entry WHERE id = {dispatchId} FOR UPDATE", cancellationToken);

    public void Add(TransferReceipt receipt) => db.Set<TransferReceipt>().Add(receipt);
}

/// <summary>Goods received against purchase orders: submitted stock receipts whose reference is the order number (for Buying).</summary>
internal sealed class StockPurchaseReceipts(StockDbContext db) : Gebeta.Buying.Contracts.IPurchaseReceiptLookup
{
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<Gebeta.Buying.Contracts.OrderedItemQty>>> ReceivedAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers,
        CancellationToken cancellationToken)
    {
        var names = orderNumbers.ToList();
        var entries = await db.Entries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && ((e.Purpose == StockEntryPurpose.Receipt && !e.IsReturn) || (e.Purpose == StockEntryPurpose.Issue && e.IsReturn))
                && e.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && e.Reference != null && names.Contains(e.Reference))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        // Goods sent back to the supplier take away from what was received.
        return entries.GroupBy(e => e.Reference!).ToDictionary(g => g.Key,
            g => (IReadOnlyList<Gebeta.Buying.Contracts.OrderedItemQty>)g.SelectMany(e => e.Lines.Select(l => (l.ItemId, Qty: e.IsReturn ? -l.Qty : l.Qty)))
                .GroupBy(l => l.ItemId).Select(x => new Gebeta.Buying.Contracts.OrderedItemQty(x.Key, x.Sum(l => l.Qty))).ToList());
    }
}

/// <summary>Goods delivered against sales orders: submitted stock issues whose reference is the order number (for Selling).</summary>
internal sealed class StockSalesDeliveries(StockDbContext db) : Gebeta.Selling.Contracts.ISalesDeliveryLookup
{
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<Gebeta.Selling.Contracts.OrderedItemQty>>> DeliveredAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers,
        CancellationToken cancellationToken)
    {
        var names = orderNumbers.ToList();
        var entries = await db.Entries.AsNoTracking()
            .Where(e => e.CompanyId == companyId && ((e.Purpose == StockEntryPurpose.Issue && !e.IsReturn) || (e.Purpose == StockEntryPurpose.Receipt && e.IsReturn))
                && e.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && e.Reference != null && names.Contains(e.Reference))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        // Goods the customer sent back take away from what was delivered.
        return entries.GroupBy(e => e.Reference!).ToDictionary(g => g.Key,
            g => (IReadOnlyList<Gebeta.Selling.Contracts.OrderedItemQty>)g.SelectMany(e => e.Lines.Select(l => (l.ItemId, Qty: e.IsReturn ? -l.Qty : l.Qty)))
                .GroupBy(l => l.ItemId).Select(x => new Gebeta.Selling.Contracts.OrderedItemQty(x.Key, x.Sum(l => l.Qty))).ToList());
    }
}

internal sealed class StockNumbers(StockDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IStockNumbers;

internal sealed class StockMigrator(StockDbContext db) : IModuleMigrator
{
    public string ModuleId => StockModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class StockDbContextDesignTimeFactory : IDesignTimeDbContextFactory<StockDbContext>
{
    public StockDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<StockDbContext>();
        StockDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new StockDbContext(options.Options);
    }
}

/// <summary>
/// Current valuation rates for Manufacturing's BOM costing and Selling's quotation margins: value over quantity of each item across the company's
/// warehouses, today. An item with nothing on hand has no rate.
/// </summary>
internal sealed class StockItemCosts(IStockRepository stock, TimeProvider clock) : Gebeta.Manufacturing.Contracts.IItemCostLookup, Gebeta.Selling.Contracts.ISalesItemCosts
{
    public Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        ValuationRatesAsync(companyId, itemIds, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, decimal>> ValuationRatesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        var wanted = itemIds.ToHashSet();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime);
        return (await stock.BalancesAsync(companyId, today, cancellationToken).ConfigureAwait(false))
            .Where(b => wanted.Contains(b.ItemId))
            .GroupBy(b => b.ItemId)
            .Select(g => (Item: g.Key, Qty: g.Sum(b => b.QtyAfter), Value: g.Sum(b => b.ValueAfter)))
            .Where(x => x.Qty > 0m)
            .ToDictionary(x => x.Item, x => Math.Round(x.Value / x.Qty, 4));
    }
}

/// <summary>
/// Production movements for Manufacturing: materials issued into work in progress and what was made received out of it, as ordinary stock entries (so they
/// are valued, reposted and journalled like any other) with the work order as reference and account 1350 Work in Progress on the other side.
/// </summary>
internal sealed class StockProductionMovements(
    Gebeta.Application.ICommandHandler<Gebeta.Stock.Application.CreateStockEntryCommand, Gebeta.Stock.Contracts.StockEntryDto> create,
    Gebeta.Application.ICommandHandler<Gebeta.Stock.Application.SubmitStockEntryCommand, Gebeta.Stock.Contracts.StockEntryDto> submit,
    IStockRepository stock,
    IStockUnitOfWork unitOfWork) : Gebeta.Manufacturing.Contracts.IProductionStock
{
    private const string Wip = Gebeta.Manufacturing.Contracts.ProductionAccounts.WorkInProgress;

    public Task<(Gebeta.Manufacturing.Contracts.ProductionStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string workOrderNumber, DateOnly date,
        IReadOnlyList<Gebeta.Manufacturing.Contracts.ProductionStockLine> lines, CancellationToken cancellationToken) =>
        MoveAsync(companyId, workOrderNumber, date, StockEntryPurpose.Issue, $"Materials for {workOrderNumber}",
            lines.Select(l => new Gebeta.Stock.Application.StockEntryLineInput(l.ItemId, l.Qty, null, l.WarehouseId, null)).ToList(), cancellationToken);

    public Task<(Gebeta.Manufacturing.Contracts.ProductionStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string workOrderNumber, DateOnly date,
        IReadOnlyList<Gebeta.Manufacturing.Contracts.ProductionStockLine> lines, CancellationToken cancellationToken) =>
        MoveAsync(companyId, workOrderNumber, date, StockEntryPurpose.Receipt, $"Made on {workOrderNumber}",
            lines.Select(l => new Gebeta.Stock.Application.StockEntryLineInput(l.ItemId, l.Qty, l.Rate ?? 0m, null, l.WarehouseId)).ToList(), cancellationToken, batchFromReference: true);

    public Task<(Gebeta.Manufacturing.Contracts.ProductionStockMovement? Movement, string? Problem)> IssueToExpenseAsync(Guid companyId, string reference, DateOnly date,
        string accountCode, IReadOnlyList<Gebeta.Manufacturing.Contracts.ProductionStockLine> lines, CancellationToken cancellationToken) =>
        MoveAsync(companyId, reference, date, StockEntryPurpose.Issue, $"Used on {reference}",
            lines.Select(l => new Gebeta.Stock.Application.StockEntryLineInput(l.ItemId, l.Qty, null, l.WarehouseId, null)).ToList(), cancellationToken, accountCode);

    public async Task<Gebeta.Manufacturing.Contracts.ProductionStockValues> ValuesAsync(Guid companyId, string workOrderNumber, CancellationToken cancellationToken)
    {
        var entries = await stock.EntriesByReferenceAsync(companyId, workOrderNumber, Wip, cancellationToken).ConfigureAwait(false);
        return new Gebeta.Manufacturing.Contracts.ProductionStockValues(entries.Where(e => e.Purpose == StockEntryPurpose.Issue).Sum(e => e.TotalValue),
            entries.Where(e => e.Purpose == StockEntryPurpose.Receipt).Sum(e => e.TotalValue));
    }

    private async Task<(Gebeta.Manufacturing.Contracts.ProductionStockMovement? Movement, string? Problem)> MoveAsync(Guid companyId, string workOrderNumber, DateOnly date,
        StockEntryPurpose purpose, string remark, List<Gebeta.Stock.Application.StockEntryLineInput> lines, CancellationToken cancellationToken, string? counterAccount = null,
        bool batchFromReference = false)
    {
        var draft = await create.Handle(new Gebeta.Stock.Application.CreateStockEntryCommand(companyId, purpose, date, lines, counterAccount ?? Wip, remark, null, workOrderNumber,
                BatchFromReference: batchFromReference), cancellationToken)
            .ConfigureAwait(false);
        if (draft.IsFailure)
        {
            return (null, draft.Error!.Message);
        }

        var posted = await submit.Handle(new Gebeta.Stock.Application.SubmitStockEntryCommand(draft.Value.Id), cancellationToken).ConfigureAwait(false);
        if (posted.IsFailure)
        {
            if (await stock.GetEntryAsync(draft.Value.Id, cancellationToken).ConfigureAwait(false) is { } entry)
            {
                stock.RemoveDraft(entry); // nothing half-made is left behind
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            return (null, posted.Error!.Message);
        }

        return (new Gebeta.Manufacturing.Contracts.ProductionStockMovement(posted.Value.Id, posted.Value.Number!, posted.Value.Lines.Sum(l => l.Value)), null);
    }
}

internal sealed class TransferReceiptConfiguration : IEntityTypeConfiguration<TransferReceipt>
{
    public void Configure(EntityTypeBuilder<TransferReceipt> builder)
    {
        builder.ToTable("transfer_receipt");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(60);
        builder.HasIndex(r => new { r.CompanyId, r.Name }).IsUnique();
        builder.HasIndex(r => new { r.CompanyId, r.PostingDate });
        builder.HasIndex(r => r.DispatchId);
        builder.Property(r => r.DispatchNumber).HasMaxLength(60).IsRequired();
        builder.Property(r => r.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.WriteOffAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(r => r.Remark).HasMaxLength(300);
        builder.Property<List<TransferReceiptLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(r => r.Lines);
        builder.Ignore(r => r.TotalRejected);
        builder.Ignore(r => r.DocumentType);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class MaterialRequestConfiguration : IEntityTypeConfiguration<MaterialRequest>
{
    public void Configure(EntityTypeBuilder<MaterialRequest> builder)
    {
        builder.ToTable("material_request");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(60);
        builder.HasIndex(r => new { r.CompanyId, r.Name }).IsUnique();
        builder.HasIndex(r => new { r.CompanyId, r.PostingDate });
        builder.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Approval).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Department).HasMaxLength(140).IsRequired();
        builder.Property(r => r.Remark).HasMaxLength(300);
        builder.Property(r => r.ApprovedBy).HasMaxLength(140);
        builder.Property(r => r.RejectReason).HasMaxLength(300);
        builder.Property(r => r.StopReason).HasMaxLength(300);
        builder.Property<List<MaterialRequestLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(r => r.Lines);
        builder.Ignore(r => r.IsOpen);
        builder.Ignore(r => r.DocumentType);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class SupplyPlanConfiguration : IEntityTypeConfiguration<SupplyPlan>
{
    public void Configure(EntityTypeBuilder<SupplyPlan> builder)
    {
        builder.ToTable("supply_plan");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(60);
        builder.HasIndex(p => new { p.CompanyId, p.Name }).IsUnique();
        builder.Property(p => p.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Department).HasMaxLength(140).IsRequired();
        builder.Property(p => p.DepartmentKey).HasMaxLength(140).IsRequired();
        builder.HasIndex(p => new { p.CompanyId, p.DepartmentKey, p.YearStart }).IsUnique().HasFilter("doc_status <> 'Cancelled'"); // one live plan per department and year
        builder.Property(p => p.FiscalYear).HasMaxLength(30).IsRequired();
        builder.Property(p => p.Remark).HasMaxLength(300);
        builder.Property<List<SupplyPlanLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(p => p.Lines);
        builder.Ignore(p => p.EstimatedTotal);
        builder.Ignore(p => p.DocumentType);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class SupplyPlanRepository(StockDbContext db) : ISupplyPlanRepository
{
    public Task<SupplyPlan?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Set<SupplyPlan>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SupplyPlan>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<SupplyPlan>().AsNoTracking().Where(p => p.CompanyId == companyId).OrderByDescending(p => p.YearStart).ThenBy(p => p.Department)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<SupplyPlan?> LiveAsync(Guid companyId, string departmentKey, DateOnly yearStart, CancellationToken cancellationToken) =>
        db.Set<SupplyPlan>().AsNoTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId && p.DepartmentKey == departmentKey && p.YearStart == yearStart
            && p.DocStatus != Gebeta.SharedKernel.DocStatus.Cancelled, cancellationToken);

    public void Add(SupplyPlan plan) => db.Set<SupplyPlan>().Add(plan);
}

internal sealed class MaterialRequestRepository(StockDbContext db) : IMaterialRequestRepository
{
    public Task<MaterialRequest?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Set<MaterialRequest>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<MaterialRequest?> LockAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<MaterialRequest>().FromSqlInterpolated($"SELECT * FROM stock.material_request WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);

    public Task<MaterialRequest?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken) =>
        db.Set<MaterialRequest>().AsNoTracking().FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Name == number, cancellationToken);

    public async Task<IReadOnlyList<MaterialRequest>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<MaterialRequest>().AsNoTracking().Where(r => r.CompanyId == companyId && r.PostingDate >= from && r.PostingDate <= to)
            .OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, decimal>>> FulfilledByEntriesAsync(IReadOnlyCollection<Guid> requestIds, Guid? exceptEntryId,
        CancellationToken cancellationToken)
    {
        var ids = requestIds.ToList();
        var entries = await db.Entries.AsNoTracking()
            .Where(e => e.MaterialRequestId != null && ids.Contains(e.MaterialRequestId.Value) && e.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted
                && (exceptEntryId == null || e.Id != exceptEntryId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return entries.GroupBy(e => e.MaterialRequestId!.Value).ToDictionary(g => g.Key,
            g => (IReadOnlyDictionary<Guid, decimal>)g.SelectMany(e => e.Lines).GroupBy(l => l.ItemId).ToDictionary(x => x.Key, x => x.Sum(l => l.Qty)));
    }

    public void Add(MaterialRequest request) => db.Set<MaterialRequest>().Add(request);
}

/// <summary>Material requests for Buying: a purchase order may name an approved, open purchase request.</summary>
internal sealed class StockMaterialRequests(StockDbContext db) : Gebeta.Buying.Contracts.IMaterialRequestLookup
{
    public async Task<Gebeta.Buying.Contracts.MaterialRequestInfo?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken)
    {
        var r = await db.Set<MaterialRequest>().AsNoTracking().FirstOrDefaultAsync(x => x.CompanyId == companyId && x.Name == number.Trim(), cancellationToken).ConfigureAwait(false);
        return r is null
            ? null
            : new Gebeta.Buying.Contracts.MaterialRequestInfo(r.Id, r.Name!, r.CompanyId, r.Type.ToString(), r.Type == MaterialRequestType.Purchase && r.IsOpen, r.Department,
                r.Lines.Select(l => new Gebeta.Buying.Contracts.MaterialRequestLine(l.ItemId, l.ItemCode, l.Qty)).ToList());
    }
}

/// <summary>Purchase orders raised against material requests, from Buying (none when Buying is not installed).</summary>
internal sealed class RequestPurchaseOrdersFromBuying([Microsoft.Extensions.DependencyInjection.FromKeyedServices(StockModule.Id)] Gebeta.Buying.Contracts.IMaterialRequestOrders orders)
    : IRequestPurchaseOrders
{
    public async Task<IReadOnlyList<RequestPurchaseOrder>> ForRequestsAsync(Guid companyId, IReadOnlyCollection<string> requestNumbers, CancellationToken cancellationToken) =>
        (await orders.OrdersAsync(companyId, requestNumbers, cancellationToken).ConfigureAwait(false))
        .Select(o => new RequestPurchaseOrder(o.OrderId, o.OrderNumber, o.OrderDate, o.RequestNumber, o.Lines.Select(l => (l.ItemId, l.Qty)).ToList())).ToList();
}

/// <summary>On hand today per item and warehouse, for Selling to check orders against.</summary>
internal sealed class StockOnHandForSales(IStockRepository stock, TimeProvider clock) : Gebeta.Selling.Contracts.ISalesStockLookup
{
    public bool Tracked => true;

    public async Task<IReadOnlyList<Gebeta.Selling.Contracts.StockOnHand>> OnHandAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        var wanted = itemIds.ToHashSet();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime);
        var transit = (await stock.ListWarehousesAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(w => w.IsTransit).Select(w => w.Id).ToHashSet();
        return (await stock.BalancesAsync(companyId, today, cancellationToken).ConfigureAwait(false))
            .Where(b => wanted.Contains(b.ItemId) && !transit.Contains(b.WarehouseId) && b.QtyAfter != 0m) // goods on the road are not there to sell yet
            .Select(b => new Gebeta.Selling.Contracts.StockOnHand(b.ItemId, b.WarehouseId, b.QtyAfter)).ToList();
    }
}

internal sealed class NoSalesReservations : Gebeta.Selling.Contracts.ISalesReservations
{
    public Task<IReadOnlyList<Gebeta.Selling.Contracts.ReservedStock>> ReservedAsync(Guid companyId, Guid? exceptOrderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Gebeta.Selling.Contracts.ReservedStock>>([]);
}

internal sealed class StockReservations([Microsoft.Extensions.DependencyInjection.FromKeyedServices(StockModule.Id)] Gebeta.Selling.Contracts.ISalesReservations sales) : IStockReservations
{
    public async Task<IReadOnlyList<(Guid ItemId, Guid? WarehouseId, decimal Qty)>> ReservedAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await sales.ReservedAsync(companyId, null, cancellationToken).ConfigureAwait(false)).Select(r => (r.ItemId, r.WarehouseId, r.Qty)).ToList();
}

internal sealed class NoRequestOrders : Gebeta.Buying.Contracts.IMaterialRequestOrders
{
    public Task<IReadOnlyList<Gebeta.Buying.Contracts.RequestOrder>> OrdersAsync(Guid companyId, IReadOnlyCollection<string> requestNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Gebeta.Buying.Contracts.RequestOrder>>([]);
}
