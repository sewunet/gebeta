using System.Globalization;
using Gebeta.Application;
using Gebeta.Fleet.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Fleet.Infrastructure.Persistence;

/// <summary>Fleet's database: PostgreSQL schema <c>fleet</c>, with its own migration history.</summary>
public sealed class FleetDbContext(DbContextOptions<FleetDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IFleetUnitOfWork
{
    public const string SchemaName = "fleet";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleDocument> Documents => Set<VehicleDocument>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<FuelEntry> Fuel => Set<FuelEntry>();
    public DbSet<ServiceRecord> Services => Set<ServiceRecord>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<VehicleIncident> Incidents => Set<VehicleIncident>();
    public DbSet<FleetSettings> Settings => Set<FleetSettings>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        builder.ToTable("vehicle");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.PlateNumber).HasMaxLength(20).IsRequired();
        builder.HasIndex(v => new { v.CompanyId, v.PlateNumber }).IsUnique();
        builder.Property(v => v.Make).HasMaxLength(60).IsRequired();
        builder.Property(v => v.Model).HasMaxLength(60).IsRequired();
        builder.Property(v => v.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.FuelType).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.TankCapacityLitres).HasPrecision(9, 2);
        builder.Property(v => v.MonthlyFuelLitres).HasPrecision(9, 1);
        builder.Property(v => v.ChassisNumber).HasMaxLength(40);
        builder.Property(v => v.EngineNumber).HasMaxLength(40);
        builder.Property(v => v.LibreNumber).HasMaxLength(40);
        builder.Property(v => v.AssetNumber).HasMaxLength(60);
        builder.Property(v => v.Department).HasMaxLength(140);
        builder.Property(v => v.Remark).HasMaxLength(300);
        builder.HasIndex(v => v.TrackerDeviceId).IsUnique().HasFilter("tracker_device_id IS NOT NULL"); // one GPS server for the installation: a tracker is in one vehicle
        builder.Property(v => v.CreatedBy).HasMaxLength(140);
        builder.Property(v => v.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // two readings or plans saved at once: one waits and tries again
        builder.Ignore(v => v.DomainEvents);
    }
}

