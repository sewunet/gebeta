namespace Gebeta.Demo;

/// <summary>
/// <c>dotnet run --project src/Tools/Gebeta.Demo -- "Host=localhost;Database=gebeta;Username=gebeta;Password=…"</c> (or set <c>GEBETA_DEMO_DB</c>). Loads the demo
/// company once into the database the API uses; then start the API (with RabbitMQ) so it delivers the stock, production and payroll postings to the ledger.
/// <c>--institution sacco</c> or <c>--institution mfi</c> loads instead one institution of the SACCO and MFI demo, each into its own database (docs/institutions.md).
/// <c>--restaurant</c> adds only the restaurant, <c>--letters</c> only the Documentation Office and <c>--batches</c> only batches on pasta and milk, <c>--fleet</c> only the fleet, to a demo company loaded before there was one.
/// </summary>
internal static class DemoProgram
{
    public static async Task<int> Main(string[] args)
    {
        var connection = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || args[i - 1] != "--institution")).FirstOrDefault() ?? Environment.GetEnvironmentVariable("GEBETA_DEMO_DB");
        if (string.IsNullOrWhiteSpace(connection))
        {
            await Console.Error.WriteLineAsync("Give the database: Gebeta.Demo \"Host=…;Database=gebeta;Username=…;Password=…\" (or set GEBETA_DEMO_DB).");
            return 2;
        }

        await using var host = new DemoHost(connection);
        using var http = host.CreateClient();
        var api = new Api(http);
        try
        {
            var institution = args.SkipWhile(a => a != "--institution").Skip(1).FirstOrDefault();
            var summary = args.Contains("--institution")
                ? await DemoInstitution.LoadAsync(api, Console.Out, institution ?? "")
                : args.Contains("--restaurant")
                ? await DemoRestaurant.AddAsync(api, Console.Out, host.Clock)
                : args.Contains("--letters")
                ? await DemoLetters.AddAsync(api, Console.Out, host.Clock)
                : args.Contains("--batches")
                ? await DemoBatches.AddAsync(api, Console.Out, host.Clock)
                : args.Contains("--fleet")
                ? await DemoFleet.AddAsync(api, Console.Out, host.Clock)
                : await DemoScript.RunAsync(api, Console.Out, volume: args.Contains("--volume"), host.Clock);
            Console.WriteLine();
            Console.WriteLine(summary);
            Console.WriteLine($"{api.Calls} API calls. Start the API with RabbitMQ so it delivers the stock, production and payroll postings to the ledger.");
            return 0;
        }
        catch (InvalidOperationException ex)
        {
            await Console.Error.WriteLineAsync($"Stopped: {ex.Message}");
            return 1;
        }
    }
}
