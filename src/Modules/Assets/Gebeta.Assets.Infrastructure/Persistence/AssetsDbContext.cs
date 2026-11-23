using Gebeta.Assets.Application;
using Gebeta.Assets.Domain;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Assets.Infrastructure.Persistence;

/// <summary>Assets' database: PostgreSQL schema <c>assets</c>, with its own migration history.</summary>
public sealed class AssetsDbContext(DbContextOptions<AssetsDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IAssetsUnitOfWork
{
    public const string SchemaName = "assets";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<AssetCategory> Categories => Set<AssetCategory>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<DepreciationRun> Runs => Set<DepreciationRun>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class AssetCategoryConfiguration : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> builder)
    {
        builder.ToTable("asset_category");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasIndex(c => new { c.CompanyId, c.Code }).IsUnique();
        builder.Property(c => c.Code).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(140).IsRequired();
        builder.Property(c => c.AssetAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.AccumulatedDepreciationAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.DepreciationExpenseAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Method).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.TaxClass).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.DecliningRatePercent).HasPrecision(7, 4);
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("asset");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => a.CategoryId);
        builder.HasIndex(a => a.ParentAssetId).HasFilter("parent_asset_id IS NOT NULL");
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Description).HasMaxLength(200).IsRequired();
        builder.Property(a => a.TagNumber).HasMaxLength(60);
        builder.Property(a => a.Location).HasMaxLength(140);
        builder.Property(a => a.Custodian).HasMaxLength(140);
        builder.Property(a => a.PurchaseReference).HasMaxLength(60);
        builder.Property(a => a.Cost).HasPrecision(21, 2);
        builder.Property(a => a.ResidualValue).HasPrecision(21, 2);
        builder.Property(a => a.OpeningAccumulatedDepreciation).HasPrecision(21, 2);
        builder.Property(a => a.AccumulatedDepreciation).HasPrecision(21, 2);
        builder.Property(a => a.DisposalProceeds).HasPrecision(21, 2);
        builder.Property(a => a.DecliningRatePercent).HasPrecision(7, 4);
        builder.Property(a => a.Method).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.DisposalMethod).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.ProceedsAccountCode).HasMaxLength(20);
        builder.Property(a => a.DisposalReason).HasMaxLength(300);
        builder.Ignore(a => a.BookValue);
        builder.Ignore(a => a.IsDisposed);
        builder.Ignore(a => a.IsFullyDepreciated);
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // a run and a disposal of the same asset cannot both win
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class DepreciationRunConfiguration : IEntityTypeConfiguration<DepreciationRun>
{
    public void Configure(EntityTypeBuilder<DepreciationRun> builder)
    {
        builder.ToTable("depreciation_run");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Number).HasMaxLength(60);
        builder.HasIndex(r => new { r.CompanyId, r.Start }).IsUnique().HasFilter("status = 'Posted'"); // one posted run per month
        builder.Property(r => r.Label).HasMaxLength(40).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.CancelReason).HasMaxLength(300);
        builder.Property<List<DepreciationLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(r => r.Lines);
        builder.Ignore(r => r.Total);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class AssetRepository(AssetsDbContext db) : IAssetRepository
{
    public Task<AssetCategory?> GetCategoryAsync(Guid id, CancellationToken cancellationToken) => db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AssetCategory>> ListCategoriesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Categories.AsNoTracking().Where(c => c.CompanyId == companyId).OrderBy(c => c.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(AssetCategory category) => db.Categories.Add(category);

    public Task<Asset?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Assets.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Asset>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Assets.AsNoTracking().Where(a => a.CompanyId == companyId).OrderBy(a => a.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Asset>> InUseAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Assets.Where(a => a.CompanyId == companyId && a.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && a.DisposedOn == null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Asset>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.ToList();
        return await db.Assets.Where(a => list.Contains(a.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(Asset asset) => db.Assets.Add(asset);

    public Task<DepreciationRun?> GetRunAsync(Guid id, CancellationToken cancellationToken) => db.Runs.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<DepreciationRun?> LatestPostedRunAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Runs.FromSqlInterpolated($"SELECT * FROM assets.depreciation_run WHERE company_id = {companyId} AND status = 'Posted' ORDER BY \"end\" DESC LIMIT 1 FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DepreciationRun>> ListRunsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Runs.AsNoTracking().Where(r => r.CompanyId == companyId).OrderByDescending(r => r.End).ThenByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(DepreciationRun run) => db.Runs.Add(run);
}

/// <summary>Which permissions guard an asset, for its attachments (/api/attachments).</summary>
internal sealed class AssetsRecordPermissions(AssetsDbContext db) : Gebeta.Application.IRecordPermissions
{
    public async Task<Gebeta.Application.RecordPermissions?> ForAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken) =>
        await db.Assets.AsNoTracking().AnyAsync(a => a.Id == recordId && a.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
            ? new Gebeta.Application.RecordPermissions(Gebeta.Assets.Contracts.AssetsPermissions.Read, Gebeta.Assets.Contracts.AssetsPermissions.Manage)
            : null;
}

internal sealed class AssetsNumbers(AssetsDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IAssetsNumbers;

internal sealed class AssetsMigrator(AssetsDbContext db) : IModuleMigrator
{
    public string ModuleId => AssetsModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class AssetsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AssetsDbContext>
{
    public AssetsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AssetsDbContext>();
        AssetsDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new AssetsDbContext(options.Options);
    }
}