internal sealed class VehicleDocumentConfiguration : IEntityTypeConfiguration<VehicleDocument>
{
    public void Configure(EntityTypeBuilder<VehicleDocument> builder)
    {
        builder.ToTable("vehicle_document");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.HasIndex(d => new { d.CompanyId, d.VehicleId });
        builder.Property(d => d.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(d => d.Reference).HasMaxLength(60);
        builder.Property(d => d.Issuer).HasMaxLength(140);
        builder.Property(d => d.Cost).HasPrecision(21, 2);
        builder.Property(d => d.Remark).HasMaxLength(300);
        builder.Property(d => d.CreatedBy).HasMaxLength(140);
        builder.Property(d => d.ModifiedBy).HasMaxLength(140);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class DriverConfiguration : IEntityTypeConfiguration<Driver>
{
    public void Configure(EntityTypeBuilder<Driver> builder)
    {
        builder.ToTable("driver");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Name).HasMaxLength(140).IsRequired();
        builder.Property(d => d.Phone).HasMaxLength(30);
        builder.Property(d => d.LicenceNumber).HasMaxLength(40).IsRequired();
        builder.HasIndex(d => new { d.CompanyId, d.LicenceNumber }).IsUnique();
        builder.HasIndex(d => new { d.CompanyId, d.EmployeeId }).IsUnique().HasFilter("employee_id IS NOT NULL");
        builder.Property(d => d.LicenceGrade).HasMaxLength(60);
        builder.Property(d => d.CreatedBy).HasMaxLength(140);
        builder.Property(d => d.ModifiedBy).HasMaxLength(140);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal static class FleetCostConfiguration
{
    public static void Common<T>(EntityTypeBuilder<T> builder)
        where T : FleetCost
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(60);
        builder.HasIndex(c => new { c.CompanyId, c.Name }).IsUnique();
        builder.HasIndex(c => new { c.CompanyId, c.PostingDate });
        builder.HasIndex(c => new { c.VehicleId, c.PostingDate });
        builder.HasIndex(c => c.AmendedFromId).HasFilter("amended_from_id IS NOT NULL");
        builder.Property(c => c.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.VehiclePlate).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Payment).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.PaidFromAccountCode).HasMaxLength(20);
        builder.Property(c => c.ExpenseAccountCode).HasMaxLength(20).IsRequired();
        builder.Property(c => c.ReceiptNumber).HasMaxLength(60);
        builder.Property(c => c.Remark).HasMaxLength(300);
        builder.Property(c => c.CreatedBy).HasMaxLength(140);
        builder.Property(c => c.ModifiedBy).HasMaxLength(140);
        builder.Ignore(c => c.Total);
        builder.Ignore(c => c.Posts);
        builder.Ignore(c => c.DocumentType);
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class FuelEntryConfiguration : IEntityTypeConfiguration<FuelEntry>
{
    public void Configure(EntityTypeBuilder<FuelEntry> builder)
    {
        builder.ToTable("fuel_entry");
        FleetCostConfiguration.Common(builder);
        builder.Property(f => f.DriverName).HasMaxLength(140);
        builder.Property(f => f.FuelType).HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.Litres).HasPrecision(12, 3);
        builder.Property(f => f.Amount).HasPrecision(21, 2);
        builder.Property(f => f.Station).HasMaxLength(140);
        builder.Ignore(f => f.PricePerLitre);
    }
}

internal sealed class ServiceRecordConfiguration : IEntityTypeConfiguration<ServiceRecord>
{
    public void Configure(EntityTypeBuilder<ServiceRecord> builder)
    {
        builder.ToTable("service_record");
        FleetCostConfiguration.Common(builder);
        builder.Property(s => s.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Garage).HasMaxLength(140);
        builder.Property(s => s.Description).HasMaxLength(500).IsRequired();
        builder.Property(s => s.PartsCost).HasPrecision(21, 2);
        builder.Property(s => s.LabourCost).HasPrecision(21, 2);
    }
}

internal sealed class TripConfiguration : IEntityTypeConfiguration<Trip>
{
    public void Configure(EntityTypeBuilder<Trip> builder)
    {
        builder.ToTable("trip");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(60);
        builder.HasIndex(t => new { t.CompanyId, t.Name }).IsUnique();
        builder.HasIndex(t => new { t.CompanyId, t.PostingDate });
        builder.HasIndex(t => t.AmendedFromId).HasFilter("amended_from_id IS NOT NULL");

        // A vehicle is out on one approved trip at a time.
        builder.HasIndex(t => t.VehicleId).IsUnique().HasFilter("doc_status = 'Submitted' AND returned_on IS NULL").HasDatabaseName("ix_trip_one_open_per_vehicle");
        builder.Property(t => t.DocStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.VehiclePlate).HasMaxLength(20).IsRequired();
        builder.Property(t => t.DriverName).HasMaxLength(140).IsRequired();
        builder.Property(t => t.RequestedBy).HasMaxLength(140);
        builder.Property(t => t.Purpose).HasMaxLength(300).IsRequired();
        builder.Property(t => t.Origin).HasMaxLength(140);
        builder.Property(t => t.Destination).HasMaxLength(140).IsRequired();
        builder.Property(t => t.Passengers).HasMaxLength(300);
        builder.Property(t => t.ReturnRemark).HasMaxLength(300);
        builder.Property(t => t.ApprovedBy).HasMaxLength(140);
        builder.Property(t => t.CreatedBy).HasMaxLength(140);
        builder.Property(t => t.ModifiedBy).HasMaxLength(140);
        builder.Ignore(t => t.IsCompleted);
        builder.Ignore(t => t.DistanceKm);
        builder.Ignore(t => t.State);
        builder.Ignore(t => t.DocumentType);
        builder.Ignore(t => t.DomainEvents);
    }
}

internal sealed class VehicleIncidentConfiguration : IEntityTypeConfiguration<VehicleIncident>
{
    public void Configure(EntityTypeBuilder<VehicleIncident> builder)
    {
        builder.ToTable("incident");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Number).HasMaxLength(60).IsRequired();
        builder.HasIndex(i => new { i.CompanyId, i.Number }).IsUnique();
        builder.HasIndex(i => new { i.CompanyId, i.OccurredOn });
        builder.HasIndex(i => i.VehicleId);
        builder.Property(i => i.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.ClaimStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.VehiclePlate).HasMaxLength(20).IsRequired();
        builder.Property(i => i.DriverName).HasMaxLength(140);
        builder.Property(i => i.Place).HasMaxLength(200);
        builder.Property(i => i.Description).HasMaxLength(1000).IsRequired();
        builder.Property(i => i.PoliceReference).HasMaxLength(60);
        builder.Property(i => i.ThirdParty).HasMaxLength(300);
        builder.Property(i => i.Insurer).HasMaxLength(140);
        builder.Property(i => i.ClaimNumber).HasMaxLength(60);
        foreach (var amount in new[] { nameof(VehicleIncident.FineAmount), nameof(VehicleIncident.RepairCost), nameof(VehicleIncident.ClaimedAmount),
                     nameof(VehicleIncident.SettledAmount), nameof(VehicleIncident.RecoverFromDriver) })
        {
            builder.Property(amount).HasPrecision(21, 2);
        }

        builder.Property(i => i.Remark).HasMaxLength(500);
        builder.Property(i => i.CreatedBy).HasMaxLength(140);
        builder.Property(i => i.ModifiedBy).HasMaxLength(140);
        builder.Ignore(i => i.NetCost);
        builder.Ignore(i => i.ClaimPending);
        builder.Ignore(i => i.DomainEvents);
    }
}

internal sealed class FleetSettingsConfiguration : IEntityTypeConfiguration<FleetSettings>
{
    public void Configure(EntityTypeBuilder<FleetSettings> builder)
    {
        builder.ToTable("settings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => s.CompanyId).IsUnique();
        builder.Property(s => s.MinimumKm).HasPrecision(6, 1);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class FleetRepository(FleetDbContext db) : IFleetRepository
{
    public Task<VehicleIncident?> GetIncidentAsync(Guid id, CancellationToken cancellationToken) => db.Incidents.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<IReadOnlyList<VehicleIncident>> ListIncidentsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken) =>
        await db.Incidents.AsNoTracking()
            .Where(i => i.CompanyId == companyId && (from == null || i.OccurredOn >= from) && (to == null || i.OccurredOn <= to) && (vehicleId == null || i.VehicleId == vehicleId))
            .OrderByDescending(i => i.OccurredOn).ThenByDescending(i => i.Number).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(VehicleIncident incident) => db.Incidents.Add(incident);

    public void Remove(VehicleIncident incident) => db.Incidents.Remove(incident);

    public Task<FleetSettings?> GetSettingsAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Settings.FirstOrDefaultAsync(s => s.CompanyId == companyId, cancellationToken);

    public void Add(FleetSettings settings) => db.Settings.Add(settings);

    public Task<Vehicle?> GetVehicleAsync(Guid id, CancellationToken cancellationToken) => db.Vehicles.FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Vehicle>> ListVehiclesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Vehicles.AsNoTracking().Where(v => v.CompanyId == companyId).OrderBy(v => v.PlateNumber).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> PlateTakenAsync(Guid companyId, string plate, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Vehicles.AnyAsync(v => v.CompanyId == companyId && v.PlateNumber == plate && v.Id != exceptId, cancellationToken);

    public void Add(Vehicle vehicle) => db.Vehicles.Add(vehicle);

    public async Task<IReadOnlyList<Vehicle>> VehiclesWithTrackersAsync(IReadOnlyCollection<long> deviceIds, CancellationToken cancellationToken) =>
        await db.Vehicles.AsNoTracking().Where(v => v.TrackerDeviceId != null && deviceIds.Contains(v.TrackerDeviceId.Value)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<VehicleDocument>> DocumentsAsync(Guid companyId, Guid? vehicleId, CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking().Where(d => d.CompanyId == companyId && (vehicleId == null || d.VehicleId == vehicleId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<VehicleDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken) => db.Documents.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public void Add(VehicleDocument document) => db.Documents.Add(document);

    public void Remove(VehicleDocument document) => db.Documents.Remove(document);

    public Task<Driver?> GetDriverAsync(Guid id, CancellationToken cancellationToken) => db.Drivers.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Driver>> ListDriversAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Drivers.AsNoTracking().Where(d => d.CompanyId == companyId).OrderBy(d => d.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Driver driver) => db.Drivers.Add(driver);

    public Task<FuelEntry?> GetFuelAsync(Guid id, CancellationToken cancellationToken) => db.Fuel.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FuelEntry>> ListFuelAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken) =>
        await db.Fuel.AsNoTracking()
            .Where(f => f.CompanyId == companyId && (from == null || f.PostingDate >= from) && (to == null || f.PostingDate <= to) && (vehicleId == null || f.VehicleId == vehicleId))
            .OrderByDescending(f => f.PostingDate).ThenByDescending(f => f.OdometerKm).ThenByDescending(f => f.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FuelEntry>> SubmittedFuelAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        await db.Fuel.AsNoTracking().Where(f => f.VehicleId == vehicleId && f.DocStatus == DocStatus.Submitted)
            .OrderBy(f => f.PostingDate).ThenBy(f => f.OdometerKm).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(FuelEntry entry) => db.Fuel.Add(entry);

    public Task<ServiceRecord?> GetServiceAsync(Guid id, CancellationToken cancellationToken) => db.Services.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ServiceRecord>> ListServicesAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken) =>
        await db.Services.AsNoTracking()
            .Where(s => s.CompanyId == companyId && (from == null || s.PostingDate >= from) && (to == null || s.PostingDate <= to) && (vehicleId == null || s.VehicleId == vehicleId))
            .OrderByDescending(s => s.PostingDate).ThenByDescending(s => s.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ServiceRecord?> LatestPlannedServiceAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        db.Services.AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.DocStatus == DocStatus.Submitted && (s.NextServiceKm != null || s.NextServiceDate != null))
            .OrderByDescending(s => s.PostingDate).ThenByDescending(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);

    public void Add(ServiceRecord record) => db.Services.Add(record);

    public Task<Trip?> GetTripAsync(Guid id, CancellationToken cancellationToken) => db.Trips.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Trip>> ListTripsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? vehicleId, CancellationToken cancellationToken) =>
        await db.Trips.AsNoTracking()
            .Where(t => t.CompanyId == companyId && (from == null || t.PostingDate >= from) && (to == null || t.PostingDate <= to) && (vehicleId == null || t.VehicleId == vehicleId))
            .OrderByDescending(t => t.PostingDate).ThenByDescending(t => t.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Trip?> OpenTripAsync(Guid vehicleId, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.VehicleId == vehicleId && t.DocStatus == DocStatus.Submitted && t.ReturnedOn == null && t.Id != exceptId,
            cancellationToken);

    public void Add(Trip trip) => db.Trips.Add(trip);
}

/// <summary>Which permissions guard a fleet record, for its attachments (a vehicle's libre and insurance scans, a fuel receipt, a garage invoice).</summary>
internal sealed class FleetRecordPermissions(FleetDbContext db) : IRecordPermissions
{
    public async Task<RecordPermissions?> ForAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        if (await db.Vehicles.AsNoTracking().AnyAsync(v => v.Id == recordId && v.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(FleetPermissions.VehiclesRead, FleetPermissions.VehiclesEdit);
        }

        if (await db.Fuel.AsNoTracking().AnyAsync(f => f.Id == recordId && f.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(FleetPermissions.FuelRead, FleetPermissions.FuelCreate);
        }

        if (await db.Services.AsNoTracking().AnyAsync(s => s.Id == recordId && s.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(FleetPermissions.ServicesRead, FleetPermissions.ServicesCreate);
        }

        return await db.Trips.AsNoTracking().AnyAsync(t => t.Id == recordId && t.CompanyId == companyId, cancellationToken).ConfigureAwait(false)
            ? new RecordPermissions(FleetPermissions.TripsRead, FleetPermissions.TripsCreate)
            : null;
    }
}

/// <summary>
/// Vehicles' papers (inspection, insurance, licences) and drivers' licences expiring within the threshold's days, or already past, and services due by
/// date or within <see cref="FleetDue.ServiceKmWarning"/> km. A renewal has a new expiry, so it is told about again when it in turn comes due.
/// </summary>
internal sealed class FleetRenewalsDueCondition(IFleetRepository fleet) : IAlertCondition
{
    public string Id => "fleet.renewals-due";
    public string Name => "Vehicle papers, driving licences and services due";
    public string Description => "Inspection, insurance and licences of vehicles and drivers about to expire or expired, and vehicles due for service.";
    public string RequiredPermission => FleetPermissions.VehiclesRead;
    public AlertThreshold? Threshold { get; } = new("days", FleetDue.DefaultDays, 1, 120);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var due = await FleetDue.ForCompanyAsync(fleet, context.CompanyId, context.Today, context.Threshold, cancellationToken).ConfigureAwait(false);
        return due.Take(AlertLimits.MaxItems).Select(d =>
        {
            var subject = d.VehiclePlate ?? d.DriverName ?? string.Empty;
            var what = d.Kind == "Licence" ? $"driving licence {d.What}" : d.Kind == "Service" ? "service" : Words(d.What);
            var when = d.DueDate is { } date
                ? (d.Overdue && d.DaysLeft < 0 ? $"expired on {date:yyyy-MM-dd}" : $"due {date:yyyy-MM-dd}")
                : $"due at {d.DueKm:N0} km";
            var title = string.Create(CultureInfo.InvariantCulture, $"{subject}: {what} {when}");
            var key = $"{d.Kind}:{d.VehicleId ?? d.DriverId}:{d.What}:{d.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? d.DueKm?.ToString(CultureInfo.InvariantCulture)}";
            return new AlertItem(key, title, null, d.VehicleId is null ? null : "Vehicle", d.VehicleId,
                d.Overdue ? NotificationSeverity.Critical : NotificationSeverity.Warning);
        }).ToList();
    }

    private static string Words(string kind) => kind switch
    {
        "AnnualInspection" => "annual inspection",
        "ThirdPartyInsurance" => "third-party insurance",
        "ComprehensiveInsurance" => "comprehensive insurance",
        "OperatingLicence" => "operating licence",
        _ => "paper",
    };
}

internal sealed class FleetNumbers(FleetDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IFleetNumbers;

internal sealed class FleetMigrator(FleetDbContext db) : IModuleMigrator
{
    public string ModuleId => FleetModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class FleetDbContextDesignTimeFactory : IDesignTimeDbContextFactory<FleetDbContext>
{
    public FleetDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FleetDbContext>();
        FleetDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new FleetDbContext(options.Options);
    }
}
