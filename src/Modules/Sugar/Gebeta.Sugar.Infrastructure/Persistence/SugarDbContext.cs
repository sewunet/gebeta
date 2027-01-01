using Gebeta.Application;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Application;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Sugar.Infrastructure.Persistence;

/// <summary>Sugar's database: PostgreSQL schema <c>sugar</c>, with its own migration history.</summary>
public sealed class SugarDbContext(DbContextOptions<SugarDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), ISugarUnitOfWork
{
    public const string SchemaName = "sugar";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<FarmSection> Sections => Set<FarmSection>();
    public DbSet<Variety> Varieties => Set<Variety>();
    public DbSet<FieldOperation> Operations => Set<FieldOperation>();
    public DbSet<Machine> Machines => Set<Machine>();
    public DbSet<SugarSettings> Settings => Set<SugarSettings>();
    public DbSet<CaneField> Fields => Set<CaneField>();
    public DbSet<Crop> Crops => Set<Crop>();
    public DbSet<FieldJobCard> JobCards => Set<FieldJobCard>();
    public DbSet<WeighbridgeTicket> Tickets => Set<WeighbridgeTicket>();
    public DbSet<Grower> Growers => Set<Grower>();
    public DbSet<CanePrice> Prices => Set<CanePrice>();
    public DbSet<GrowerAdvance> Advances => Set<GrowerAdvance>();
    public DbSet<CanePaymentRun> Runs => Set<CanePaymentRun>();
    public DbSet<MillProduct> Products => Set<MillProduct>();
    public DbSet<CrushingSeason> Seasons => Set<CrushingSeason>();
    public DbSet<DailyMillReport> MillReports => Set<DailyMillReport>();
    public DbSet<SugarAllocation> Allocations => Set<SugarAllocation>();
    public DbSet<LoadingOrder> LoadingOrders => Set<LoadingOrder>();
    public DbSet<GatePass> GatePasses => Set<GatePass>();
    public DbSet<OperationProcedure> Procedures => Set<OperationProcedure>();
    public DbSet<MachineRate> MachineRates => Set<MachineRate>();
    public DbSet<MachineDowntime> Downtime => Set<MachineDowntime>();
    public DbSet<Canal> Canals => Set<Canal>();
    public DbSet<IrrigationRecord> Irrigations => Set<IrrigationRecord>();
    public DbSet<WeatherStation> Stations => Set<WeatherStation>();
    public DbSet<FieldObservation> Observations => Set<FieldObservation>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal static class Common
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
}

internal sealed class CampaignConfiguration : IEntityTypeConfiguration<Campaign>
{
    public void Configure(EntityTypeBuilder<Campaign> builder)
    {
        builder.ToTable("campaign");
        Common.Audit(builder);
        builder.Property(c => c.Name).HasMaxLength(40).IsRequired();
        builder.HasIndex(c => new { c.CompanyId, c.Name }).IsUnique();
        builder.HasIndex(c => c.CompanyId).IsUnique().HasFilter("is_current").HasDatabaseName("ix_campaign_one_current"); // one current campaign a company
    }
}

