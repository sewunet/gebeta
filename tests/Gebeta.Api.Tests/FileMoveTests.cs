using Gebeta.Core.Infrastructure.Persistence;
using Gebeta.Migration;
using Gebeta.Modularity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Gebeta.Api.Tests;

/// <summary>Upgrading an installation whose attachments are still in the main database (docs/adr/0010-files-database.md).</summary>
public class FileMoveTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<object?> Sql(string connectionString, string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteScalarAsync(Ct);
    }

    [Fact]
    public async Task Files_move_to_their_own_database_and_none_leaves_the_main_one_before_its_copy_is_proven()
    {
        const string name = "gebeta_file_move";
        foreach (var database in new[] { name, name + "_files" })
        {
            await Sql(factory.ConnectionString, $"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)");
        }

        var main = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = name }.ConnectionString;
        var files = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = name + "_files" }.ConnectionString;
        await using var services = MigrationHost.Build(main, modules: ["core"]);
        Guid first = Guid.Parse("00000000-0000-0000-0000-000000000001"), second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        byte[] one = [.. "%PDF-1.7 one"u8], two = [.. Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7))];

        // The database as the version before left it, with two files.
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await db.GetService<IMigrator>().MigrateAsync("CompanyImporter", Ct);
            foreach (var (id, data) in new[] { (first, one), (second, two) })
            {
                await Sql(main, """
                    INSERT INTO core.attachment (id, company_id, entity_id, file_name, content_type, size, sha256, created_at)
                    VALUES ($1, $1, $1, 'a.pdf', 'application/pdf', $2, 'x', now())
                    """, id, (long)data.Length);
                await Sql(main, "INSERT INTO core.attachment_content (id, data) VALUES ($1, $2)", id, data);
            }

            // Updating the schema alone, without the move, stops rather than dropping the files.
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync(Ct));
            Assert.Equal(2L, await Sql(main, "SELECT count(*) FROM core.attachment_content"));
            await scope.ServiceProvider.GetRequiredService<FilesDbContext>().Database.MigrateAsync(Ct);
        }

        async Task Migrate()
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetServices<IModuleMigrator>().Single(m => m.ModuleId == "core").MigrateAsync(Ct);
        }

        // The second file's copy is damaged: the first moves, the second stays where it is, and the upgrade stops.
        await Sql(files, "INSERT INTO files.attachment_content (id, data) VALUES ($1, $2)", second, new byte[] { 1 });
        await Assert.ThrowsAsync<InvalidOperationException>(Migrate);
        Assert.Equal(second, await Sql(main, "SELECT id FROM core.attachment_content"));

        // With the damaged copy gone it continues where it stopped; running it once more changes nothing.
        await Sql(files, "DELETE FROM files.attachment_content WHERE id = $1", second);
        await Migrate();
        await Migrate();
        Assert.Equal(one, await Sql(files, "SELECT data FROM files.attachment_content WHERE id = $1", first));
        Assert.Equal(two, await Sql(files, "SELECT data FROM files.attachment_content WHERE id = $1", second));
        Assert.Equal(DBNull.Value, await Sql(main, "SELECT to_regclass('core.attachment_content')::text"));
        Assert.Equal(2L, await Sql(main, "SELECT count(*) FROM core.attachment"));
    }
}
