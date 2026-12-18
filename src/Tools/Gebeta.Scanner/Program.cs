using System.Net.Sockets;
using Gebeta.Scanner;

// GebetaScan                        run (it starts by itself after signing in)
// GebetaScan install <address>      install for this user, for the Gebeta at this address; again with another address adds it
// GebetaScan uninstall
// GebetaScan list [file]            the scanners it finds
// GebetaScan --demo <address>       run with a scanner made of two pictures
switch (args)
{
    case ["install", var address] when Settings.OriginOf(address) is { } site:
        Installation.Install(site);
        return 0;
    case ["install", ..]:
        await Console.Error.WriteLineAsync("Give the address of Gebeta, such as https://erp.example.et").ConfigureAwait(false);
        return 2;
    case ["uninstall"]:
        Installation.Uninstall();
        return 0;
    case ["list", ..]:
        using (var logs = LoggerFactory.Create(l => l.AddSimpleConsole()))
        using (var scanner = new Naps2Scanner(logs.CreateLogger<Naps2Scanner>()))
        {
            var found = await scanner.ListAsync(CancellationToken.None).ConfigureAwait(false);
            var text = $"Gebeta Scan {ScanServer.Version}{Environment.NewLine}{found.Count} scanner(s){Environment.NewLine}" + string.Join(Environment.NewLine, found.Select(s => $"{s.Driver}  {s.Name}"));
            if (args is [_, var file])
            {
                await File.WriteAllTextAsync(file, text).ConfigureAwait(false);
            }
            else
            {
                await Console.Out.WriteLineAsync(text).ConfigureAwait(false);
            }
        }

        return 0;
    case ["--demo", var address] when Settings.OriginOf(address) is { } site:
        await RunAsync([site], new DemoScanner()).ConfigureAwait(false);
        return 0;
    case []:
        await RunAsync(Settings.Load().Sites, null).ConfigureAwait(false);
        return 0;
    default:
        await Console.Error.WriteLineAsync("GebetaScan [install <address> | uninstall | list [file] | --demo <address>]").ConfigureAwait(false);
        return 2;
}

static async Task RunAsync(IReadOnlyCollection<string> sites, IScanner? scanner)
{
    var app = ScanServer.Build(sites, scanner);
    await using (app.ConfigureAwait(false))
    {
        try
        {
            await app.RunAsync().ConfigureAwait(false);
        }
        catch (IOException e) when (e.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException or SocketException)
        {
            // It already runs.
        }
    }
}