internal sealed class FarmSectionConfiguration : IEntityTypeConfiguration<FarmSection>
{
    public void Configure(EntityTypeBuilder<FarmSection> builder)
    {
        builder.ToTable("farm_section");
        Common.Audit(builder);
        builder.Property(s => s.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(s => new { s.CompanyId, s.Code }).IsUnique();
        builder.Property(s => s.Name).HasMaxLength(140).IsRequired();
        builder.Property(s => s.Supervisor).HasMaxLength(140);
    }
}

internal sealed class VarietyConfiguration : IEntityTypeConfiguration<Variety>
{
    public void Configure(EntityTypeBuilder<Variety> builder)
    {
        builder.ToTable("variety");
        Common.Audit(builder);
        builder.Property(v => v.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(v => new { v.CompanyId, v.Code }).IsUnique();
        builder.Property(v => v.Name).HasMaxLength(140).IsRequired();
        builder.Property(v => v.Remark).HasMaxLength(300);
    }
}

internal sealed class FieldOperationConfiguration : IEntityTypeConfiguration<FieldOperation>
{
    public void Configure(EntityTypeBuilder<FieldOperation> builder)
    {
        builder.ToTable("field_operation");
        Common.Audit(builder);
        builder.Property(o => o.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(o => new { o.CompanyId, o.Code }).IsUnique();
        builder.Property(o => o.Name).HasMaxLength(140).IsRequired();
        builder.Property(o => o.Stage).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Unit).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.StandardRate).HasPrecision(21, 2);
    }
}

internal sealed class MachineConfiguration : IEntityTypeConfiguration<Machine>
{
    public void Configure(EntityTypeBuilder<Machine> builder)
    {
        builder.ToTable("machine");
        Common.Audit(builder);
        builder.Property(m => m.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(m => new { m.CompanyId, m.Code }).IsUnique();
        builder.Property(m => m.Name).HasMaxLength(140).IsRequired();
        builder.Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.PlateNumber).HasMaxLength(20);
        builder.Property(m => m.AssetNumber).HasMaxLength(60);
        builder.Property(m => m.RatePerHour).HasPrecision(21, 2);
        builder.Property(m => m.FuelLitresPerHour).HasPrecision(9, 2);
    }
}

internal sealed class SugarSettingsConfiguration : IEntityTypeConfiguration<SugarSettings>
{
    public void Configure(EntityTypeBuilder<SugarSettings> builder)
    {
        builder.ToTable("settings");
        Common.Audit(builder);
        builder.HasIndex(s => s.CompanyId).IsUnique();
        builder.Property(s => s.FuelPricePerLitre).HasPrecision(21, 4);
        builder.Property(s => s.MaterialsAccountCode).HasMaxLength(20);
        builder.Property(s => s.CaneAccountCode).HasMaxLength(20);
        builder.Property(s => s.GrowerPayableAccountCode).HasMaxLength(20);
        builder.Property(s => s.GrowerAdvancesAccountCode).HasMaxLength(20);
        builder.Property(s => s.ServicesIncomeAccountCode).HasMaxLength(20);
        builder.Property(s => s.LevyPayableAccountCode).HasMaxLength(20);
        builder.Property(s => s.WithholdingAccountCode).HasMaxLength(20);
        builder.Ignore(s => s.CaneAccount);
        builder.Ignore(s => s.GrowerPayableAccount);
        builder.Ignore(s => s.GrowerAdvancesAccount);
        builder.Ignore(s => s.ServicesIncomeAccount);
        builder.Ignore(s => s.LevyPayableAccount);
        builder.Ignore(s => s.WithholdingAccount);
    }
}

internal sealed class CaneFieldConfiguration : IEntityTypeConfiguration<CaneField>
{
    public void Configure(EntityTypeBuilder<CaneField> builder)
    {
        builder.ToTable("field");
        Common.Audit(builder);
        builder.Property(f => f.Number).HasMaxLength(30).IsRequired();
        builder.HasIndex(f => new { f.CompanyId, f.Number }).IsUnique();
        builder.HasIndex(f => f.SectionId);
        builder.Property(f => f.GrossHa).HasPrecision(9, 2);
        builder.Property(f => f.NetHa).HasPrecision(9, 2);
        builder.Property(f => f.SoilType).HasMaxLength(60);
        builder.Property(f => f.Irrigation).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.Canal).HasMaxLength(60);
        builder.HasIndex(f => f.CanalId).HasFilter("canal_id IS NOT NULL");
        builder.Property(f => f.Village).HasMaxLength(140);
        builder.Property(f => f.Latitude).HasPrecision(9, 6);
        builder.Property(f => f.Longitude).HasPrecision(9, 6);
        builder.Property(f => f.Supervisor).HasMaxLength(140);
        builder.Property(f => f.Remark).HasMaxLength(300);
        builder.HasIndex(f => f.GrowerId).HasFilter("grower_id IS NOT NULL");
        builder.Property(f => f.GrowerName).HasMaxLength(140);
        builder.HasMany(f => f.Crops).WithOne().HasForeignKey(c => c.FieldId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(f => f.Crops).HasField("_crops").UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        builder.Ignore(f => f.CurrentCrop);
        builder.Ignore(f => f.LatestCrop);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class CropConfiguration : IEntityTypeConfiguration<Crop>
{
    public void Configure(EntityTypeBuilder<Crop> builder)
    {
        builder.ToTable("crop");
        Common.Audit(builder);
        builder.HasIndex(c => new { c.FieldId, c.Cycle, c.StartedOn });
        builder.HasIndex(c => c.FieldId).IsUnique().HasFilter("status IN ('Growing', 'Harvesting')").HasDatabaseName("ix_crop_one_current_per_field");
        builder.Property(c => c.VarietyCode).HasMaxLength(30).IsRequired();
        builder.Property(c => c.AreaHa).HasPrecision(9, 2);
        builder.Property(c => c.EstimatedTch).HasPrecision(9, 2);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.AbandonReason).HasMaxLength(300);
        builder.Property(c => c.Tonnes).HasPrecision(21, 3);
        builder.Property(c => c.MachineCost).HasPrecision(21, 2);
        builder.Property(c => c.FuelCost).HasPrecision(21, 2);
        builder.Property(c => c.LabourCost).HasPrecision(21, 2);
        builder.Property(c => c.MaterialCost).HasPrecision(21, 2);
        builder.Ignore(c => c.TotalCost);
        builder.Ignore(c => c.EndedOn);
        builder.Ignore(c => c.Label);
        builder.Ignore(c => c.Tch);
        builder.Ignore(c => c.Tchm);
        builder.Ignore(c => c.CostPerHa);
        builder.Ignore(c => c.CostPerTonne);
        builder.Property<List<PlannedOperation>>("_plan").HasColumnName("plan").IsJsonList();
        builder.Property(c => c.ProcedureCode).HasMaxLength(30);
        builder.Ignore(c => c.Plan);
        builder.Ignore(c => c.PlannedCost);
        builder.Property<uint>("Version").IsRowVersion(); // two loads or job cards of one crop submitted at once: one waits and tries again
    }
}

internal sealed class FieldJobCardConfiguration : IEntityTypeConfiguration<FieldJobCard>
{
    public void Configure(EntityTypeBuilder<FieldJobCard> builder)
    {
        builder.ToTable("field_job_card");
        Common.Document(builder);
        builder.HasIndex(j => new { j.FieldId, j.PostingDate });
        builder.HasIndex(j => j.CropId);
        builder.HasIndex(j => j.MachineId).HasFilter("machine_id IS NOT NULL");
        builder.Property(j => j.FieldNumber).HasMaxLength(30).IsRequired();
        builder.Property(j => j.OperationCode).HasMaxLength(30).IsRequired();
        builder.Property(j => j.OperationName).HasMaxLength(140).IsRequired();
        builder.Property(j => j.Stage).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.Unit).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.Quantity).HasPrecision(21, 3);
        builder.Property(j => j.MachineCode).HasMaxLength(30);
        builder.Property(j => j.ImplementCode).HasMaxLength(30);
        builder.Property(j => j.ExpectedHours).HasPrecision(12, 2);
        builder.Property(j => j.MeterStart).HasPrecision(12, 1);
        builder.Property(j => j.MeterEnd).HasPrecision(12, 1);
        builder.Property(j => j.MachineRate).HasPrecision(21, 2);
        builder.Property(j => j.FuelLitres).HasPrecision(12, 2);
        builder.Property(j => j.FuelPricePerLitre).HasPrecision(21, 4);
        builder.Property(j => j.Supervisor).HasMaxLength(140);
        builder.Property(j => j.Remark).HasMaxLength(300);
        builder.Property(j => j.StockEntryNumber).HasMaxLength(60);
        builder.Property<List<LabourLine>>("_labour").HasColumnName("labour").IsJsonList();
        builder.Property<List<MaterialLine>>("_materials").HasColumnName("materials").IsJsonList();
        builder.Ignore(j => j.Labour);
        builder.Ignore(j => j.Materials);
        builder.Ignore(j => j.Hours);
        builder.Ignore(j => j.MachineCost);
        builder.Ignore(j => j.FuelCost);
        builder.Ignore(j => j.LabourCost);
        builder.Ignore(j => j.MaterialCost);
        builder.Ignore(j => j.TotalCost);
        builder.Ignore(j => j.IssuesStock);
        builder.Ignore(j => j.IsChargeable);
        builder.HasIndex(j => new { j.GrowerId, j.PaymentRunId }).HasFilter("grower_id IS NOT NULL");
        builder.Property<uint>("Version").IsRowVersion(); // two payment runs submitted at once cannot both charge it
    }
}

