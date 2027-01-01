using Gebeta.Accounting.Application;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Accounting.Infrastructure.Persistence;

/// <summary>Accounting's database: PostgreSQL schema <c>accounting</c>, with its own migration history.</summary>
public sealed class AccountingDbContext(DbContextOptions<AccountingDbContext> options, TimeProvider? clock = null)
    : ModuleDbContext(options, clock), IAccountingUnitOfWork
{
    public const string SchemaName = "accounting";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> Journals => Set<JournalEntry>();
    public DbSet<GlEntry> GlEntries => Set<GlEntry>();

    /// <summary>
    /// The lock date, enforced where every ledger row is written (manual journals, invoices, payments, and
    /// journals from Payroll and Cash): no row may be dated on or before the end of the latest closed month.
    /// A journal from another module into a closed month fails its message, which is retried and dead-lettered.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var posting = ChangeTracker.Entries<GlEntry>().Where(e => e.State == EntityState.Added)
            .GroupBy(e => e.Entity.CompanyId).Select(g => (Company: g.Key, Earliest: g.Min(e => e.Entity.PostingDate))).ToList();
        foreach (var (company, earliest) in posting)
        {
            var closed = await Set<PeriodClosing>().AsNoTracking().Where(p => p.CompanyId == company && p.Status == PeriodClosingStatus.Closed)
                .OrderByDescending(p => p.End).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (closed is not null && earliest <= closed.End)
            {
                throw new Gebeta.SharedKernel.DomainException("accounting.period_closed",
                    $"The books are closed up to {closed.End:yyyy-MM-dd} ({closed.Label}); nothing can be posted on {earliest:yyyy-MM-dd}. Reopen the month first.");
            }
        }

        await CheckVatLockAsync(cancellationToken).ConfigureAwait(false);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The VAT lock: once a month's VAT is closed (and the return filed), nothing more may be posted to input VAT or VAT payable in or before that
    /// month, except by the VAT closing itself (its journal, its payment, their reversals).
    /// </summary>
    private async Task CheckVatLockAsync(CancellationToken cancellationToken)
    {
        var vatClosingJournals = ChangeTracker.Entries<JournalEntry>().Where(e => e.Entity.Source == JournalSource.VatClosing).Select(e => e.Entity.Id).ToHashSet();
        var added = ChangeTracker.Entries<GlEntry>().Where(e => e.State == EntityState.Added && !vatClosingJournals.Contains(e.Entity.VoucherId))
            .Select(e => e.Entity).GroupBy(g => g.CompanyId).ToList();
        foreach (var company in added)
        {
            var closed = await Set<Gebeta.Accounting.Domain.Invoicing.VatClosing>().AsNoTracking()
                .Where(v => v.CompanyId == company.Key && v.Status != Gebeta.Accounting.Domain.Invoicing.VatClosingStatus.Cancelled)
                .OrderByDescending(v => v.End).Select(v => new { v.End, v.Label }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (closed is null || company.Min(g => g.PostingDate) > closed.End)
            {
                continue;
            }

            var vatAccounts = await Accounts.AsNoTracking()
                .Where(a => a.CompanyId == company.Key && (a.Code == Gebeta.Accounting.Domain.Invoicing.Invoice.InputVatAccount
                    || a.Code == Gebeta.Accounting.Domain.Invoicing.Invoice.OutputVatAccount))
                .Select(a => a.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (company.FirstOrDefault(g => g.PostingDate <= closed.End && vatAccounts.Contains(g.AccountId)) is { } locked)
            {
                throw new Gebeta.SharedKernel.DomainException("accounting.vat_closed",
                    $"VAT is closed up to {closed.End:yyyy-MM-dd} ({closed.Label}); {locked.VoucherNumber} would change VAT on {locked.PostingDate:yyyy-MM-dd}. "
                    + "Date it after the VAT month, or cancel the VAT closing first.");
            }
        }
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("account");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Code).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Name).HasMaxLength(140).IsRequired();
        builder.Property(a => a.RootType).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(a => new { a.CompanyId, a.Code }).IsUnique();
        builder.Ignore(a => a.IsDebitNormal);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class JournalConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("journal_entry");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.Property(j => j.Name).HasMaxLength(60);
        builder.HasIndex(j => new { j.CompanyId, j.Name }).IsUnique();
        builder.HasIndex(j => new { j.CompanyId, j.PostingDate });
        builder.HasIndex(j => j.SourceId).IsUnique().HasFilter("source_id IS NOT NULL");
        builder.Property(j => j.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.Remark).HasMaxLength(300).IsRequired();
        builder.Property(j => j.SourceNumber).HasMaxLength(60);
        builder.Property<List<JournalLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(j => j.Lines);
        builder.Ignore(j => j.TotalDebit);
        builder.Ignore(j => j.TotalCredit);
        builder.Ignore(j => j.DocumentType);
        builder.Property(j => j.CreatedBy).HasMaxLength(140);
        builder.Property(j => j.ModifiedBy).HasMaxLength(140);
        builder.Ignore(j => j.DomainEvents);
    }
}

internal sealed class GlEntryConfiguration : IEntityTypeConfiguration<GlEntry>
{
    public void Configure(EntityTypeBuilder<GlEntry> builder)
    {
        builder.ToTable("gl_entry");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Debit).HasPrecision(21, 2);
        builder.Property(g => g.Credit).HasPrecision(21, 2);
        builder.Property(g => g.VoucherNumber).HasMaxLength(60).IsRequired();
        builder.Property(g => g.Description).HasMaxLength(300).IsRequired();
        builder.HasIndex(g => new { g.CompanyId, g.PostingDate });
        builder.HasIndex(g => new { g.AccountId, g.PostingDate });
        builder.HasIndex(g => g.VoucherId);
        builder.HasIndex(g => new { g.CompanyId, g.CostCenterId, g.PostingDate }); // profit and loss by cost centre
        builder.Property(g => g.CreatedBy).HasMaxLength(140);
        builder.Property(g => g.ModifiedBy).HasMaxLength(140);
        builder.Ignore(g => g.DomainEvents);
    }
}

