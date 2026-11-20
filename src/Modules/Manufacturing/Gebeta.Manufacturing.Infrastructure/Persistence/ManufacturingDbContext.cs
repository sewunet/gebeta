using Gebeta.Application;
using Gebeta.Manufacturing.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Workstations;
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
