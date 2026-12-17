using Gebeta.Buying.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Agreements;
using Gebeta.Buying.Domain.Imports;
using Gebeta.Buying.Domain.Orders;
using Gebeta.Buying.Domain.Quotations;
using Gebeta.Buying.Domain.Tenders;
using Gebeta.Buying.Domain.Transport;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Buying.Infrastructure.Persistence;

/// <summary>Buying's database: PostgreSQL schema <c>buying</c>, with its own migration history.</summary>
public sealed class BuyingDbContext(DbContextOptions<BuyingDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IBuyingUnitOfWork
{
    public const string SchemaName = "buying";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<RequestForQuotation> Rfqs => Set<RequestForQuotation>();
    public DbSet<PurchaseApprovalPolicy> ApprovalPolicies => Set<PurchaseApprovalPolicy>();
    public DbSet<BlanketAgreement> BlanketAgreements => Set<BlanketAgreement>();
    public DbSet<LetterOfCredit> LettersOfCredit => Set<LetterOfCredit>();
    public DbSet<Tender> Tenders => Set<Tender>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_order");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Name).HasMaxLength(60);
        builder.HasIndex(o => new { o.CompanyId, o.Name }).IsUnique();
        builder.HasIndex(o => new { o.CompanyId, o.PostingDate });
        builder.HasIndex(o => o.SupplierId);
        builder.HasIndex(o => o.AgreementId);
        builder.Property(o => o.MaterialRequestNumber).HasMaxLength(60);
        builder.HasIndex(o => new { o.CompanyId, o.MaterialRequestNumber }).HasFilter("material_request_number IS NOT NULL");
        builder.HasOne<BlanketAgreement>().WithMany().HasForeignKey(o => o.AgreementId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(o => o.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.SupplierName).HasMaxLength(140).IsRequired();
        builder.Property(o => o.Remark).HasMaxLength(300);
        builder.Property<List<PurchaseOrderLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Property(o => o.RfqNumber).HasMaxLength(60);
        builder.Property(o => o.Approval).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ApprovalStatus.NotRequired).HasSentinel(ApprovalStatus.NotRequired);
        builder.Property(o => o.ApprovalRequestedBy).HasMaxLength(140);
        builder.Property(o => o.ApprovedBy).HasMaxLength(140);
        builder.Property(o => o.RejectReason).HasMaxLength(500);
        builder.Ignore(o => o.Lines);
        builder.Ignore(o => o.NetTotal);
        builder.Ignore(o => o.DocumentType);
        builder.Property(o => o.CreatedBy).HasMaxLength(140);
        builder.Property(o => o.ModifiedBy).HasMaxLength(140);
        builder.Ignore(o => o.DomainEvents);
    }
}

