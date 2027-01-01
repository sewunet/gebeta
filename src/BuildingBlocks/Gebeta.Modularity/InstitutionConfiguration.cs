using System.Data.Common;
using Gebeta.Application;
using Microsoft.Extensions.Configuration;

namespace Gebeta.Modularity;

/// <summary>
/// Reads the institutions from <c>Institutions:&lt;key&gt;</c> (Name, Authority, Suspended, Hosts, ClientId) and their databases from <c>ConnectionStrings:&lt;key&gt;</c>
/// and, optionally, <c>ConnectionStrings:&lt;key&gt;_files</c>. Without that section the installation serves one institution, from
/// <c>ConnectionStrings:Main</c>, as before. A mistake that could mix two institutions' data stops the start.
/// </summary>
public static class InstitutionConfiguration
{
    public const string Section = "Institutions";
    public const string MainConnectionName = "Main";
    public const string FilesConnectionName = "Files";
    public const string SingleKey = "main";
    private const int MaxKey = 30;

    public static InstitutionCatalogue Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var entries = configuration.GetSection(Section).GetChildren().ToList();
        if (entries.Count == 0)
        {
            var main = configuration.GetConnectionString(MainConnectionName);
            return new InstitutionCatalogue(string.IsNullOrWhiteSpace(main) ? []
                : [new Institution(SingleKey, SingleKey, main, configuration.GetConnectionString(FilesConnectionName))], isMultiple: false);
        }

        var institutions = entries.Select(e => ReadOne(configuration, e)).ToList();
        if (institutions.TrueForAll(i => !i.IsActive))
        {
            throw new ModuleLoadException("Every institution is suspended; at least one must be active.");
        }

        RefuseShared(institutions);
        return new InstitutionCatalogue(institutions, isMultiple: true);
    }

    private static Institution ReadOne(IConfiguration configuration, IConfigurationSection entry)
    {
        var key = entry.Key.ToLowerInvariant(); // configuration keys ignore case (environment variables)
        if (key.Length > MaxKey || !char.IsAsciiLetterLower(key[0]) || !key.All(char.IsAsciiLetterOrDigit)
            || key is "main" or "files")
        {
            throw new ModuleLoadException($"Institution key '{entry.Key}' must be a letter followed by letters or digits, at most {MaxKey}, and not 'main' or 'files'.");
        }

        var authority = entry["Authority"]?.Trim().TrimEnd('/');
        if (!Uri.TryCreate(authority, UriKind.Absolute, out _))
        {
            throw new ModuleLoadException($"Institution '{key}' needs its own Keycloak realm ({Section}:{key}:Authority).");
        }

        // Never fall back to 'Main': an institution without a database of its own must not open another's.
        var main = configuration.GetConnectionString(key);
        if (string.IsNullOrWhiteSpace(main))
        {
            throw new ModuleLoadException($"Connection string '{key}' is missing for institution '{key}' (ConnectionStrings:{key}).");
        }

        var hosts = (entry["Hosts"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(h => h.ToLowerInvariant()).Distinct().ToList();
        if (hosts.Find(h => Uri.CheckHostName(h) == UriHostNameType.Unknown) is { } bad)
        {
            throw new ModuleLoadException($"Institution '{key}' has '{bad}' among its Hosts, which is not a host name.");
        }

        var clientId = entry["ClientId"]?.Trim();
        return new Institution(key, string.IsNullOrWhiteSpace(entry["Name"]) ? key : entry["Name"]!.Trim(), main, configuration.GetConnectionString($"{key}_files"),
            authority, entry["Issuer"]?.Trim(), entry["MetadataAddress"]?.Trim(), !entry.GetValue<bool>("Suspended"), hosts,
            string.IsNullOrEmpty(clientId) ? null : clientId);
    }

    private static void RefuseShared(List<Institution> institutions)
    {
        var issuers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var databases = new Dictionary<string, string>(StringComparer.Ordinal);
        var hosts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var i in institutions)
        {
            foreach (var host in i.Hosts)
            {
                if (!hosts.TryAdd(host, i.Key))
                {
                    throw new ModuleLoadException($"Institutions '{hosts[host]}' and '{i.Key}' are both served at '{host}'.");
                }
            }

            if (!issuers.TryAdd(i.Issuer!, i.Key))
            {
                throw new ModuleLoadException($"Institutions '{issuers[i.Issuer!]}' and '{i.Key}' use the same Keycloak realm.");
            }

            var main = DatabaseOf(i, i.MainConnection);
            var files = string.IsNullOrWhiteSpace(i.FilesConnection) ? main + "_files" : DatabaseOf(i, i.FilesConnection);
            foreach (var database in new[] { main, files })
            {
                if (!databases.TryAdd(database, i.Key))
                {
                    throw new ModuleLoadException($"Institutions '{databases[database]}' and '{i.Key}' use the same database.");
                }
            }
        }
    }

    /// <summary>Server, port and database name, to tell whether two connection strings open the same database.</summary>
    private static string DatabaseOf(Institution institution, string connectionString)
    {
        DbConnectionStringBuilder parts;
        try
        {
            parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        }
        catch (ArgumentException)
        {
            throw new ModuleLoadException($"A connection string of institution '{institution.Key}' cannot be read."); // without its text: it holds a password
        }

        var host = Part(parts, "Host", "Server");
        var database = Part(parts, "Database", "DB");
        if (host is null || database is null)
        {
            throw new ModuleLoadException($"The connection strings of institution '{institution.Key}' must name a Host and a Database.");
        }

        return $"{host.ToLowerInvariant()}:{Part(parts, "Port") ?? "5432"}/{database}";
    }

    private static string? Part(DbConnectionStringBuilder parts, params string[] names) =>
        names.Select(n => parts.TryGetValue(n, out var value) ? value?.ToString()?.Trim() : null).FirstOrDefault(v => !string.IsNullOrEmpty(v));
}
