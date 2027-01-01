using Gebeta.Microfinance.Application;
using Gebeta.Microfinance.Domain;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Microfinance.Infrastructure.Persistence;

/// <summary>Savings and Loans' database: PostgreSQL schema <c>microfinance</c>, with its own migration history.</summary>
public sealed class MicrofinanceDbContext(DbContextOptions<MicrofinanceDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IMicrofinanceUnitOfWork
{
    public const string SchemaName = "microfinance";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<Member> Members => Set<Member>();
    public DbSet<SavingsProduct> SavingsProducts => Set<SavingsProduct>();
    public DbSet<LoanProduct> LoanProducts => Set<LoanProduct>();
    public DbSet<MicrofinanceSettings> Settings => Set<MicrofinanceSettings>();
    public DbSet<SavingsAccount> Accounts => Set<SavingsAccount>();
    public DbSet<SavingsTransaction> Transactions => Set<SavingsTransaction>();
    public DbSet<InterestRun> InterestRuns => Set<InterestRun>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<LoanGuarantor> Guarantors => Set<LoanGuarantor>();
    public DbSet<LoanInstallment> Installments => Set<LoanInstallment>();
    public DbSet<LoanRepayment> Repayments => Set<LoanRepayment>();
    public DbSet<ProvisionRun> ProvisionRuns => Set<ProvisionRun>();
    public DbSet<LoanRecovery> Recoveries => Set<LoanRecovery>();
    public DbSet<ShareTransaction> ShareTransactions => Set<ShareTransaction>();
    public DbSet<DividendRun> DividendRuns => Set<DividendRun>();
    public DbSet<SmsMessage> SmsMessages => Set<SmsMessage>();
    public DbSet<LoanFollowUp> FollowUps => Set<LoanFollowUp>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal static class Columns
{
    public static void Audit<T>(EntityTypeBuilder<T> builder)
        where T : Entity
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.CreatedBy).HasMaxLength(140);
        builder.Property(e => e.ModifiedBy).HasMaxLength(140);
        builder.Ignore(e => e.DomainEvents);
    }

    public static void Document<T>(EntityTypeBuilder<T> builder)
        where T : DocumentBase
    {
        Audit(builder);
        builder.Property(d => d.Name).HasMaxLength(60);
        builder.HasIndex(d => new { d.CompanyId, d.Name }).IsUnique();
        builder.HasIndex(d => new { d.CompanyId, d.PostingDate });
        builder.HasIndex(d => d.AmendedFromId).HasFilter("amended_from_id IS NOT NULL");
        builder.Property(d => d.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(d => d.DocumentType);
    }

    public static PropertyBuilder<decimal> Money(PropertyBuilder<decimal> property) => property.HasPrecision(21, 2);

    public static PropertyBuilder<decimal?> Money(PropertyBuilder<decimal?> property) => property.HasPrecision(21, 2);

    public static PropertyBuilder<decimal> Rate(PropertyBuilder<decimal> property) => property.HasPrecision(9, 6);

    public static PropertyBuilder<decimal?> Rate(PropertyBuilder<decimal?> property) => property.HasPrecision(9, 6);
}

internal sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> builder)
    {
        builder.ToTable("member");
        Columns.Audit(builder);
        builder.Property(m => m.Number).HasMaxLength(30).IsRequired();
        builder.HasIndex(m => new { m.CompanyId, m.Number }).IsUnique();
        builder.HasIndex(m => new { m.CompanyId, m.NationalId }).IsUnique().HasFilter("national_id IS NOT NULL");
        builder.Property(m => m.FirstName).HasMaxLength(60).IsRequired();
        builder.Property(m => m.FatherName).HasMaxLength(60).IsRequired();
        builder.Property(m => m.GrandfatherName).HasMaxLength(60);
        builder.Ignore(m => m.FullName);
        builder.Property(m => m.Gender).HasMaxLength(10).IsRequired();
        builder.Property(m => m.Phone).HasMaxLength(20);
        builder.Property(m => m.NationalId).HasMaxLength(30);
        builder.Property(m => m.Address).HasMaxLength(200);
        builder.Property(m => m.BranchName).HasMaxLength(140).IsRequired();
        builder.HasIndex(m => new { m.CompanyId, m.BranchId });
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Employer).HasMaxLength(140);
        builder.Property(m => m.GroupName).HasMaxLength(80);
        builder.Property(m => m.Remark).HasMaxLength(500);
        builder.Property(m => m.Language).HasMaxLength(2).IsRequired();
    }
}

