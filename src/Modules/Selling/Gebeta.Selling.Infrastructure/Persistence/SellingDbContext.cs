using Gebeta.Application;
using Gebeta.Selling.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Orders;
using Gebeta.Selling.Domain.Pricing;
using Gebeta.Selling.Domain.Quotations;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Selling.Infrastructure.Persistence;

/// <summary>Selling's database: PostgreSQL schema <c>selling</c>, with its own migration history.</summary>
public sealed class SellingDbContext(DbContextOptions<SellingDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), ISellingUnitOfWork
{
    public const string SchemaName = "selling";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesQuotation> Quotations => Set<SalesQuotation>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("price_list");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasIndex(l => new { l.CompanyId, l.Name }).IsUnique();
        builder.Property(l => l.Name).HasMaxLength(100).IsRequired();
        builder.Property<List<PriceRule>>("_rules").HasColumnName("rules").IsJsonList();
        builder.Property<List<Guid>>("_customers").HasColumnName("customers").IsJsonList();
        builder.Ignore(l => l.Rules);
        builder.Ignore(l => l.Customers);
        builder.Property(l => l.CreatedBy).HasMaxLength(140);
        builder.Property(l => l.ModifiedBy).HasMaxLength(140);
        builder.Ignore(l => l.DomainEvents);
    }
}

internal sealed class PriceListRepository(SellingDbContext db) : IPriceListRepository
{
    public Task<PriceList?> GetAsync(Guid id, CancellationToken cancellationToken) => db.PriceLists.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PriceList>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.PriceLists.Where(l => l.CompanyId == companyId).OrderByDescending(l => l.IsDefault).ThenBy(l => l.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PriceList list) => db.PriceLists.Add(list);
}

internal sealed class SalesQuotationConfiguration : IEntityTypeConfiguration<SalesQuotation>
{
    public void Configure(EntityTypeBuilder<SalesQuotation> builder)
    {
        builder.ToTable("sales_quotation");
        builder.HasKey(q => q.Id);
        builder.Property(q => q.Id).ValueGeneratedNever();
        builder.Property(q => q.Name).HasMaxLength(60);
        builder.HasIndex(q => new { q.CompanyId, q.Name }).IsUnique();
        builder.HasIndex(q => new { q.CompanyId, q.PostingDate });
        builder.Property(q => q.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(q => q.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(q => q.CustomerName).HasMaxLength(140);
        builder.Property(q => q.ProspectName).HasMaxLength(140);
        builder.Property(q => q.ProspectTin).HasMaxLength(10);
        builder.Property(q => q.DeliveryTerms).HasMaxLength(300);
        builder.Property(q => q.PaymentTerms).HasMaxLength(300);
        builder.Property(q => q.Remark).HasMaxLength(500);
        builder.Property(q => q.LostReason).HasMaxLength(300);
        builder.Property(q => q.OrderNumber).HasMaxLength(60);
        builder.Property<List<QuotationLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(q => q.Lines);
        builder.Ignore(q => q.NetTotal);
        builder.Ignore(q => q.DiscountTotal);
        builder.Ignore(q => q.To);
        builder.Ignore(q => q.DocumentType);
        builder.Property(q => q.CreatedBy).HasMaxLength(140);
        builder.Property(q => q.ModifiedBy).HasMaxLength(140);
        builder.Ignore(q => q.DomainEvents);
    }
}

internal sealed class SalesQuotationRepository(SellingDbContext db) : ISalesQuotationRepository
{
    public Task<SalesQuotation?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Quotations.FirstOrDefaultAsync(q => q.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalesQuotation>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Quotations.AsNoTracking().Where(q => q.CompanyId == companyId && q.PostingDate >= from && q.PostingDate <= to).OrderByDescending(q => q.PostingDate)
            .ThenByDescending(q => q.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SalesQuotation quotation) => db.Quotations.Add(quotation);
}

internal sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable("sales_order");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Name).HasMaxLength(60);
        builder.HasIndex(o => new { o.CompanyId, o.Name }).IsUnique();
        builder.HasIndex(o => new { o.CompanyId, o.PostingDate });
        builder.HasIndex(o => o.CustomerId);
        builder.Property(o => o.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.CustomerName).HasMaxLength(140).IsRequired();
        builder.Property(o => o.Remark).HasMaxLength(300);
        builder.Property<List<SalesOrderLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(o => o.Lines);
        builder.Ignore(o => o.NetTotal);
        builder.Ignore(o => o.DocumentType);
        builder.Property(o => o.CreatedBy).HasMaxLength(140);
        builder.Property(o => o.ModifiedBy).HasMaxLength(140);
        builder.Ignore(o => o.DomainEvents);
    }
}

