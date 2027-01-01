using Gebeta.Application;
using Gebeta.Manufacturing.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Maintenance;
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
    public DbSet<MaintenanceRequest> MaintenanceRequests => Set<MaintenanceRequest>();
    public DbSet<MaintenanceDepartment> MaintenanceDepartments => Set<MaintenanceDepartment>();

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
        // Quantities made and values issued and received change with each movement: a write over a newer one is refused (409), not lost.
        builder.Property<uint>("Version").IsRowVersion();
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
        // Its time logs are a list: a log written over a newer card is refused (409), not lost.
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class WorkOrderRepository(ManufacturingDbContext db) : IWorkOrderRepository
{
    public Task<WorkOrder?> GetAsync(Guid id, CancellationToken cancellationToken) => db.WorkOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    // xmin (the row version) is a system column that "*" leaves out, so it is named.
    public Task<WorkOrder?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        db.WorkOrders.FromSql($"SELECT *, xmin FROM manufacturing.work_order WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkOrder>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.WorkOrders.AsNoTracking().Where(o => o.CompanyId == companyId && o.PostingDate >= from && o.PostingDate <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<JobCard>> JobCardsAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        await db.JobCards.Where(c => c.WorkOrderId == workOrderId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<JobCard?> GetJobCardAsync(Guid id, CancellationToken cancellationToken) => db.JobCards.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<JobCard>> OpenJobCardsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.JobCards.AsNoTracking().Where(c => c.CompanyId == companyId && (c.Status == JobCardStatus.Open || c.Status == JobCardStatus.InProgress))
            .OrderBy(c => c.WorkOrderName).ThenBy(c => c.Sequence).ThenBy(c => c.Machine).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<decimal> MinutesOnWorkstationAsync(Guid companyId, Guid workstationId, DateTimeOffset sinceUtc, CancellationToken cancellationToken)
    {
        var since = sinceUtc.ToUniversalTime();
        var cards = await db.JobCards.AsNoTracking().Where(c => c.CompanyId == companyId && c.WorkstationId == workstationId && c.ModifiedAt >= since)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return Math.Round((decimal)cards.SelectMany(c => c.TimeLogs).Where(l => l.To > since)
            .Sum(l => (l.To - (l.From < since ? since : l.From)).TotalMinutes), 2);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> HoursByWorkstationAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var since = from.ToUniversalTime(); // a log is added after it happens, so its card changed after the period began
        var cards = await db.JobCards.AsNoTracking().Where(c => c.CompanyId == companyId && c.ModifiedAt >= since).ToListAsync(cancellationToken).ConfigureAwait(false);
        return cards.GroupBy(c => c.WorkstationId).ToDictionary(g => g.Key, g => Math.Round((decimal)g.SelectMany(c => c.TimeLogs).Where(l => l.To > from && l.From < to)
            .Sum(l => ((l.To < to ? l.To : to) - (l.From > from ? l.From : from)).TotalHours), 2));
    }

    public void Add(WorkOrder order) => db.WorkOrders.Add(order);

    public void Add(JobCard card) => db.JobCards.Add(card);
}

internal sealed class MaintenanceDepartmentConfiguration : IEntityTypeConfiguration<MaintenanceDepartment>
{
    public void Configure(EntityTypeBuilder<MaintenanceDepartment> builder)
    {
        builder.ToTable("maintenance_department");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.HasIndex(d => new { d.CompanyId, d.Code }).IsUnique();
        builder.Property(d => d.Code).HasMaxLength(20).IsRequired();
        builder.Property(d => d.Name).HasMaxLength(140).IsRequired();
        builder.Property(d => d.CreatedBy).HasMaxLength(140);
        builder.Property(d => d.ModifiedBy).HasMaxLength(140);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class MaintenanceRequestConfiguration : IEntityTypeConfiguration<MaintenanceRequest>
{
    public void Configure(EntityTypeBuilder<MaintenanceRequest> builder)
    {
        builder.ToTable("maintenance_request");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(60).IsRequired();
        builder.HasIndex(r => new { r.CompanyId, r.Name }).IsUnique();
        builder.HasIndex(r => new { r.CompanyId, r.RequestDate });
        builder.HasIndex(r => new { r.CompanyId, r.Status });
        builder.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Equipment).HasMaxLength(140).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(2000).IsRequired();
        builder.Property(r => r.RequestedBy).HasMaxLength(140);
        builder.Property(r => r.CompletionNote).HasMaxLength(2000);
        builder.Property<List<MaintenanceLabour>>("_labour").HasColumnName("labour").IsJsonList();
        builder.Property<List<MaintenancePart>>("_parts").HasColumnName("parts").IsJsonList();
        builder.Ignore(r => r.Labour);
        builder.Ignore(r => r.Parts);
        builder.Ignore(r => r.LabourHours);
        builder.Ignore(r => r.PartsValue);
        builder.Ignore(r => r.DowntimeHours);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class MaintenancePlanConfiguration : IEntityTypeConfiguration<MaintenancePlan>
{
    public void Configure(EntityTypeBuilder<MaintenancePlan> builder)
    {
        builder.ToTable("maintenance_plan");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => p.CompanyId);
        builder.Property(p => p.Name).HasMaxLength(140).IsRequired();
        builder.Property(p => p.Equipment).HasMaxLength(140).IsRequired();
        builder.Property(p => p.Work).HasMaxLength(2000).IsRequired();
        builder.Property(p => p.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.EveryRunningHours).HasPrecision(18, 2);
        builder.Property(p => p.OpenRequestNumber).HasMaxLength(60);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class MaintenanceRepository(ManufacturingDbContext db) : IMaintenanceRepository
{
    public Task<MaintenanceRequest?> GetAsync(Guid id, CancellationToken cancellationToken) => db.MaintenanceRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<MaintenanceRequest>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.MaintenanceRequests.AsNoTracking().Where(r => r.CompanyId == companyId && r.RequestDate >= from && r.RequestDate <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(MaintenanceRequest request) => db.MaintenanceRequests.Add(request);

    public async Task<IReadOnlyList<MaintenanceDepartment>> DepartmentsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.MaintenanceDepartments.AsNoTracking().Where(d => d.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<MaintenanceDepartment?> GetDepartmentAsync(Guid id, CancellationToken cancellationToken) => db.MaintenanceDepartments.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public void Add(MaintenanceDepartment department) => db.MaintenanceDepartments.Add(department);

    public async Task<IReadOnlyList<MaintenancePlan>> PlansAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<MaintenancePlan>().Where(p => p.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<MaintenancePlan?> GetPlanAsync(Guid id, CancellationToken cancellationToken) => db.Set<MaintenancePlan>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Add(MaintenancePlan plan) => db.Set<MaintenancePlan>().Add(plan);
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
            return new RecordPermissions(ManufacturingPermissions.BomsRead, ManufacturingPermissions.BomsEdit);
        }

        if (await db.WorkOrders.AsNoTracking().AnyAsync(o => o.Id == recordId && o.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(ManufacturingPermissions.WorkOrdersRead, ManufacturingPermissions.WorkOrdersEdit);
        }

        if (await db.MaintenanceRequests.AsNoTracking().AnyAsync(r => r.Id == recordId && r.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(ManufacturingPermissions.MaintenanceRead, ManufacturingPermissions.MaintenanceRequest);
        }

        if (await db.Workstations.AsNoTracking().AnyAsync(w => w.Id == recordId && w.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(ManufacturingPermissions.WorkstationsRead, ManufacturingPermissions.WorkstationsEdit);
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

    public Task<(ProductionStockMovement? Movement, string? Problem)> IssueToExpenseAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<ProductionStockLine> lines, CancellationToken cancellationToken) => stock.IssueToExpenseAsync(companyId, reference, date, accountCode, lines, cancellationToken);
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

    public Task<(ProductionStockMovement? Movement, string? Problem)> IssueToExpenseAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<ProductionStockLine> lines, CancellationToken cancellationToken) => Task.FromResult<(ProductionStockMovement?, string?)>((null, "Stock is not installed."));
}

/// <summary>Employees' time and completed units on job cards, for Payroll's overtime and piece work: each time log that names an employee, overlapping the period asked for.</summary>
internal sealed class JobCardShopFloorTime(ManufacturingDbContext db) : Gebeta.Payroll.Contracts.IShopFloorTimeLookup
{
    public async Task<IReadOnlyList<Gebeta.Payroll.Contracts.ShopFloorTime>> TimeAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        // Time logs live inside each card; cards made more than a year before the period cannot hold time in it.
        var since = from.ToUniversalTime().AddYears(-1); // the database compares in UTC
        var cards = await db.JobCards.AsNoTracking().Where(c => c.CompanyId == companyId && c.CreatedAt >= since).ToListAsync(cancellationToken).ConfigureAwait(false);
        return cards.SelectMany(c => c.TimeLogs.Where(l => l.EmployeeId is not null && l.From < to && l.To > from)
                .Select(l => new Gebeta.Payroll.Contracts.ShopFloorTime(l.EmployeeId!.Value, l.From, l.To, c.Name, c.OperationName, l.CompletedQty)))
            .OrderBy(t => t.From).ToList();
    }
}

/// <summary>Manufacturing keeps no links to other modules' documents; it recognises its work order and maintenance request numbers (for search).</summary>
internal sealed class ManufacturingRelatedDocuments(ManufacturingDbContext db) : IRelatedDocuments
{
    public Task<IReadOnlyList<RelatedDocument>> ForAsync(Guid companyId, Guid id, string? number, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RelatedDocument>>([]);

    public async Task<RelatedDocument?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken)
    {
        if (await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(o => o.CompanyId == companyId && o.Name == number, cancellationToken).ConfigureAwait(false) is { } order)
        {
            return new RelatedDocument("WorkOrder", order.Id, order.Name, order.PostingDate, order.State.ToString(), null);
        }

        return await db.MaintenanceRequests.AsNoTracking().FirstOrDefaultAsync(r => r.CompanyId == companyId && r.Name == number, cancellationToken).ConfigureAwait(false) is { } request
            ? new RelatedDocument("MaintenanceRequest", request.Id, request.Name, request.RequestDate, request.Status.ToString(), null)
            : null;
    }
}
