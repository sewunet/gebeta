using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gebeta.Scanner;

/// <summary>
/// What the Gebeta page in the browser talks to. It listens on this PC only, and every website a user opens can reach that address, so it answers only
/// pages of the Gebeta addresses it was installed with.
/// </summary>
public static class ScanServer
{
    /// <summary>The web app looks for the program here; changing it means changing both.</summary>
    public const int Port = 18622;

    public static string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static WebApplication Build(IReadOnlyCollection<string> sites, IScanner? scanner = null, int port = Port)
    {
        ArgumentNullException.ThrowIfNull(sites);
        // Nothing from the folder it is started in or from the environment changes how it listens.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ApplicationName = "GebetaScan" });
        builder.WebHost.UseKestrelCore().ConfigureKestrel(k =>
        {
            k.ListenLocalhost(port);
            k.Limits.MaxRequestBodySize = 16 * 1024;
            k.AddServerHeader = false;
        });
        builder.Services.AddRoutingCore();
        builder.Logging.AddSimpleConsole().SetMinimumLevel(LogLevel.Warning);
        if (scanner is null)
        {
            builder.Services.AddSingleton<IScanner, Naps2Scanner>();
        }
        else
        {
            builder.Services.AddSingleton(scanner);
        }

        var app = builder.Build();
        var allowed = sites.Select(Settings.OriginOf).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        app.Use((context, next) => GuardAsync(context, next, allowed));
        app.UseRouting();
        var one = new SemaphoreSlim(1, 1); // a scanner does one thing at a time
        app.MapGet("/status", () => Results.Json(new { app = "gebeta-scan", version = Version }, Json));
        app.MapGet("/scanners", async (IScanner s, CancellationToken ct) => Results.Json(await s.ListAsync(ct).ConfigureAwait(false), Json));
        app.MapPost("/scan", (HttpContext context, IScanner s) => ScanAsync(context, s, one));
        return app;
    }

    private static async Task GuardAsync(HttpContext context, RequestDelegate next, HashSet<string> allowed)
    {
        // The host too: a website can point a name of its own at 127.0.0.1 and would then be its own origin.
        var origin = context.Request.Headers.Origin.ToString();
        if (context.Request.Host.Host is not ("localhost" or "127.0.0.1") || !allowed.Contains(origin))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var headers = context.Response.Headers;
        headers.AccessControlAllowOrigin = origin;
        headers.Vary = "Origin";
        headers.CacheControl = "no-store";
        if (HttpMethods.IsOptions(context.Request.Method))
        {
            headers.AccessControlAllowMethods = "GET, POST";
            headers.AccessControlAllowHeaders = "Content-Type";
            headers["Access-Control-Allow-Private-Network"] = "true"; // the browser asks before a page on the network may reach this PC
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        await next(context).ConfigureAwait(false);
    }

    /// <summary>One JSON object per line, sent as each page comes out of the scanner. The browser going away stops the scan.</summary>
    private static async Task ScanAsync(HttpContext context, IScanner scanner, SemaphoreSlim one)
    {
        var ct = context.RequestAborted;
        ScanRequest? request = null;
        try
        {
            // JSON only: a form that another page posts here would not be asked about first.
            request = context.Request.HasJsonContentType() ? await JsonSerializer.DeserializeAsync<ScanRequest>(context.Request.Body, Json, ct).ConfigureAwait(false) : null;
        }
        catch (JsonException)
        {
            // answered below
        }

        if (request is not { IsValid: true })
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        context.Response.ContentType = "application/x-ndjson";
        async Task LineAsync(ScanLine line)
        {
            await JsonSerializer.SerializeAsync(context.Response.Body, line, Json, ct).ConfigureAwait(false);
            await context.Response.WriteAsync("\n", ct).ConfigureAwait(false);
            await context.Response.Body.FlushAsync(ct).ConfigureAwait(false);
        }

        if (!await one.WaitAsync(0, ct).ConfigureAwait(false))
        {
            await LineAsync(new ScanLine(Error: "busy")).ConfigureAwait(false);
            return;
        }

        try
        {
            var pages = 0;
            await foreach (var page in scanner.ScanAsync(request, ct).ConfigureAwait(false))
            {
                pages++;
                await LineAsync(new ScanLine(Convert.ToBase64String(page), request.Dpi)).ConfigureAwait(false);
            }

            await LineAsync(pages > 0 ? new ScanLine(Done: true) : new ScanLine(Error: "feeder_empty")).ConfigureAwait(false);
        }
        catch (ScanException e)
        {
            await LineAsync(new ScanLine(Error: e.Code)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // nobody is listening any more
        }
        finally
        {
            one.Release();
        }
    }
}
