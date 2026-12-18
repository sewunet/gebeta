using Gebeta.Persistence;
using Gebeta.Restaurant.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Restaurant.Infrastructure.Persistence;

internal sealed class TableCodeConfiguration : IEntityTypeConfiguration<TableCode>
{
    public void Configure(EntityTypeBuilder<TableCode> builder)
    {
        builder.ToTable("table_code");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Code).HasMaxLength(TableCode.Length).IsRequired();
        builder.HasIndex(c => c.Code).IsUnique();
        builder.HasIndex(c => new { c.OutletId, c.TableId }).IsUnique();
        builder.Ignore(c => c.DomainEvents);
    }
}

internal sealed class GuestRequestConfiguration : IEntityTypeConfiguration<GuestRequest>
{
    public void Configure(EntityTypeBuilder<GuestRequest> builder)
    {
        builder.ToTable("guest_request");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => new { r.OutletId, r.TableId, r.At });
        builder.HasIndex(r => r.OutletId, "Waiting").HasFilter("status = 'Waiting'").HasDatabaseName("ix_guest_request_waiting");
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property<List<GuestDish>>("_dishes").HasColumnName("dishes").IsJsonList();
        builder.Ignore(r => r.Dishes);
        builder.Property(r => r.Total).HasPrecision(18, 2);
        builder.Property(r => r.Reason).HasMaxLength(200);
        builder.Property(r => r.HandledBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class GuestRequestRepository(RestaurantDbContext db) : IGuestRequestRepository
{
    public Task<TableCode?> FindCodeAsync(string code, CancellationToken cancellationToken) =>
        db.Set<TableCode>().AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, cancellationToken);

    public async Task<IReadOnlyList<TableCode>> ListCodesAsync(Guid outletId, CancellationToken cancellationToken) =>
        await db.Set<TableCode>().Where(c => c.OutletId == outletId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<GuestRequest?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Set<GuestRequest>().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<GuestRequest>> ListOfTableAsync(Guid outletId, Guid tableId, DateTimeOffset since, CancellationToken cancellationToken) =>
        await db.Set<GuestRequest>().AsNoTracking().Where(r => r.OutletId == outletId && r.TableId == tableId && r.At > since).OrderBy(r => r.At).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<GuestRequest>> ListWaitingAsync(Guid outletId, DateTimeOffset since, CancellationToken cancellationToken) =>
        await db.Set<GuestRequest>().AsNoTracking().Where(r => r.OutletId == outletId && r.Status == GuestRequestStatus.Waiting && r.At > since).OrderBy(r => r.At)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> RefuseAsync(Guid id, string reason, string by, DateTimeOffset at, CancellationToken cancellationToken) =>
        await db.Set<GuestRequest>().Where(r => r.Id == id && r.Status == GuestRequestStatus.Waiting).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, GuestRequestStatus.Refused)
            .SetProperty(r => r.Reason, reason).SetProperty(r => r.HandledBy, by).SetProperty(r => r.HandledAt, at), cancellationToken).ConfigureAwait(false) > 0;

    // Also over a refusal of the same moment: the kitchen has the order.
    public Task AcceptAsync(Guid id, string by, DateTimeOffset at, CancellationToken cancellationToken) =>
        db.Set<GuestRequest>().Where(r => r.Id == id && r.Status != GuestRequestStatus.Accepted).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, GuestRequestStatus.Accepted)
            .SetProperty(r => r.Reason, (string?)null).SetProperty(r => r.HandledBy, by).SetProperty(r => r.HandledAt, at), cancellationToken);

    public void Add(TableCode code) => db.Add(code);

    public void Add(GuestRequest request) => db.Add(request);
}
