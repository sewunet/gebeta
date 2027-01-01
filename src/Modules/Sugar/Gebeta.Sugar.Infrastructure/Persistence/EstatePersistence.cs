using Gebeta.Persistence;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Sugar.Infrastructure.Persistence;

// The estate step's tables (docs/modules/sugar.md, section 5).

internal sealed class OperationProcedureConfiguration : IEntityTypeConfiguration<OperationProcedure>
{
    public void Configure(EntityTypeBuilder<OperationProcedure> builder)
    {
        builder.ToTable("operation_procedure");
        Common.Audit(builder);
        builder.Property(p => p.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(p => new { p.CompanyId, p.Code }).IsUnique();
        builder.Property(p => p.Name).HasMaxLength(140).IsRequired();
        builder.Property(p => p.ForCrop).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Remark).HasMaxLength(300);
        builder.Property<List<ProcedureLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(p => p.Lines);
        builder.Ignore(p => p.CostPerHa);
    }
}

internal sealed class MachineRateConfiguration : IEntityTypeConfiguration<MachineRate>
{
    public void Configure(EntityTypeBuilder<MachineRate> builder)
    {
        builder.ToTable("machine_rate");
        Common.Audit(builder);
        builder.HasIndex(r => new { r.CompanyId, r.MachineId, r.OperationId, r.ImplementId }).IsUnique().AreNullsDistinct(false);
        builder.Property(r => r.MachineCode).HasMaxLength(30).IsRequired();
        builder.Property(r => r.OperationCode).HasMaxLength(30).IsRequired();
        builder.Property(r => r.ImplementCode).HasMaxLength(30);
        builder.Property(r => r.MachinePart).HasPrecision(21, 2);
        builder.Property(r => r.ConsumablePart).HasPrecision(21, 2);
        builder.Property(r => r.MaintenancePart).HasPrecision(21, 2);
        builder.Property(r => r.HaPerHour).HasPrecision(9, 3);
        builder.Property(r => r.FuelLitresPerHour).HasPrecision(9, 2);
        builder.Ignore(r => r.RatePerHour);
        builder.Ignore(r => r.RatePerHa);
    }
}

internal sealed class MachineDowntimeConfiguration : IEntityTypeConfiguration<MachineDowntime>
{
    public void Configure(EntityTypeBuilder<MachineDowntime> builder)
    {
        builder.ToTable("machine_downtime");
        Common.Document(builder);
        builder.HasIndex(d => new { d.MachineId, d.PostingDate });
        builder.Property(d => d.MachineCode).HasMaxLength(30).IsRequired();
        builder.Property(d => d.Remark).HasMaxLength(300);
        builder.Property<List<DowntimeLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(d => d.Lines);
        builder.Ignore(d => d.Hours);
    }
}

internal sealed class CanalConfiguration : IEntityTypeConfiguration<Canal>
{
    public void Configure(EntityTypeBuilder<Canal> builder)
    {
        builder.ToTable("canal");
        Common.Audit(builder);
        builder.Property(c => c.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(c => new { c.CompanyId, c.Code }).IsUnique();
        builder.Property(c => c.Name).HasMaxLength(140).IsRequired();
        builder.Property(c => c.Level).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Bank).HasConversion<string>().HasMaxLength(10);
        builder.HasIndex(c => c.ParentId).HasFilter("parent_id IS NOT NULL");
        builder.Property(c => c.LengthKm).HasPrecision(9, 2);
        builder.Property(c => c.CommandAreaHa).HasPrecision(12, 2);
    }
}

internal sealed class IrrigationRecordConfiguration : IEntityTypeConfiguration<IrrigationRecord>
{
    public void Configure(EntityTypeBuilder<IrrigationRecord> builder)
    {
        builder.ToTable("irrigation_record");
        Common.Document(builder);
        builder.HasIndex(r => new { r.FieldId, r.PostingDate });
        builder.HasIndex(r => r.CropId).HasFilter("crop_id IS NOT NULL");
        builder.Property(r => r.FieldNumber).HasMaxLength(30).IsRequired();
        builder.Property(r => r.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Irrigator).HasMaxLength(140);
        builder.Property(r => r.Remark).HasMaxLength(300);
        builder.Property<List<IrrigationLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(r => r.Lines);
        builder.Ignore(r => r.LastDate);
        builder.Ignore(r => r.AreaHa);
        builder.Ignore(r => r.Hours);
    }
}

