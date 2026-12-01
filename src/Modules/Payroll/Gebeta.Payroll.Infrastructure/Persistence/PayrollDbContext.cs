using Gebeta.Modularity;
using Gebeta.Payroll.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Payroll.Domain.BackPay;
using Gebeta.Payroll.Domain.Salary;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Payroll.Infrastructure.Persistence;

/// <summary>Payroll's database: PostgreSQL schema <c>payroll</c>, with its own migration history.</summary>
public sealed class PayrollDbContext(DbContextOptions<PayrollDbContext> options, TimeProvider? clock = null)
    : ModuleDbContext(options, clock), IPayrollUnitOfWork
{
    public const string SchemaName = "payroll";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<SalaryStructureDefinition> SalaryStructures => Set<SalaryStructureDefinition>();
    public DbSet<SalaryStructureAssignment> Assignments => Set<SalaryStructureAssignment>();
    public DbSet<SalarySlip> SalarySlips => Set<SalarySlip>();
    public DbSet<AdditionalSalary> AdditionalSalaries => Set<AdditionalSalary>();
    public DbSet<EmployeeLoan> Loans => Set<EmployeeLoan>();
    public DbSet<SalaryBackPayment> BackPayments => Set<SalaryBackPayment>();
    public DbSet<AdditionalPayEntry> AdditionalPay => Set<AdditionalPayEntry>();
    public DbSet<PayrollRun> Runs => Set<PayrollRun>();
    public DbSet<EmployeePayrollProfile> Profiles => Set<EmployeePayrollProfile>();
    public DbSet<SalaryPaymentDistribution> Distributions => Set<SalaryPaymentDistribution>();
    public DbSet<SalaryGrade> Grades => Set<SalaryGrade>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class SalaryStructureConfiguration : IEntityTypeConfiguration<SalaryStructureDefinition>
{
    public void Configure(EntityTypeBuilder<SalaryStructureDefinition> builder)
    {
        builder.ToTable("salary_structure");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(140).IsRequired();
        builder.HasIndex(s => new { s.CompanyId, s.Name }).IsUnique();
        builder.Property<List<SalaryComponentLine>>("_components").HasColumnName("components").IsJsonList();
        builder.Ignore(s => s.Components);
        builder.Property<List<string>>("_variables").HasColumnName("variables").IsJsonList();
        builder.Ignore(s => s.Variables);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class AssignmentConfiguration : IEntityTypeConfiguration<SalaryStructureAssignment>
{
    public void Configure(EntityTypeBuilder<SalaryStructureAssignment> builder)
    {
        builder.ToTable("salary_structure_assignment");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Base).HasPrecision(21, 2);
        builder.Property<List<PayValue>>("_values").HasColumnName("pay_values").IsJsonList();
        builder.Ignore(a => a.Values);
        builder.HasIndex(a => new { a.EmployeeId, a.FromDate }).IsUnique();
        builder.Property(a => a.GradeCode).HasMaxLength(20);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class SalarySlipConfiguration : IEntityTypeConfiguration<SalarySlip>
{
    public void Configure(EntityTypeBuilder<SalarySlip> builder)
    {
        builder.ToTable("salary_slip");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(60);
        builder.Property<List<AdditionalPay>>("_additional").HasColumnName("additional").IsJsonList();
        builder.Ignore(s => s.Additional);
        builder.HasIndex(s => new { s.CompanyId, s.Name }).IsUnique();
        builder.HasIndex(s => new { s.EmployeeId, s.PeriodStart });
        builder.HasIndex(s => new { s.CompanyId, s.PeriodStart });
        builder.Property(s => s.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.EmployeeNumber).HasMaxLength(40).IsRequired();
        builder.Property(s => s.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.StructureName).HasMaxLength(140).IsRequired();
        builder.Property(s => s.TaxTable).HasMaxLength(40).IsRequired();
        foreach (var money in new[] { nameof(SalarySlip.Base), nameof(SalarySlip.GrossPay), nameof(SalarySlip.TaxableEarnings),
                     nameof(SalarySlip.TotalDeductions), nameof(SalarySlip.NetPay), nameof(SalarySlip.EmployerContributions) })
        {
            builder.Property(money).HasPrecision(21, 2);
        }

        builder.Property(s => s.PaymentDays).HasPrecision(9, 3);
        builder.Property(s => s.TotalWorkingDays).HasPrecision(9, 3);
        builder.Property<List<SalarySlipLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(s => s.Lines);
        builder.Ignore(s => s.DocumentType);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class SalaryStructureRepository(PayrollDbContext db) : ISalaryStructureRepository
{
    public Task<SalaryStructureDefinition?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.SalaryStructures.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalaryStructureDefinition>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.SalaryStructures.AsNoTracking().Where(s => s.CompanyId == companyId).OrderBy(s => s.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> NameExistsAsync(Guid companyId, string name, CancellationToken cancellationToken) =>
        db.SalaryStructures.AnyAsync(s => s.CompanyId == companyId && s.Name == name, cancellationToken);

    public void Add(SalaryStructureDefinition structure) => db.SalaryStructures.Add(structure);
}

internal sealed class AssignmentRepository(PayrollDbContext db) : ISalaryStructureAssignmentRepository
{
    public async Task<IReadOnlyList<SalaryStructureAssignment>> ListForEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.Assignments.AsNoTracking().Where(a => a.EmployeeId == employeeId).OrderBy(a => a.FromDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SalaryStructureAssignment>> StartingBetweenAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Assignments.AsNoTracking().Where(a => a.CompanyId == companyId && a.FromDate >= from && a.FromDate <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<SalaryStructureAssignment?> InForceOnAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken) =>
        db.Assignments.AsNoTracking().Where(a => a.EmployeeId == employeeId && a.FromDate <= date)
            .OrderByDescending(a => a.FromDate).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SalaryStructureAssignment>> InForceForCompanyAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken) =>
        (await db.Assignments.AsNoTracking().Where(a => a.CompanyId == companyId && a.FromDate <= date).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(a => a.EmployeeId).Select(g => g.MaxBy(a => a.FromDate)!).ToList();

    public void Add(SalaryStructureAssignment assignment) => db.Assignments.Add(assignment);
}

internal sealed class SalaryGradeConfiguration : IEntityTypeConfiguration<SalaryGrade>
{
    public void Configure(EntityTypeBuilder<SalaryGrade> builder)
    {
        builder.ToTable("salary_grade");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.HasIndex(g => new { g.CompanyId, g.Code }).IsUnique();
        builder.Property(g => g.Code).HasMaxLength(20).IsRequired();
        builder.Property(g => g.Name).HasMaxLength(140).IsRequired();
        builder.Property<List<decimal>>("_steps").HasColumnName("steps").IsJsonList();
        builder.Ignore(g => g.Steps);
        builder.Property(g => g.CreatedBy).HasMaxLength(140);
        builder.Property(g => g.ModifiedBy).HasMaxLength(140);
        builder.Ignore(g => g.DomainEvents);
    }
}

internal sealed class SalaryGradeRepository(PayrollDbContext db) : ISalaryGradeRepository
{
    public Task<SalaryGrade?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Grades.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalaryGrade>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Grades.AsNoTracking().Where(g => g.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SalaryGrade grade) => db.Grades.Add(grade);
}

internal sealed class SalarySlipRepository(PayrollDbContext db) : ISalarySlipRepository
{
    public Task<SalarySlip?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.SalarySlips.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalarySlip>> ListAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.SalarySlips.AsNoTracking()
            .Where(s => s.CompanyId == companyId && (from == null || s.PeriodEnd >= from) && (to == null || s.PeriodStart <= to))
            .OrderBy(s => s.PeriodStart).ThenBy(s => s.EmployeeNumber)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> HasActiveSlipAsync(Guid employeeId, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken) =>
        db.SalarySlips.AnyAsync(s => s.EmployeeId == employeeId && s.DocStatus != Gebeta.SharedKernel.DocStatus.Cancelled
            && s.PeriodStart <= periodEnd && s.PeriodEnd >= periodStart, cancellationToken);

    public async Task<IReadOnlyList<SalarySlip>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.SalarySlips.AsNoTracking().Where(s => ids.Contains(s.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> NumberExistsAsync(Guid companyId, string number, CancellationToken cancellationToken) =>
        db.SalarySlips.AnyAsync(s => s.CompanyId == companyId && s.Name == number, cancellationToken);

    public async Task<IReadOnlyList<SalarySlip>> SubmittedForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.SalarySlips.AsNoTracking()
            .Where(s => s.EmployeeId == employeeId && s.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && s.PeriodStart >= from && s.PeriodStart <= to)
            .OrderBy(s => s.PeriodStart).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SalarySlip slip) => db.SalarySlips.Add(slip);
}

internal sealed class BackPaymentConfiguration : IEntityTypeConfiguration<SalaryBackPayment>
{
    public void Configure(EntityTypeBuilder<SalaryBackPayment> builder)
    {
        builder.ToTable("salary_back_payment");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Name).HasMaxLength(60);
        builder.HasIndex(b => new { b.CompanyId, b.Name }).IsUnique();
        builder.HasIndex(b => new { b.EmployeeId, b.EffectiveFrom });
        builder.Property(b => b.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.EmployeeNumber).HasMaxLength(40).IsRequired();
        builder.Property(b => b.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(b => b.NewBase).HasPrecision(21, 2);
        builder.Property(b => b.Reason).HasMaxLength(500).IsRequired();
        builder.Property(b => b.Reference).HasMaxLength(140);
        builder.Property<List<BackPaymentMonth>>("_months").HasColumnName("months").IsJsonList();
        builder.Ignore(b => b.Months);
        // Its own link column: source_id is a plain reference shared by every document that gives entries (additional salary too).
        builder.HasMany(b => b.Entries).WithOne().HasForeignKey("BackPaymentId").OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(b => b.Entries).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_entries");
        foreach (var computed in new[] { nameof(SalaryBackPayment.TotalGrossArrears), nameof(SalaryBackPayment.TotalAdditionalTax),
                     nameof(SalaryBackPayment.TotalOtherDeductions), nameof(SalaryBackPayment.TotalEmployerContributions), nameof(SalaryBackPayment.NetArrears) })
        {
            builder.Ignore(computed);
        }

        builder.Ignore(b => b.DocumentType);
        builder.Property(b => b.CreatedBy).HasMaxLength(140);
        builder.Property(b => b.ModifiedBy).HasMaxLength(140);
        builder.Ignore(b => b.DomainEvents);
    }
}

internal sealed class AdditionalPayConfiguration : IEntityTypeConfiguration<AdditionalPayEntry>
{
    public void Configure(EntityTypeBuilder<AdditionalPayEntry> builder)
    {
        builder.ToTable("additional_pay");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Name).HasMaxLength(140).IsRequired();
        builder.Property(e => e.Abbreviation).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Amount).HasPrecision(21, 2);
        builder.Property(e => e.SourceType).HasMaxLength(60).IsRequired();
        builder.Property(e => e.SourceNumber).HasMaxLength(60);
        builder.HasIndex(e => new { e.EmployeeId, e.PayrollDate });
        builder.HasIndex(e => e.SalarySlipId);
        builder.HasIndex(e => e.SourceId);
        builder.Property(e => e.CreatedBy).HasMaxLength(140);
        builder.Property(e => e.ModifiedBy).HasMaxLength(140);
        builder.Ignore(e => e.DomainEvents);
    }
}

internal sealed class AdditionalSalaryConfiguration : IEntityTypeConfiguration<AdditionalSalary>
{
    public void Configure(EntityTypeBuilder<AdditionalSalary> builder)
    {
        builder.ToTable("additional_salary");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => new { a.CompanyId, a.PayrollDate });
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Component).HasMaxLength(140).IsRequired();
        builder.Property(a => a.Abbreviation).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.Remark).HasMaxLength(500);
        builder.Property<List<AdditionalSalaryLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(a => a.Lines);
        builder.Ignore(a => a.Total);
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class EmployeeLoanConfiguration : IEntityTypeConfiguration<EmployeeLoan>
{
    public void Configure(EntityTypeBuilder<EmployeeLoan> builder)
    {
        builder.ToTable("employee_loan");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Name).HasMaxLength(60);
        builder.HasIndex(l => new { l.CompanyId, l.Name }).IsUnique();
        builder.HasIndex(l => new { l.EmployeeId, l.DocStatus });
        builder.Property(l => l.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(l => l.EmployeeNumber).HasMaxLength(40).IsRequired();
        builder.Property(l => l.EmployeeName).HasMaxLength(140).IsRequired();
        builder.Property(l => l.Component).HasMaxLength(140).IsRequired();
        builder.Property(l => l.Abbreviation).HasMaxLength(20).IsRequired();
        builder.Property(l => l.Principal).HasPrecision(18, 2);
        builder.Property(l => l.Instalment).HasPrecision(18, 2);
        builder.Property(l => l.Remark).HasMaxLength(500);
        builder.Property<List<LoanRepayment>>("_repayments").HasColumnName("repayments").IsJsonList();
        builder.Ignore(l => l.Repayments);
        builder.Ignore(l => l.Recovered);
        builder.Ignore(l => l.Balance);
        builder.Ignore(l => l.IsCompleted);
        builder.Ignore(l => l.DocumentType);
        builder.Property(l => l.CreatedBy).HasMaxLength(140);
        builder.Property(l => l.ModifiedBy).HasMaxLength(140);
        builder.Ignore(l => l.DomainEvents);
    }
}

internal sealed class EmployeeLoanRepository(PayrollDbContext db) : IEmployeeLoanRepository
{
    public Task<EmployeeLoan?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Loans.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EmployeeLoan>> RunningForAsync(Guid employeeId, CancellationToken cancellationToken) =>
        (await db.Loans.Where(l => l.EmployeeId == employeeId && l.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && !l.IsStopped)
            .OrderBy(l => l.StartMonth).ThenBy(l => l.Name).ToListAsync(cancellationToken).ConfigureAwait(false))
        .Where(l => !l.IsCompleted).ToList();

    public async Task<IReadOnlyList<EmployeeLoan>> ListAsync(Guid companyId, Guid? employeeId, CancellationToken cancellationToken) =>
        await db.Loans.AsNoTracking().Where(l => l.CompanyId == companyId && (employeeId == null || l.EmployeeId == employeeId))
            .OrderByDescending(l => l.StartMonth).ThenByDescending(l => l.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(EmployeeLoan loan) => db.Loans.Add(loan);
}

internal sealed class SalaryPaymentDistributionConfiguration : IEntityTypeConfiguration<SalaryPaymentDistribution>
{
    public void Configure(EntityTypeBuilder<SalaryPaymentDistribution> builder)
    {
        builder.ToTable("salary_payment_distribution");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Number).HasMaxLength(60).IsRequired();
        builder.HasIndex(d => new { d.CompanyId, d.Number }).IsUnique();
        builder.HasIndex(d => d.EmployeeId);
        builder.Property(d => d.EmployeeName).HasMaxLength(140).IsRequired();
        builder.Property(d => d.CashAmount).HasPrecision(18, 2);
        builder.Property(d => d.Reason).HasMaxLength(500);
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.DecidedBy).HasMaxLength(140);
        builder.Property(d => d.RejectionReason).HasMaxLength(500);
        builder.Ignore(d => d.IsLive);
        builder.Property(d => d.CreatedBy).HasMaxLength(140);
        builder.Property(d => d.ModifiedBy).HasMaxLength(140);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class SalaryPaymentDistributionRepository(PayrollDbContext db) : ISalaryPaymentDistributionRepository
{
    public Task<SalaryPaymentDistribution?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Distributions.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalaryPaymentDistribution>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Distributions.AsNoTracking().Where(d => d.CompanyId == companyId).OrderByDescending(d => d.EffectiveFrom).ThenByDescending(d => d.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SalaryPaymentDistribution>> OfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.Distributions.AsNoTracking().Where(d => d.EmployeeId == employeeId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SalaryPaymentDistribution distribution) => db.Distributions.Add(distribution);
}

internal sealed class AdditionalSalaryRepository(PayrollDbContext db) : IAdditionalSalaryRepository
{
    public Task<AdditionalSalary?> GetAsync(Guid id, CancellationToken cancellationToken) => db.AdditionalSalaries.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AdditionalSalary>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.AdditionalSalaries.AsNoTracking().Where(a => a.CompanyId == companyId && a.PayrollDate >= from && a.PayrollDate <= to)
            .OrderByDescending(a => a.PayrollDate).ThenByDescending(a => a.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(AdditionalSalary additionalSalary) => db.AdditionalSalaries.Add(additionalSalary);
}

internal sealed class BackPaymentRepository(PayrollDbContext db) : IBackPaymentRepository
{
    public Task<SalaryBackPayment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.BackPayments.Include(b => b.Entries).FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SalaryBackPayment>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.BackPayments.AsNoTracking().Include(b => b.Entries).Where(b => b.CompanyId == companyId)
            .OrderByDescending(b => b.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SalaryBackPayment>> SubmittedOverlappingAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.BackPayments.AsNoTracking()
            .Where(b => b.EmployeeId == employeeId && b.DocStatus == Gebeta.SharedKernel.DocStatus.Submitted && b.EffectiveFrom <= to && b.EffectiveTo >= from)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SalaryBackPayment backPayment) => db.BackPayments.Add(backPayment);
}

internal sealed class AdditionalPayRepository(PayrollDbContext db) : IAdditionalPayRepository
{
    public async Task<IReadOnlyList<AdditionalPayEntry>> PendingAsync(Guid employeeId, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken) =>
        await db.AdditionalPay.Where(e => e.EmployeeId == employeeId && !e.IsCancelled && e.SalarySlipId == null
                && e.PayrollDate >= periodStart && e.PayrollDate <= periodEnd)
            .OrderBy(e => e.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AdditionalPayEntry>> ForSlipAsync(Guid salarySlipId, CancellationToken cancellationToken) =>
        await db.AdditionalPay.Where(e => e.SalarySlipId == salarySlipId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AdditionalPayEntry>> ForSlipsAsync(IReadOnlyCollection<Guid> salarySlipIds, CancellationToken cancellationToken) =>
        await db.AdditionalPay.AsNoTracking().Where(e => e.SalarySlipId != null && salarySlipIds.Contains(e.SalarySlipId.Value)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AdditionalPayEntry>> FromSourceAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await db.AdditionalPay.Where(e => e.SourceId == sourceId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(IEnumerable<AdditionalPayEntry> entries) => db.AdditionalPay.AddRange(entries);
}

internal sealed class PayrollNumbers(PayrollDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IPayrollNumbers;

/// <summary>Asks the payment-days capability (HR when installed, otherwise Payroll's fallback).</summary>
internal sealed class PayrollPaymentDays([FromKeyedServices(PayrollModule.Id)] IPaymentDaysProvider provider) : IPayrollPaymentDays
{
    public Task<decimal?> GetAsync(Guid employeeId, DateOnly periodStart, DateOnly periodEnd, decimal totalWorkingDays, CancellationToken cancellationToken) =>
        provider.GetPaymentDaysAsync(employeeId, periodStart, periodEnd, totalWorkingDays, cancellationToken);
}

/// <summary>Fallback without HR: no attendance data, so Payroll uses joining and leaving dates.</summary>
internal sealed class NoAttendanceData : IPaymentDaysProvider
{
    public Task<decimal?> GetPaymentDaysAsync(Guid employeeId, DateOnly periodStart, DateOnly periodEnd, decimal totalWorkingDays, CancellationToken cancellationToken) =>
        Task.FromResult<decimal?>(null);
}

internal sealed class PayrollMigrator(PayrollDbContext db) : IModuleMigrator
{
    public string ModuleId => PayrollModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the host.</summary>
internal sealed class PayrollDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PayrollDbContext>
{
    public PayrollDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PayrollDbContext>();
        PayrollDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new PayrollDbContext(options.Options);
    }
}

internal sealed class PayrollRunConfiguration : IEntityTypeConfiguration<PayrollRun>
{
    public void Configure(EntityTypeBuilder<PayrollRun> builder)
    {
        builder.ToTable("payroll_run");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(60);
        builder.HasIndex(r => new { r.CompanyId, r.Name }).IsUnique();
        builder.HasIndex(r => new { r.CompanyId, r.PeriodStart });
        builder.Property(r => r.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property<List<Guid>>("_slipIds").HasColumnName("slip_ids").IsRequired();
        builder.Ignore(r => r.SlipIds);
        builder.Property<List<PayrollRunIssue>>("_issues").HasColumnName("issues").IsJsonList();
        builder.Ignore(r => r.Issues);
        builder.Ignore(r => r.DocumentType);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class PayrollProfileConfiguration : IEntityTypeConfiguration<EmployeePayrollProfile>
{
    public void Configure(EntityTypeBuilder<EmployeePayrollProfile> builder)
    {
        builder.ToTable("employee_payroll_profile");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => p.EmployeeId).IsUnique();
        builder.HasIndex(p => p.CompanyId);
        builder.Property(p => p.PaymentMethod).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.BankName).HasMaxLength(100);
        builder.Property(p => p.BankAccountNumber).HasMaxLength(30);
        builder.Property(p => p.PensionNumber).HasMaxLength(40);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class PayrollRunRepository(PayrollDbContext db) : IPayrollRunRepository
{
    public Task<PayrollRun?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Runs.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PayrollRun>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Runs.AsNoTracking().Where(r => r.CompanyId == companyId).OrderByDescending(r => r.PeriodStart).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PayrollRun run) => db.Runs.Add(run);
}

internal sealed class PayrollProfileRepository(PayrollDbContext db) : IPayrollProfileRepository
{
    public Task<EmployeePayrollProfile?> GetAsync(Guid employeeId, CancellationToken cancellationToken) =>
        db.Profiles.FirstOrDefaultAsync(p => p.EmployeeId == employeeId, cancellationToken);

    public async Task<IReadOnlyList<EmployeePayrollProfile>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Profiles.AsNoTracking().Where(p => p.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(EmployeePayrollProfile profile) => db.Profiles.Add(profile);
}

internal sealed class OvertimeSheetConfiguration : IEntityTypeConfiguration<Gebeta.Payroll.Domain.Overtime.OvertimeSheet>
{
    public void Configure(EntityTypeBuilder<Gebeta.Payroll.Domain.Overtime.OvertimeSheet> builder)
    {
        builder.ToTable("overtime_sheet");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(60);
        builder.HasIndex(s => new { s.CompanyId, s.Name }).IsUnique();
        builder.HasIndex(s => new { s.CompanyId, s.PostingDate });
        builder.Property(s => s.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Remark).HasMaxLength(500);
        builder.Property(s => s.AdditionalSalaryNumber).HasMaxLength(60);
        builder.Property<List<Gebeta.Payroll.Domain.Overtime.OvertimeLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(s => s.Lines);
        builder.Ignore(s => s.Total);
        builder.Ignore(s => s.DocumentType);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class OvertimeRepository(PayrollDbContext db) : Gebeta.Payroll.Domain.Overtime.IOvertimeRepository
{
    public Task<Gebeta.Payroll.Domain.Overtime.OvertimeSheet?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Payroll.Domain.Overtime.OvertimeSheet>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Payroll.Domain.Overtime.OvertimeSheet>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Payroll.Domain.Overtime.OvertimeSheet>().AsNoTracking().Where(s => s.CompanyId == companyId && s.PostingDate >= from && s.PostingDate <= to)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Gebeta.Payroll.Domain.Overtime.OvertimeSheet sheet) => db.Set<Gebeta.Payroll.Domain.Overtime.OvertimeSheet>().Add(sheet);

    public async Task<IReadOnlyList<Gebeta.Payroll.Domain.Overtime.OvertimeSheet>> WithLinesBetweenAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        // Lines are JSON: sheets dated from two months before to four after the period hold any line in it (a sheet is dated for the payroll month after the work).
        (await db.Set<Gebeta.Payroll.Domain.Overtime.OvertimeSheet>().AsNoTracking()
            .Where(s => s.CompanyId == companyId && s.DocStatus != Gebeta.SharedKernel.DocStatus.Cancelled && s.PostingDate >= from.AddDays(-62) && s.PostingDate <= to.AddDays(124))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Where(s => s.Lines.Any(l => l.Date >= from && l.Date <= to)).ToList();
}

/// <summary>Shop-floor time through the capability Manufacturing provides (or the fallback below).</summary>
internal sealed class ShopFloorTimeAccess([FromKeyedServices(PayrollModule.Id)] IShopFloorTimeLookup lookup) : IShopFloorTime
{
    public bool Available => lookup is not NoShopFloorTime;

    public Task<IReadOnlyList<ShopFloorTime>> TimeAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        lookup.TimeAsync(companyId, from, to, cancellationToken);
}

/// <summary>Without Manufacturing: no shop-floor time; overtime is entered by hand.</summary>
internal sealed class NoShopFloorTime : IShopFloorTimeLookup
{
    public Task<IReadOnlyList<ShopFloorTime>> TimeAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ShopFloorTime>>([]);
}

/// <summary>Time-clock extra hours through the capability HR provides (or the fallback below).</summary>
internal sealed class AttendanceOvertimeAccess([FromKeyedServices(PayrollModule.Id)] IAttendanceExtraHoursLookup lookup) : IAttendanceOvertime
{
    public bool Available => lookup is not NoAttendanceExtraHours;

    public Task<IReadOnlyList<AttendanceExtraHours>> ExtraHoursAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        lookup.ExtraHoursAsync(companyId, from, to, cancellationToken);
}

/// <summary>Without HR: no time clock; overtime comes from the shop floor or by hand.</summary>
internal sealed class NoAttendanceExtraHours : IAttendanceExtraHoursLookup
{
    public Task<IReadOnlyList<AttendanceExtraHours>> ExtraHoursAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttendanceExtraHours>>([]);
}

internal sealed class PieceRateConfiguration : IEntityTypeConfiguration<Gebeta.Payroll.Domain.Piecework.PieceRate>
{
    public void Configure(EntityTypeBuilder<Gebeta.Payroll.Domain.Piecework.PieceRate> builder)
    {
        builder.ToTable("piece_rate");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => r.CompanyId);
        builder.Property(r => r.Operation).HasMaxLength(140);
        builder.Property(r => r.Uom).HasMaxLength(20);
        builder.Property(r => r.Rate).HasPrecision(18, 4);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class PieceworkSheetConfiguration : IEntityTypeConfiguration<Gebeta.Payroll.Domain.Piecework.PieceworkSheet>
{
    public void Configure(EntityTypeBuilder<Gebeta.Payroll.Domain.Piecework.PieceworkSheet> builder)
    {
        builder.ToTable("piecework_sheet");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(60);
        builder.HasIndex(s => new { s.CompanyId, s.Name }).IsUnique();
        builder.HasIndex(s => new { s.CompanyId, s.PostingDate });
        builder.Property(s => s.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Remark).HasMaxLength(500);
        builder.Property(s => s.AdditionalSalaryNumber).HasMaxLength(60);
        builder.Property<List<Gebeta.Payroll.Domain.Piecework.PieceworkLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(s => s.Lines);
        builder.Ignore(s => s.Total);
        builder.Ignore(s => s.DocumentType);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class PieceworkRepository(PayrollDbContext db) : Gebeta.Payroll.Domain.Piecework.IPieceworkRepository
{
    public Task<Gebeta.Payroll.Domain.Piecework.PieceworkSheet?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Payroll.Domain.Piecework.PieceworkSheet>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Gebeta.Payroll.Domain.Piecework.PieceworkSheet>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Payroll.Domain.Piecework.PieceworkSheet>().AsNoTracking().Where(s => s.CompanyId == companyId && s.PostingDate >= from && s.PostingDate <= to)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Gebeta.Payroll.Domain.Piecework.PieceworkSheet sheet) => db.Set<Gebeta.Payroll.Domain.Piecework.PieceworkSheet>().Add(sheet);

    public async Task<IReadOnlyList<Gebeta.Payroll.Domain.Piecework.PieceRate>> RatesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<Gebeta.Payroll.Domain.Piecework.PieceRate>().Where(r => r.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Gebeta.Payroll.Domain.Piecework.PieceRate?> GetRateAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Gebeta.Payroll.Domain.Piecework.PieceRate>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void Add(Gebeta.Payroll.Domain.Piecework.PieceRate rate) => db.Set<Gebeta.Payroll.Domain.Piecework.PieceRate>().Add(rate);
}