internal sealed class WeighbridgeTicketConfiguration : IEntityTypeConfiguration<WeighbridgeTicket>
{
    public void Configure(EntityTypeBuilder<WeighbridgeTicket> builder)
    {
        builder.ToTable("weighbridge_ticket");
        Common.Document(builder);
        builder.HasIndex(t => new { t.FieldId, t.PostingDate });
        builder.HasIndex(t => t.CropId);
        builder.Property(t => t.FieldNumber).HasMaxLength(30).IsRequired();
        builder.Property(t => t.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Haulage).HasMaxLength(30);
        builder.Property(t => t.Trailer).HasMaxLength(30);
        builder.Property(t => t.Driver).HasMaxLength(140);
        builder.Property(t => t.GrossKg).HasPrecision(12, 0);
        builder.Property(t => t.TareKg).HasPrecision(12, 0);
        builder.Property(t => t.Remark).HasMaxLength(300);
        builder.Ignore(t => t.NetKg);
        builder.Ignore(t => t.NetTonnes);
        builder.Ignore(t => t.HoursSinceBurn);
        builder.Ignore(t => t.IsStale);
        builder.Property(t => t.Pol).HasPrecision(5, 2);
        builder.HasIndex(t => new { t.GrowerId, t.PaymentRunId }).HasFilter("grower_id IS NOT NULL");
        builder.Property<uint>("Version").IsRowVersion(); // two payment runs submitted at once cannot both pay it
    }
}

