using Gebeta.Application;
using Gebeta.Manufacturing.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.Manufacturing.Domain.WorkOrders;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Manufacturing.Infrastructure.Persistence;

/// <summary>Manufacturing's database: PostgreSQL schema <c>manufacturing</c>, with its own migration history.</summary>
public sealed class ManufacturingDbContext(DbContextOptions<ManufacturingDbContext> options, TimeProvider? clock = null)
    : ModuleDbContext(options, clock), IManufacturingUnitOfWork
{
    public const string SchemaName = "manufacturing";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<Workstation> Workstations => Set<Workstation>();
    public DbSet<Bom> Boms => Set<Bom>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<JobCard> JobCards => Set<JobCard>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class WorkstationConfiguration : IEntityTypeConfiguration<Workstation>
{
    public void Configure(EntityTypeBuilder<Workstation> builder)
    {
        builder.ToTable("workstation");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.HasIndex(w => new { w.CompanyId, w.Code }).IsUnique();
        builder.Property(w => w.Code).HasMaxLength(20).IsRequired();
        builder.Property(w => w.Name).HasMaxLength(140).IsRequired();
        builder.Property<List<WorkstationCostComponent>>("_components").HasColumnName("components").IsJsonList();
        builder.Ignore(w => w.Components);
        builder.Ignore(w => w.HourRate);
        builder.Property(w => w.CreatedBy).HasMaxLength(140);
        builder.Property(w => w.ModifiedBy).HasMaxLength(140);
        builder.Ignore(w => w.DomainEvents);
    }
}

internal sealed class BomConfiguration : IEntityTypeConfiguration<Bom>
{
    public void Configure(EntityTypeBuilder<Bom> builder)
    {
        builder.ToTable("bom");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.HasIndex(b => new { b.CompanyId, b.ItemId, b.Version }).IsUnique();
        builder.Property(b => b.ItemCode).HasMaxLength(60).IsRequired();
        builder.Property(b => b.ItemName).HasMaxLength(140).IsRequired();
        builder.Property(b => b.Uom).HasMaxLength(20).IsRequired();
        builder.Property(b => b.Quantity).HasPrecision(18, 3);
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.Remark).HasMaxLength(500);
        builder.Property<List<BomMaterial>>("_materials").HasColumnName("materials").IsJsonList();
        builder.Property<List<BomOperation>>("_operations").HasColumnName("operations").IsJsonList();
        builder.Property<List<BomOutput>>("_outputs").HasColumnName("outputs").IsJsonList();
        builder.Ignore(b => b.Materials);
        builder.Ignore(b => b.Operations);
        builder.Ignore(b => b.Outputs);
        builder.Ignore(b => b.Name);
        builder.Property(b => b.CreatedBy).HasMaxLength(140);
        builder.Property(b => b.ModifiedBy).HasMaxLength(140);
        builder.Ignore(b => b.DomainEvents);
    }
}

