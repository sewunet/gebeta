using Gebeta.Core.Domain.Departments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Core.Infrastructure.Persistence;

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("department");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(d => new { d.CompanyId, d.Code }).IsUnique();
        builder.Property(d => d.Name).HasMaxLength(140).IsRequired();
        builder.Property(d => d.NameAmharic).HasMaxLength(140);
        builder.Property(d => d.CreatedBy).HasMaxLength(140);
        builder.Property(d => d.ModifiedBy).HasMaxLength(140);
        builder.Ignore(d => d.DomainEvents);
    }
}

internal sealed class DepartmentRepository(CoreDbContext db) : IDepartmentRepository
{
    public Task<Department?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Set<Department>().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Department>> ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Set<Department>().AsNoTracking().Where(d => d.CompanyId == companyId).OrderBy(d => d.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken) =>
        db.Set<Department>().AnyAsync(d => d.CompanyId == companyId && d.Code == code, cancellationToken);

    public void Add(Department department) => db.Set<Department>().Add(department);
}
