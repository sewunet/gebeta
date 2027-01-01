using System.Runtime.CompilerServices;

namespace Gebeta.ArchitectureTests;

public class InstitutionRulesTests
{
    /// <summary>A module that reads a connection string itself would open the same database for every institution (docs/institutions.md).</summary>
    [Fact]
    public void Modules_never_read_a_connection_string_themselves()
    {
        var modules = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src", "Modules");
        var offenders = Directory.EnumerateFiles(modules, "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("GetConnectionString(", StringComparison.Ordinal) || text.Contains("\"ConnectionStrings", StringComparison.Ordinal)))
            .Select(Path.GetFileName).ToList();
        Assert.Empty(offenders);
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