internal sealed class GrowerConfiguration : IEntityTypeConfiguration<Grower>
{
    public void Configure(EntityTypeBuilder<Grower> builder)
    {
        builder.ToTable("grower");
        Common.Audit(builder);
        builder.Property(g => g.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(g => new { g.CompanyId, g.Code }).IsUnique();
        builder.HasIndex(g => new { g.CompanyId, g.PartyId }).IsUnique();
        builder.HasIndex(g => g.CooperativeId).HasFilter("cooperative_id IS NOT NULL");
        builder.Property(g => g.Name).HasMaxLength(140).IsRequired();
        builder.Property(g => g.Tin).HasMaxLength(20);
        builder.Property(g => g.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(g => g.LevyPerTonne).HasPrecision(21, 2);
        builder.Property(g => g.ContractNumber).HasMaxLength(60);
        builder.Property(g => g.LandHa).HasPrecision(12, 2);
        builder.Property(g => g.Village).HasMaxLength(140);
        builder.Property(g => g.BankName).HasMaxLength(140);
        builder.Property(g => g.BankAccount).HasMaxLength(40);
        builder.Property(g => g.Remark).HasMaxLength(300);
    }
}

internal sealed class CanePriceConfiguration : IEntityTypeConfiguration<CanePrice>
{
    public void Configure(EntityTypeBuilder<CanePrice> builder)
    {
        builder.ToTable("cane_price");
        Common.Audit(builder);
        builder.HasIndex(p => new { p.CampaignId, p.EffectiveFrom }).IsUnique();
        builder.HasIndex(p => p.CompanyId);
        builder.Property(p => p.PricePerTonne).HasPrecision(21, 2);
        builder.Property(p => p.BasePol).HasPrecision(5, 2);
        builder.Property(p => p.PremiumPerPoint).HasPrecision(21, 2);
        builder.Property(p => p.DeductionPerPoint).HasPrecision(21, 2);
        builder.Property(p => p.CuttingPerTonne).HasPrecision(21, 2);
        builder.Property(p => p.HaulagePerTonne).HasPrecision(21, 2);
        builder.Property(p => p.Remark).HasMaxLength(300);
        builder.Ignore(p => p.Terms);
    }
}

internal sealed class GrowerAdvanceConfiguration : IEntityTypeConfiguration<GrowerAdvance>
{
    public void Configure(EntityTypeBuilder<GrowerAdvance> builder)
    {
        builder.ToTable("grower_advance");
        Common.Document(builder);
        builder.HasIndex(a => a.GrowerId);
        builder.HasIndex(a => a.FromRunId).HasFilter("from_run_id IS NOT NULL");
        builder.Property(a => a.GrowerCode).HasMaxLength(30).IsRequired();
        builder.Property(a => a.GrowerName).HasMaxLength(140).IsRequired();
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Description).HasMaxLength(300).IsRequired();
        builder.Property(a => a.Amount).HasPrecision(21, 2);
        builder.Property(a => a.PaidFromAccount).HasMaxLength(20);
        builder.Property(a => a.Recovered).HasPrecision(21, 2);
        builder.Ignore(a => a.Balance);
        builder.Property<uint>("Version").IsRowVersion(); // two payment runs submitted at once cannot both recover it
    }
}

internal sealed class CanePaymentRunConfiguration : IEntityTypeConfiguration<CanePaymentRun>
{
    public void Configure(EntityTypeBuilder<CanePaymentRun> builder)
    {
        builder.ToTable("cane_payment_run");
        Common.Document(builder);
        builder.HasIndex(r => r.CampaignId);
        builder.Property(r => r.CampaignName).HasMaxLength(40).IsRequired();
        builder.Property(r => r.Remark).HasMaxLength(300);
        builder.Property(r => r.PaidFromAccount).HasMaxLength(20);
        builder.Property(r => r.PaymentReference).HasMaxLength(60);
        builder.Property<List<PaymentLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(r => r.Lines);
        builder.Ignore(r => r.Tonnes);
        builder.Ignore(r => r.Gross);
        builder.Ignore(r => r.Charges);
        builder.Ignore(r => r.Levy);
        builder.Ignore(r => r.Withholding);
        builder.Ignore(r => r.AdvancesRecovered);
        builder.Ignore(r => r.CarriedForward);
        builder.Ignore(r => r.Net);
    }
}

internal sealed class MillProductConfiguration : IEntityTypeConfiguration<MillProduct>
{
    public void Configure(EntityTypeBuilder<MillProduct> builder)
    {
        builder.ToTable("mill_product");
        Common.Audit(builder);
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();
        builder.Property(p => p.Code).HasMaxLength(30).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(140).IsRequired();
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.UnitKg).HasPrecision(12, 3);
        builder.Property(p => p.StandardCost).HasPrecision(21, 4);
        builder.Property(p => p.ItemCode).HasMaxLength(60);
    }
}

internal sealed class CrushingSeasonConfiguration : IEntityTypeConfiguration<CrushingSeason>
{
    public void Configure(EntityTypeBuilder<CrushingSeason> builder)
    {
        builder.ToTable("crushing_season");
        Common.Audit(builder);
        builder.HasIndex(s => s.CampaignId).IsUnique(); // one season a campaign
        builder.HasIndex(s => s.CompanyId);
        builder.Property(s => s.PlanCaneTonnes).HasPrecision(18, 3);
        builder.Property(s => s.PlanSugarTonnes).HasPrecision(18, 3);
        builder.Property(s => s.Remark).HasMaxLength(300);
        builder.Ignore(s => s.PlanRecovery);
        builder.Ignore(s => s.PlanTcd);
    }
}

