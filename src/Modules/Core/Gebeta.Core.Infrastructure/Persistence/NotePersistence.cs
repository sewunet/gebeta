using Gebeta.Core.Domain.Notes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Core.Infrastructure.Persistence;

internal sealed class NoteConfiguration : IEntityTypeConfiguration<Note>
{
    public void Configure(EntityTypeBuilder<Note> builder)
    {
        builder.ToTable("note");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.HasIndex(n => new { n.CompanyId, n.EntityId });
        builder.Property(n => n.Text).HasMaxLength(Note.MaxLength).IsRequired();
        builder.Property(n => n.CreatedBy).HasMaxLength(140);
        builder.Property(n => n.ModifiedBy).HasMaxLength(140);
        builder.Ignore(n => n.DomainEvents);
    }
}

internal sealed class NoteRepository(CoreDbContext db) : INoteRepository
{
    public async Task<IReadOnlyList<Note>> ForEntityAsync(Guid companyId, Guid entityId, CancellationToken cancellationToken) =>
        await db.Set<Note>().AsNoTracking().Where(n => n.CompanyId == companyId && n.EntityId == entityId).OrderByDescending(n => n.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Note note) => db.Set<Note>().Add(note);
}
