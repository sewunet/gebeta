using Gebeta.Hr.Application;
using Gebeta.Hr.Domain.Attendance;
using Gebeta.Hr.Domain.Leave;
using Gebeta.Hr.Domain.Discipline;
using Gebeta.Hr.Domain.Guarantees;
using Gebeta.Hr.Domain.Jobs;
using Gebeta.Hr.Domain.Leaving;
using Gebeta.Hr.Domain.Performance;
using Gebeta.Hr.Domain.Records;
using Gebeta.Hr.Domain.Training;
using Gebeta.Hr.Domain.Travel;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Hr.Infrastructure.Persistence;

/// <summary>HR's database: PostgreSQL schema <c>hr</c>, with its own migration history.</summary>
public sealed class HrDbContext(DbContextOptions<HrDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IHrUnitOfWork
{
    public const string SchemaName = "hr";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<LeaveApplication> LeaveApplications => Set<LeaveApplication>();
    public DbSet<LeaveLedgerEntry> LeaveLedger => Set<LeaveLedgerEntry>();
    public DbSet<AttendanceRecord> Attendance => Set<AttendanceRecord>();
    public DbSet<PerDiemGrade> PerDiemGrades => Set<PerDiemGrade>();
    public DbSet<EmployeePerDiemGrade> EmployeeGrades => Set<EmployeePerDiemGrade>();
    public DbSet<PerDiemClaim> Claims => Set<PerDiemClaim>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<BranchOffice> BranchOffices => Set<BranchOffice>();
    public DbSet<EmployeeAdvance> Advances => Set<EmployeeAdvance>();
    public DbSet<ClearanceTemplate> ClearanceTemplates => Set<ClearanceTemplate>();
    public DbSet<Separation> Separations => Set<Separation>();
    public DbSet<DisciplinaryActionType> DisciplinaryTypes => Set<DisciplinaryActionType>();
    public DbSet<DisciplinaryAction> DisciplinaryActions => Set<DisciplinaryAction>();
    public DbSet<AppraisalTemplate> AppraisalTemplates => Set<AppraisalTemplate>();
    public DbSet<ImprovementArea> ImprovementAreas => Set<ImprovementArea>();
    public DbSet<Appraisal> Appraisals => Set<Appraisal>();
    public DbSet<CollateralType> CollateralTypes => Set<CollateralType>();
    public DbSet<EmployeeGuarantee> Guarantees => Set<EmployeeGuarantee>();
    public DbSet<EmployeeJob> Jobs => Set<EmployeeJob>();
    public DbSet<JobChange> JobChanges => Set<JobChange>();
    public DbSet<InternalVacancy> Vacancies => Set<InternalVacancy>();
    public DbSet<LeavePlan> LeavePlans => Set<LeavePlan>();
    public DbSet<Checkin> Checkins => Set<Checkin>();
    public DbSet<TrainingPlan> TrainingPlans => Set<TrainingPlan>();
    public DbSet<EmployeeRecord> EmployeeRecords => Set<EmployeeRecord>();
    public DbSet<TrainingEvent> TrainingEvents => Set<TrainingEvent>();
    public DbSet<TrainingCommitment> TrainingCommitments => Set<TrainingCommitment>();
    public DbSet<AttendancePolicy> AttendancePolicies => Set<AttendancePolicy>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class LeaveApplicationConfiguration : IEntityTypeConfiguration<LeaveApplication>
{
    public void Configure(EntityTypeBuilder<LeaveApplication> builder)
    {
        builder.ToTable("leave_application");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => new { a.EmployeeId, a.FromDate });
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Days).HasPrecision(9, 2);
        builder.Property(a => a.Reason).HasMaxLength(500);
        builder.Property(a => a.ApprovedBy).HasMaxLength(140);
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class LeaveLedgerConfiguration : IEntityTypeConfiguration<LeaveLedgerEntry>
{
    public void Configure(EntityTypeBuilder<LeaveLedgerEntry> builder)
    {
        builder.ToTable("leave_ledger_entry");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Days).HasPrecision(9, 2);
        builder.HasIndex(e => new { e.EmployeeId, e.Type });
        builder.HasIndex(e => new { e.EmployeeId, e.Type, e.FiscalYear }).IsUnique().HasFilter("source = 'Allocation'");
        builder.Property(e => e.CreatedBy).HasMaxLength(140);
        builder.Property(e => e.ModifiedBy).HasMaxLength(140);
        builder.Ignore(e => e.DomainEvents);
    }
}

internal sealed class AttendanceConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> builder)
    {
        builder.ToTable("attendance_record");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => new { r.EmployeeId, r.Date }).IsUnique();
        builder.HasIndex(r => new { r.CompanyId, r.Date });
        builder.Ignore(r => r.UnpaidDays);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class LeaveRepository(HrDbContext db) : ILeaveRepository
{
    public Task<LeaveApplication?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.LeaveApplications.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LeaveApplication>> ForEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.LeaveApplications.AsNoTracking().Where(a => a.EmployeeId == employeeId).OrderByDescending(a => a.FromDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LeaveApplication>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.LeaveApplications.AsNoTracking().Where(a => a.CompanyId == companyId && a.FromDate <= to && a.ToDate >= from)
            .OrderBy(a => a.FromDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LeaveApplication>> ApprovedAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.LeaveApplications.AsNoTracking()
            .Where(a => a.EmployeeId == employeeId && a.DocStatus == DocStatus.Submitted && a.FromDate <= to && a.ToDate >= from)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> HasOverlapAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken, Guid? except = null) =>
        db.LeaveApplications.AnyAsync(a => a.EmployeeId == employeeId && a.DocStatus != DocStatus.Cancelled && a.FromDate <= to && a.ToDate >= from && a.Id != except, cancellationToken);

    public async Task<decimal> BalanceAsync(Guid employeeId, LeaveType type, CancellationToken cancellationToken) =>
        await db.LeaveLedger.Where(e => e.EmployeeId == employeeId && e.Type == type).SumAsync(e => e.Days, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LeaveLedgerEntry>> LedgerAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.LeaveLedger.AsNoTracking().Where(e => e.EmployeeId == employeeId).OrderBy(e => e.Date).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> AllocatedAsync(Guid employeeId, LeaveType type, int fiscalYear, CancellationToken cancellationToken) =>
        db.LeaveLedger.AnyAsync(e => e.EmployeeId == employeeId && e.Type == type && e.FiscalYear == fiscalYear
            && (e.Source == LeaveLedgerSource.Allocation || e.Source == LeaveLedgerSource.Opening), cancellationToken); // an opening balance may include the year

    public void Add(LeaveApplication application) => db.LeaveApplications.Add(application);

    public void Add(LeaveLedgerEntry entry) => db.LeaveLedger.Add(entry);

    public async Task<IReadOnlyList<LeaveLedgerEntry>> CompanyLedgerAsync(Guid companyId, LeaveType type, CancellationToken cancellationToken) =>
        await db.LeaveLedger.AsNoTracking().Where(e => e.CompanyId == companyId && e.Type == type).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class AttendanceRepository(HrDbContext db) : IAttendanceRepository
{
    public Task<AttendanceRecord?> GetAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken) =>
        db.Attendance.FirstOrDefaultAsync(r => r.EmployeeId == employeeId && r.Date == date, cancellationToken);

    public async Task<IReadOnlyList<AttendanceRecord>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Attendance.AsNoTracking().Where(r => r.CompanyId == companyId && r.Date >= from && r.Date <= to).OrderBy(r => r.Date)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AttendanceRecord>> ForEmployeeAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Attendance.AsNoTracking().Where(r => r.EmployeeId == employeeId && r.Date >= from && r.Date <= to)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(AttendanceRecord record) => db.Attendance.Add(record);
}

internal sealed class PerDiemGradeConfiguration : IEntityTypeConfiguration<PerDiemGrade>
{
    public void Configure(EntityTypeBuilder<PerDiemGrade> builder)
    {
        builder.ToTable("per_diem_grade");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.HasIndex(g => new { g.CompanyId, g.Code }).IsUnique();
        builder.Property(g => g.Code).HasMaxLength(20).IsRequired();
        builder.Property(g => g.Name).HasMaxLength(140).IsRequired();
        builder.Property(g => g.DailyRate).HasPrecision(18, 2);
        builder.Property(g => g.BedLimitPerNight).HasPrecision(18, 2);
        builder.Property(g => g.MonthlyExpenseLimit).HasPrecision(18, 2);
        builder.Property(g => g.Basis).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.SalaryPercent).HasPrecision(7, 2);
        builder.Property<List<PerDiemComponent>>("_components").HasColumnName("components").IsJsonList();
        builder.Property<List<CategoryLimit>>("_categoryLimits").HasColumnName("category_limits").IsJsonList();
        builder.Ignore(g => g.Components);
        builder.Ignore(g => g.CategoryLimits);
        builder.Ignore(g => g.Rules);
        builder.Property(g => g.CreatedBy).HasMaxLength(140);
        builder.Property(g => g.ModifiedBy).HasMaxLength(140);
        builder.Ignore(g => g.DomainEvents);
    }
}

internal sealed class BranchOfficeConfiguration : IEntityTypeConfiguration<BranchOffice>
{
    public void Configure(EntityTypeBuilder<BranchOffice> builder)
    {
        builder.ToTable("branch_office");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.HasIndex(b => new { b.CompanyId, b.Name }).IsUnique();
        builder.Property(b => b.Name).HasMaxLength(140).IsRequired();
        builder.Property(b => b.Address).HasMaxLength(300);
        builder.Property(b => b.Phone).HasMaxLength(30);
        builder.Property(b => b.CreatedBy).HasMaxLength(140);
        builder.Property(b => b.ModifiedBy).HasMaxLength(140);
        builder.Ignore(b => b.DomainEvents);
    }
}

internal sealed class ExpenseCategoryConfiguration : IEntityTypeConfiguration<ExpenseCategory>
{
    public void Configure(EntityTypeBuilder<ExpenseCategory> builder)
    {
        builder.ToTable("expense_category");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasIndex(c => new { c.CompanyId, c.Name }).IsUnique();
        builder.Property(c => c.Name).HasMaxLength(80).IsRequired();
        builder.Property(c => c.AccountCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class EmployeePerDiemGradeConfiguration : IEntityTypeConfiguration<EmployeePerDiemGrade>
{
    public void Configure(EntityTypeBuilder<EmployeePerDiemGrade> builder)
    {
        builder.ToTable("employee_per_diem_grade");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasIndex(a => a.EmployeeId).IsUnique();
        builder.HasIndex(a => a.CompanyId);
        builder.Ignore(a => a.HistoryOwnerId);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class PerDiemClaimConfiguration : IEntityTypeConfiguration<PerDiemClaim>
{
    public void Configure(EntityTypeBuilder<PerDiemClaim> builder)
    {
        builder.ToTable("per_diem_claim");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(60);
        builder.HasIndex(c => new { c.CompanyId, c.Name }).IsUnique();
        builder.HasIndex(c => new { c.EmployeeId, c.PostingDate });
        builder.Property(c => c.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Approval).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.GradeCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Purpose).HasMaxLength(300).IsRequired();
        builder.Property(c => c.Destination).HasMaxLength(140);
        builder.Property(c => c.AccountCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.PaidFromAccountCode).HasMaxLength(20);
        builder.Property(c => c.PaymentReference).HasMaxLength(60);
        builder.Property(c => c.ApprovedBy).HasMaxLength(140);
        builder.Property(c => c.RejectReason).HasMaxLength(300);
        builder.Property(c => c.AdvanceNumber).HasMaxLength(60);
        builder.HasIndex(c => c.AdvanceId).HasFilter("advance_id IS NOT NULL");
        builder.Property(c => c.Basis).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.SalaryPercent).HasPrecision(7, 2);
        builder.Property(c => c.CategoryName).HasMaxLength(80);
        builder.Property<List<PerDiemLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(c => c.Lines);
        foreach (var money in new[] { nameof(PerDiemClaim.FromAdvance), nameof(PerDiemClaim.DailyRate), nameof(PerDiemClaim.PerDiemAmount), nameof(PerDiemClaim.HotelReceipts),
                     nameof(PerDiemClaim.BedLimitPerNight), nameof(PerDiemClaim.HotelRefund), nameof(PerDiemClaim.ExpenseAmount), nameof(PerDiemClaim.MonthlyLimit),
                     nameof(PerDiemClaim.Total), nameof(PerDiemClaim.SalaryBase), nameof(PerDiemClaim.CategoryLimit) })
        {
            builder.Property(money).HasPrecision(18, 2);
        }

        builder.Ignore(c => c.IsPaid);
        builder.Ignore(c => c.ExpenseMonth);
        builder.Ignore(c => c.DocumentType);
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // two people approving or paying at once cannot both win
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class EmployeeAdvanceConfiguration : IEntityTypeConfiguration<EmployeeAdvance>
{
    public void Configure(EntityTypeBuilder<EmployeeAdvance> builder)
    {
        builder.ToTable("employee_advance");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => a.EmployeeId);
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Approval).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Purpose).HasMaxLength(300).IsRequired();
        builder.Property(a => a.Amount).HasPrecision(18, 2);
        builder.Property(a => a.ApprovedBy).HasMaxLength(140);
        builder.Property(a => a.RejectReason).HasMaxLength(300);
        builder.Property(a => a.PaidFromAccountCode).HasMaxLength(20);
        builder.Property(a => a.PaymentReference).HasMaxLength(60);
        builder.Property<List<AdvanceSettlement>>("_settlements").HasColumnName("settlements").IsJsonList();
        builder.Ignore(a => a.Settlements);
        builder.Ignore(a => a.IsPaid);
        builder.Ignore(a => a.Settled);
        builder.Ignore(a => a.Outstanding);
        builder.Ignore(a => a.IsSettled);
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // a claim paid out of it and cash returned at once cannot both take the same balance
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class ClearanceTemplateConfiguration : IEntityTypeConfiguration<ClearanceTemplate>
{
    public void Configure(EntityTypeBuilder<ClearanceTemplate> builder)
    {
        builder.ToTable("clearance_template");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasIndex(t => t.CompanyId);
        builder.Property(t => t.Name).HasMaxLength(140).IsRequired();
        builder.Property<List<string>>("_departments").HasColumnName("departments").IsJsonList();
        builder.Ignore(t => t.Departments);
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class SeparationConfiguration : IEntityTypeConfiguration<Separation>
{
    public void Configure(EntityTypeBuilder<Separation> builder)
    {
        builder.ToTable("separation");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(60);
        builder.HasIndex(s => new { s.CompanyId, s.Name }).IsUnique();
        builder.HasIndex(s => s.EmployeeId).IsUnique().HasFilter("doc_status <> 'Cancelled'"); // one separation per employee at a time
        builder.Property(s => s.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Reason).HasConversion<string>().HasMaxLength(40);
        builder.Property(s => s.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Remark).HasMaxLength(500);
        builder.Property(s => s.SeveranceOverride).HasMaxLength(300);
        builder.Property(s => s.CompletedBy).HasMaxLength(140);
        builder.Property(s => s.ServiceYears).HasPrecision(7, 2);
        builder.Property(s => s.SeveranceDays).HasPrecision(9, 2);
        builder.Property(s => s.AdditionalDays).HasPrecision(9, 2);
        builder.Property(s => s.LeaveDays).HasPrecision(9, 2);
        foreach (var money in new[] { nameof(Separation.MonthlyWage), nameof(Separation.SeveranceAmount), nameof(Separation.LeavePay), nameof(Separation.AdvancesOutstanding) })
        {
            builder.Property(money).HasPrecision(18, 2);
        }

        builder.Property<List<ClearanceItem>>("_clearance").HasColumnName("clearance").IsJsonList();
        builder.Ignore(s => s.Clearance);
        builder.Ignore(s => s.DailyWage);
        builder.Ignore(s => s.NetSettlement);
        builder.Ignore(s => s.IsCompleted);
        builder.Ignore(s => s.IsCleared);
        builder.Ignore(s => s.DocumentType);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // two departments clearing at once both count
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class DisciplinaryActionTypeConfiguration : IEntityTypeConfiguration<DisciplinaryActionType>
{
    public void Configure(EntityTypeBuilder<DisciplinaryActionType> builder)
    {
        builder.ToTable("disciplinary_action_type");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasIndex(t => new { t.CompanyId, t.Name }).IsUnique();
        builder.Property(t => t.Name).HasMaxLength(140).IsRequired();
        builder.Property(t => t.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class DisciplinaryActionConfiguration : IEntityTypeConfiguration<DisciplinaryAction>
{
    public void Configure(EntityTypeBuilder<DisciplinaryAction> builder)
    {
        builder.ToTable("disciplinary_action");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => a.EmployeeId);
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.TypeName).HasMaxLength(140).IsRequired();
        builder.Property(a => a.Description).HasMaxLength(1000).IsRequired();
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class CollateralTypeConfiguration : IEntityTypeConfiguration<CollateralType>
{
    public void Configure(EntityTypeBuilder<CollateralType> builder)
    {
        builder.ToTable("collateral_type");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasIndex(t => new { t.CompanyId, t.Name }).IsUnique();
        builder.Property(t => t.Name).HasMaxLength(140).IsRequired();
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class EmployeeGuaranteeConfiguration : IEntityTypeConfiguration<EmployeeGuarantee>
{
    public void Configure(EntityTypeBuilder<EmployeeGuarantee> builder)
    {
        builder.ToTable("employee_guarantee");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Name).HasMaxLength(60);
        builder.HasIndex(g => new { g.CompanyId, g.Name }).IsUnique();
        builder.HasIndex(g => g.EmployeeId);
        builder.Property(g => g.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(g => g.Beneficiary).HasMaxLength(200);
        builder.Property(g => g.BeneficiaryAddress).HasMaxLength(300);
        builder.Property(g => g.GuaranteedPerson).HasMaxLength(200);
        builder.Property(g => g.Amount).HasPrecision(18, 2);
        builder.OwnsOne(g => g.Guarantor, guarantor =>
        {
            guarantor.Property(p => p.FullName).HasColumnName("guarantor_full_name").HasMaxLength(200);
            guarantor.Property(p => p.DateOfBirth).HasColumnName("guarantor_date_of_birth");
            guarantor.Property(p => p.SubCity).HasColumnName("guarantor_sub_city").HasMaxLength(100);
            guarantor.Property(p => p.Woreda).HasColumnName("guarantor_woreda").HasMaxLength(50);
            guarantor.Property(p => p.Kebele).HasColumnName("guarantor_kebele").HasMaxLength(50);
            guarantor.Property(p => p.HouseNumber).HasColumnName("guarantor_house_number").HasMaxLength(50);
            guarantor.Property(p => p.Phone).HasColumnName("guarantor_phone").HasMaxLength(30);
            guarantor.Property(p => p.PlaceOfWork).HasColumnName("guarantor_place_of_work").HasMaxLength(200);
            guarantor.Property(p => p.MonthlyIncome).HasColumnName("guarantor_monthly_income").HasPrecision(18, 2);
        });
        builder.Property(g => g.CollateralTypeName).HasMaxLength(140);
        builder.Property(g => g.CollateralValue).HasPrecision(18, 2);
        builder.Property(g => g.CollateralDescription).HasMaxLength(300);
        builder.Property<List<GuaranteeWitness>>("_witnesses").HasColumnName("witnesses").IsJsonList();
        builder.Ignore(g => g.Witnesses);
        builder.Ignore(g => g.IsActive);
        builder.Property(g => g.Remark).HasMaxLength(1000);
        builder.Property(g => g.ReleaseReason).HasMaxLength(500);
        builder.Property(g => g.ReleasedBy).HasMaxLength(140);
        builder.Ignore(g => g.DocumentType);
        builder.Property(g => g.CreatedBy).HasMaxLength(140);
        builder.Property(g => g.ModifiedBy).HasMaxLength(140);
        builder.Ignore(g => g.DomainEvents);
    }
}

internal sealed class EmployeeJobConfiguration : IEntityTypeConfiguration<EmployeeJob>
{
    public void Configure(EntityTypeBuilder<EmployeeJob> builder)
    {
        builder.ToTable("employee_job");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.HasIndex(j => new { j.EmployeeId, j.FromDate }).IsUnique();
        builder.HasIndex(j => j.CompanyId);
        builder.Property(j => j.Designation).HasMaxLength(140).IsRequired();
        builder.Property(j => j.Department).HasMaxLength(140).IsRequired();
        builder.Property(j => j.Location).HasMaxLength(140);
        builder.Property(j => j.Reason).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.SourceNumber).HasMaxLength(60);
        builder.Property(j => j.Remark).HasMaxLength(500);
        builder.Property(j => j.CreatedBy).HasMaxLength(140);
        builder.Property(j => j.ModifiedBy).HasMaxLength(140);
        builder.Ignore(j => j.DomainEvents);
    }
}

internal sealed class JobChangeConfiguration : IEntityTypeConfiguration<JobChange>
{
    public void Configure(EntityTypeBuilder<JobChange> builder)
    {
        builder.ToTable("job_change");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(60);
        builder.HasIndex(c => new { c.CompanyId, c.Name }).IsUnique();
        builder.Property(c => c.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Reason).HasMaxLength(500).IsRequired();
        builder.Property<List<JobChangeLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(c => c.Lines);
        builder.Ignore(c => c.DocumentType);
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class InternalVacancyConfiguration : IEntityTypeConfiguration<InternalVacancy>
{
    public void Configure(EntityTypeBuilder<InternalVacancy> builder)
    {
        builder.ToTable("internal_vacancy");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Name).HasMaxLength(60);
        builder.HasIndex(v => new { v.CompanyId, v.Name }).IsUnique();
        builder.Property(v => v.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.Designation).HasMaxLength(140).IsRequired();
        builder.Property(v => v.Department).HasMaxLength(140).IsRequired();
        builder.Property(v => v.Location).HasMaxLength(140);
        builder.Property(v => v.GradeCode).HasMaxLength(20);
        builder.Property(v => v.PassMark).HasPrecision(9, 2);
        builder.Property(v => v.Requirements).HasMaxLength(2000);
        builder.Property(v => v.PromotionNumber).HasMaxLength(60);
        builder.Property<List<VacancyCriterion>>("_criteria").HasColumnName("criteria").IsJsonList();
        builder.Property<List<VacancyApplicant>>("_applicants").HasColumnName("applicants").IsJsonList();
        builder.Ignore(v => v.Criteria);
        builder.Ignore(v => v.Applicants);
        builder.Ignore(v => v.DocumentType);
        builder.Property(v => v.CreatedBy).HasMaxLength(140);
        builder.Property(v => v.ModifiedBy).HasMaxLength(140);
        // Applications are a list on the vacancy: a write over a newer one is refused (409), never an application lost.
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(v => v.DomainEvents);
    }
}

internal sealed class EmployeeRecordConfiguration : IEntityTypeConfiguration<EmployeeRecord>
{
    public void Configure(EntityTypeBuilder<EmployeeRecord> builder)
    {
        builder.ToTable("employee_record");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => r.EmployeeId).IsUnique();
        builder.HasIndex(r => r.CompanyId);
        builder.Property(r => r.Nationality).HasMaxLength(60);
        builder.Property(r => r.MaritalStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.MotherName).HasMaxLength(140);
        builder.Property(r => r.SpouseName).HasMaxLength(140);
        builder.Property(r => r.FaydaNumber).HasMaxLength(16);
        builder.Property(r => r.PensionNumber).HasMaxLength(30);
        builder.Property(r => r.Phone).HasMaxLength(10);
        builder.Property(r => r.PersonalEmail).HasMaxLength(140);
        builder.OwnsOne(r => r.BirthPlace, a =>
        {
            a.Property(x => x.Region).HasColumnName("birth_region").HasMaxLength(60);
            a.Property(x => x.SubCity).HasColumnName("birth_sub_city").HasMaxLength(100);
            a.Property(x => x.Woreda).HasColumnName("birth_woreda").HasMaxLength(30);
            a.Property(x => x.Kebele).HasColumnName("birth_kebele").HasMaxLength(30);
            a.Property(x => x.HouseNumber).HasColumnName("birth_house_number").HasMaxLength(30);
            a.Property(x => x.Town).HasColumnName("birth_town").HasMaxLength(100);
        });
        builder.OwnsOne(r => r.Address, a =>
        {
            a.Property(x => x.Region).HasColumnName("address_region").HasMaxLength(60);
            a.Property(x => x.SubCity).HasColumnName("address_sub_city").HasMaxLength(100);
            a.Property(x => x.Woreda).HasColumnName("address_woreda").HasMaxLength(30);
            a.Property(x => x.Kebele).HasColumnName("address_kebele").HasMaxLength(30);
            a.Property(x => x.HouseNumber).HasColumnName("address_house_number").HasMaxLength(30);
            a.Property(x => x.Town).HasColumnName("address_town").HasMaxLength(100);
        });
        builder.OwnsOne(r => r.Emergency, c =>
        {
            c.Property(x => x.Name).HasColumnName("emergency_name").HasMaxLength(140);
            c.Property(x => x.Relationship).HasColumnName("emergency_relationship").HasMaxLength(60);
            c.Property(x => x.Phone).HasColumnName("emergency_phone").HasMaxLength(10);
        });
        builder.Property<List<Child>>("_children").HasColumnName("children").IsJsonList();
        builder.Property<List<Education>>("_education").HasColumnName("education").IsJsonList();
        builder.Property<List<Experience>>("_experience").HasColumnName("experience").IsJsonList();
        builder.Ignore(r => r.Children);
        builder.Ignore(r => r.EducationHistory);
        builder.Ignore(r => r.ExperienceHistory);
        builder.Ignore(r => r.RetiresOn);
        builder.Ignore(r => r.HighestEducation);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class EmployeeRecordRepository(HrDbContext db) : IEmployeeRecordRepository
{
    public Task<EmployeeRecord?> GetAsync(Guid employeeId, CancellationToken cancellationToken) => db.EmployeeRecords.FirstOrDefaultAsync(r => r.EmployeeId == employeeId, cancellationToken);

    public async Task<IReadOnlyList<EmployeeRecord>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.EmployeeRecords.AsNoTracking().Where(r => r.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(EmployeeRecord record) => db.EmployeeRecords.Add(record);
}

internal sealed class TrainingPlanConfiguration : IEntityTypeConfiguration<TrainingPlan>
{
    public void Configure(EntityTypeBuilder<TrainingPlan> builder)
    {
        builder.ToTable("training_plan");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => new { p.CompanyId, p.FiscalYear });
        builder.Property(p => p.Subject).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Provider).HasMaxLength(200);
        builder.Property(p => p.Location).HasMaxLength(200);
        builder.Property(p => p.SkillGap).HasMaxLength(1000);
        builder.Property(p => p.ExpectedOutcome).HasMaxLength(1000);
        builder.Property(p => p.PlannedCost).HasPrecision(18, 2);
        builder.Property(p => p.ApprovedBy).HasMaxLength(140);
        builder.Property<List<int>>("_months").HasColumnName("months").IsJsonList();
        builder.Property<List<string>>("_departments").HasColumnName("departments").IsJsonList();
        builder.Ignore(p => p.Months);
        builder.Ignore(p => p.Departments);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class TrainingEventConfiguration : IEntityTypeConfiguration<TrainingEvent>
{
    public void Configure(EntityTypeBuilder<TrainingEvent> builder)
    {
        builder.ToTable("training_event");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Name).HasMaxLength(60);
        builder.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique();
        builder.Property(e => e.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Title).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Provider).HasMaxLength(200);
        builder.Property(e => e.Location).HasMaxLength(200);
        builder.Property(e => e.Cost).HasPrecision(18, 2);
        builder.Property<List<TrainingParticipant>>("_participants").HasColumnName("participants").IsJsonList();
        builder.Ignore(e => e.Participants);
        builder.Ignore(e => e.Days);
        builder.Ignore(e => e.DocumentType);
        builder.Property(e => e.CreatedBy).HasMaxLength(140);
        builder.Property(e => e.ModifiedBy).HasMaxLength(140);
        builder.Ignore(e => e.DomainEvents);
    }
}

internal sealed class TrainingCommitmentConfiguration : IEntityTypeConfiguration<TrainingCommitment>
{
    public void Configure(EntityTypeBuilder<TrainingCommitment> builder)
    {
        builder.ToTable("training_commitment");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasIndex(c => c.CompanyId);
        builder.HasIndex(c => c.EmployeeId);
        builder.Property(c => c.EmployeeName).HasMaxLength(140).IsRequired();
        builder.Property(c => c.Program).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Institution).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Level).HasMaxLength(60).IsRequired();
        builder.Property(c => c.Cost).HasPrecision(18, 2);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.EmployeeObligation).HasMaxLength(1000);
        builder.Property(c => c.CompanyObligation).HasMaxLength(1000);
        builder.Property(c => c.DecidedBy).HasMaxLength(140);
        builder.Property(c => c.RejectReason).HasMaxLength(500);
        builder.OwnsOne(c => c.Guarantor, g =>
        {
            g.Property(x => x.FullName).HasColumnName("guarantor_name").HasMaxLength(140);
            g.Property(x => x.Phone).HasColumnName("guarantor_phone").HasMaxLength(30);
            g.Property(x => x.SubCity).HasColumnName("guarantor_sub_city").HasMaxLength(100);
            g.Property(x => x.Woreda).HasColumnName("guarantor_woreda").HasMaxLength(30);
            g.Property(x => x.Kebele).HasColumnName("guarantor_kebele").HasMaxLength(30);
            g.Property(x => x.HouseNumber).HasColumnName("guarantor_house_number").HasMaxLength(30);
            g.Property(x => x.Workplace).HasColumnName("guarantor_workplace").HasMaxLength(200);
            g.Property(x => x.MonthlySalary).HasColumnName("guarantor_monthly_salary").HasPrecision(18, 2);
        });
        builder.Property<List<string>>("_witnesses").HasColumnName("witnesses").IsJsonList();
        builder.Ignore(c => c.Witnesses);
        builder.Ignore(c => c.ServiceEnds);
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class TrainingRepository(HrDbContext db) : ITrainingRepository
{
    public Task<TrainingPlan?> GetPlanAsync(Guid id, CancellationToken cancellationToken) => db.TrainingPlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TrainingPlan>> PlansAsync(Guid companyId, int fiscalYear, CancellationToken cancellationToken) =>
        await db.TrainingPlans.AsNoTracking().Where(p => p.CompanyId == companyId && p.FiscalYear == fiscalYear).OrderBy(p => p.Subject).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(TrainingPlan plan) => db.TrainingPlans.Add(plan);

    public Task<TrainingEvent?> GetEventAsync(Guid id, CancellationToken cancellationToken) => db.TrainingEvents.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TrainingEvent>> EventsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.TrainingEvents.AsNoTracking().Where(e => e.CompanyId == companyId).OrderByDescending(e => e.StartDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TrainingEvent>> EventsOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        // Participants are kept as JSON; the employee's id is looked for in it as text.
        var id = employeeId.ToString();
        return await db.TrainingEvents.FromSqlInterpolated($"select * from hr.training_event where participants::text like {"%" + id + "%"}").AsNoTracking()
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(TrainingEvent trainingEvent) => db.TrainingEvents.Add(trainingEvent);

    public Task<TrainingCommitment?> GetCommitmentAsync(Guid id, CancellationToken cancellationToken) =>
        db.TrainingCommitments.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TrainingCommitment>> CommitmentsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.TrainingCommitments.AsNoTracking().Where(c => c.CompanyId == companyId).OrderByDescending(c => c.StartDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TrainingCommitment>> CommitmentsOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.TrainingCommitments.AsNoTracking().Where(c => c.EmployeeId == employeeId).OrderByDescending(c => c.StartDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(TrainingCommitment commitment) => db.TrainingCommitments.Add(commitment);
}

internal sealed class CheckinConfiguration : IEntityTypeConfiguration<Checkin>
{
    public void Configure(EntityTypeBuilder<Checkin> builder)
    {
        builder.ToTable("checkin");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Time).HasColumnType("timestamp without time zone"); // local (Addis Ababa) time, as the device keeps it
        builder.HasIndex(c => new { c.EmployeeId, c.Time }).IsUnique();
        builder.HasIndex(c => new { c.CompanyId, c.Time });
        builder.Property(c => c.Direction).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Source).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Device).HasMaxLength(60);
        builder.Property(c => c.Reason).HasMaxLength(300);
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class AttendancePolicyConfiguration : IEntityTypeConfiguration<AttendancePolicy>
{
    public void Configure(EntityTypeBuilder<AttendancePolicy> builder)
    {
        builder.ToTable("attendance_policy");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => p.CompanyId).IsUnique();
        builder.Property(p => p.WeekdayHours).HasPrecision(5, 2);
        builder.Property(p => p.SaturdayHours).HasPrecision(5, 2);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class CheckinRepository(HrDbContext db) : ICheckinRepository
{
    public Task<AttendancePolicy?> PolicyAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.AttendancePolicies.FirstOrDefaultAsync(p => p.CompanyId == companyId, cancellationToken);

    public void Add(AttendancePolicy policy) => db.AttendancePolicies.Add(policy);

    public async Task<IReadOnlyList<Checkin>> ListAsync(Guid companyId, DateTime from, DateTime to, CancellationToken cancellationToken) =>
        await db.Checkins.AsNoTracking().Where(c => c.CompanyId == companyId && c.Time >= from && c.Time <= to).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Checkin?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Checkins.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(Checkin checkin) => db.Checkins.Add(checkin);

    public void AddRange(IEnumerable<Checkin> checkins) => db.Checkins.AddRange(checkins);

    public void Remove(Checkin checkin) => db.Checkins.Remove(checkin);
}

internal sealed class LeavePlanConfiguration : IEntityTypeConfiguration<LeavePlan>
{
    public void Configure(EntityTypeBuilder<LeavePlan> builder)
    {
        builder.ToTable("leave_plan");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasIndex(p => new { p.CompanyId, p.FiscalYear });
        builder.HasIndex(p => new { p.EmployeeId, p.FiscalYear });
        builder.Property(p => p.EmployeeName).HasMaxLength(140).IsRequired();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.DecidedBy).HasMaxLength(140);
        builder.Property(p => p.RejectReason).HasMaxLength(500);
        builder.Property<List<LeavePlanPart>>("_parts").HasColumnName("parts").IsJsonList();
        builder.Ignore(p => p.Parts);
        builder.Ignore(p => p.TotalDays);
        builder.Property(p => p.CreatedBy).HasMaxLength(140);
        builder.Property(p => p.ModifiedBy).HasMaxLength(140);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class LeavePlanRepository(HrDbContext db) : ILeavePlanRepository
{
    public Task<LeavePlan?> GetAsync(Guid id, CancellationToken cancellationToken) => db.LeavePlans.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LeavePlan>> ListAsync(Guid companyId, int fiscalYear, CancellationToken cancellationToken) =>
        await db.LeavePlans.AsNoTracking().Where(p => p.CompanyId == companyId && p.FiscalYear == fiscalYear).OrderBy(p => p.EmployeeName)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<LeavePlan?> LiveForAsync(Guid employeeId, int fiscalYear, CancellationToken cancellationToken) =>
        db.LeavePlans.FirstOrDefaultAsync(p => p.EmployeeId == employeeId && p.FiscalYear == fiscalYear && p.Status != LeavePlanStatus.Cancelled, cancellationToken);

    public void Add(LeavePlan plan) => db.LeavePlans.Add(plan);
}

internal sealed class VacancyRepository(HrDbContext db) : IVacancyRepository
{
    public Task<InternalVacancy?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Vacancies.FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    // xmin (the row version) is a system column that "*" leaves out, so it is named.
    public Task<InternalVacancy?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        db.Vacancies.FromSql($"SELECT *, xmin FROM hr.internal_vacancy WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<InternalVacancy>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Vacancies.AsNoTracking().Where(v => v.CompanyId == companyId).OrderByDescending(v => v.PostingDate).ThenByDescending(v => v.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(InternalVacancy vacancy) => db.Vacancies.Add(vacancy);
}

internal sealed class JobRepository(HrDbContext db) : IJobRepository
{
    public async Task<IReadOnlyList<EmployeeJob>> HistoryAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.Jobs.Where(j => j.EmployeeId == employeeId).OrderBy(j => j.FromDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<EmployeeJob>> InForceAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken) =>
        (await db.Jobs.AsNoTracking().Where(j => j.CompanyId == companyId && j.FromDate <= date).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(j => j.EmployeeId).Select(g => g.MaxBy(j => j.FromDate)!).ToList();

    public void Add(EmployeeJob job) => db.Jobs.Add(job);

    public void Remove(EmployeeJob job) => db.Jobs.Remove(job);

    public async Task<IReadOnlyList<BranchOffice>> BranchesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.BranchOffices.Where(b => b.CompanyId == companyId).OrderBy(b => b.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<BranchOffice?> GetBranchAsync(Guid id, CancellationToken cancellationToken) => db.BranchOffices.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public void Add(BranchOffice branch) => db.BranchOffices.Add(branch);

    public Task<JobChange?> GetChangeAsync(Guid id, CancellationToken cancellationToken) => db.JobChanges.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<JobChange>> ListChangesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.JobChanges.AsNoTracking().Where(c => c.CompanyId == companyId).OrderByDescending(c => c.PostingDate).ThenByDescending(c => c.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(JobChange change) => db.JobChanges.Add(change);

    public void Remove(JobChange change) => db.JobChanges.Remove(change);
}

internal sealed class GuaranteeRepository(HrDbContext db) : IGuaranteeRepository
{
    public Task<CollateralType?> GetCollateralTypeAsync(Guid id, CancellationToken cancellationToken) => db.CollateralTypes.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CollateralType>> ListCollateralTypesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.CollateralTypes.AsNoTracking().Where(t => t.CompanyId == companyId).OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(CollateralType type) => db.CollateralTypes.Add(type);

    public Task<EmployeeGuarantee?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Guarantees.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EmployeeGuarantee>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Guarantees.AsNoTracking().Where(g => g.CompanyId == companyId).OrderByDescending(g => g.PostingDate).ThenByDescending(g => g.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<EmployeeGuarantee>> ActiveOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.Guarantees.Where(g => g.EmployeeId == employeeId && g.DocStatus == DocStatus.Submitted && g.ReleasedOn == null)
            .OrderBy(g => g.PostingDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(EmployeeGuarantee guarantee) => db.Guarantees.Add(guarantee);
}

internal sealed class AppraisalTemplateConfiguration : IEntityTypeConfiguration<AppraisalTemplate>
{
    public void Configure(EntityTypeBuilder<AppraisalTemplate> builder)
    {
        builder.ToTable("appraisal_template");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasIndex(t => t.CompanyId);
        builder.Property(t => t.Name).HasMaxLength(140).IsRequired();
        builder.Property<List<AppraisalCriterion>>("_criteria").HasColumnName("criteria").IsJsonList();
        builder.Ignore(t => t.Criteria);
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class ImprovementAreaConfiguration : IEntityTypeConfiguration<ImprovementArea>
{
    public void Configure(EntityTypeBuilder<ImprovementArea> builder)
    {
        builder.ToTable("improvement_area");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.Property(a => a.Name).HasMaxLength(140).IsRequired();
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class AppraisalConfiguration : IEntityTypeConfiguration<Appraisal>
{
    public void Configure(EntityTypeBuilder<Appraisal> builder)
    {
        builder.ToTable("appraisal");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.HasIndex(a => new { a.CompanyId, a.Name }).IsUnique();
        builder.HasIndex(a => a.EmployeeId);
        builder.Property(a => a.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.EmployeeName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.TemplateName).HasMaxLength(140).IsRequired();
        builder.Property(a => a.Reviewer).HasMaxLength(140);
        builder.Property(a => a.ReviewedBy).HasMaxLength(140);
        builder.Property(a => a.Reflection).HasMaxLength(2000);
        builder.Property(a => a.ReviewerComment).HasMaxLength(2000);
        builder.Property<List<CriterionScore>>("_scores").HasColumnName("scores").IsJsonList();
        builder.Property<List<string>>("_improvementAreas").HasColumnName("improvement_areas").IsJsonList();
        builder.Ignore(a => a.Scores);
        builder.Ignore(a => a.ImprovementAreas);
        builder.Ignore(a => a.SelfTotal);
        builder.Ignore(a => a.Total);
        builder.Ignore(a => a.DocumentType);
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class AppraisalRepository(HrDbContext db) : IAppraisalRepository
{
    public Task<AppraisalTemplate?> GetTemplateAsync(Guid id, CancellationToken cancellationToken) => db.AppraisalTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AppraisalTemplate>> ListTemplatesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.AppraisalTemplates.AsNoTracking().Where(t => t.CompanyId == companyId).OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(AppraisalTemplate template) => db.AppraisalTemplates.Add(template);

    public async Task<IReadOnlyList<ImprovementArea>> ListAreasAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.ImprovementAreas.AsNoTracking().Where(a => a.CompanyId == companyId).OrderBy(a => a.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(ImprovementArea area) => db.ImprovementAreas.Add(area);

    public Task<Appraisal?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Appraisals.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Appraisal>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Appraisals.AsNoTracking().Where(a => a.CompanyId == companyId).OrderByDescending(a => a.PeriodTo).ThenBy(a => a.EmployeeName)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Appraisal>> ForEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.Appraisals.AsNoTracking().Where(a => a.EmployeeId == employeeId).OrderByDescending(a => a.PeriodTo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Appraisal appraisal) => db.Appraisals.Add(appraisal);
}

internal sealed class DisciplineRepository(HrDbContext db) : IDisciplineRepository
{
    public Task<DisciplinaryActionType?> GetTypeAsync(Guid id, CancellationToken cancellationToken) => db.DisciplinaryTypes.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DisciplinaryActionType>> ListTypesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.DisciplinaryTypes.AsNoTracking().Where(t => t.CompanyId == companyId).OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(DisciplinaryActionType type) => db.DisciplinaryTypes.Add(type);

    public Task<DisciplinaryAction?> GetAsync(Guid id, CancellationToken cancellationToken) => db.DisciplinaryActions.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DisciplinaryAction>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.DisciplinaryActions.AsNoTracking().Where(a => a.CompanyId == companyId).OrderByDescending(a => a.PostingDate).ThenByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DisciplinaryAction>> SuspensionsAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.DisciplinaryActions.AsNoTracking()
            .Where(a => a.EmployeeId == employeeId && a.DocStatus == DocStatus.Submitted && a.SuspensionFrom != null && a.SuspensionFrom <= to && a.SuspensionTo >= from)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(DisciplinaryAction action) => db.DisciplinaryActions.Add(action);
}

internal sealed class SeparationRepository(HrDbContext db) : ISeparationRepository
{
    public Task<ClearanceTemplate?> GetTemplateAsync(Guid id, CancellationToken cancellationToken) => db.ClearanceTemplates.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ClearanceTemplate>> ListTemplatesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.ClearanceTemplates.AsNoTracking().Where(t => t.CompanyId == companyId).OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(ClearanceTemplate template) => db.ClearanceTemplates.Add(template);

    public Task<Separation?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Separations.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Separation>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Separations.AsNoTracking().Where(s => s.CompanyId == companyId).OrderByDescending(s => s.LastWorkingDay).ThenByDescending(s => s.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Separation?> OpenForAsync(Guid employeeId, CancellationToken cancellationToken, Guid? except = null) =>
        db.Separations.AsNoTracking().FirstOrDefaultAsync(s => s.EmployeeId == employeeId && s.DocStatus != DocStatus.Cancelled && s.Id != except, cancellationToken);

    public void Add(Separation separation) => db.Separations.Add(separation);
}

internal sealed class EmployeeAdvanceRepository(HrDbContext db) : IEmployeeAdvanceRepository
{
    public Task<EmployeeAdvance?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Advances.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EmployeeAdvance>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Advances.AsNoTracking().Where(a => a.CompanyId == companyId).OrderByDescending(a => a.PostingDate).ThenByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<EmployeeAdvance>> OfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.Advances.AsNoTracking().Where(a => a.EmployeeId == employeeId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(EmployeeAdvance advance) => db.Advances.Add(advance);
}

internal sealed class PerDiemRepository(HrDbContext db) : IPerDiemRepository
{
    public Task<PerDiemGrade?> GetGradeAsync(Guid id, CancellationToken cancellationToken) => db.PerDiemGrades.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PerDiemGrade>> ListGradesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.PerDiemGrades.AsNoTracking().Where(g => g.CompanyId == companyId).OrderBy(g => g.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PerDiemGrade grade) => db.PerDiemGrades.Add(grade);

    public Task<EmployeePerDiemGrade?> GradeOfAsync(Guid employeeId, CancellationToken cancellationToken) =>
        db.EmployeeGrades.FirstOrDefaultAsync(a => a.EmployeeId == employeeId, cancellationToken);

    public async Task<IReadOnlyList<EmployeePerDiemGrade>> AssignmentsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.EmployeeGrades.AsNoTracking().Where(a => a.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(EmployeePerDiemGrade assignment) => db.EmployeeGrades.Add(assignment);

    public Task<PerDiemClaim?> GetClaimAsync(Guid id, CancellationToken cancellationToken) => db.Claims.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PerDiemClaim>> ListClaimsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Claims.AsNoTracking().Where(c => c.CompanyId == companyId).OrderByDescending(c => c.PostingDate).ThenByDescending(c => c.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PerDiemClaim>> ExpenseClaimsAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Claims.AsNoTracking().Where(c => c.EmployeeId == employeeId && c.Kind == ClaimKind.Expense && c.PostingDate >= from && c.PostingDate <= to)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PerDiemClaim claim) => db.Claims.Add(claim);

    public async Task<IReadOnlyList<ExpenseCategory>> ListCategoriesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.ExpenseCategories.Where(c => c.CompanyId == companyId).OrderBy(c => c.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ExpenseCategory?> GetCategoryAsync(Guid id, CancellationToken cancellationToken) =>
        db.ExpenseCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(ExpenseCategory category) => db.ExpenseCategories.Add(category);
}

internal sealed class HrNumbers(HrDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IHrNumbers;

internal sealed class HrMigrator(HrDbContext db) : IModuleMigrator
{
    public string ModuleId => HrModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class HrDbContextDesignTimeFactory : IDesignTimeDbContextFactory<HrDbContext>
{
    public HrDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<HrDbContext>();
        HrDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new HrDbContext(options.Options);
    }
}