internal sealed class SalesOrderRepository(SellingDbContext db) : ISalesOrderRepository
{
    public async Task<IReadOnlyList<SalesOrder>> OpenAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.SalesOrders.AsNoTracking().Where(o => o.CompanyId == companyId && o.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && !o.IsClosed).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<SalesOrder?> GetAsync(Guid id, CancellationToken cancellationToken) => db.SalesOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalesOrder>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.SalesOrders.AsNoTracking().Where(o => o.CompanyId == companyId && o.PostingDate >= from && o.PostingDate <= to)
            .OrderByDescending(o => o.PostingDate).ThenByDescending(o => o.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SalesOrder>> OpenForCustomerAsync(Guid companyId, Guid customerId, CancellationToken cancellationToken) =>
        await db.SalesOrders.AsNoTracking()
            .Where(o => o.CompanyId == companyId && o.CustomerId == customerId && o.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && !o.IsClosed)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SalesOrder order) => db.SalesOrders.Add(order);
}

/// <summary>
/// The customer's sales orders not yet billed, for the credit limit (docs/requirements/competitive-features.md #7), with VAT as the customer will pay
/// it. Billing and the VAT rate come from Accounting; without it, nothing counts as billed and orders count at their net amount.
/// </summary>
internal sealed class UnbilledOrdersExposure(ISalesOrderRepository orders, IOrderFulfilment fulfilment, IOrderVat vat) : ICustomerExposureSource
{
    public async Task<CreditExposure> ExposureAsync(Guid companyId, Guid customerId, CancellationToken cancellationToken)
    {
        var open = await orders.OpenForCustomerAsync(companyId, customerId, cancellationToken).ConfigureAwait(false);
        var billed = open.Count == 0
            ? new Dictionary<string, IReadOnlyList<OrderedItemQty>>()
            : await fulfilment.BilledAsync(companyId, open.Select(o => o.Name!).ToList(), cancellationToken).ConfigureAwait(false);
        var vatPercent = open.Count == 0 ? 0m : await vat.VatPercentAsync(companyId, cancellationToken).ConfigureAwait(false);
        var byOrder = open.ToDictionary(o => o.Name!, o => OrderVat.Gross(o.UnbilledAmount(
                (billed.GetValueOrDefault(o.Name!) ?? []).GroupBy(q => q.ItemId).ToDictionary(g => g.Key, g => g.Sum(q => q.Qty))), vatPercent))
            .Where(kv => kv.Value > 0m).ToDictionary(kv => kv.Key, kv => kv.Value);
        return new CreditExposure(SellingModule.Id, "Sales orders not yet billed", byOrder.Values.Sum(), byOrder);
    }
}

internal sealed class SellingNumbers(SellingDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), ISellingNumbers;

/// <summary>Fulfilment through the capabilities other modules provide (or the fallbacks below).</summary>
internal sealed class OrderFulfilment(
    [FromKeyedServices(SellingModule.Id)] ISalesDeliveryLookup deliveries,
    [FromKeyedServices(SellingModule.Id)] ISalesBillingLookup billing) : IOrderFulfilment
{
    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> DeliveredAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken) =>
        deliveries.DeliveredAsync(companyId, orders, cancellationToken);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken) =>
        billing.BilledAsync(companyId, orders, cancellationToken);
}

/// <summary>The VAT rate through the capability Accounting provides (or the fallback below).</summary>
internal sealed class OrderVatRate([FromKeyedServices(SellingModule.Id)] ISalesVatRate rate) : IOrderVat
{
    public Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken) => rate.VatPercentAsync(companyId, cancellationToken);
}

/// <summary>Without Accounting: no VAT is known, so orders count at their net amount.</summary>
internal sealed class NoVat : ISalesVatRate
{
    public Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken) => Task.FromResult(0m);
}

/// <summary>Without Stock: no deliveries are known.</summary>
/// <summary>Without Stock: stock is not tracked, so orders are not checked against it.</summary>
internal sealed class NoStock : ISalesStockLookup
{
    public bool Tracked => false;

    public Task<IReadOnlyList<StockOnHand>> OnHandAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StockOnHand>>([]);
}

internal sealed class StockAvailability([FromKeyedServices(SellingModule.Id)] ISalesStockLookup stock) : IStockAvailability
{
    public bool Tracked => stock.Tracked;

    public Task<IReadOnlyList<StockOnHand>> OnHandAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        stock.OnHandAsync(companyId, itemIds, cancellationToken);
}

internal sealed class NoDeliveries : ISalesDeliveryLookup
{
    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> DeliveredAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>>(new Dictionary<string, IReadOnlyList<OrderedItemQty>>());
}

/// <summary>Without Accounting: no invoices are known.</summary>
internal sealed class NoBilling : ISalesBillingLookup
{
    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>>(new Dictionary<string, IReadOnlyList<OrderedItemQty>>());
}

internal sealed class SellingMigrator(SellingDbContext db) : IModuleMigrator
{
    public string ModuleId => SellingModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class SellingDbContextDesignTimeFactory : IDesignTimeDbContextFactory<SellingDbContext>
{
    public SellingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SellingDbContext>();
        SellingDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new SellingDbContext(options.Options);
    }
}