internal sealed class SugarAllocationConfiguration : IEntityTypeConfiguration<SugarAllocation>
{
    public void Configure(EntityTypeBuilder<SugarAllocation> builder)
    {
        builder.ToTable("sugar_allocation");
        Common.Document(builder);
        builder.Property(a => a.Title).HasMaxLength(80).IsRequired();
        builder.Property(a => a.Remark).HasMaxLength(300);
        builder.Property<List<AllocationLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(a => a.Lines);
        builder.Ignore(a => a.Qty);
        builder.Ignore(a => a.Tonnes);
        builder.Ignore(a => a.Amount);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class LoadingOrderConfiguration : IEntityTypeConfiguration<LoadingOrder>
{
    public void Configure(EntityTypeBuilder<LoadingOrder> builder)
    {
        builder.ToTable("loading_order");
        Common.Document(builder);
        builder.HasIndex(o => new { o.AllocationId, o.AllocationLineId });
        builder.Property(o => o.AllocationNumber).HasMaxLength(40);
        builder.Property(o => o.BuyerName).HasMaxLength(140).IsRequired();
        builder.Property(o => o.BuyerTin).HasMaxLength(20);
        builder.Property(o => o.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Region).HasMaxLength(80);
        builder.Property(o => o.ProductCode).HasMaxLength(30);
        builder.Property(o => o.ProductName).HasMaxLength(140);
        builder.Property(o => o.UnitKg).HasPrecision(18, 3);
        builder.Property(o => o.Qty).HasPrecision(18, 3);
        builder.Property(o => o.Loaded).HasPrecision(18, 3);
        builder.Property(o => o.Price).HasPrecision(18, 4);
        builder.Property(o => o.VatPercent).HasPrecision(5, 2);
        builder.Property(o => o.WithholdingPercent).HasPrecision(5, 2);
        builder.Property(o => o.TruckPlate).HasMaxLength(20);
        builder.Property(o => o.Driver).HasMaxLength(140);
        builder.Property(o => o.Remark).HasMaxLength(300);
        builder.ComplexProperty(o => o.Payment, p =>
        {
            p.Property(x => x.Method).HasConversion<string>().HasMaxLength(20).HasColumnName("payment_method");
            p.Property(x => x.Reference).HasMaxLength(60).HasColumnName("payment_reference");
            p.Property(x => x.Bank).HasMaxLength(80).HasColumnName("payment_bank");
            p.Property(x => x.PaidOn).HasColumnName("paid_on");
            p.Property(x => x.Amount).HasPrecision(18, 2).HasColumnName("amount_paid");
            p.Property(x => x.DepositAccount).HasMaxLength(20).HasColumnName("deposit_account");
            p.Property(x => x.Withheld).HasPrecision(18, 2).HasColumnName("withheld");
            p.Property(x => x.WithholdingReceipt).HasMaxLength(60).HasColumnName("withholding_receipt");
        });
        foreach (var computed in new[] { nameof(LoadingOrder.Net), nameof(LoadingOrder.Vat), nameof(LoadingOrder.Total), nameof(LoadingOrder.Payable), nameof(LoadingOrder.Remaining),
            nameof(LoadingOrder.Tonnes), nameof(LoadingOrder.IsPaid) })
        {
            builder.Ignore(computed);
        }

        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class GatePassConfiguration : IEntityTypeConfiguration<GatePass>
{
    public void Configure(EntityTypeBuilder<GatePass> builder)
    {
        builder.ToTable("gate_pass");
        Common.Document(builder);
        builder.HasIndex(g => g.LoadingOrderId);
        builder.Property(g => g.LoadingOrderNumber).HasMaxLength(40);
        builder.Property(g => g.BuyerName).HasMaxLength(140).IsRequired();
        builder.Property(g => g.ProductCode).HasMaxLength(30);
        builder.Property(g => g.ProductName).HasMaxLength(140);
        builder.Property(g => g.UnitKg).HasPrecision(18, 3);
        builder.Property(g => g.Qty).HasPrecision(18, 3);
        builder.Property(g => g.TruckPlate).HasMaxLength(20).IsRequired();
        builder.Property(g => g.Trailer).HasMaxLength(20);
        builder.Property(g => g.Driver).HasMaxLength(140).IsRequired();
        builder.Property(g => g.DriverLicence).HasMaxLength(40);
        builder.Property(g => g.CheckedBy).HasMaxLength(140);
        builder.Property(g => g.Remark).HasMaxLength(300);
        builder.Property(g => g.StockEntryNumber).HasMaxLength(40);
        builder.Ignore(g => g.Tonnes);
        builder.Ignore(g => g.IssuesStock);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class DailyMillReportConfiguration : IEntityTypeConfiguration<DailyMillReport>
{
    public void Configure(EntityTypeBuilder<DailyMillReport> builder)
    {
        builder.ToTable("daily_mill_report");
        Common.Document(builder);
        builder.HasIndex(r => new { r.SeasonId, r.PostingDate });
        foreach (var tonnes in new[] { nameof(DailyMillReport.CaneReceived), nameof(DailyMillReport.OpeningYard), nameof(DailyMillReport.CaneCrushed), nameof(DailyMillReport.ClosingYard) })
        {
            builder.Property<decimal>(tonnes).HasPrecision(18, 3);
        }

        builder.Property(r => r.HoursCrushed).HasPrecision(5, 2);
        builder.Property(r => r.PolPercentCane).HasPrecision(5, 2);
        builder.Property(r => r.Purity).HasPrecision(5, 2);
        builder.Property(r => r.FibrePercent).HasPrecision(5, 2);
        builder.Property(r => r.Remark).HasMaxLength(300);
        builder.Property(r => r.StockEntryNumber).HasMaxLength(40);
        builder.Property<List<Stoppage>>("_stoppages").HasColumnName("stoppages").IsJsonList();
        builder.Property<List<MillOutput>>("_outputs").HasColumnName("outputs").IsJsonList();
        builder.Ignore(r => r.Stoppages);
        builder.Ignore(r => r.Outputs);
        builder.Ignore(r => r.StoppageHours);
        builder.Ignore(r => r.Tcd);
        builder.Ignore(r => r.TimeEfficiency);
        builder.Ignore(r => r.SugarTonnes);
        builder.Ignore(r => r.MolassesTonnes);
        builder.Ignore(r => r.BagasseTonnes);
        builder.Ignore(r => r.Recovery);
        builder.Ignore(r => r.TcTs);
        builder.Ignore(r => r.MolassesPercent);
        builder.Ignore(r => r.BagassePercent);
        builder.Ignore(r => r.ReceivesStock);
        builder.Property<uint>("Version").IsRowVersion(); // two people cannot submit the same day at once
    }
}

internal sealed class SugarRepository(SugarDbContext db) : ISugarRepository
{
    public async Task<IReadOnlyList<Campaign>> CampaignsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Campaigns.AsNoTracking().Where(c => c.CompanyId == companyId).OrderByDescending(c => c.StartsOn).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Campaign?> GetCampaignAsync(Guid id, CancellationToken cancellationToken) => db.Campaigns.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(Campaign campaign) => db.Campaigns.Add(campaign);

    public async Task<IReadOnlyList<FarmSection>> SectionsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Sections.AsNoTracking().Where(s => s.CompanyId == companyId).OrderBy(s => s.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<FarmSection?> GetSectionAsync(Guid id, CancellationToken cancellationToken) => db.Sections.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public void Add(FarmSection section) => db.Sections.Add(section);

    public async Task<IReadOnlyList<Variety>> VarietiesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Varieties.AsNoTracking().Where(v => v.CompanyId == companyId).OrderBy(v => v.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Variety?> GetVarietyAsync(Guid id, CancellationToken cancellationToken) => db.Varieties.FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public void Add(Variety variety) => db.Varieties.Add(variety);

    public async Task<IReadOnlyList<FieldOperation>> OperationsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Operations.AsNoTracking().Where(o => o.CompanyId == companyId).OrderBy(o => o.Stage).ThenBy(o => o.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<FieldOperation?> GetOperationAsync(Guid id, CancellationToken cancellationToken) => db.Operations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public void Add(FieldOperation operation) => db.Operations.Add(operation);

    public async Task<IReadOnlyList<Machine>> MachinesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Machines.AsNoTracking().Where(m => m.CompanyId == companyId).OrderBy(m => m.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Machine?> GetMachineAsync(Guid id, CancellationToken cancellationToken) => db.Machines.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public void Add(Machine machine) => db.Machines.Add(machine);

    public Task<SugarSettings?> GetSettingsAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Settings.FirstOrDefaultAsync(s => s.CompanyId == companyId, cancellationToken);

    public void Add(SugarSettings settings) => db.Settings.Add(settings);

    public Task<bool> CodeTakenAsync<T>(Guid companyId, string code, Guid? exceptId, CancellationToken cancellationToken)
        where T : Entity =>
        typeof(T) switch
        {
            var t when t == typeof(FarmSection) => db.Sections.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            var t when t == typeof(Variety) => db.Varieties.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            var t when t == typeof(FieldOperation) => db.Operations.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            var t when t == typeof(Machine) => db.Machines.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            var t when t == typeof(Grower) => db.Growers.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            var t when t == typeof(CaneField) => db.Fields.AnyAsync(x => x.CompanyId == companyId && x.Number == code && x.Id != exceptId, cancellationToken),
            _ => throw new InvalidOperationException($"{typeof(T).Name} has no code."),
        };

    public async Task<IReadOnlyList<CaneField>> FieldsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Fields.AsNoTracking().Where(f => f.CompanyId == companyId).OrderBy(f => f.Number).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<CaneField?> GetFieldAsync(Guid id, CancellationToken cancellationToken) => db.Fields.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public void Add(CaneField field) => db.Fields.Add(field);

    public Task<FieldJobCard?> GetJobCardAsync(Guid id, CancellationToken cancellationToken) => db.JobCards.FirstOrDefaultAsync(j => j.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FieldJobCard>> JobCardsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? fieldId, CancellationToken cancellationToken) =>
        await db.JobCards.AsNoTracking()
            .Where(j => j.CompanyId == companyId && (from == null || j.PostingDate >= from) && (to == null || j.PostingDate <= to) && (fieldId == null || j.FieldId == fieldId))
            .OrderByDescending(j => j.PostingDate).ThenByDescending(j => j.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FieldJobCard>> SubmittedCardsOfMachineAsync(Guid machineId, CancellationToken cancellationToken) =>
        await db.JobCards.AsNoTracking().Where(j => j.MachineId == machineId && j.DocStatus == DocStatus.Submitted).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FieldJobCard>> SubmittedCardsOfCropsAsync(IReadOnlyCollection<Guid> cropIds, CancellationToken cancellationToken) =>
        await db.JobCards.AsNoTracking().Where(j => j.CropId != null && cropIds.Contains(j.CropId.Value) && j.DocStatus == DocStatus.Submitted)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(FieldJobCard card) => db.JobCards.Add(card);

    public Task<WeighbridgeTicket?> GetTicketAsync(Guid id, CancellationToken cancellationToken) => db.Tickets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WeighbridgeTicket>> TicketsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? fieldId, CancellationToken cancellationToken) =>
        await db.Tickets.AsNoTracking()
            .Where(t => t.CompanyId == companyId && (from == null || t.PostingDate >= from) && (to == null || t.PostingDate <= to) && (fieldId == null || t.FieldId == fieldId))
            .OrderByDescending(t => t.WeighedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WeighbridgeTicket>> SubmittedTicketsOfCropAsync(Guid cropId, CancellationToken cancellationToken) =>
        await db.Tickets.AsNoTracking().Where(t => t.CropId == cropId && t.DocStatus == DocStatus.Submitted).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(WeighbridgeTicket ticket) => db.Tickets.Add(ticket);

    public async Task<IReadOnlyList<Grower>> GrowersAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Growers.Where(g => g.CompanyId == companyId).OrderBy(g => g.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Grower?> GetGrowerAsync(Guid id, CancellationToken cancellationToken) => db.Growers.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public Task<bool> PartyIsGrowerAsync(Guid companyId, Guid partyId, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Growers.AnyAsync(g => g.CompanyId == companyId && g.PartyId == partyId && g.Id != exceptId, cancellationToken);

    public void Add(Grower grower) => db.Growers.Add(grower);

    public async Task<IReadOnlyList<CanePrice>> PricesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Prices.AsNoTracking().Where(p => p.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<CanePrice?> GetPriceAsync(Guid id, CancellationToken cancellationToken) => db.Prices.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Add(CanePrice price) => db.Prices.Add(price);

    public Task<GrowerAdvance?> GetAdvanceAsync(Guid id, CancellationToken cancellationToken) => db.Advances.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<GrowerAdvance>> AdvancesAsync(Guid companyId, Guid? growerId, CancellationToken cancellationToken) =>
        await db.Advances.Where(a => a.CompanyId == companyId && (growerId == null || a.GrowerId == growerId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<GrowerAdvance>> AdvancesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Advances.Where(a => ids.Contains(a.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(GrowerAdvance advance) => db.Advances.Add(advance);

    public async Task<IReadOnlyList<WeighbridgeTicket>> UnpaidGrowerTicketsAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken) =>
        await db.Tickets.AsNoTracking()
            .Where(t => t.CompanyId == companyId && t.GrowerId != null && t.PaymentRunId == null && t.DocStatus == DocStatus.Submitted && t.PostingDate <= to)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FieldJobCard>> UnchargedGrowerCardsAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken) =>
        await db.JobCards.AsNoTracking()
            .Where(j => j.CompanyId == companyId && j.GrowerId != null && j.ChargeToGrower && j.PaymentRunId == null && j.DocStatus == DocStatus.Submitted && j.PostingDate <= to)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WeighbridgeTicket>> TicketsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Tickets.Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FieldJobCard>> JobCardsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.JobCards.Where(j => ids.Contains(j.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<CanePaymentRun?> GetRunAsync(Guid id, CancellationToken cancellationToken) => db.Runs.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CanePaymentRun>> RunsAsync(Guid companyId, Guid? campaignId, CancellationToken cancellationToken) =>
        await db.Runs.AsNoTracking().Where(r => r.CompanyId == companyId && (campaignId == null || r.CampaignId == campaignId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(CanePaymentRun run) => db.Runs.Add(run);

    public async Task<IReadOnlyList<MillProduct>> ProductsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Products.AsNoTracking().Where(p => p.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<MillProduct?> GetProductAsync(Guid id, CancellationToken cancellationToken) => db.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Add(MillProduct product) => db.Products.Add(product);

    public async Task<IReadOnlyList<CrushingSeason>> SeasonsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Seasons.AsNoTracking().Where(s => s.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<CrushingSeason?> GetSeasonAsync(Guid id, CancellationToken cancellationToken) => db.Seasons.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<CrushingSeason?> SeasonOfCampaignAsync(Guid campaignId, CancellationToken cancellationToken) =>
        db.Seasons.FirstOrDefaultAsync(s => s.CampaignId == campaignId, cancellationToken);

    public void Add(CrushingSeason season) => db.Seasons.Add(season);

    public Task<DailyMillReport?> GetMillReportAsync(Guid id, CancellationToken cancellationToken) => db.MillReports.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DailyMillReport>> MillReportsAsync(Guid companyId, Guid? seasonId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.MillReports.AsNoTracking()
            .Where(r => r.CompanyId == companyId && (seasonId == null || r.SeasonId == seasonId) && (from == null || r.PostingDate >= from) && (to == null || r.PostingDate <= to))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(DailyMillReport report) => db.MillReports.Add(report);

    public Task<SugarAllocation?> GetAllocationAsync(Guid id, CancellationToken cancellationToken) => db.Allocations.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SugarAllocation>> AllocationsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.Allocations.AsNoTracking().Where(a => a.CompanyId == companyId && (to == null || a.PostingDate <= to) && (from == null || a.PeriodTo >= from))
            .OrderByDescending(a => a.PostingDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(SugarAllocation allocation) => db.Allocations.Add(allocation);

    public Task<LoadingOrder?> GetLoadingOrderAsync(Guid id, CancellationToken cancellationToken) => db.LoadingOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LoadingOrder>> LoadingOrdersAsync(Guid companyId, Guid? allocationId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.LoadingOrders.AsNoTracking()
            .Where(o => o.CompanyId == companyId && (allocationId == null || o.AllocationId == allocationId) && (from == null || o.PostingDate >= from) && (to == null || o.PostingDate <= to))
            .OrderByDescending(o => o.PostingDate).ThenByDescending(o => o.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(LoadingOrder order) => db.LoadingOrders.Add(order);

    public Task<GatePass?> GetGatePassAsync(Guid id, CancellationToken cancellationToken) => db.GatePasses.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<IReadOnlyList<GatePass>> GatePassesAsync(Guid companyId, Guid? loadingOrderId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.GatePasses.AsNoTracking()
            .Where(g => g.CompanyId == companyId && (loadingOrderId == null || g.LoadingOrderId == loadingOrderId) && (from == null || g.PostingDate >= from) && (to == null || g.PostingDate <= to))
            .OrderByDescending(g => g.PostingDate).ThenByDescending(g => g.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(GatePass pass) => db.GatePasses.Add(pass);

    public async Task<decimal> CaneReceivedAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken)
    {
        var kg = await db.Tickets.AsNoTracking().Where(t => t.CompanyId == companyId && t.PostingDate == date && t.DocStatus == DocStatus.Submitted)
            .SumAsync(t => t.GrossKg - t.TareKg, cancellationToken).ConfigureAwait(false);
        return Math.Round(kg / 1000m, 3, MidpointRounding.AwayFromZero);
    }
}

internal sealed class SugarRecordPermissions(SugarDbContext db) : IRecordPermissions
{
    public async Task<RecordPermissions?> ForAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        if (await db.Fields.AsNoTracking().AnyAsync(f => f.Id == recordId && f.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SugarPermissions.FieldsRead, SugarPermissions.FieldsEdit);
        }

        if (await db.JobCards.AsNoTracking().AnyAsync(j => j.Id == recordId && j.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SugarPermissions.JobCardsRead, SugarPermissions.JobCardsCreate);
        }

        if (await db.Tickets.AsNoTracking().AnyAsync(t => t.Id == recordId && t.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SugarPermissions.WeighbridgeRead, SugarPermissions.WeighbridgeCreate);
        }

        if (await db.Growers.AsNoTracking().AnyAsync(g => g.Id == recordId && g.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SugarPermissions.GrowersRead, SugarPermissions.GrowersEdit);
        }

        if (await db.Advances.AsNoTracking().AnyAsync(a => a.Id == recordId && a.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SugarPermissions.AdvancesRead, SugarPermissions.AdvancesCreate);
        }

        if (await db.Runs.AsNoTracking().AnyAsync(r => r.Id == recordId && r.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SugarPermissions.PaymentsRead, SugarPermissions.PaymentsCreate);
        }

        return await db.MillReports.AsNoTracking().AnyAsync(r => r.Id == recordId && r.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
            ? new RecordPermissions(SugarPermissions.MillRead, SugarPermissions.MillCreate)
            : await db.Allocations.AsNoTracking().AnyAsync(a => a.Id == recordId && a.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
                || await db.LoadingOrders.AsNoTracking().AnyAsync(o => o.Id == recordId && o.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
                ? new RecordPermissions(SugarPermissions.SalesRead, SugarPermissions.SalesCreate)
            : await db.GatePasses.AsNoTracking().AnyAsync(g => g.Id == recordId && g.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
                ? new RecordPermissions(SugarPermissions.GatePassesRead, SugarPermissions.GatePassesCreate)
            : await db.Downtime.AsNoTracking().AnyAsync(d => d.Id == recordId && d.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
                ? new RecordPermissions(SugarPermissions.DowntimeRead, SugarPermissions.DowntimeCreate)
            : await db.Irrigations.AsNoTracking().AnyAsync(r => r.Id == recordId && r.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
                ? new RecordPermissions(SugarPermissions.IrrigationRead, SugarPermissions.IrrigationCreate)
            : await db.Observations.AsNoTracking().AnyAsync(o => o.Id == recordId && o.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
                ? new RecordPermissions(SugarPermissions.ObservationsRead, SugarPermissions.ObservationsEdit)
            : null;
    }
}

internal sealed class SugarNumbers(SugarDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), ISugarNumbers;

internal sealed class SugarMigrator(SugarDbContext db) : IModuleMigrator
{
    public string ModuleId => SugarModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

/// <summary>Stock as Sugar sees it: Stock's own <see cref="ISugarStock"/> when installed, else <see cref="NoSugarStock"/>.</summary>
internal sealed class SugarStockAccess([FromKeyedServices(SugarModule.Id)] ISugarStock stock) : ISugarStockAccess
{
    public bool Available => stock.Available;

    public Task<(SugarStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<SugarStockLine> lines, CancellationToken cancellationToken) => stock.IssueAsync(companyId, reference, date, accountCode, lines, cancellationToken);

    public Task<(SugarStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<SugarReceiptLine> lines, CancellationToken cancellationToken) => stock.ReceiveAsync(companyId, reference, date, accountCode, lines, cancellationToken);

    public Task<string?> CancelAsync(Guid entryId, CancellationToken cancellationToken) => stock.CancelAsync(entryId, cancellationToken);
}

/// <summary>Without Stock: materials are kept as typed, nothing is issued; what the mill makes is only reported.</summary>
internal sealed class NoSugarStock : ISugarStock
{
    public bool Available => false;

    public Task<(SugarStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<SugarStockLine> lines, CancellationToken cancellationToken) => Task.FromResult<(SugarStockMovement?, string?)>((null, "Stock is not installed."));

    public Task<(SugarStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<SugarReceiptLine> lines, CancellationToken cancellationToken) => Task.FromResult<(SugarStockMovement?, string?)>((null, "Stock is not installed."));

    public Task<string?> CancelAsync(Guid entryId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

/// <summary>Accounting as Sugar sees it: Accounting's own <see cref="ISugarLedger"/> when installed, else <see cref="NoSugarLedger"/>.</summary>
internal sealed class SugarLedgerAccess([FromKeyedServices(SugarModule.Id)] ISugarLedger ledger) : ISugarLedgerAccess
{
    public bool Available => ledger.Available;

    public Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        ledger.UnknownAccountAsync(companyId, codes, cancellationToken);

    public Task<SugarWithholding> WithholdingAsync(Guid companyId, CancellationToken cancellationToken) => ledger.WithholdingAsync(companyId, cancellationToken);

    public Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken) => ledger.VatPercentAsync(companyId, cancellationToken);

    public Task<IReadOnlyDictionary<Guid, string>> InvoiceNumbersAsync(Guid companyId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ledger.InvoiceNumbersAsync(companyId, ids, cancellationToken);
}

/// <summary>Without Accounting: any account code is accepted, nothing is posted, and withholding is the Ethiopian default.</summary>
internal sealed class NoSugarLedger : ISugarLedger
{
    public bool Available => false;

    public Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public Task<SugarWithholding> WithholdingAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var d = WithholdingTerms.EthiopianDefault;
        return Task.FromResult(new SugarWithholding(d.RatePercent, d.GoodsThreshold, d.NoTinRatePercent));
    }

    /// <summary>A sugar factory is VAT-registered: the standard rate.</summary>
    public Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken) => Task.FromResult(SugarAccounts.VatPercent);

    public Task<IReadOnlyDictionary<Guid, string>> InvoiceNumbersAsync(Guid companyId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
}

internal sealed class SugarDbContextDesignTimeFactory : IDesignTimeDbContextFactory<SugarDbContext>
{
    public SugarDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SugarDbContext>();
        SugarDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new SugarDbContext(options.Options);
    }
}