internal sealed class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> builder)
    {
        builder.ToTable("work_order");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Name).HasMaxLength(60);
        builder.HasIndex(o => new { o.CompanyId, o.Name }).IsUnique();
        builder.HasIndex(o => new { o.CompanyId, o.PostingDate });
        builder.Property(o => o.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.ItemCode).HasMaxLength(60).IsRequired();
        builder.Property(o => o.ItemName).HasMaxLength(140).IsRequired();
        builder.Property(o => o.Uom).HasMaxLength(20).IsRequired();
        builder.Property(o => o.BomName).HasMaxLength(80).IsRequired();
        builder.Property(o => o.Quantity).HasPrecision(18, 3);
        builder.Property(o => o.ProducedQty).HasPrecision(18, 3);
        builder.Property(o => o.PlannedUnitCost).HasPrecision(18, 4);
        builder.Property(o => o.Remark).HasMaxLength(500);
        builder.Property<List<WorkOrderMaterial>>("_materials").HasColumnName("materials").IsJsonList();
        builder.Property<List<WorkOrderOperation>>("_operations").HasColumnName("operations").IsJsonList();
        builder.Property<List<WorkOrderOutput>>("_outputs").HasColumnName("outputs").IsJsonList();
        builder.Property<List<WorkOrderMovement>>("_movements").HasColumnName("movements").IsJsonList();
        builder.Ignore(o => o.Outputs);
        builder.Ignore(o => o.Movements);
        builder.Ignore(o => o.WipBalance);
        builder.Property(o => o.IssuedValue).HasPrecision(18, 2);
        builder.Property(o => o.AbsorbedOperatingCost).HasPrecision(18, 2);
        builder.Property(o => o.ReceivedValue).HasPrecision(18, 2);
        builder.Property(o => o.VarianceValue).HasPrecision(18, 2);
        builder.Ignore(o => o.Materials);
        builder.Ignore(o => o.Operations);
        builder.Ignore(o => o.State);
        builder.Ignore(o => o.DocumentType);
        builder.Property(o => o.CreatedBy).HasMaxLength(140);
        builder.Property(o => o.ModifiedBy).HasMaxLength(140);
        builder.Ignore(o => o.DomainEvents);
    }
}