internal sealed class AccountRepository(AccountingDbContext db) : IAccountRepository
{
    public async Task<IReadOnlyList<Account>> ListAsync(Guid companyId, CancellationToken cancellationToken)
    {
        // Accounts added in this unit of work (chart just set up) are visible too.
        var saved = await db.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var pending = db.ChangeTracker.Entries<Account>().Where(e => e.State == EntityState.Added && e.Entity.CompanyId == companyId).Select(e => e.Entity);
        return saved.Concat(pending).DistinctBy(a => a.Id).OrderBy(a => a.Code, StringComparer.Ordinal).ToList();
    }

    public Task<bool> AnyAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Accounts.AnyAsync(a => a.CompanyId == companyId, cancellationToken);

    public void Add(Account account) => db.Accounts.Add(account);
}

internal sealed class JournalRepository(AccountingDbContext db) : IJournalRepository
{
    public Task<JournalEntry?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Journals.FirstOrDefaultAsync(j => j.Id == id, cancellationToken);

    public Task<JournalEntry?> FindBySourceAsync(Guid sourceId, CancellationToken cancellationToken) =>
        db.Journals.FirstOrDefaultAsync(j => j.SourceId == sourceId, cancellationToken);

    public async Task<IReadOnlyList<JournalEntry>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Journals.AsNoTracking().Where(j => j.CompanyId == companyId && j.PostingDate >= from && j.PostingDate <= to)
            .OrderBy(j => j.PostingDate).ThenBy(j => j.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(JournalEntry journal) => db.Journals.Add(journal);

    public void Add(IEnumerable<GlEntry> entries) => db.GlEntries.AddRange(entries);

    public async Task<IReadOnlyList<(Guid AccountId, decimal Debit, decimal Credit)>> TotalsAsync(Guid companyId, DateOnly asOf, CancellationToken cancellationToken) =>
        (await db.GlEntries.AsNoTracking().Where(g => g.CompanyId == companyId && g.PostingDate <= asOf)
            .GroupBy(g => g.AccountId)
            .Select(g => new { AccountId = g.Key, Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit) })
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        .Select(x => (x.AccountId, x.Debit, x.Credit)).ToList();

    public async Task<IReadOnlyList<(Guid AccountId, decimal Debit, decimal Credit)>> TotalsBetweenAsync(Guid companyId, DateOnly from, DateOnly to,
        CancellationToken cancellationToken, bool excludeYearEnd = false, (Guid Id, bool IncludeUnassigned)? costCenter = null, JournalSource? excludeSource = null) =>
        (await Filtered(db.GlEntries.AsNoTracking().Where(g => g.CompanyId == companyId && g.PostingDate >= from && g.PostingDate <= to), costCenter)
            .Where(g => !excludeYearEnd || !db.Journals.Any(j => j.Id == g.VoucherId && j.Source == JournalSource.YearEnd))
            .Where(g => excludeSource == null || !db.Journals.Any(j => j.Id == g.VoucherId && j.Source == excludeSource))
            .GroupBy(g => g.AccountId)
            .Select(g => new { AccountId = g.Key, Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit) })
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        .Select(x => (x.AccountId, x.Debit, x.Credit)).ToList();

    private static IQueryable<GlEntry> Filtered(IQueryable<GlEntry> rows, (Guid Id, bool IncludeUnassigned)? costCenter)
    {
        if (costCenter is not { } c)
        {
            return rows;
        }

        var id = c.Id;
        return c.IncludeUnassigned ? rows.Where(g => g.CostCenterId == id || g.CostCenterId == null) : rows.Where(g => g.CostCenterId == id);
    }

    public Task<JournalEntry?> FindSubmittedAsync(Guid companyId, JournalSource source, DateOnly postingDate, CancellationToken cancellationToken) =>
        db.Journals.FirstOrDefaultAsync(j => j.CompanyId == companyId && j.Source == source && j.PostingDate == postingDate && j.DocStatus == DocStatus.Submitted,
            cancellationToken);

    public async Task<IReadOnlyList<GlEntry>> EntriesAsync(Guid companyId, Guid accountId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.GlEntries.AsNoTracking().Where(g => g.CompanyId == companyId && g.AccountId == accountId && g.PostingDate >= from && g.PostingDate <= to)
            .OrderBy(g => g.PostingDate).ThenBy(g => g.CreatedAt).ThenBy(g => g.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class PeriodClosingConfiguration : IEntityTypeConfiguration<PeriodClosing>
{
    public void Configure(EntityTypeBuilder<PeriodClosing> builder)
    {
        builder.ToTable("period_closing");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => new { p.CompanyId, p.End });
        builder.Property(p => p.Label).HasMaxLength(40).IsRequired();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.TotalDebit).HasPrecision(21, 2);
        builder.Property(p => p.TotalCredit).HasPrecision(21, 2);
        builder.Property(p => p.NetProfit).HasPrecision(21, 2);
        builder.Property(p => p.ClosedBy).HasMaxLength(140).IsRequired();
        builder.Property(p => p.ReopenedBy).HasMaxLength(140);
        builder.Property(p => p.ReopenReason).HasMaxLength(300);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class PeriodClosingRepository(AccountingDbContext db) : IPeriodClosingRepository
{
    public Task<PeriodClosing?> LatestClosedAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Set<PeriodClosing>().Where(p => p.CompanyId == companyId && p.Status == PeriodClosingStatus.Closed)
            .OrderByDescending(p => p.End).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PeriodClosing>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<PeriodClosing>().AsNoTracking().Where(p => p.CompanyId == companyId)
            .OrderByDescending(p => p.End).ThenByDescending(p => p.ClosedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PeriodClosing closing) => db.Set<PeriodClosing>().Add(closing);
}

internal sealed class VatClosingConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Invoicing.VatClosing>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Invoicing.VatClosing> builder)
    {
        builder.ToTable("vat_closing");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.HasIndex(v => new { v.CompanyId, v.End });
        builder.HasIndex(v => new { v.CompanyId, v.Start }).IsUnique().HasFilter("status <> 'Cancelled'"); // one closing per month, even when two close at once
        builder.Property(v => v.Label).HasMaxLength(40).IsRequired();
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        foreach (var amount in new[] { "OutputVat", "InputVat", "CreditBroughtForward", "Offset", "Payable", "CreditCarriedForward", "InvoiceOutputVat", "InvoiceInputVat" })
        {
            builder.Property(amount).HasPrecision(21, 2);
        }

        builder.Property(v => v.JournalNumber).HasMaxLength(60);
        builder.Property(v => v.PaymentJournalNumber).HasMaxLength(60);
        builder.Property(v => v.BankAccountCode).HasMaxLength(20);
        builder.Property(v => v.PaymentReference).HasMaxLength(140);
        builder.Property(v => v.CancelReason).HasMaxLength(300);
        builder.Property(v => v.CreatedBy).HasMaxLength(140);
        builder.Property(v => v.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(v => v.DomainEvents);
    }
}

internal sealed class VatClosingRepository(AccountingDbContext db) : Gebeta.Accounting.Domain.Invoicing.IVatClosingRepository
{
    public Task<Gebeta.Accounting.Domain.Invoicing.VatClosing?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Invoicing.VatClosing>().FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public Task<Gebeta.Accounting.Domain.Invoicing.VatClosing?> LatestActiveAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Invoicing.VatClosing>()
            .Where(v => v.CompanyId == companyId && v.Status != Gebeta.Accounting.Domain.Invoicing.VatClosingStatus.Cancelled)
            .OrderByDescending(v => v.End).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.VatClosing>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.VatClosing>().AsNoTracking().Where(v => v.CompanyId == companyId)
            .OrderByDescending(v => v.End).ThenByDescending(v => v.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Gebeta.Accounting.Domain.Invoicing.VatClosing closing) => db.Set<Gebeta.Accounting.Domain.Invoicing.VatClosing>().Add(closing);
}

internal sealed class AccountingNumbers(AccountingDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IAccountingNumbers;

internal sealed class AccountingMigrator(AccountingDbContext db) : IModuleMigrator
{
    public string ModuleId => AccountingModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class AccountingDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AccountingDbContext>
{
    public AccountingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AccountingDbContext>();
        AccountingDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new AccountingDbContext(options.Options);
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Invoicing.Invoice>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Invoicing.Invoice> builder)
    {
        builder.ToTable("invoice");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Name).HasMaxLength(60);
        builder.HasIndex(i => new { i.CompanyId, i.Name }).IsUnique();
        builder.HasIndex(i => new { i.CompanyId, i.Kind, i.PostingDate });
        builder.HasIndex(i => new { i.CompanyId, i.PartyId, i.PostingDate }); // statements of account
        builder.HasIndex(i => new { i.CompanyId, i.Kind, i.DueDate }).HasFilter("outstanding > 0"); // what is overdue (alerts), without reading paid invoices
        builder.Property(i => i.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.PartyName).HasMaxLength(140).IsRequired();
        builder.Property(i => i.PartyTin).HasMaxLength(10);
        builder.Property(i => i.SupplierInvoiceNumber).HasMaxLength(60);
        builder.Property(i => i.ReturnAgainstNumber).HasMaxLength(60);
        builder.Property(i => i.WithholdingReceiptNumber).HasMaxLength(60);
        builder.Property(i => i.PurchaseVoucherNumber).HasMaxLength(60);
        builder.Property(i => i.SellerName).HasMaxLength(140);
        builder.Property(i => i.SellerIdNumber).HasMaxLength(60);
        builder.Property(i => i.SellerAddress).HasMaxLength(200);
        builder.Property(i => i.SellerPhone).HasMaxLength(40);
        builder.Ignore(i => i.NeedsPurchaseVoucher);
        builder.Property(i => i.OrderReference).HasMaxLength(60);
        builder.Property(i => i.MatchAcceptedBy).HasMaxLength(140);
        builder.HasIndex(i => new { i.CompanyId, i.OrderReference }).HasFilter("order_reference IS NOT NULL");
        builder.Property(i => i.WithholdingBase).HasPrecision(21, 2);
        builder.Property(i => i.TotAmount).HasPrecision(21, 2);
        builder.Property(i => i.TotGoodsRatePercent).HasPrecision(5, 2);
        builder.Property(i => i.TotServicesRatePercent).HasPrecision(5, 2);
        builder.Property(i => i.WithholdingRatePercent).HasPrecision(5, 2);
        builder.Ignore(i => i.SupplyType);
        builder.Ignore(i => i.NeedsWithholdingReceipt);
        builder.HasIndex(i => i.ReturnAgainstId).HasFilter("return_against_id IS NOT NULL");
        foreach (var money in new[] { "NetTotal", "VatAmount", "WithholdingAmount", "Outstanding", "PaidAtTill" })
        {
            builder.Property(money).HasPrecision(21, 2);
        }

        builder.Property<List<Gebeta.Accounting.Domain.Invoicing.InvoiceLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Property<List<Gebeta.Accounting.Domain.Invoicing.TillReceipt>>("_tillReceipts").HasColumnName("till_receipts").IsJsonList().HasDefaultValueSql("'[]'");
        builder.Property(i => i.TillShift).HasMaxLength(60);
        builder.HasIndex(i => new { i.CompanyId, i.TillShift }).HasFilter("till_shift IS NOT NULL");
        builder.Ignore(i => i.TillReceipts);
        builder.Ignore(i => i.Owed);
        builder.Ignore(i => i.Lines);
        builder.Ignore(i => i.GrandTotal);
        builder.Ignore(i => i.PayableAmount);
        builder.Ignore(i => i.DocumentType);
        builder.Property(i => i.CreatedBy).HasMaxLength(140);
        builder.Property(i => i.ModifiedBy).HasMaxLength(140);
        // The outstanding amount is changed by payments, notes, advances and tills: a write over a newer one is refused (409), not lost.
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(i => i.DomainEvents);
    }
}

internal sealed class CustomerAdvanceConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance> builder)
    {
        builder.ToTable("customer_advance");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => new { a.CompanyId, a.CustomerId });
        builder.HasIndex(a => new { a.CompanyId, a.OrderReference }).HasFilter("order_reference IS NOT NULL");
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.CustomerName).HasMaxLength(140).IsRequired();
        builder.Property(a => a.Amount).HasPrecision(21, 2);
        builder.Property(a => a.VatPercent).HasPrecision(5, 2);
        builder.Property(a => a.VatAmount).HasPrecision(21, 2);
        builder.Property(a => a.BankAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Reference).HasMaxLength(140);
        builder.Property(a => a.OrderReference).HasMaxLength(60);
        builder.Property<List<Gebeta.Accounting.Domain.Invoicing.AdvanceApplication>>("_applications").HasColumnName("applications").IsJsonList();
        builder.Ignore(a => a.Applications);
        builder.Ignore(a => a.Applied);
        builder.Ignore(a => a.Remaining);
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        // Two invoices settled from one advance at the same moment: the second is refused (409) instead of applying the advance twice and losing
        // the first application from the list.
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class CustomerAdvanceRepository(AccountingDbContext db) : Gebeta.Accounting.Domain.Invoicing.ICustomerAdvanceRepository
{
    public Task<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance>().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance>> ListAsync(Guid companyId, Guid? customerId, string? orderReference, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance>().AsNoTracking()
            .Where(a => a.CompanyId == companyId && (customerId == null || a.CustomerId == customerId) && (orderReference == null || a.OrderReference == orderReference))
            .OrderByDescending(a => a.PostingDate).ThenByDescending(a => a.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance>> ReceivedBetweenAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance>().AsNoTracking()
            .Where(a => a.CompanyId == companyId && a.DocStatus == DocStatus.Submitted).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Gebeta.Accounting.Domain.Invoicing.CustomerAdvance advance) => db.Set<Gebeta.Accounting.Domain.Invoicing.CustomerAdvance>().Add(advance);
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Invoicing.Payment>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Invoicing.Payment> builder)
    {
        builder.HasIndex(p => p.EmployeeAdvanceId).HasFilter("employee_advance_id IS NOT NULL");
        builder.ToTable("payment");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(60);
        builder.HasIndex(p => new { p.CompanyId, p.Name }).IsUnique();
        builder.HasIndex(p => new { p.CompanyId, p.PartyId, p.PostingDate }); // statements of account
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        builder.OwnsMany<Gebeta.Accounting.Domain.Invoicing.PaymentAllocation>("_allocations", a =>
        {
            a.ToTable("payment_allocation");
            a.WithOwner().HasForeignKey("PaymentId");
            a.Property<int>("Id");
            a.HasKey("PaymentId", "Id");
            a.Property(x => x.InvoiceNumber).HasMaxLength(60);
            a.Property(x => x.Amount).HasPrecision(21, 2);
            a.HasIndex(x => x.InvoiceId);
        });
        builder.Ignore(p => p.Allocations);
        builder.Property(p => p.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.PartyName).HasMaxLength(140).IsRequired();
        builder.Property(p => p.Amount).HasPrecision(21, 2);
        builder.Property(p => p.BankAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Reference).HasMaxLength(100);
        builder.Ignore(p => p.DocumentType);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        // Two cancels of one payment at the same moment: the second is refused instead of putting the amount back twice.
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class InvoiceRepository(AccountingDbContext db) : Gebeta.Accounting.Domain.Invoicing.IInvoiceRepository
{
    public Task<Gebeta.Accounting.Domain.Invoicing.Invoice?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Invoice>> ListAsync(Guid companyId, Gebeta.Accounting.Domain.Invoicing.InvoiceKind? kind,
        DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && (kind == null || i.Kind == kind) && i.PostingDate >= from && i.PostingDate <= to)
            .OrderBy(i => i.PostingDate).ThenBy(i => i.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Payment>> PaymentsAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.Payment>().AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.PostingDate >= from && p.PostingDate <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Gebeta.Accounting.Domain.Invoicing.Payment?> GetPaymentAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Invoicing.Payment>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Payment>> PaymentsForInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.Payment>().AsNoTracking()
            .Where(p => EF.Property<List<Gebeta.Accounting.Domain.Invoicing.PaymentAllocation>>(p, "_allocations").Any(a => a.InvoiceId == invoiceId))
            .OrderBy(p => p.PostingDate).ThenBy(p => p.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Invoice>> ReturnsAgainstAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking().Where(i => i.ReturnAgainstId == invoiceId)
            .OrderBy(i => i.PostingDate).ThenBy(i => i.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Invoice>> ForPartyAsync(Guid companyId, Guid partyId, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.PartyId == partyId && i.PostingDate <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, decimal>> BilledAgainstOrderAsync(Guid companyId, string orderNumber, Guid? exceptId, CancellationToken cancellationToken)
    {
        var invoices = await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Kind == Gebeta.Accounting.Domain.Invoicing.InvoiceKind.Purchase && i.DocStatus == DocStatus.Submitted
                && i.OrderReference == orderNumber && i.Id != exceptId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return invoices.SelectMany(i => i.Lines.Where(l => l.ItemId is not null).Select(l => (Item: l.ItemId!.Value, Qty: i.IsReturn ? -l.Quantity : l.Quantity)))
            .GroupBy(x => x.Item).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
    }

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Invoice>> OpenPurchasesDueAsync(Guid companyId, DateOnly dueBy, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Kind == Gebeta.Accounting.Domain.Invoicing.InvoiceKind.Purchase && i.Outstanding > 0m && i.DueDate <= dueBy
                && !i.IsReturn && i.DocStatus == DocStatus.Submitted)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Invoice>> LockAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        // Rows are locked in id order, so two payments over overlapping invoices cannot deadlock. xmin (the row version) is a system column that
        // "*" leaves out, so it is named.
        var array = ids.Distinct().ToArray();
        return await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>()
            .FromSqlInterpolated($"SELECT *, xmin FROM accounting.invoice WHERE id = ANY({array}) ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> SameSupplierInvoiceAsync(Guid companyId, Guid supplierId, string supplierInvoiceNumber, Guid? exceptId, bool submittedOnly,
        CancellationToken cancellationToken)
    {
        // One supplier's numbers are few enough to compare here, ignoring case and surrounding spaces.
        var number = supplierInvoiceNumber.Trim();
        var candidates = await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.PartyId == supplierId && i.Kind == Gebeta.Accounting.Domain.Invoicing.InvoiceKind.Purchase && !i.IsReturn
                && i.Id != exceptId && i.SupplierInvoiceNumber != null
                && (submittedOnly ? i.DocStatus == DocStatus.Submitted : i.DocStatus != DocStatus.Cancelled))
            .Select(i => new { i.Name, i.SupplierInvoiceNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var found = candidates.FirstOrDefault(i => string.Equals(i.SupplierInvoiceNumber!.Trim(), number, StringComparison.OrdinalIgnoreCase));
        return found is null ? null : found.Name ?? "a draft";
    }

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Invoicing.Payment>> PaymentsForPartyAsync(Guid companyId, Guid partyId, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Invoicing.Payment>().AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.PartyId == partyId && p.PostingDate <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Gebeta.Accounting.Domain.Invoicing.Invoice invoice) => db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().Add(invoice);

    public void Add(Gebeta.Accounting.Domain.Invoicing.Payment payment) => db.Set<Gebeta.Accounting.Domain.Invoicing.Payment>().Add(payment);
}

internal sealed class BankAccountConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Banking.BankAccount>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Banking.BankAccount> builder)
    {
        builder.ToTable("bank_account");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Name).HasMaxLength(140).IsRequired();
        builder.Property(b => b.BankName).HasMaxLength(140).IsRequired();
        builder.Property(b => b.AccountNumber).HasMaxLength(40).IsRequired();
        builder.Property(b => b.LedgerAccountCode).HasMaxLength(20).IsRequired();
        builder.HasIndex(b => b.LedgerAccountId).IsUnique();
        builder.HasIndex(b => b.CompanyId);
        builder.Property(b => b.CreatedBy).HasMaxLength(140);
        builder.Property(b => b.ModifiedBy).HasMaxLength(140);
        builder.Ignore(b => b.DomainEvents);
    }
}

internal sealed class BankStatementLineConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Banking.BankStatementLine>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Banking.BankStatementLine> builder)
    {
        builder.ToTable("bank_statement_line");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasIndex(l => new { l.BankAccountId, l.Date });
        builder.Property(l => l.Description).HasMaxLength(300).IsRequired();
        builder.Property(l => l.Reference).HasMaxLength(100);
        builder.Property(l => l.Amount).HasPrecision(21, 2);
        builder.Property(l => l.Balance).HasPrecision(21, 2);
        builder.Property(l => l.CreatedBy).HasMaxLength(140);
        builder.Property(l => l.ModifiedBy).HasMaxLength(140);
        builder.Ignore(l => l.DomainEvents);
    }
}

internal sealed class BankUnmatchLogConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Banking.BankUnmatchLog>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Banking.BankUnmatchLog> builder)
    {
        builder.ToTable("bank_unmatch_log");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasIndex(l => new { l.BankAccountId, l.UnmatchedAt });
        builder.Property(l => l.StatementDescription).HasMaxLength(500).IsRequired();
        builder.Property(l => l.StatementAmount).HasPrecision(21, 2);
        builder.Property(l => l.Vouchers).HasMaxLength(2000).IsRequired();
        builder.Property(l => l.MatchedBy).HasMaxLength(140);
        builder.Property(l => l.Reason).HasMaxLength(500).IsRequired();
        builder.Property(l => l.UnmatchedBy).HasMaxLength(140).IsRequired();
        builder.Ignore(l => l.DomainEvents);
    }
}

internal sealed class BankMatchConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Banking.BankMatch>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Banking.BankMatch> builder)
    {
        builder.ToTable("bank_match");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasIndex(m => m.GlEntryId).IsUnique(); // a ledger row is matched to at most one statement line
        builder.HasIndex(m => new { m.BankAccountId, m.StatementLineId });
        builder.Property(m => m.Amount).HasPrecision(21, 2);
        builder.Property(m => m.CreatedBy).HasMaxLength(140);
        builder.Property(m => m.ModifiedBy).HasMaxLength(140);
        builder.Ignore(m => m.DomainEvents);
    }
}

