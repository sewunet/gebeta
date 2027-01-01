using Gebeta.Core.Domain.Printing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Core.Infrastructure.Persistence;

internal sealed class PrintDesignConfiguration : IEntityTypeConfiguration<PrintDesign>
{
    public void Configure(EntityTypeBuilder<PrintDesign> builder)
    {
        builder.ToTable("print_design");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.HasIndex(d => new { d.CompanyId, d.DocumentKind });
        builder.Property(d => d.Name).HasMaxLength(PrintDesign.MaxName).IsRequired();
        builder.Property(d => d.DocumentKind).HasMaxLength(PrintDesign.MaxKind).IsRequired();
        builder.Property(d => d.Design).IsRequired();
        builder.Property(d => d.CreatedBy).HasMaxLength(140);
        builder.Property(d => d.ModifiedBy).HasMaxLength(140);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class PrintDesignRepository(CoreDbContext db) : IPrintDesignRepository
{
    public Task<PrintDesign?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<PrintDesign>().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PrintDesign>> ListAsync(Guid companyId, string? documentKind, CancellationToken cancellationToken) =>
        await db.Set<PrintDesign>().AsNoTracking()
            .Where(d => d.CompanyId == companyId && (documentKind == null || d.DocumentKind == documentKind || d.DocumentKind == ""))
            .OrderBy(d => d.DocumentKind).ThenBy(d => d.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PrintDesign>> DefaultsAsync(Guid companyId, string documentKind, CancellationToken cancellationToken) =>
        await db.Set<PrintDesign>().Where(d => d.CompanyId == companyId && d.DocumentKind == documentKind && d.IsDefault)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PrintDesign design) => db.Set<PrintDesign>().Add(design);

    public void Remove(PrintDesign design) => db.Set<PrintDesign>().Remove(design);
}