internal sealed class JobCardConfiguration : IEntityTypeConfiguration<JobCard>
{
    public void Configure(EntityTypeBuilder<JobCard> builder)
    {
        builder.ToTable("job_card");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(60).IsRequired();
        builder.HasIndex(c => new { c.CompanyId, c.Name }).IsUnique();
        builder.HasIndex(c => c.WorkOrderId);
        builder.HasIndex(c => new { c.CompanyId, c.Status });
        builder.Property(c => c.WorkOrderName).HasMaxLength(60).IsRequired();
        builder.Property(c => c.OperationName).HasMaxLength(140).IsRequired();
        builder.Property(c => c.WorkstationCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.ForQty).HasPrecision(18, 3);
        builder.Property(c => c.PlannedMinutes).HasPrecision(18, 2);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property<List<JobCardTimeLog>>("_timeLogs").HasColumnName("time_logs").IsJsonList();
        builder.Ignore(c => c.TimeLogs);
        builder.Ignore(c => c.ActualMinutes);
        builder.Ignore(c => c.CompletedQty);
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class WorkOrderRepository(ManufacturingDbContext db) : IWorkOrderRepository
{
    public Task<WorkOrder?> GetAsync(Guid id, CancellationToken cancellationToken) => db.WorkOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WorkOrder>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.WorkOrders.AsNoTracking().Where(o => o.CompanyId == companyId && o.PostingDate >= from && o.PostingDate <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<JobCard>> JobCardsAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        await db.JobCards.Where(c => c.WorkOrderId == workOrderId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<JobCard?> GetJobCardAsync(Guid id, CancellationToken cancellationToken) => db.JobCards.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<JobCard>> OpenJobCardsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.JobCards.AsNoTracking().Where(c => c.CompanyId == companyId && (c.Status == JobCardStatus.Open || c.Status == JobCardStatus.InProgress))
            .OrderBy(c => c.WorkOrderName).ThenBy(c => c.Sequence).ThenBy(c => c.Machine).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(WorkOrder order) => db.WorkOrders.Add(order);

    public void Add(JobCard card) => db.JobCards.Add(card);
}

internal sealed class ManufacturingNumbers(ManufacturingDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IManufacturingNumbers;

internal sealed class WorkstationRepository(ManufacturingDbContext db) : IWorkstationRepository
{
    public Task<Workstation?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Workstations.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Workstation>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Workstations.AsNoTracking().Where(w => w.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> CodeTakenAsync(Guid companyId, string code, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Workstations.AnyAsync(w => w.CompanyId == companyId && w.Code == code && w.Id != exceptId, cancellationToken);

    public void Add(Workstation workstation) => db.Workstations.Add(workstation);
}

internal sealed class BomRepository(ManufacturingDbContext db) : IBomRepository
{
    public Task<Bom?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Boms.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Bom>> ListAsync(Guid companyId, Guid? itemId, CancellationToken cancellationToken) =>
        await db.Boms.AsNoTracking().Where(b => b.CompanyId == companyId && (itemId == null || b.ItemId == itemId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Bom bom) => db.Boms.Add(bom);

    public void Remove(Bom bom) => db.Boms.Remove(bom);
}

/// <summary>Valuation rates through the capability Stock provides (or the fallback below).</summary>
internal sealed class ItemCosts([FromKeyedServices(ManufacturingModule.Id)] IItemCostLookup lookup) : IItemCosts
{
    public Task<IReadOnlyDictionary<Guid, decimal>> ValuationRatesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        lookup.ValuationRatesAsync(companyId, itemIds, cancellationToken);
}

/// <summary>Without Stock: no valuation rates; BOMs use the estimates on their lines.</summary>
internal sealed class NoItemCosts : IItemCostLookup
{
    public Task<IReadOnlyDictionary<Guid, decimal>> ValuationRatesAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
}

/// <summary>Which permissions guard this module's records, for the files attached to them.</summary>
internal sealed class ManufacturingRecordPermissions(ManufacturingDbContext db) : IRecordPermissions
{
    public async Task<RecordPermissions?> ForAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        if (await db.Boms.AsNoTracking().AnyAsync(b => b.Id == recordId && b.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(ManufacturingPermissions.BomsRead, ManufacturingPermissions.BomsManage);
        }

        if (await db.WorkOrders.AsNoTracking().AnyAsync(o => o.Id == recordId && o.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(ManufacturingPermissions.WorkOrdersRead, ManufacturingPermissions.WorkOrdersManage);
        }

        if (await db.Workstations.AsNoTracking().AnyAsync(w => w.Id == recordId && w.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(ManufacturingPermissions.WorkstationsRead, ManufacturingPermissions.WorkstationsManage);
        }

        return null;
    }
}

internal sealed class ManufacturingMigrator(ManufacturingDbContext db) : IModuleMigrator
{
    public string ModuleId => ManufacturingModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class ManufacturingDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ManufacturingDbContext>
{
    public ManufacturingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ManufacturingDbContext>();
        ManufacturingDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new ManufacturingDbContext(options.Options);
    }
}

/// <summary>Stock movements for work orders through the capability Stock provides (or the fallback below).</summary>
internal sealed class ProductionStockAccess([FromKeyedServices(ManufacturingModule.Id)] IProductionStock stock) : IProductionStockAccess
{
    public bool Available => stock is not NoProductionStock;

    public Task<(ProductionStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken) => stock.IssueAsync(companyId, workOrderNumber, date, lines, cancellationToken);

    public Task<(ProductionStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken) => stock.ReceiveAsync(companyId, workOrderNumber, date, lines, cancellationToken);

    public Task<ProductionStockValues> ValuesAsync(Guid companyId, string workOrderNumber, CancellationToken cancellationToken) =>
        stock.ValuesAsync(companyId, workOrderNumber, cancellationToken);
}

/// <summary>Without Stock: work orders record quantities on themselves.</summary>
internal sealed class NoProductionStock : IProductionStock
{
    public Task<(ProductionStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken) => Task.FromResult<(ProductionStockMovement?, string?)>((null, "Stock is not installed."));

    public Task<(ProductionStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string workOrderNumber, DateOnly date, IReadOnlyList<ProductionStockLine> lines,
        CancellationToken cancellationToken) => Task.FromResult<(ProductionStockMovement?, string?)>((null, "Stock is not installed."));

    public Task<ProductionStockValues> ValuesAsync(Guid companyId, string workOrderNumber, CancellationToken cancellationToken) =>
        Task.FromResult(new ProductionStockValues(0m, 0m));
}