internal sealed class BankRepository(AccountingDbContext db) : Gebeta.Accounting.Domain.Banking.IBankRepository
{
    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Banking.BankAccount>> ListAccountsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Banking.BankAccount>().AsNoTracking().Where(b => b.CompanyId == companyId).OrderBy(b => b.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Gebeta.Accounting.Domain.Banking.BankAccount?> GetAccountAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Banking.BankAccount>().FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public void Add(Gebeta.Accounting.Domain.Banking.BankAccount account) => db.Set<Gebeta.Accounting.Domain.Banking.BankAccount>().Add(account);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Banking.BankStatementLine>> LinesAsync(Guid bankAccountId, DateOnly from, DateOnly to,
        CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Banking.BankStatementLine>().AsNoTracking()
            .Where(l => l.BankAccountId == bankAccountId && l.Date >= from && l.Date <= to)
            .OrderBy(l => l.Date).ThenBy(l => l.CreatedAt).ThenBy(l => l.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Gebeta.Accounting.Domain.Banking.BankStatementLine?> GetLineAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Banking.BankStatementLine>().AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public void Add(IEnumerable<Gebeta.Accounting.Domain.Banking.BankStatementLine> lines) => db.Set<Gebeta.Accounting.Domain.Banking.BankStatementLine>().AddRange(lines);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Banking.BankMatch>> MatchesAsync(Guid bankAccountId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Banking.BankMatch>().Where(m => m.BankAccountId == bankAccountId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Banking.BankMatch>> MatchesForLineAsync(Guid statementLineId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Banking.BankMatch>().Where(m => m.StatementLineId == statementLineId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(IEnumerable<Gebeta.Accounting.Domain.Banking.BankMatch> matches) => db.Set<Gebeta.Accounting.Domain.Banking.BankMatch>().AddRange(matches);

    public void Remove(IEnumerable<Gebeta.Accounting.Domain.Banking.BankMatch> matches) => db.Set<Gebeta.Accounting.Domain.Banking.BankMatch>().RemoveRange(matches);

    public void Add(Gebeta.Accounting.Domain.Banking.BankUnmatchLog log) => db.Set<Gebeta.Accounting.Domain.Banking.BankUnmatchLog>().Add(log);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Banking.BankUnmatchLog>> UnmatchLogAsync(Guid bankAccountId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Banking.BankUnmatchLog>().AsNoTracking().Where(l => l.BankAccountId == bankAccountId)
            .OrderByDescending(l => l.UnmatchedAt).ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Purchase invoices by id, for Buying to link a transporter's bill to its transport order.</summary>
internal sealed class AccountingPurchaseBills(AccountingDbContext db) : Gebeta.Buying.Contracts.IPurchaseBillLookup
{
    public async Task<IReadOnlyDictionary<Guid, Gebeta.Buying.Contracts.PurchaseBillInfo>> FindAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        var ids = invoiceIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, Gebeta.Buying.Contracts.PurchaseBillInfo>();
        }

        return await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => ids.Contains(i.Id) && i.Kind == Gebeta.Accounting.Domain.Invoicing.InvoiceKind.Purchase)
            .ToDictionaryAsync(i => i.Id, i => new Gebeta.Buying.Contracts.PurchaseBillInfo(i.Id, i.Name, i.CompanyId, i.PartyId, i.DocStatus.ToString(), i.NetTotal, i.IsReturn),
                cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Quantities billed against purchase orders: submitted purchase invoices naming the order; debit notes count negative (for Buying).</summary>
internal sealed class AccountingPurchaseBilling(AccountingDbContext db) : Gebeta.Buying.Contracts.IPurchaseBillingLookup
{
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<Gebeta.Buying.Contracts.OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers,
        CancellationToken cancellationToken)
    {
        var names = orderNumbers.ToList();
        var invoices = await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Kind == Gebeta.Accounting.Domain.Invoicing.InvoiceKind.Purchase && i.DocStatus == DocStatus.Submitted
                && i.OrderReference != null && names.Contains(i.OrderReference))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return invoices.GroupBy(i => i.OrderReference!).ToDictionary(g => g.Key,
            g => (IReadOnlyList<Gebeta.Buying.Contracts.OrderedItemQty>)g
                .SelectMany(i => i.Lines.Where(l => l.ItemId is not null).Select(l => (l.ItemId!.Value, Qty: i.IsReturn ? -l.Quantity : l.Quantity)))
                .GroupBy(x => x.Item1).Select(x => new Gebeta.Buying.Contracts.OrderedItemQty(x.Key, x.Sum(q => q.Qty))).ToList());
    }
}

/// <summary>Quantities invoiced against sales orders: submitted sales invoices naming the order; credit notes count negative (for Selling).</summary>
internal sealed class AccountingSalesBilling(AccountingDbContext db) : Gebeta.Selling.Contracts.ISalesBillingLookup
{
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<Gebeta.Selling.Contracts.OrderedItemQty>>> BilledAsync(Guid companyId, IReadOnlyCollection<string> orderNumbers,
        CancellationToken cancellationToken)
    {
        var names = orderNumbers.ToList();
        var invoices = await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.Kind == Gebeta.Accounting.Domain.Invoicing.InvoiceKind.Sales && i.DocStatus == DocStatus.Submitted
                && i.OrderReference != null && names.Contains(i.OrderReference))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return invoices.GroupBy(i => i.OrderReference!).ToDictionary(g => g.Key,
            g => (IReadOnlyList<Gebeta.Selling.Contracts.OrderedItemQty>)g
                .SelectMany(i => i.Lines.Where(l => l.ItemId is not null).Select(l => (l.ItemId!.Value, Qty: i.IsReturn ? -l.Quantity : l.Quantity)))
                .GroupBy(x => x.Item1).Select(x => new Gebeta.Selling.Contracts.OrderedItemQty(x.Key, x.Sum(q => q.Qty))).ToList());
    }
}

/// <summary>
/// What a customer still owes on submitted sales invoices (opening invoices included; credit notes have already reduced the invoice they return), for the
/// credit limit (docs/requirements/competitive-features.md #7).
/// </summary>
internal sealed class UnpaidInvoicesExposure(AccountingDbContext db) : Gebeta.Application.ICustomerExposureSource
{
    public async Task<Gebeta.Application.CreditExposure> ExposureAsync(Guid companyId, Guid customerId, CancellationToken cancellationToken)
    {
        var owed = await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.PartyId == customerId && i.Kind == Gebeta.Accounting.Domain.Invoicing.InvoiceKind.Sales
                && i.DocStatus == DocStatus.Submitted && !i.IsReturn)
            .SumAsync(i => i.Outstanding, cancellationToken).ConfigureAwait(false);
        return new Gebeta.Application.CreditExposure(AccountingModule.Id, "Unpaid sales invoices", owed, new Dictionary<string, decimal>());
    }
}

/// <summary>For Restaurant: whether an outlet's accounts exist, and the invoices made for its shifts.</summary>
internal sealed class AccountingRestaurantLedger(AccountingDbContext db, ChartSetup chart) : Gebeta.Restaurant.Contracts.IRestaurantLedger
{
    public async Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        if (await chart.EnsureAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var known = await db.Set<Account>().AsNoTracking().Where(a => a.CompanyId == companyId && !a.IsGroup).Select(a => a.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
        return codes.FirstOrDefault(c => !known.Contains(c));
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> InvoicesAsync(Guid companyId, IReadOnlyCollection<string> shiftNumbers, CancellationToken cancellationToken)
    {
        var numbers = shiftNumbers.ToList();
        var found = await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == companyId && i.TillShift != null && numbers.Contains(i.TillShift)).OrderBy(i => i.Name).Select(i => new { i.TillShift, i.Name })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.GroupBy(i => i.TillShift!).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(i => i.Name ?? string.Empty).ToList());
    }
}

/// <summary>Whether Sugar's settings name accounts one can post to, and the withholding Accounting applies on goods bought.</summary>
internal sealed class AccountingSugarLedger(AccountingDbContext db, ChartSetup chart, AccountingOptions options, Gebeta.Application.ICompanyDirectory companies)
    : Gebeta.Sugar.Contracts.ISugarLedger
{
    public bool Available => true;

    public async Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        if (await chart.EnsureAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var known = await db.Set<Account>().AsNoTracking().Where(a => a.CompanyId == companyId && !a.IsGroup).Select(a => a.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
        return codes.FirstOrDefault(c => !known.Contains(c));
    }

    /// <summary>None when the company is not a designated withholding agent.</summary>
    public Task<Gebeta.Sugar.Contracts.SugarWithholding> WithholdingAsync(Guid companyId, CancellationToken cancellationToken) =>
        Task.FromResult(options.IsWithholdingAgent
            ? new Gebeta.Sugar.Contracts.SugarWithholding(options.WithholdingRatePercent, options.WithholdingGoodsThreshold, options.WithholdingNoTinRatePercent)
            : new Gebeta.Sugar.Contracts.SugarWithholding(0m, decimal.MaxValue, 0m));

    public async Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken) =>
        await companies.GetAsync(companyId, cancellationToken).ConfigureAwait(false) is { IsVatRegistered: true } ? options.VatRatePercent : 0m;

    public async Task<IReadOnlyDictionary<Guid, string>> InvoiceNumbersAsync(Guid companyId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return await db.Set<Gebeta.Accounting.Domain.Invoicing.Invoice>().AsNoTracking().Where(i => i.CompanyId == companyId && wanted.Contains(i.Id) && i.Name != null)
            .ToDictionaryAsync(i => i.Id, i => i.Name!, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Whether Savings and Loans' products and counters name accounts one can post to.</summary>
internal sealed class AccountingMicrofinanceLedger(AccountingDbContext db, ChartSetup chart) : Gebeta.Microfinance.Contracts.IMicrofinanceLedger
{
    public async Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        if (await chart.EnsureAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var wanted = codes.Distinct().ToList();
        var known = await db.Set<Account>().AsNoTracking().Where(a => a.CompanyId == companyId && !a.IsGroup && wanted.Contains(a.Code)).Select(a => a.Code)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return wanted.FirstOrDefault(c => !known.Contains(c));
    }

    public async Task<IReadOnlyList<string>> AddAccountsAsync(Guid companyId, IReadOnlyList<Gebeta.Microfinance.Contracts.MicrofinanceAccount> accounts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        await chart.EnsureAsync(companyId, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var added = await chart.AddAsync(companyId, accounts.Select(a => (a.Code, a.Name, Enum.Parse<RootType>(a.Kind), a.ParentCode)).ToList(), cancellationToken)
            .ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return added;
    }
}

/// <summary>The VAT this company charges on sales, for Selling's credit check: the configured rate when the company is VAT-registered, else 0.</summary>
internal sealed class AccountingSalesVatRate(Gebeta.Application.ICompanyDirectory companies, AccountingOptions options) : Gebeta.Selling.Contracts.ISalesVatRate
{
    public async Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken) =>
        await companies.GetAsync(companyId, cancellationToken).ConfigureAwait(false) is { IsVatRegistered: true } ? options.VatRatePercent : 0m;
}

internal sealed class RecurringDocumentConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Recurring.RecurringDocument>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Recurring.RecurringDocument> builder)
    {
        builder.ToTable("recurring_document");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasIndex(t => new { t.CompanyId, t.NextDate });
        builder.Property(t => t.Name).HasMaxLength(140).IsRequired();
        builder.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Calendar).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Frequency).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.PartyName).HasMaxLength(140);
        builder.Property(t => t.Remark).HasMaxLength(500);
        builder.Property(t => t.LastNumber).HasMaxLength(60);
        builder.Property<List<Gebeta.Accounting.Domain.Recurring.RecurringJournalLine>>("_journalLines").HasColumnName("journal_lines").IsJsonList();
        builder.Property<List<Gebeta.Accounting.Domain.Recurring.RecurringInvoiceLine>>("_invoiceLines").HasColumnName("invoice_lines").IsJsonList();
        builder.Ignore(t => t.JournalLines);
        builder.Ignore(t => t.InvoiceLines);
        builder.Ignore(t => t.IsInvoice);
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class RecurringDocumentRepository(AccountingDbContext db) : Gebeta.Accounting.Domain.Recurring.IRecurringDocumentRepository
{
    public Task<Gebeta.Accounting.Domain.Recurring.RecurringDocument?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Recurring.RecurringDocument>().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Recurring.RecurringDocument>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Recurring.RecurringDocument>().Where(t => t.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Gebeta.Accounting.Domain.Recurring.RecurringDocument document) => db.Set<Gebeta.Accounting.Domain.Recurring.RecurringDocument>().Add(document);

    public void Remove(Gebeta.Accounting.Domain.Recurring.RecurringDocument document) => db.Set<Gebeta.Accounting.Domain.Recurring.RecurringDocument>().Remove(document);
}

/// <summary>Orders from Buying for the three-way match, through its capability (or nothing without Buying).</summary>
internal sealed class PurchaseOrdersFromBuying([FromKeyedServices(AccountingModule.Id)] Gebeta.Buying.Contracts.IPurchaseOrderLookup lookup) : IPurchaseOrders
{
    public bool Available => lookup is not NoPurchaseOrders;

    public async Task<OrderForMatch?> FindAsync(Guid companyId, string orderNumber, CancellationToken cancellationToken) =>
        await lookup.FindAsync(companyId, orderNumber, cancellationToken).ConfigureAwait(false) is { } o
            ? new OrderForMatch(o.Number, o.SupplierId, o.SupplierName, o.Status, o.ReceiptsTracked, o.Lines.Select(l => (l.ItemId, l.ItemCode, l.Qty, l.Rate, l.ReceivedQty)).ToList())
            : null;
}

/// <summary>Without Buying: no orders, so purchase invoices are not matched.</summary>
internal sealed class NoPurchaseOrders : Gebeta.Buying.Contracts.IPurchaseOrderLookup
{
    public Task<Gebeta.Buying.Contracts.PurchaseOrderMatch?> FindAsync(Guid companyId, string orderNumber, CancellationToken cancellationToken) =>
        Task.FromResult<Gebeta.Buying.Contracts.PurchaseOrderMatch?>(null);
}

internal sealed class BudgetConfiguration : IEntityTypeConfiguration<Gebeta.Accounting.Domain.Budgets.Budget>
{
    public void Configure(EntityTypeBuilder<Gebeta.Accounting.Domain.Budgets.Budget> builder)
    {
        builder.ToTable("budget");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.HasIndex(b => new { b.CompanyId, b.YearStart, b.Name }).IsUnique();
        builder.Property(b => b.Name).HasMaxLength(140).IsRequired();
        builder.Property(b => b.FiscalYear).HasMaxLength(20).IsRequired();
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.ApprovedBy).HasMaxLength(140);
        builder.Property<List<Gebeta.Accounting.Domain.Budgets.BudgetLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(b => b.Lines);
        builder.Property(b => b.CreatedBy).HasMaxLength(140);
        builder.Property(b => b.ModifiedBy).HasMaxLength(140);
        builder.Ignore(b => b.DomainEvents);
    }
}

internal sealed class BudgetRepository(AccountingDbContext db) : Gebeta.Accounting.Domain.Budgets.IBudgetRepository
{
    public Task<Gebeta.Accounting.Domain.Budgets.Budget?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Budgets.Budget>().FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Accounting.Domain.Budgets.Budget>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Accounting.Domain.Budgets.Budget>().AsNoTracking().Where(b => b.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> NameTakenAsync(Guid companyId, DateOnly yearStart, string name, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Accounting.Domain.Budgets.Budget>().AnyAsync(b => b.CompanyId == companyId && b.YearStart == yearStart && b.Name == name, cancellationToken);

    public void Add(Gebeta.Accounting.Domain.Budgets.Budget budget) => db.Set<Gebeta.Accounting.Domain.Budgets.Budget>().Add(budget);

    public void Remove(Gebeta.Accounting.Domain.Budgets.Budget budget) => db.Set<Gebeta.Accounting.Domain.Budgets.Budget>().Remove(budget);
}
