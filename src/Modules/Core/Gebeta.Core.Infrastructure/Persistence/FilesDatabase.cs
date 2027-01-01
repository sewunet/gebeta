using System.Security.Cryptography;
using Gebeta.Core.Domain.Attachments;
using Gebeta.Modularity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Gebeta.Core.Infrastructure.Persistence;

/// <summary>
/// The files database (docs/adr/0010-files-database.md): the bytes of every attachment, in a PostgreSQL database of their own so the main one stays
/// small. What a file is called and which record it belongs to stay in <see cref="CoreDbContext"/>.
/// </summary>
public sealed class FilesDbContext(DbContextOptions<FilesDbContext> options) : DbContext(options)
{
    public const string SchemaName = "files";
    public const string ConnectionStringName = "Files";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.Entity<AttachmentContent>(b =>
        {
            b.ToTable("attachment_content");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).ValueGeneratedNever();
            b.Property(c => c.Data).IsRequired();
        });
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(CoreDbContext.MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();

    /// <summary>The given connection string, or the main database's server and user with <c>_files</c> after its name.</summary>
    internal static string ConnectionString(string? configured, string main)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        var builder = new NpgsqlConnectionStringBuilder(main);
        builder.Database = $"{builder.Database ?? builder.Username}_files";
        return builder.ConnectionString;
    }
}

internal sealed class FileStore(FilesDbContext db) : IFileStore
{
    public async Task SaveAsync(AttachmentContent content, CancellationToken cancellationToken)
    {
        db.Add(content);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.ChangeTracker.Clear(); // do not hold the bytes for the rest of the request
    }

    public Task<byte[]?> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<AttachmentContent>().AsNoTracking().Where(c => c.Id == id).Select(c => c.Data).FirstOrDefaultAsync(cancellationToken)!;

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<AttachmentContent>().Where(c => c.Id == id).ExecuteDeleteAsync(cancellationToken);
}

/// <summary>The same store, for files other modules keep themselves.</summary>
internal sealed class FileVault(IFileStore files) : Gebeta.Application.IFileVault
{
    public async Task<Guid> SaveAsync(byte[] content, CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        await files.SaveAsync(new AttachmentContent(id, content), cancellationToken).ConfigureAwait(false);
        return id;
    }

    public Task<byte[]?> ReadAsync(Guid id, CancellationToken cancellationToken) => files.ReadAsync(id, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => files.DeleteAsync(id, cancellationToken);
}

/// <summary>
/// Moves the files an older version kept in the main database (<c>core.attachment_content</c>) to the files database. A file leaves the main database
/// only after its copy was read back and has the same SHA-256, one file at a time, so an interrupted move simply continues at the next start. The
/// migration that drops the old table refuses to run while a file is left in it.
/// </summary>
internal sealed class FileMove(CoreDbContext main, FilesDbContext files, ILogger<FileMove> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!await main.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false)
            || !await main.Database.SqlQuery<bool>($"SELECT to_regclass('core.attachment_content') IS NOT NULL AS \"Value\"").SingleAsync(cancellationToken).ConfigureAwait(false))
        {
            return; // a new installation, or moved already
        }

        var ids = await main.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM core.attachment_content ORDER BY id").ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in ids)
        {
            var data = await main.Database.SqlQuery<byte[]>($"SELECT data AS \"Value\" FROM core.attachment_content WHERE id = {id}")
                .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (data is null)
            {
                continue; // removed, or moved by another server, meanwhile
            }

            await files.Database.ExecuteSqlAsync($"INSERT INTO files.attachment_content (id, data) VALUES ({id}, {data}) ON CONFLICT (id) DO NOTHING", cancellationToken).ConfigureAwait(false);
            var copied = await files.Database.SqlQuery<byte[]>($"SELECT sha256(data) AS \"Value\" FROM files.attachment_content WHERE id = {id}")
                .SingleAsync(cancellationToken).ConfigureAwait(false);
            if (!copied.AsSpan().SequenceEqual(SHA256.HashData(data)))
            {
                throw new InvalidOperationException($"The copy of attachment {id} in the files database differs from the original. Nothing was removed; check the files database.");
            }

            await main.Database.ExecuteSqlAsync($"DELETE FROM core.attachment_content WHERE id = {id}", cancellationToken).ConfigureAwait(false);
        }

        if (ids.Count > 0)
        {
            FilesLog.Moved(logger, ids.Count);
        }
    }
}

/// <summary>Readiness: the files database of every active institution answers.</summary>
internal sealed class FilesDatabaseHealthCheck(IServiceScopeFactory scopes, Gebeta.Application.IInstitutions institutions) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        scopes.CheckInstitutionsAsync(institutions, "files", (sp, ct) => sp.GetRequiredService<FilesDbContext>().Database.CanConnectAsync(ct), cancellationToken);
}

/// <summary>Lets <c>dotnet ef migrations add --context FilesDbContext</c> build the model without starting the host.</summary>
internal sealed class FilesDbContextDesignTimeFactory : IDesignTimeDbContextFactory<FilesDbContext>
{
    public FilesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FilesDbContext>();
        FilesDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta_files;Username=gebeta");
        return new FilesDbContext(options.Options);
    }
}

internal static partial class FilesLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} attachments moved from the main database to the files database.")]
    public static partial void Moved(ILogger logger, int count);
}
