using Gebeta.Modularity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gebeta.Core.Infrastructure.Persistence;

internal sealed class CoreMigrator(CoreDbContext db, FilesDbContext files, FileMove move, TimeProvider clock) : IModuleMigrator
{
    public string ModuleId => CoreModule.Id;

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await files.Database.MigrateAsync(cancellationToken).ConfigureAwait(false); // creates the files database when it is not there
        await move.RunAsync(cancellationToken).ConfigureAwait(false);               // before Core's own migrations, which drop the old table
        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        await CoreSeed.EnsureSystemRolesAsync(db, clock, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Readiness: Core's database of every active institution answers.</summary>
internal sealed class CoreDatabaseHealthCheck(IServiceScopeFactory scopes, Gebeta.Application.IInstitutions institutions) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        scopes.CheckInstitutionsAsync(institutions, "Core", (sp, ct) => sp.GetRequiredService<CoreDbContext>().Database.CanConnectAsync(ct), cancellationToken);
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the host.</summary>
internal sealed class CoreDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CoreDbContext>
{
    public CoreDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>();
        CoreModule.ConfigureDbContext(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new CoreDbContext(options.Options);
    }
}
