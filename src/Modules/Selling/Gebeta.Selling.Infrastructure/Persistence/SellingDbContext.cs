using Gebeta.Application;
using Gebeta.Selling.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Guarantees;
using Gebeta.Selling.Domain.Margins;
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
    public DbSet<MarginPolicy> MarginPolicies => Set<MarginPolicy>();
    public DbSet<SalesGuarantee> Guarantees => Set<SalesGuarantee>();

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
        builder.Property(q => q.TenderReference).HasMaxLength(100);
        builder.Property(q => q.ProductLine).HasMaxLength(60);
        builder.Property(q => q.BidBondRequired).HasPrecision(21, 6);
        builder.Property(q => q.SalesOwner).HasMaxLength(140);
        builder.Property(q => q.Approval).HasConversion<string>().HasMaxLength(20);
        builder.Property(q => q.ApprovalRequestedBy).HasMaxLength(140);
        builder.Property(q => q.ApprovedBy).HasMaxLength(140);
        builder.HasIndex(q => new { q.CompanyId, q.Approval });
        builder.Property<List<QuotationLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Property<List<QuotationApprovalEvent>>("_approvals").HasColumnName("approvals").IsJsonList();
        builder.Ignore(q => q.Lines);
        builder.Ignore(q => q.Approvals);
        builder.Ignore(q => q.IsTender);
        builder.Ignore(q => q.NeedsApproval);
        builder.Ignore(q => q.CostTotal);
        builder.Ignore(q => q.MarginPercent);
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

internal sealed class MarginPolicyConfiguration : IEntityTypeConfiguration<MarginPolicy>
{
    public void Configure(EntityTypeBuilder<MarginPolicy> builder)
    {
        builder.ToTable("margin_policy");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => p.CompanyId).IsUnique();
        builder.Property(p => p.DefaultMinPercent).HasPrecision(9, 6);
        builder.Property<List<MarginRule>>("_rules").HasColumnName("rules").IsJsonList();
        builder.Ignore(p => p.Rules);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class MarginPolicyRepository(SellingDbContext db) : IMarginPolicyRepository
{
    public Task<MarginPolicy?> GetAsync(Guid companyId, CancellationToken cancellationToken) => db.MarginPolicies.FirstOrDefaultAsync(p => p.CompanyId == companyId, cancellationToken);

    public void Add(MarginPolicy policy) => db.MarginPolicies.Add(policy);
}

internal sealed class SalesGuaranteeConfiguration : IEntityTypeConfiguration<SalesGuarantee>
{
    public void Configure(EntityTypeBuilder<SalesGuarantee> builder)
    {
        builder.ToTable("sales_guarantee");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Name).HasMaxLength(60);
        builder.HasIndex(g => new { g.CompanyId, g.Name }).IsUnique();
        builder.HasIndex(g => new { g.CompanyId, g.State, g.ExpiryDate });
        builder.HasIndex(g => g.QuotationId);
        builder.Property(g => g.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.Form).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.QuotationNumber).HasMaxLength(60);
        builder.Property(g => g.Beneficiary).HasMaxLength(140).IsRequired();
        builder.Property(g => g.Amount).HasPrecision(21, 6);
        builder.Property(g => g.Issuer).HasMaxLength(140).IsRequired();
        builder.Property(g => g.Reference).HasMaxLength(60);
        builder.Property(g => g.Remark).HasMaxLength(500);
        builder.Ignore(g => g.DocumentType);
        builder.Property(g => g.CreatedBy).HasMaxLength(140);
        builder.Property(g => g.ModifiedBy).HasMaxLength(140);
        builder.Ignore(g => g.DomainEvents);
    }
}

internal sealed class SalesGuaranteeRepository(SellingDbContext db) : ISalesGuaranteeRepository
{
    public Task<SalesGuarantee?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Guarantees.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalesGuarantee>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Guarantees.AsNoTracking().Where(g => g.CompanyId == companyId).OrderBy(g => g.State).ThenBy(g => g.ExpiryDate).ThenBy(g => g.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SalesGuarantee>> ForQuotationAsync(Guid quotationId, CancellationToken cancellationToken) =>
        await db.Guarantees.AsNoTracking().Where(g => g.QuotationId == quotationId).OrderBy(g => g.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SalesGuarantee guarantee) => db.Guarantees.Add(guarantee);
}

/// <summary>Bid bonds and guarantees still with the buyer that expire within the threshold's days, or already have: extend them with the issuer or get them back.</summary>
internal sealed class GuaranteesExpiringCondition(SellingDbContext db) : IAlertCondition
{
    public string Id => "selling.guarantees-expiring";
    public string Name => "Bid bonds and guarantees expiring";
    public string Description => "Active bid bonds and performance guarantees that expire within the days set, or have expired while still with the buyer.";
    public string RequiredPermission => SellingPermissions.GuaranteesRead;
    public AlertThreshold? Threshold { get; } = new("days", 14, 1, 90);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var until = context.Today.AddDays(context.Threshold);
        var due = await db.Guarantees.AsNoTracking()
            .Where(g => g.CompanyId == context.CompanyId && g.State == GuaranteeState.Active && g.ExpiryDate <= until)
            .OrderBy(g => g.ExpiryDate).ThenBy(g => g.Name).Take(AlertLimits.MaxItems).ToListAsync(cancellationToken).ConfigureAwait(false);
        return due.Select(g =>
        {
            var days = g.ExpiryDate.DayNumber - context.Today.DayNumber;
            var when = days < 0 ? $"expired {-days} day{(days == -1 ? string.Empty : "s")} ago" : days == 0 ? "expires today" : $"expires in {days} day{(days == 1 ? string.Empty : "s")}";
            var title = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{g.Name} to {g.Beneficiary}: {g.Amount:N2} {when}");
            var body = $"{g.Kind} from {g.Issuer}{(g.Reference is null ? string.Empty : $" ({g.Reference})")}{(g.QuotationNumber is null ? string.Empty : $" for {g.QuotationNumber}")}, expiry {g.ExpiryDate:yyyy-MM-dd}.";

            // The key carries the expiry, so an extended guarantee is announced again when the new date comes near.
            return new AlertItem($"{g.Id:N}:{g.ExpiryDate:yyyyMMdd}", title, body, "SalesGuarantee", g.Id, days < 0 ? NotificationSeverity.Critical : NotificationSeverity.Warning);
        }).ToList();
    }
}

/// <summary>Unit costs through the capability Stock provides (or none).</summary>
internal sealed class QuotationCosts([FromKeyedServices(SellingModule.Id)] ISalesItemCosts costs) : IQuotationCosts
{
    public Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        costs.UnitCostsAsync(companyId, itemIds, cancellationToken);
}

/// <summary>Without Stock: no cost is known.</summary>
internal sealed class NoCosts : ISalesItemCosts
{
    public Task<IReadOnlyDictionary<Guid, decimal>> UnitCostsAsync(Guid companyId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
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