internal sealed class SavingsProductConfiguration : IEntityTypeConfiguration<SavingsProduct>
{
    public void Configure(EntityTypeBuilder<SavingsProduct> builder)
    {
        builder.ToTable("savings_product");
        Columns.Audit(builder);
        builder.Property(p => p.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();
        builder.Property(p => p.Name).HasMaxLength(140).IsRequired();
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        Columns.Rate(builder.Property(p => p.AnnualRate));
        Columns.Rate(builder.Property(p => p.InterestTaxRate));
        Columns.Money(builder.Property(p => p.MinimumBalance));
        builder.Property(p => p.AccountCode).HasMaxLength(20).IsRequired();
        builder.Property(p => p.InterestExpenseAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(p => p.TaxAccountCode).HasMaxLength(20).IsRequired();
        Columns.Rate(builder.Property(p => p.EarlyRate));
        builder.Ignore(p => p.Accounts);
    }
}

internal sealed class LoanProductConfiguration : IEntityTypeConfiguration<LoanProduct>
{
    public void Configure(EntityTypeBuilder<LoanProduct> builder)
    {
        builder.ToTable("loan_product");
        Columns.Audit(builder);
        builder.Property(p => p.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();
        builder.Property(p => p.Name).HasMaxLength(140).IsRequired();
        builder.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
        Columns.Rate(builder.Property(p => p.AnnualRate));
        Columns.Rate(builder.Property(p => p.ServiceFeeRate));
        Columns.Rate(builder.Property(p => p.RequiredSavingsRate));
        Columns.Money(builder.Property(p => p.MinAmount));
        Columns.Money(builder.Property(p => p.MaxAmount));
        builder.Property(p => p.PortfolioAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(p => p.InterestIncomeAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(p => p.FeeIncomeAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Frequency).HasConversion<string>().HasMaxLength(20);
        Columns.Rate(builder.Property(p => p.PenaltyRate));
        builder.Property(p => p.PenaltyIncomeAccountCode).HasMaxLength(20).IsRequired();
        Columns.Rate(builder.Property(p => p.MaxDebtServiceRatio));
        builder.Ignore(p => p.Accounts);
    }
}

internal sealed class SettingsConfiguration : IEntityTypeConfiguration<MicrofinanceSettings>
{
    public void Configure(EntityTypeBuilder<MicrofinanceSettings> builder)
    {
        builder.ToTable("microfinance_settings");
        Columns.Audit(builder);
        builder.HasIndex(s => s.CompanyId).IsUnique();
        foreach (var rate in new[] { nameof(MicrofinanceSettings.PassRate), nameof(MicrofinanceSettings.SpecialMentionRate), nameof(MicrofinanceSettings.SubstandardRate),
                     nameof(MicrofinanceSettings.DoubtfulRate), nameof(MicrofinanceSettings.LossRate) })
        {
            builder.Property(rate).HasPrecision(9, 6);
        }

        builder.Property(s => s.ProvisionAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(s => s.ProvisionExpenseAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(s => s.RecoveryIncomeAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(s => s.TakeOnAccountCode).HasMaxLength(20).IsRequired();
        Columns.Money(builder.Property(s => s.ShareValue));
        builder.Property(s => s.ShareCapitalAccountCode).HasMaxLength(20).IsRequired();
        Columns.Rate(builder.Property(s => s.DividendTaxRate));
        builder.Property(s => s.DividendTaxAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(s => s.DividendSourceAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(s => s.SmsSignature).HasMaxLength(40);
        Columns.Money(builder.Property(s => s.CommitteeThreshold));
        builder.Ignore(s => s.ApprovalRules);
        builder.Ignore(s => s.EligibilityRules);
    }
}

internal sealed class SavingsAccountConfiguration : IEntityTypeConfiguration<SavingsAccount>
{
    public void Configure(EntityTypeBuilder<SavingsAccount> builder)
    {
        builder.ToTable("savings_account");
        Columns.Audit(builder);
        builder.Property(a => a.Number).HasMaxLength(30).IsRequired();
        builder.HasIndex(a => new { a.CompanyId, a.Number }).IsUnique();
        builder.HasIndex(a => new { a.MemberId, a.ProductId }).IsUnique().HasFilter("status = 'Open'");
        builder.HasIndex(a => a.ProductId);
        builder.Property(a => a.MemberNumber).HasMaxLength(30).IsRequired();
        builder.Property(a => a.MemberName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.ProductCode).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.BranchName).HasMaxLength(140).IsRequired();
        builder.Property(a => a.AccountCode).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        Columns.Money(builder.Property(a => a.Balance));
        Columns.Rate(builder.Property(a => a.FixedRate));
        Columns.Rate(builder.Property(a => a.EarlyRate));
        builder.HasIndex(a => a.MaturesOn).HasFilter("matures_on IS NOT NULL");

        // PostgreSQL row version: two tellers cannot change the same balance at once.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class SavingsTransactionConfiguration : IEntityTypeConfiguration<SavingsTransaction>
{
    public void Configure(EntityTypeBuilder<SavingsTransaction> builder)
    {
        builder.ToTable("savings_transaction");
        Columns.Document(builder);
        builder.HasIndex(t => new { t.AccountId, t.PostingDate });
        builder.HasIndex(t => t.InterestRunId).HasFilter("interest_run_id IS NOT NULL");
        builder.HasIndex(t => t.DividendRunId).HasFilter("dividend_run_id IS NOT NULL");
        builder.Property(t => t.AccountNumber).HasMaxLength(30).IsRequired();
        builder.Property(t => t.MemberName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
        Columns.Money(builder.Property(t => t.Amount));
        Columns.Money(builder.Property(t => t.GrossInterest));
        Columns.Money(builder.Property(t => t.Tax));
        builder.Property(t => t.CashAccountCode).HasMaxLength(20);
        builder.Property(t => t.Reference).HasMaxLength(60);
        builder.Ignore(t => t.SignedAmount);
    }
}

internal sealed class InterestRunConfiguration : IEntityTypeConfiguration<InterestRun>
{
    public void Configure(EntityTypeBuilder<InterestRun> builder)
    {
        builder.ToTable("interest_run");
        Columns.Document(builder);
        builder.HasIndex(r => new { r.ProductId, r.PostingDate });
        builder.Property(r => r.ProductCode).HasMaxLength(20).IsRequired();
        Columns.Rate(builder.Property(r => r.AnnualRate));
        Columns.Money(builder.Property(r => r.Gross));
        Columns.Money(builder.Property(r => r.Tax));
        builder.Ignore(r => r.To);
        builder.Ignore(r => r.Net);
    }
}

internal sealed class LoanConfiguration : IEntityTypeConfiguration<Loan>
{
    public void Configure(EntityTypeBuilder<Loan> builder)
    {
        builder.ToTable("loan");
        Columns.Document(builder);
        builder.HasIndex(l => new { l.CompanyId, l.Status });
        builder.HasIndex(l => l.MemberId);
        builder.Property(l => l.MemberNumber).HasMaxLength(30).IsRequired();
        builder.Property(l => l.MemberName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.ProductCode).HasMaxLength(20).IsRequired();
        builder.Property(l => l.BranchName).HasMaxLength(140).IsRequired();
        builder.Property(l => l.LoanOfficerName).HasMaxLength(140);
        Columns.Money(builder.Property(l => l.Principal));
        Columns.Rate(builder.Property(l => l.AnnualRate));
        builder.Property(l => l.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Purpose).HasMaxLength(300).IsRequired();
        Columns.Money(builder.Property(l => l.ServiceFee));
        builder.Property(l => l.PortfolioAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(l => l.InterestIncomeAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(l => l.FeeIncomeAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.ApprovedBy).HasMaxLength(140);
        builder.Property(l => l.DisbursedFromAccountCode).HasMaxLength(20);
        Columns.Money(builder.Property(l => l.PrincipalRepaid));
        Columns.Money(builder.Property(l => l.InterestRepaid));
        Columns.Money(builder.Property(l => l.WrittenOffAmount));
        builder.Property(l => l.WriteOffReference).HasMaxLength(120);
        builder.Property(l => l.Frequency).HasConversion<string>().HasMaxLength(20);
        Columns.Rate(builder.Property(l => l.PenaltyRate));
        builder.Property(l => l.PenaltyIncomeAccountCode).HasMaxLength(20).IsRequired();
        Columns.Money(builder.Property(l => l.PenaltyRepaid));
        Columns.Money(builder.Property(l => l.CapitalisedInterest));
        builder.Property(l => l.RescheduleReason).HasMaxLength(300);
        Columns.Money(builder.Property(l => l.RecoveredAmount));
        builder.Property(l => l.TakeOnReference).HasMaxLength(60);
        Columns.Money(builder.Property(l => l.RequestedAmount));
        Columns.Money(builder.Property(l => l.MonthlyIncome));
        Columns.Money(builder.Property(l => l.OtherObligations));
        Columns.Money(builder.Property(l => l.ExistingInstalments));
        Columns.Rate(builder.Property(l => l.DebtServiceRatio));
        Columns.Money(builder.Property(l => l.MaxEligibleAmount));
        Columns.Money(builder.Property(l => l.RecommendedAmount));
        builder.Property(l => l.AppraisalNotes).HasMaxLength(500);
        builder.Property(l => l.AppraisedBy).HasMaxLength(140);
        builder.Property(l => l.CommitteeReference).HasMaxLength(120);
        builder.Property(l => l.ApprovalNote).HasMaxLength(500);
        builder.Property(l => l.RejectedBy).HasMaxLength(140);
        builder.Property(l => l.RejectionReason).HasMaxLength(500);
        builder.Property(l => l.AgreementReference).HasMaxLength(60);
        builder.Property(l => l.AgreementRecordedBy).HasMaxLength(140);
        builder.Ignore(l => l.Outstanding);
        builder.Ignore(l => l.Penalties);

        // Two repayments of one loan cannot change its totals at once.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class LoanGuarantorConfiguration : IEntityTypeConfiguration<LoanGuarantor>
{
    public void Configure(EntityTypeBuilder<LoanGuarantor> builder)
    {
        builder.ToTable("loan_guarantor");
        Columns.Audit(builder);
        builder.HasIndex(g => new { g.LoanId, g.MemberId }).IsUnique();
        builder.HasIndex(g => g.MemberId);
        builder.Property(g => g.MemberNumber).HasMaxLength(30).IsRequired();
        builder.Property(g => g.MemberName).HasMaxLength(200).IsRequired();
        Columns.Money(builder.Property(g => g.Amount));
    }
}

internal sealed class LoanInstallmentConfiguration : IEntityTypeConfiguration<LoanInstallment>
{
    public void Configure(EntityTypeBuilder<LoanInstallment> builder)
    {
        builder.ToTable("loan_installment");
        Columns.Audit(builder);
        builder.HasIndex(i => new { i.LoanId, i.Number }).IsUnique();
        builder.HasIndex(i => i.DueOn);
        Columns.Money(builder.Property(i => i.Principal));
        Columns.Money(builder.Property(i => i.Interest));
        Columns.Money(builder.Property(i => i.PrincipalPaid));
        Columns.Money(builder.Property(i => i.InterestPaid));
        Columns.Money(builder.Property(i => i.InterestWaived));
        Columns.Money(builder.Property(i => i.PenaltyPaid));
        builder.Ignore(i => i.PrincipalLeft);
        builder.Ignore(i => i.InterestLeft);
        builder.Ignore(i => i.Left);
        builder.Ignore(i => i.Settled);
    }
}

internal sealed class LoanRepaymentConfiguration : IEntityTypeConfiguration<LoanRepayment>
{
    public void Configure(EntityTypeBuilder<LoanRepayment> builder)
    {
        builder.ToTable("loan_repayment");
        Columns.Document(builder);
        builder.HasIndex(r => new { r.LoanId, r.PostingDate });
        builder.Property(r => r.LoanNumber).HasMaxLength(60).IsRequired();
        builder.Property(r => r.MemberName).HasMaxLength(200).IsRequired();
        Columns.Money(builder.Property(r => r.Amount));
        Columns.Money(builder.Property(r => r.Principal));
        Columns.Money(builder.Property(r => r.Interest));
        Columns.Money(builder.Property(r => r.Penalty));
        builder.Property(r => r.CashAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(r => r.Reference).HasMaxLength(60);
        builder.Property(r => r.AllocationText).HasColumnName("allocation").HasMaxLength(8000).IsRequired();
        builder.Ignore(r => r.Allocations);
    }
}

internal sealed class ProvisionRunConfiguration : IEntityTypeConfiguration<ProvisionRun>
{
    public void Configure(EntityTypeBuilder<ProvisionRun> builder)
    {
        builder.ToTable("provision_run");
        Columns.Document(builder);
        Columns.Money(builder.Property(r => r.Portfolio));
        Columns.Money(builder.Property(r => r.Required));
        Columns.Money(builder.Property(r => r.BookedBefore));
        builder.Ignore(r => r.Adjustment);
    }
}

internal sealed class LoanRecoveryConfiguration : IEntityTypeConfiguration<LoanRecovery>
{
    public void Configure(EntityTypeBuilder<LoanRecovery> builder)
    {
        builder.ToTable("loan_recovery");
        Columns.Document(builder);
        builder.HasIndex(r => new { r.LoanId, r.PostingDate });
        builder.Property(r => r.LoanNumber).HasMaxLength(60).IsRequired();
        builder.Property(r => r.MemberName).HasMaxLength(200).IsRequired();
        Columns.Money(builder.Property(r => r.Amount));
        builder.Property(r => r.CashAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(r => r.IncomeAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(r => r.Reference).HasMaxLength(60);
    }
}

internal sealed class ShareTransactionConfiguration : IEntityTypeConfiguration<ShareTransaction>
{
    public void Configure(EntityTypeBuilder<ShareTransaction> builder)
    {
        builder.ToTable("share_transaction");
        Columns.Document(builder);
        builder.HasIndex(t => new { t.CompanyId, t.MemberId, t.PostingDate });
        builder.Property(t => t.MemberNumber).HasMaxLength(30).IsRequired();
        builder.Property(t => t.MemberName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
        Columns.Money(builder.Property(t => t.ShareValue));
        Columns.Money(builder.Property(t => t.Amount));
        builder.Property(t => t.CashAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(t => t.ShareCapitalAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(t => t.Reference).HasMaxLength(60);
        builder.Ignore(t => t.SignedShares);
    }
}

internal sealed class DividendRunConfiguration : IEntityTypeConfiguration<DividendRun>
{
    public void Configure(EntityTypeBuilder<DividendRun> builder)
    {
        builder.ToTable("dividend_run");
        Columns.Document(builder);
        Columns.Money(builder.Property(r => r.Declared));
        Columns.Money(builder.Property(r => r.Gross));
        Columns.Money(builder.Property(r => r.Tax));
        Columns.Rate(builder.Property(r => r.TaxRate));
        builder.Property(r => r.Reference).HasMaxLength(120).IsRequired();
        builder.Property(r => r.SavingsProductCode).HasMaxLength(20).IsRequired();
        builder.Ignore(r => r.Net);
    }
}

internal sealed class LoanFollowUpConfiguration : IEntityTypeConfiguration<LoanFollowUp>
{
    public void Configure(EntityTypeBuilder<LoanFollowUp> builder)
    {
        builder.ToTable("loan_follow_up");
        Columns.Audit(builder);
        builder.HasIndex(f => new { f.LoanId, f.Date });
        builder.HasIndex(f => new { f.CompanyId, f.Date });
        builder.Property(f => f.LoanNumber).HasMaxLength(60).IsRequired();
        builder.Property(f => f.MemberName).HasMaxLength(200).IsRequired();
        builder.Property(f => f.BranchName).HasMaxLength(140).IsRequired();
        builder.Property(f => f.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.Contact).HasMaxLength(140);
        builder.Property(f => f.Notes).HasMaxLength(1000);
        Columns.Money(builder.Property(f => f.PromisedAmount));
        Columns.Money(builder.Property(f => f.OverdueThen));
    }
}

internal sealed class SmsMessageConfiguration : IEntityTypeConfiguration<SmsMessage>
{
    public void Configure(EntityTypeBuilder<SmsMessage> builder)
    {
        builder.ToTable("sms_message");
        Columns.Audit(builder);
        builder.HasIndex(m => new { m.LoanId, m.InstallmentNumber, m.Kind }).IsUnique();
        builder.HasIndex(m => new { m.CompanyId, m.CreatedAt });
        builder.Property(m => m.MemberName).HasMaxLength(200).IsRequired();
        builder.Property(m => m.Phone).HasMaxLength(20).IsRequired();
        builder.Property(m => m.LoanNumber).HasMaxLength(60).IsRequired();
        Columns.Money(builder.Property(m => m.Amount));
        builder.Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Language).HasMaxLength(2).IsRequired();
        builder.Property(m => m.Text).HasMaxLength(480).IsRequired();
        builder.Property(m => m.Error).HasMaxLength(300);
    }
}

internal sealed class MicrofinanceRepository(MicrofinanceDbContext db) : IMicrofinanceRepository
{
    public Task<Member?> GetMemberAsync(Guid id, CancellationToken cancellationToken) => db.Members.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Member>> MembersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.Members.Where(m => ids.Contains(m.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Member>> ListMembersAsync(Guid companyId, string? search, Guid? branchId, MemberStatus? status, CancellationToken cancellationToken)
    {
        var query = db.Members.AsNoTracking().Where(m => m.CompanyId == companyId && (branchId == null || m.BranchId == branchId) && (status == null || m.Status == status));
        if (search?.Trim() is { Length: > 0 } text)
        {
            var like = $"%{text.Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            query = query.Where(m => EF.Functions.ILike(m.Number, like) || EF.Functions.ILike(m.FirstName + " " + m.FatherName + " " + (m.GrandfatherName ?? ""), like)
                || (m.Phone != null && EF.Functions.ILike(m.Phone, like)) || (m.NationalId != null && EF.Functions.ILike(m.NationalId, like))
                || (m.GroupName != null && EF.Functions.ILike(m.GroupName, like)));
        }

        return await query.OrderBy(m => m.Number).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> NationalIdTakenAsync(Guid companyId, string nationalId, Guid? exceptMemberId, CancellationToken cancellationToken) =>
        db.Members.AnyAsync(m => m.CompanyId == companyId && m.NationalId == nationalId && m.Id != exceptMemberId, cancellationToken);

    public void Add(Member member) => db.Members.Add(member);

    public Task<SavingsProduct?> GetSavingsProductAsync(Guid id, CancellationToken cancellationToken) => db.SavingsProducts.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SavingsProduct>> ListSavingsProductsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.SavingsProducts.AsNoTracking().Where(p => p.CompanyId == companyId).OrderBy(p => p.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<LoanProduct?> GetLoanProductAsync(Guid id, CancellationToken cancellationToken) => db.LoanProducts.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LoanProduct>> ListLoanProductsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.LoanProducts.AsNoTracking().Where(p => p.CompanyId == companyId).OrderBy(p => p.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> ProductCodeTakenAsync(Guid companyId, string code, CancellationToken cancellationToken) =>
        await db.SavingsProducts.AnyAsync(p => p.CompanyId == companyId && p.Code == code, cancellationToken).ConfigureAwait(false)
        || await db.LoanProducts.AnyAsync(p => p.CompanyId == companyId && p.Code == code, cancellationToken).ConfigureAwait(false);

    public void Add(SavingsProduct product) => db.SavingsProducts.Add(product);

    public void Add(LoanProduct product) => db.LoanProducts.Add(product);

    public Task<MicrofinanceSettings?> GetSettingsAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Settings.FirstOrDefaultAsync(s => s.CompanyId == companyId, cancellationToken);

    public void Add(MicrofinanceSettings settings) => db.Settings.Add(settings);

    public Task<SavingsAccount?> GetAccountAsync(Guid id, CancellationToken cancellationToken) => db.Accounts.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SavingsAccount>> ListAccountsAsync(Guid companyId, Guid? memberId, Guid? productId, Guid? branchId, SavingsAccountStatus? status,
        CancellationToken cancellationToken) =>
        await db.Accounts.AsNoTracking()
            .Where(a => a.CompanyId == companyId && (memberId == null || a.MemberId == memberId) && (productId == null || a.ProductId == productId)
                && (branchId == null || a.BranchId == branchId) && (status == null || a.Status == status))
            .OrderBy(a => a.Number).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SavingsAccount>> AccountsOfProductAsync(Guid productId, CancellationToken cancellationToken) =>
        await db.Accounts.Where(a => a.ProductId == productId).OrderBy(a => a.Number).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> HasOpenAccountAsync(Guid memberId, Guid productId, CancellationToken cancellationToken) =>
        db.Accounts.AnyAsync(a => a.MemberId == memberId && a.ProductId == productId && a.Status == SavingsAccountStatus.Open, cancellationToken);

    public void Add(SavingsAccount account) => db.Accounts.Add(account);

    public Task<SavingsTransaction?> GetTransactionAsync(Guid id, CancellationToken cancellationToken) => db.Transactions.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SavingsTransaction>> TransactionsAsync(Guid accountId, CancellationToken cancellationToken) =>
        await db.Transactions.AsNoTracking().Where(t => t.AccountId == accountId).OrderBy(t => t.PostingDate).ThenBy(t => t.CreatedAt).ThenBy(t => t.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SavingsTransaction>> ListTransactionsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.Transactions.AsNoTracking()
            .Where(t => t.CompanyId == companyId && t.InterestRunId == null && t.DividendRunId == null && (from == null || t.PostingDate >= from) && (to == null || t.PostingDate <= to))
            .OrderByDescending(t => t.PostingDate).ThenByDescending(t => t.Name).Take(2000).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(Guid AccountId, DateOnly Date, decimal Signed)>> MovementsOfProductAsync(Guid productId, DateOnly to, CancellationToken cancellationToken)
    {
        var rows = await (from t in db.Transactions.AsNoTracking()
                          join a in db.Accounts.AsNoTracking() on t.AccountId equals a.Id
                          where a.ProductId == productId && t.DocStatus == DocStatus.Submitted && t.PostingDate <= to
                          select new { t.AccountId, t.PostingDate, t.Kind, t.Amount }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => (r.AccountId, r.PostingDate, r.Kind == SavingsTransactionKind.Withdrawal ? -r.Amount : r.Amount)).ToList();
    }

    public async Task<IReadOnlyList<SavingsTransaction>> TransactionsOfRunAsync(Guid runId, CancellationToken cancellationToken) =>
        await db.Transactions.Where(t => t.InterestRunId == runId).OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SavingsTransaction transaction) => db.Transactions.Add(transaction);

    public Task<InterestRun?> GetInterestRunAsync(Guid id, CancellationToken cancellationToken) => db.InterestRuns.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<InterestRun>> ListInterestRunsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.InterestRuns.AsNoTracking().Where(r => r.CompanyId == companyId).OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<InterestRun?> LatestInterestRunAsync(Guid productId, CancellationToken cancellationToken) =>
        db.InterestRuns.Where(r => r.ProductId == productId && r.DocStatus == DocStatus.Submitted).OrderByDescending(r => r.PostingDate).FirstOrDefaultAsync(cancellationToken);

    public void Add(InterestRun run) => db.InterestRuns.Add(run);

    public Task<Loan?> GetLoanAsync(Guid id, CancellationToken cancellationToken) => db.Loans.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Loan>> ListLoansAsync(Guid companyId, Guid? memberId, LoanStatus? status, Guid? branchId, CancellationToken cancellationToken) =>
        await db.Loans.AsNoTracking()
            .Where(l => l.CompanyId == companyId && (memberId == null || l.MemberId == memberId) && (status == null || l.Status == status) && (branchId == null || l.BranchId == branchId))
            .OrderByDescending(l => l.PostingDate).ThenByDescending(l => l.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Loan>> OpenLoansOfMemberAsync(Guid memberId, CancellationToken cancellationToken) =>
        await db.Loans.AsNoTracking().Where(l => l.MemberId == memberId
                && (l.Status == LoanStatus.Applied || l.Status == LoanStatus.Appraised || l.Status == LoanStatus.Approved || l.Status == LoanStatus.Active))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Loan>> OpenLoansGuaranteedByAsync(Guid memberId, CancellationToken cancellationToken) =>
        await (from g in db.Guarantors.AsNoTracking()
               join l in db.Loans.AsNoTracking() on g.LoanId equals l.Id
               where g.MemberId == memberId && (l.Status == LoanStatus.Approved || l.Status == LoanStatus.Active)
               select l).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LoanGuarantor>> GuarantorsAsync(Guid loanId, CancellationToken cancellationToken) =>
        await db.Guarantors.AsNoTracking().Where(g => g.LoanId == loanId).OrderBy(g => g.MemberNumber).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task ReplaceGuarantorsAsync(Guid loanId, IReadOnlyList<LoanGuarantor> guarantors, CancellationToken cancellationToken)
    {
        db.Guarantors.RemoveRange(await db.Guarantors.Where(g => g.LoanId == loanId).ToListAsync(cancellationToken).ConfigureAwait(false));
        db.Guarantors.AddRange(guarantors);
    }

    public async Task<IReadOnlyList<LoanInstallment>> InstallmentsAsync(Guid loanId, CancellationToken cancellationToken) =>
        await db.Installments.Where(i => i.LoanId == loanId).OrderBy(i => i.Number).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LoanInstallment>> InstallmentsOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken) =>
        loanIds.Count == 0 ? [] : await db.Installments.AsNoTracking().Where(i => loanIds.Contains(i.LoanId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(IEnumerable<LoanInstallment> installments) => db.Installments.AddRange(installments);

    public void Remove(IEnumerable<LoanInstallment> installments) => db.Installments.RemoveRange(installments);

    public async Task RemoveInstallmentsAsync(Guid loanId, CancellationToken cancellationToken) =>
        db.Installments.RemoveRange(await db.Installments.Where(i => i.LoanId == loanId).ToListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<IReadOnlyDictionary<Guid, (decimal Savings, decimal Compulsory)>> SavingsByMemberAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await db.Accounts.AsNoTracking().Where(a => a.CompanyId == companyId).GroupBy(a => a.MemberId)
            .Select(g => new { g.Key, Savings = g.Sum(a => a.Balance), Compulsory = g.Where(a => a.Kind == SavingsKind.Compulsory).Sum(a => a.Balance) })
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Key, r => (r.Savings, r.Compulsory));

    public async Task<IReadOnlyDictionary<Guid, decimal>> OutstandingByMemberAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await db.Loans.AsNoTracking().Where(l => l.CompanyId == companyId && l.Status == LoanStatus.Active).GroupBy(l => l.MemberId)
            .Select(g => new { g.Key, Owed = g.Sum(l => l.Principal + l.CapitalisedInterest - l.PrincipalRepaid) }).ToListAsync(cancellationToken).ConfigureAwait(false))
        .ToDictionary(r => r.Key, r => r.Owed);

    public void Add(Loan loan) => db.Loans.Add(loan);

    public Task<LoanRepayment?> GetRepaymentAsync(Guid id, CancellationToken cancellationToken) => db.Repayments.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LoanRepayment>> RepaymentsAsync(Guid loanId, CancellationToken cancellationToken) =>
        await db.Repayments.AsNoTracking().Where(r => r.LoanId == loanId).OrderBy(r => r.PostingDate).ThenBy(r => r.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LoanRepayment>> RepaymentsOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken) =>
        loanIds.Count == 0 ? [] : await db.Repayments.AsNoTracking().Where(r => loanIds.Contains(r.LoanId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LoanRepayment>> ListRepaymentsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.Repayments.AsNoTracking().Where(r => r.CompanyId == companyId && (from == null || r.PostingDate >= from) && (to == null || r.PostingDate <= to))
            .OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name).Take(2000).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(LoanRepayment repayment) => db.Repayments.Add(repayment);

    public async Task<IReadOnlyList<ProvisionRun>> ListProvisionRunsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.ProvisionRuns.AsNoTracking().Where(r => r.CompanyId == companyId).OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ProvisionRun?> GetProvisionRunAsync(Guid id, CancellationToken cancellationToken) => db.ProvisionRuns.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<(decimal Booked, decimal WrittenOff)> BookedProvisionAsync(Guid companyId, DateOnly on, CancellationToken cancellationToken)
    {
        var booked = await db.ProvisionRuns.Where(r => r.CompanyId == companyId && r.DocStatus == DocStatus.Submitted && r.PostingDate <= on)
            .SumAsync(r => r.Required - r.BookedBefore, cancellationToken).ConfigureAwait(false);
        var writtenOff = await db.Loans.Where(l => l.CompanyId == companyId && l.Status == LoanStatus.WrittenOff && l.WrittenOffOn <= on)
            .SumAsync(l => l.WrittenOffAmount ?? 0m, cancellationToken).ConfigureAwait(false);
        return (booked, writtenOff);
    }

    public void Add(ProvisionRun run) => db.ProvisionRuns.Add(run);

    public Task<LoanRecovery?> GetRecoveryAsync(Guid id, CancellationToken cancellationToken) => db.Recoveries.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LoanRecovery>> RecoveriesAsync(Guid loanId, CancellationToken cancellationToken) =>
        await db.Recoveries.AsNoTracking().Where(r => r.LoanId == loanId).OrderBy(r => r.PostingDate).ThenBy(r => r.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<decimal> RecoveredAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken) =>
        db.Recoveries.Where(r => r.CompanyId == companyId && r.DocStatus == DocStatus.Submitted && r.PostingDate <= to).SumAsync(r => r.Amount, cancellationToken);

    public void Add(LoanRecovery recovery) => db.Recoveries.Add(recovery);

    public Task<ShareTransaction?> GetShareTransactionAsync(Guid id, CancellationToken cancellationToken) =>
        db.ShareTransactions.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ShareTransaction>> ShareTransactionsAsync(Guid companyId, Guid? memberId, CancellationToken cancellationToken) =>
        await db.ShareTransactions.AsNoTracking().Where(t => t.CompanyId == companyId && (memberId == null || t.MemberId == memberId))
            .OrderBy(t => t.PostingDate).ThenBy(t => t.CreatedAt).Take(5000).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(Guid MemberId, DateOnly Date, int Signed)>> ShareMovementsAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken) =>
        (await db.ShareTransactions.AsNoTracking().Where(t => t.CompanyId == companyId && t.DocStatus == DocStatus.Submitted && t.PostingDate <= to)
            .Select(t => new { t.MemberId, t.PostingDate, t.Kind, t.Shares }).ToListAsync(cancellationToken).ConfigureAwait(false))
        .Select(t => (t.MemberId, t.PostingDate, t.Kind == ShareTransactionKind.Redemption ? -t.Shares : t.Shares)).ToList();

    public Task<bool> AnySharesAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.ShareTransactions.AnyAsync(t => t.CompanyId == companyId && t.DocStatus == DocStatus.Submitted, cancellationToken);

    public void Add(ShareTransaction transaction) => db.ShareTransactions.Add(transaction);

    public Task<DividendRun?> GetDividendRunAsync(Guid id, CancellationToken cancellationToken) => db.DividendRuns.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DividendRun>> ListDividendRunsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.DividendRuns.AsNoTracking().Where(r => r.CompanyId == companyId).OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SavingsTransaction>> TransactionsOfDividendRunAsync(Guid runId, CancellationToken cancellationToken) =>
        await db.Transactions.Where(t => t.DividendRunId == runId).OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(DividendRun run) => db.DividendRuns.Add(run);

    public async Task<IReadOnlySet<(Guid LoanId, int Installment, ReminderKind Kind)>> RemindersSentAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken) =>
        loanIds.Count == 0
            ? new HashSet<(Guid, int, ReminderKind)>()
            : (await db.SmsMessages.AsNoTracking().Where(m => loanIds.Contains(m.LoanId)).Select(m => new { m.LoanId, m.InstallmentNumber, m.Kind })
                .ToListAsync(cancellationToken).ConfigureAwait(false)).Select(m => (m.LoanId, m.InstallmentNumber, m.Kind)).ToHashSet();

    public async Task<IReadOnlyList<SmsMessage>> ListSmsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var start = from is { } f ? new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(3)).ToUniversalTime() : (DateTimeOffset?)null;
        var end = to is { } t ? new DateTimeOffset(t.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(3)).ToUniversalTime() : (DateTimeOffset?)null;
        return await db.SmsMessages.AsNoTracking().Where(m => m.CompanyId == companyId && (start == null || m.CreatedAt >= start) && (end == null || m.CreatedAt < end))
            .OrderByDescending(m => m.CreatedAt).ThenBy(m => m.LoanNumber).Take(2000).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> CompaniesWithRemindersAsync(CancellationToken cancellationToken) =>
        await db.Settings.AsNoTracking().Where(s => s.RemindersEnabled).Select(s => s.CompanyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SmsMessage message) => db.SmsMessages.Add(message);

    public Task<LoanFollowUp?> GetFollowUpAsync(Guid id, CancellationToken cancellationToken) => db.FollowUps.SingleOrDefaultAsync(f => f.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LoanFollowUp>> FollowUpsOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken) =>
        loanIds.Count == 0 ? [] : await db.FollowUps.AsNoTracking().Where(f => loanIds.Contains(f.LoanId)).OrderBy(f => f.Date).ThenBy(f => f.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LoanRecovery>> RecoveriesOfLoansAsync(IReadOnlyCollection<Guid> loanIds, CancellationToken cancellationToken) =>
        loanIds.Count == 0 ? [] : await db.Recoveries.AsNoTracking().Where(r => loanIds.Contains(r.LoanId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(LoanFollowUp followUp) => db.FollowUps.Add(followUp);

    public void Remove(LoanFollowUp followUp) => db.FollowUps.Remove(followUp);
}

internal sealed class MicrofinanceNumbers(MicrofinanceDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IMicrofinanceNumbers;

internal sealed class MicrofinanceMigrator(MicrofinanceDbContext db) : IModuleMigrator
{
    public string ModuleId => MicrofinanceModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class MicrofinanceDbContextDesignTimeFactory : IDesignTimeDbContextFactory<MicrofinanceDbContext>
{
    public MicrofinanceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MicrofinanceDbContext>();
        MicrofinanceDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new MicrofinanceDbContext(options.Options);
    }
}
