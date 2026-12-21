using Gebeta.Core.Domain.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Core.Infrastructure.Persistence;

internal sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("attachment");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasIndex(a => new { a.CompanyId, a.EntityId });
        builder.Property(a => a.FileName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(a => a.CreatedBy).HasMaxLength(140);
        builder.Property(a => a.ModifiedBy).HasMaxLength(140);
        builder.Ignore(a => a.DomainEvents);
    }
}

internal sealed class AttachmentRepository(CoreDbContext db) : IAttachmentRepository
{
    public Task<Attachment?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Set<Attachment>().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Attachment>> ForEntityAsync(Guid companyId, Guid entityId, CancellationToken cancellationToken) =>
        await db.Set<Attachment>().AsNoTracking().Where(a => a.CompanyId == companyId && a.EntityId == entityId).OrderBy(a => a.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Attachment attachment) => db.Set<Attachment>().Add(attachment);

    public void Remove(Attachment attachment) => db.Set<Attachment>().Remove(attachment);
}