internal sealed class BlanketAgreementConfiguration : IEntityTypeConfiguration<BlanketAgreement>
{
    public void Configure(EntityTypeBuilder<BlanketAgreement> builder)
    {
        builder.ToTable("blanket_agreement");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => new { a.CompanyId, a.PostingDate });
        builder.HasIndex(a => a.SupplierId);
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.SupplierName).HasMaxLength(140).IsRequired();
        builder.Property(a => a.AmountLimit).HasPrecision(21, 6);
        builder.Property(a => a.Remark).HasMaxLength(300);
        builder.Property<List<AgreementLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(a => a.Lines);
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class LetterOfCreditConfiguration : IEntityTypeConfiguration<LetterOfCredit>
{
    public void Configure(EntityTypeBuilder<LetterOfCredit> builder)
    {
        builder.ToTable("letter_of_credit");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasIndex(l => new { l.CompanyId, l.Number }).IsUnique();
        builder.HasIndex(l => l.OrderId).IsUnique().HasFilter("status <> 'Cancelled'"); // one LC pays one order
        builder.Property(l => l.Number).HasMaxLength(60).IsRequired();
        builder.Property(l => l.SupplierName).HasMaxLength(140).IsRequired();
        builder.Property(l => l.Bank).HasMaxLength(140).IsRequired();
        builder.Property(l => l.Currency).HasMaxLength(3).IsRequired();
        builder.Property(l => l.OrderNumber).HasMaxLength(60).IsRequired();
        builder.Property(l => l.ForeignAmount).HasPrecision(18, 2);
        builder.Property(l => l.ExchangeRate).HasPrecision(18, 4);
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property<List<LcCost>>("_costs").HasColumnName("costs").IsJsonList();
        builder.Ignore(l => l.Costs);
        builder.Ignore(l => l.FobValue);
        builder.Ignore(l => l.CifValue);
        builder.Ignore(l => l.LandedCosts);
        builder.Ignore(l => l.LandedValue);
        builder.Ignore(l => l.RecoverableTaxes);
        builder.Ignore(l => l.MarginDeposited);
        builder.Property(l => l.CreatedBy).HasMaxLength(140);
        builder.Property(l => l.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(l => l.DomainEvents);
    }
}

internal sealed class TenderConfiguration : IEntityTypeConfiguration<Tender>
{
    public void Configure(EntityTypeBuilder<Tender> builder)
    {
        builder.ToTable("tender");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(60);
        builder.HasIndex(t => new { t.CompanyId, t.Name }).IsUnique();
        builder.Property(t => t.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Title).HasMaxLength(200).IsRequired();
        builder.Property(t => t.TechnicalWeight).HasPrecision(5, 2);
        builder.Property(t => t.PriceWeight).HasPrecision(5, 2);
        builder.Property(t => t.MinimumTechnicalScore).HasPrecision(5, 2);
        builder.Property(t => t.OrderNumber).HasMaxLength(60);
        builder.Property<List<TenderLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Property<List<TenderCriterion>>("_criteria").HasColumnName("criteria").IsJsonList();
        builder.Property<List<string>>("_committee").HasColumnName("committee").IsJsonList();
        builder.Property<List<Bid>>("_bids").HasColumnName("bids").IsJsonList();
        builder.Property<List<BidDocumentSale>>("_documentSales").HasColumnName("document_sales").IsJsonList();
        builder.Ignore(t => t.DocumentSales);
        builder.Property(t => t.BidType).HasConversion<string>().HasMaxLength(30);
        builder.Property(t => t.BidDocumentPrice).HasPrecision(18, 2);
        builder.Ignore(t => t.Lines);
        builder.Ignore(t => t.Criteria);
        builder.Ignore(t => t.Committee);
        builder.Ignore(t => t.Bids);
        builder.Ignore(t => t.Stage);
        builder.Ignore(t => t.PossiblePoints);
        builder.Ignore(t => t.DocumentType);
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // two committee members scoring at once both count
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class TransportOrderConfiguration : IEntityTypeConfiguration<TransportOrder>
{
    public void Configure(EntityTypeBuilder<TransportOrder> builder)
    {
        builder.ToTable("transport_order");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Name).HasMaxLength(60);
        builder.HasIndex(o => new { o.CompanyId, o.Name }).IsUnique();
        builder.HasIndex(o => new { o.CompanyId, o.PostingDate });
        builder.Property(o => o.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.TransporterName).HasMaxLength(140).IsRequired();
        builder.Property(o => o.PlateNumber).HasMaxLength(30);
        builder.Property(o => o.DriverName).HasMaxLength(140);
        builder.Property(o => o.DriverPhone).HasMaxLength(30);
        builder.Property(o => o.PurchaseOrderNumber).HasMaxLength(60);
        builder.Property(o => o.DispatchReference).HasMaxLength(60);
        builder.Property(o => o.FromPlace).HasMaxLength(200);
        builder.Property(o => o.DistanceKm).HasPrecision(8, 1);
        builder.Property(o => o.RatePerQuintalKm).HasPrecision(12, 4);
        builder.Property(o => o.Quintals).HasPrecision(12, 2);
        builder.Property(o => o.InvoiceNumber).HasMaxLength(60);
        builder.Property(o => o.Remark).HasMaxLength(300);
        builder.Property<List<TransportLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Property<List<DestinationChange>>("_changes").HasColumnName("destination_changes").IsJsonList();
        builder.Ignore(o => o.Lines);
        builder.Ignore(o => o.Changes);
        builder.Ignore(o => o.Amount);
        builder.Ignore(o => o.Stage);
        builder.Ignore(o => o.DocumentType);
        builder.Property(o => o.CreatedBy).HasMaxLength(140);
        builder.Property(o => o.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(o => o.DomainEvents);
    }
}

internal sealed class RouteDistanceConfiguration : IEntityTypeConfiguration<RouteDistance>
{
    public void Configure(EntityTypeBuilder<RouteDistance> builder)
    {
        builder.ToTable("route_distance");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => new { r.CompanyId, r.FromWarehouseId, r.ToWarehouseId }).IsUnique();
        builder.Property(r => r.DistanceKm).HasPrecision(8, 1);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class TransportRepository(BuyingDbContext db) : ITransportRepository
{
    public Task<TransportOrder?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Set<TransportOrder>().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TransportOrder>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<TransportOrder>().AsNoTracking().Where(o => o.CompanyId == companyId).OrderByDescending(o => o.PostingDate).ThenByDescending(o => o.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(TransportOrder order) => db.Set<TransportOrder>().Add(order);

    public async Task<IReadOnlyList<RouteDistance>> RoutesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<RouteDistance>().Where(r => r.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(RouteDistance route) => db.Set<RouteDistance>().Add(route);

    public void Remove(RouteDistance route) => db.Set<RouteDistance>().Remove(route);
}

/// <summary>Transporters' bills from Accounting (or none, without it).</summary>
internal sealed class TransportBillsFromAccounting([FromKeyedServices(BuyingModule.Id)] IPurchaseBillLookup lookup) : ITransportBills
{
    public Task<IReadOnlyDictionary<Guid, PurchaseBillInfo>> FindAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken) =>
        lookup.FindAsync(invoiceIds, cancellationToken);
}

/// <summary>Without Accounting: no bills are known, so none can be linked.</summary>
internal sealed class NoBills : IPurchaseBillLookup
{
    public Task<IReadOnlyDictionary<Guid, PurchaseBillInfo>> FindAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, PurchaseBillInfo>>(new Dictionary<Guid, PurchaseBillInfo>());
}

internal sealed class SpecificationTemplateConfiguration : IEntityTypeConfiguration<SpecificationTemplate>
{
    public void Configure(EntityTypeBuilder<SpecificationTemplate> builder)
    {
        builder.ToTable("specification_template");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasIndex(t => new { t.CompanyId, t.ItemId }).IsUnique(); // one standard specification per item
        builder.Property(t => t.ItemCode).HasMaxLength(140).IsRequired();
        builder.Property(t => t.ItemName).HasMaxLength(200).IsRequired();
        builder.Property<List<SpecificationComponent>>("_components").HasColumnName("components").IsJsonList();
        builder.Ignore(t => t.Components);
        builder.Ignore(t => t.TotalPoints);
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class SpecificationTemplateRepository(BuyingDbContext db) : ISpecificationTemplateRepository
{
    public async Task<IReadOnlyList<SpecificationTemplate>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<SpecificationTemplate>().Where(t => t.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SpecificationTemplate template) => db.Set<SpecificationTemplate>().Add(template);

    public void Remove(SpecificationTemplate template) => db.Set<SpecificationTemplate>().Remove(template);
}

internal sealed class TenderRepository(BuyingDbContext db) : ITenderRepository
{
    public Task<Tender?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Tenders.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Tender>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Tenders.AsNoTracking().Where(t => t.CompanyId == companyId).OrderByDescending(t => t.PostingDate).ThenByDescending(t => t.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Tender tender) => db.Tenders.Add(tender);
}

internal sealed class LetterOfCreditRepository(BuyingDbContext db) : ILetterOfCreditRepository
{
    public Task<LetterOfCredit?> GetAsync(Guid id, CancellationToken cancellationToken) => db.LettersOfCredit.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LetterOfCredit>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.LettersOfCredit.AsNoTracking().Where(l => l.CompanyId == companyId).OrderByDescending(l => l.OpeningDate).ThenBy(l => l.Number)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> NumberExistsAsync(Guid companyId, string number, CancellationToken cancellationToken) =>
        db.LettersOfCredit.AnyAsync(l => l.CompanyId == companyId && l.Number == number, cancellationToken);

    public Task<LetterOfCredit?> ForOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.LettersOfCredit.AsNoTracking().FirstOrDefaultAsync(l => l.OrderId == orderId && l.Status != LcStatus.Cancelled, cancellationToken);

    public void Add(LetterOfCredit lc) => db.LettersOfCredit.Add(lc);
}

internal sealed class BlanketAgreementRepository(BuyingDbContext db) : IBlanketAgreementRepository
{
    public Task<BlanketAgreement?> GetAsync(Guid id, CancellationToken cancellationToken) => db.BlanketAgreements.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<BlanketAgreement?> GetLockedAsync(Guid id, CancellationToken cancellationToken) =>
        db.BlanketAgreements.FromSqlInterpolated($"SELECT * FROM buying.blanket_agreement WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BlanketAgreement>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.BlanketAgreements.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<BlanketAgreement>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.BlanketAgreements.AsNoTracking().Where(a => a.CompanyId == companyId)
            .OrderByDescending(a => a.PostingDate).ThenByDescending(a => a.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(BlanketAgreement agreement) => db.BlanketAgreements.Add(agreement);
}

internal sealed class PurchaseApprovalPolicyConfiguration : IEntityTypeConfiguration<PurchaseApprovalPolicy>
{
    public void Configure(EntityTypeBuilder<PurchaseApprovalPolicy> builder)
    {
        builder.ToTable("purchase_approval_policy");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => p.CompanyId).IsUnique();
        builder.Property(p => p.Threshold).HasPrecision(18, 2);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class RfqConfiguration : IEntityTypeConfiguration<RequestForQuotation>
{
    public void Configure(EntityTypeBuilder<RequestForQuotation> builder)
    {
        builder.ToTable("request_for_quotation");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(60);
        builder.HasIndex(r => new { r.CompanyId, r.Name }).IsUnique();
        builder.Property(r => r.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.MaterialRequestNumber).HasMaxLength(60);
        builder.Property(r => r.Terms).HasMaxLength(2000);
        builder.Property<List<RfqLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Property<List<Guid>>("_invited").HasColumnName("invited").IsJsonList();
        builder.Property<List<SupplierQuotation>>("_quotations").HasColumnName("quotations").IsJsonList();
        builder.Property<List<LineAward>>("_awards").HasColumnName("awards").IsJsonList();
        builder.Property<List<string>>("_orders").HasColumnName("orders").IsJsonList();
        builder.Ignore(r => r.Lines);
        builder.Ignore(r => r.Invited);
        builder.Ignore(r => r.Quotations);
        builder.Ignore(r => r.Awards);
        builder.Ignore(r => r.Orders);
        builder.Ignore(r => r.DocumentType);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class RfqRepository(BuyingDbContext db) : IRfqRepository
{
    public Task<RequestForQuotation?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Rfqs.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RequestForQuotation>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Rfqs.AsNoTracking().Where(r => r.CompanyId == companyId).OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(RequestForQuotation rfq) => db.Rfqs.Add(rfq);
}

internal sealed class PurchaseOrderRepository(BuyingDbContext db) : IPurchaseOrderRepository
{
    public Task<PurchaseApprovalPolicy?> ApprovalPolicyAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.ApprovalPolicies.FirstOrDefaultAsync(p => p.CompanyId == companyId, cancellationToken);

    public void Add(PurchaseApprovalPolicy policy) => db.ApprovalPolicies.Add(policy);

    public Task<PurchaseOrder?> GetAsync(Guid id, CancellationToken cancellationToken) => db.PurchaseOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PurchaseOrder>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.PurchaseOrders.AsNoTracking().Where(o => o.CompanyId == companyId && o.PostingDate >= from && o.PostingDate <= to)
            .OrderByDescending(o => o.PostingDate).ThenByDescending(o => o.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PurchaseOrder order) => db.PurchaseOrders.Add(order);

    public Task<PurchaseOrder?> FindByNumberAsync(Guid companyId, string number, CancellationToken cancellationToken) =>
        db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(o => o.CompanyId == companyId && o.Name == number, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PurchaseOrder>>> CalledOffAsync(IReadOnlyCollection<Guid> agreementIds, CancellationToken cancellationToken)
    {
        if (agreementIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<PurchaseOrder>>();
        }

        var found = await db.PurchaseOrders.AsNoTracking().Where(o => o.AgreementId != null && agreementIds.Contains(o.AgreementId.Value) && o.DocStatus == DocStatus.Submitted)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.GroupBy(o => o.AgreementId!.Value).ToDictionary(g => g.Key, g => (IReadOnlyList<PurchaseOrder>)g.ToList());
    }
}

internal sealed class BuyingNumbers(BuyingDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IBuyingNumbers;

/// <summary>Fulfilment through the capabilities other modules provide (or the fallbacks below).</summary>
internal sealed class OrderFulfilment(
    [FromKeyedServices(BuyingModule.Id)] IPurchaseReceiptLookup receipts,
    [FromKeyedServices(BuyingModule.Id)] IPurchaseBillingLookup billing) : IOrderFulfilment
{
    public bool ReceiptsTracked => receipts is not NoReceipts;

    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> ReceivedAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken) =>
        receipts.ReceivedAsync(companyId, orders, cancellationToken);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orders, CancellationToken cancellationToken) =>
        billing.BilledAsync(companyId, orders, cancellationToken);
}

/// <summary>Without Stock: no goods received are known.</summary>
internal sealed class MaterialRequestsFromStock([FromKeyedServices(BuyingModule.Id)] IMaterialRequestLookup lookup) : IMaterialRequests
{
    public Task<MaterialRequestInfo?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken) => lookup.FindAsync(companyId, number, cancellationToken);
}

/// <summary>Without Stock there are no material requests to order against.</summary>
internal sealed class NoMaterialRequests : IMaterialRequestLookup
{
    public Task<MaterialRequestInfo?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken) => Task.FromResult<MaterialRequestInfo?>(null);
}

/// <summary>Quantities ordered against material requests: submitted purchase orders naming the request (for Stock).</summary>
internal sealed class PurchaseOrdersForRequests(BuyingDbContext db) : IMaterialRequestOrders
{
    public async Task<IReadOnlyList<RequestOrder>> OrdersAsync(Guid companyId, IReadOnlyCollection<string> requestNumbers, CancellationToken cancellationToken)
    {
        var numbers = requestNumbers.ToList();
        var orders = await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(o => o.CompanyId == companyId && o.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && o.MaterialRequestNumber != null && numbers.Contains(o.MaterialRequestNumber))
            .OrderBy(o => o.PostingDate).ThenBy(o => o.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        return orders.Select(o => new RequestOrder(o.Id, o.Name, o.PostingDate, o.MaterialRequestNumber!,
            o.Lines.GroupBy(l => l.ItemId).Select(x => new OrderedItemQty(x.Key, x.Sum(l => l.Qty))).ToList())).ToList();
    }
}

internal sealed class NoReceipts : IPurchaseReceiptLookup
{
    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> ReceivedAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>>(new Dictionary<string, IReadOnlyList<OrderedItemQty>>());
}

/// <summary>Without Accounting: no bills are known.</summary>
internal sealed class NoBilling : IPurchaseBillingLookup
{
    public Task<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>>>(new Dictionary<string, IReadOnlyList<OrderedItemQty>>());
}

internal sealed class BuyingMigrator(BuyingDbContext db) : IModuleMigrator
{
    public string ModuleId => BuyingModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class BuyingDbContextDesignTimeFactory : IDesignTimeDbContextFactory<BuyingDbContext>
{
    public BuyingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BuyingDbContext>();
        BuyingDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new BuyingDbContext(options.Options);
    }
}

/// <summary>An order and what Stock received against it, for Accounting's check of supplier invoices (three-way match).</summary>
internal sealed class PurchaseOrderLookup(IPurchaseOrderRepository orders, IOrderFulfilment fulfilment,
    [FromKeyedServices(BuyingModule.Id)] IPurchaseReceiptLookup receipts) : IPurchaseOrderLookup
{
    public async Task<PurchaseOrderMatch?> FindAsync(Guid companyId, string orderNumber, CancellationToken cancellationToken)
    {
        var order = await orders.FindByNumberAsync(companyId, orderNumber.Trim(), cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return null;
        }

        var received = (await fulfilment.ReceivedAsync(companyId, [order.Name!], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(order.Name!) ?? [];
        var byItem = received.GroupBy(q => q.ItemId).ToDictionary(g => g.Key, g => g.Sum(q => q.Qty));
        return new PurchaseOrderMatch(order.Id, order.Name!, order.SupplierId, order.SupplierName, order.DocStatus.ToString(), order.IsClosed, receipts is not NoReceipts,
            order.Lines.Select(l => new PurchaseOrderMatchLine(l.ItemId, l.ItemCode, l.Qty, l.Rate, byItem.GetValueOrDefault(l.ItemId))).ToList());
    }
}