internal sealed class WeatherStationConfiguration : IEntityTypeConfiguration<WeatherStation>
{
    public void Configure(EntityTypeBuilder<WeatherStation> builder)
    {
        builder.ToTable("weather_station");
        Common.Audit(builder);
        builder.Property(s => s.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(s => new { s.CompanyId, s.Code }).IsUnique();
        builder.Property(s => s.Name).HasMaxLength(140).IsRequired();
        builder.Property(s => s.Latitude).HasPrecision(9, 6);
        builder.Property(s => s.Longitude).HasPrecision(9, 6);
    }
}

internal sealed class FieldObservationConfiguration : IEntityTypeConfiguration<FieldObservation>
{
    public void Configure(EntityTypeBuilder<FieldObservation> builder)
    {
        builder.ToTable("field_observation");
        Common.Audit(builder);
        builder.Property(o => o.Kind).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(o => new { o.CompanyId, o.Kind, o.Date });
        builder.HasIndex(o => new { o.FieldId, o.Date }).HasFilter("field_id IS NOT NULL");
        builder.Property(o => o.FieldNumber).HasMaxLength(30);
        builder.Property(o => o.StationCode).HasMaxLength(30);
        builder.Property(o => o.ObservedBy).HasMaxLength(140);
        builder.Property(o => o.Remark).HasMaxLength(300);
        builder.Property(o => o.RowSpacingM).HasPrecision(5, 2);
        builder.Property(o => o.SampleLengthM).HasPrecision(7, 2);
        builder.Property(o => o.StalkWeightKg).HasPrecision(7, 3);
        builder.Property<List<GrowthPicket>>("_pickets").HasColumnName("pickets").IsJsonList();
        builder.Property(o => o.StandardHeightCm).HasPrecision(7, 1);
        builder.Property(o => o.RainfallMm).HasPrecision(7, 1);
        builder.Property(o => o.TempMaxC).HasPrecision(5, 1);
        builder.Property(o => o.TempMinC).HasPrecision(5, 1);
        builder.Property(o => o.HumidityPercent).HasPrecision(5, 1);
        builder.Property(o => o.EvaporationMm).HasPrecision(7, 1);
        builder.Property(o => o.WindKmh).HasPrecision(6, 1);
        builder.Property(o => o.DepthCm).HasPrecision(6, 1);
        builder.Property(o => o.Moisture).HasConversion<string>().HasMaxLength(10);
        builder.Property(o => o.MoisturePercent).HasPrecision(5, 1);
        builder.Property(o => o.AreaInspectedHa).HasPrecision(9, 2);
        builder.Ignore(o => o.Pickets);
        builder.Ignore(o => o.Tch);
        builder.Ignore(o => o.StalksPerHa);
        builder.Ignore(o => o.AverageHeightCm);
        builder.Ignore(o => o.AverageStalks);
        builder.Ignore(o => o.WhipsPerHa);
    }
}

internal sealed class SugarEstateRepository(SugarDbContext db) : ISugarEstateRepository
{
    public async Task<IReadOnlyList<OperationProcedure>> ProceduresAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Procedures.AsNoTracking().Where(p => p.CompanyId == companyId).OrderBy(p => p.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<OperationProcedure?> GetProcedureAsync(Guid id, CancellationToken cancellationToken) => db.Procedures.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Add(OperationProcedure procedure) => db.Procedures.Add(procedure);

    public async Task<IReadOnlyList<MachineRate>> MachineRatesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.MachineRates.AsNoTracking().Where(r => r.CompanyId == companyId).OrderBy(r => r.MachineCode).ThenBy(r => r.OperationCode)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<MachineRate?> GetMachineRateAsync(Guid id, CancellationToken cancellationToken) => db.MachineRates.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void Add(MachineRate rate) => db.MachineRates.Add(rate);

    public Task<MachineDowntime?> GetDowntimeAsync(Guid id, CancellationToken cancellationToken) => db.Downtime.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<MachineDowntime>> DowntimeAsync(Guid companyId, Guid? machineId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await db.Downtime.AsNoTracking()
            .Where(d => d.CompanyId == companyId && (machineId == null || d.MachineId == machineId) && (from == null || d.PostingDate >= from)
                && (to == null || d.PostingDate <= to))
            .OrderByDescending(d => d.PostingDate).ThenByDescending(d => d.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(MachineDowntime downtime) => db.Downtime.Add(downtime);

    public async Task<IReadOnlyList<Canal>> CanalsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Canals.AsNoTracking().Where(c => c.CompanyId == companyId).OrderBy(c => c.Level).ThenBy(c => c.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Canal?> GetCanalAsync(Guid id, CancellationToken cancellationToken) => db.Canals.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(Canal canal) => db.Canals.Add(canal);

    public Task<IrrigationRecord?> GetIrrigationAsync(Guid id, CancellationToken cancellationToken) => db.Irrigations.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<IrrigationRecord>> IrrigationsAsync(Guid companyId, Guid? fieldId, DateOnly? from, DateOnly? to,
        CancellationToken cancellationToken) =>
        await db.Irrigations.AsNoTracking()
            .Where(r => r.CompanyId == companyId && (fieldId == null || r.FieldId == fieldId) && (from == null || r.PostingDate >= from)
                && (to == null || r.PostingDate <= to))
            .OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(IrrigationRecord record) => db.Irrigations.Add(record);

    public async Task<IReadOnlyList<WeatherStation>> StationsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Stations.AsNoTracking().Where(s => s.CompanyId == companyId).OrderBy(s => s.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<WeatherStation?> GetStationAsync(Guid id, CancellationToken cancellationToken) => db.Stations.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public void Add(WeatherStation station) => db.Stations.Add(station);

    public Task<FieldObservation?> GetObservationAsync(Guid id, CancellationToken cancellationToken) =>
        db.Observations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FieldObservation>> ObservationsAsync(Guid companyId, ObservationKind? kind, Guid? fieldId, DateOnly? from, DateOnly? to,
        CancellationToken cancellationToken) =>
        await db.Observations.AsNoTracking()
            .Where(o => o.CompanyId == companyId && (kind == null || o.Kind == kind) && (fieldId == null || o.FieldId == fieldId) && (from == null || o.Date >= from)
                && (to == null || o.Date <= to))
            .OrderByDescending(o => o.Date).ThenBy(o => o.FieldNumber).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(FieldObservation observation) => db.Observations.Add(observation);

    public void Remove(FieldObservation observation) => db.Observations.Remove(observation);

    public Task<bool> CodeTakenAsync<T>(Guid companyId, string code, Guid? exceptId, CancellationToken cancellationToken)
        where T : Entity =>
        typeof(T) switch
        {
            var t when t == typeof(OperationProcedure) => db.Procedures.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            var t when t == typeof(Canal) => db.Canals.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            var t when t == typeof(WeatherStation) => db.Stations.AnyAsync(x => x.CompanyId == companyId && x.Code == code && x.Id != exceptId, cancellationToken),
            _ => throw new InvalidOperationException($"{typeof(T).Name} has no code."),
        };
}
