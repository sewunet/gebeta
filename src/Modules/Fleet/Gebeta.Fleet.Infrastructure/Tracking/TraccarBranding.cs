using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gebeta.Fleet.Infrastructure.Tracking;

/// <summary>
/// The name, colours, logos and starting map the GPS server's pages show (section <c>Fleet:Traccar:Brand</c>), so people who open them for tracker
/// set-up, geofences or history replay meet Gebeta GPS. The logos are files in the server's override folder (deploy/traccar/override).
/// </summary>
public sealed class TraccarBrandOptions
{
    public bool Enabled { get; set; } = true;
    public string Title { get; set; } = "Gebeta GPS";
    public string Description { get; set; } = "Gebeta GPS: the vehicles of Gebeta Fleet";
    /// <summary>Gebeta's Horizon blue and slate (web/src/app.css), so buttons, ticks and links match Gebeta's screens.</summary>
    public string ColorPrimary { get; set; } = "#0070F2";
    public string ColorSecondary { get; set; } = "#1D2D3E";

    /// <summary>The logo on light backgrounds and the one on the dark login side panel, served from the override folder.</summary>
    public string Logo { get; set; } = "gebeta-gps-logo.svg";
    public string LogoInverted { get; set; } = "gebeta-gps-logo-inverted.svg";

    /// <summary>The stylesheet and script that give every menu Gebeta's look and a brand row, served from the override folder.</summary>
    public string Stylesheet { get; set; } = "gebeta-gps.css";
    public string Script { get; set; } = "gebeta-gps.js";

    /// <summary>Gebeta's own address for the brand row's link back (GEBETA_PUBLIC_URL); empty: no link.</summary>
    public string? GebetaUrl { get; set; }

    /// <summary>Where the map opens until a user picks their own: Addis Ababa.</summary>
    public double Latitude { get; set; } = 9.0108;
    public double Longitude { get; set; } = 38.7613;
    public int Zoom { get; set; } = 12;
}

/// <summary>
/// Applies <see cref="TraccarBrandOptions"/> to the GPS server once Gebeta has started, retrying while the server is still starting. It changes only what
/// differs, never fails Gebeta's start, and leaves a map position an administrator set in Traccar alone. Needs a Traccar administrator as Gebeta's GPS user.
/// </summary>
public sealed partial class TraccarBranding(IHttpClientFactory clients, IOptions<TraccarOptions> options, ILogger<TraccarBranding> logger) : BackgroundService
{
    private static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var brand = options.Value.Brand;
        if (!options.Value.Configured || !brand.Enabled)
        {
            return;
        }

        foreach (var wait in Waits)
        {
            try
            {
                await Task.Delay(wait, stoppingToken).ConfigureAwait(false);
                var http = clients.CreateClient(nameof(TraccarBranding));
                TraccarClient.Prepare(http, options.Value);
                var changed = await ApplyAsync(http, brand, stoppingToken).ConfigureAwait(false);
                if (changed)
                {
                    Branded(logger, brand.Title);
                }
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (TraccarBrandRefusedException ex)
            {
                NotBranded(logger, ex.Message);
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                NotYet(logger, ex.Message);
            }
        }

        NotBranded(logger, "it did not answer; they are branded at Gebeta's next start.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The GPS server's pages now show as {Title}.")]
    private static partial void Branded(ILogger logger, string title);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The GPS server's pages were not branded: {Reason}")]
    private static partial void NotBranded(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "The GPS server is not answering yet to be branded ({Reason}); trying again.")]
    private static partial void NotYet(ILogger logger, string reason);

    /// <summary>Reads the server's settings, sets the brand where it differs, and saves them; false when nothing needed changing.</summary>
    public static async Task<bool> ApplyAsync(HttpClient http, TraccarBrandOptions brand, CancellationToken cancellationToken)
    {
        using var read = await http.GetAsync(new Uri("api/server", UriKind.Relative), cancellationToken).ConfigureAwait(false);
        read.EnsureSuccessStatusCode();
        var server = JsonNode.Parse(await read.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))?.AsObject()
            ?? throw new System.Text.Json.JsonException("The GPS server sent no settings.");

        // A logo is set only when the server has the file, so a server without the override folder keeps its own logo rather than a broken image.
        var logos = new List<(string Key, string File)>();
        foreach (var (key, file) in new[] { ("logo", brand.Logo), ("logoInverted", brand.LogoInverted) })
        {
            if (!string.IsNullOrWhiteSpace(file) && await ServedAsync(http, file, cancellationToken).ConfigureAwait(false))
            {
                logos.Add((key, file));
            }
        }

        var wanted = Wanted(brand, logos);
        if (await HeadAsync(http, brand, cancellationToken).ConfigureAwait(false) is { } head)
        {
            wanted["customHead"] = head;
        }

        var changed = Apply(server, wanted, brand);
        if (!changed)
        {
            return false;
        }

        using var body = new StringContent(server.ToJsonString(), Encoding.UTF8, "application/json");
        using var saved = await http.PutAsync(new Uri("api/server", UriKind.Relative), body, cancellationToken).ConfigureAwait(false);
        if (saved.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
        {
            throw new TraccarBrandRefusedException($"the GPS server answered {(int)saved.StatusCode}; Gebeta's GPS user must be an administrator of the GPS server.");
        }

        saved.EnsureSuccessStatusCode();
        return true;
    }

    private static Dictionary<string, string> Wanted(TraccarBrandOptions brand, IEnumerable<(string Key, string File)> logos)
    {
        var wanted = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["title"] = brand.Title,
            ["description"] = brand.Description,
            ["colorPrimary"] = brand.ColorPrimary,
            ["colorSecondary"] = brand.ColorSecondary,
        };
        foreach (var (key, file) in logos)
        {
            wanted[key] = file.TrimStart('/');
        }

        return wanted.Where(w => !string.IsNullOrWhiteSpace(w.Value)).ToDictionary(w => w.Key, w => w.Value, StringComparer.Ordinal);
    }

    /// <summary>Sets the wanted attributes and, while the server has no map position of its own, the starting map; true when anything changed.</summary>
    private static bool Apply(JsonObject server, IReadOnlyDictionary<string, string> wanted, TraccarBrandOptions brand)
    {
        var changed = false;
        if (server["attributes"] is not JsonObject attributes)
        {
            attributes = [];
            server["attributes"] = attributes;
        }

        foreach (var (key, value) in wanted)
        {
            if (attributes[key]?.GetValueKind() == System.Text.Json.JsonValueKind.String && attributes[key]!.GetValue<string>() == value)
            {
                continue;
            }

            attributes[key] = value;
            changed = true;
        }

        var zoom = server["zoom"]?.GetValueKind() == System.Text.Json.JsonValueKind.Number ? server["zoom"]!.GetValue<int>() : 0;
        if (zoom == 0 && brand.Zoom > 0)
        {
            server["latitude"] = brand.Latitude;
            server["longitude"] = brand.Longitude;
            server["zoom"] = brand.Zoom;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// What goes in the pages' head: the stylesheet, Gebeta's name and address for the script, and the script, each with a version from the files'
    /// content so browsers fetch them again when they change. Null when the server does not serve both files.
    /// </summary>
    private static async Task<string?> HeadAsync(HttpClient http, TraccarBrandOptions brand, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(brand.Stylesheet) || string.IsNullOrWhiteSpace(brand.Script))
        {
            return null;
        }

        var css = await ContentAsync(http, brand.Stylesheet, "css", cancellationToken).ConfigureAwait(false);
        var js = await ContentAsync(http, brand.Script, "javascript", cancellationToken).ConfigureAwait(false);
        if (css is null || js is null)
        {
            return null;
        }

        var version = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(css + "\n" + js)))[..10];
        var home = Uri.TryCreate(brand.GebetaUrl?.Trim(), UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? url.ToString().TrimEnd('/') + "/" : null;
        // The default encoder escapes <, > and & as \u003C and so on, so nothing in the settings can close the script element.
        var config = System.Text.Json.JsonSerializer.Serialize(new { name = brand.Title, home });
        return $"<link rel=\"stylesheet\" href=\"{brand.Stylesheet.TrimStart('/')}?v={version}\">"
            + $"<script>window.gebetaGps={config};</script>"
            + $"<script src=\"{brand.Script.TrimStart('/')}?v={version}\" defer></script>";
    }

    private static async Task<bool> ServedAsync(HttpClient http, string file, CancellationToken cancellationToken) =>
        await ContentAsync(http, file, "svg", cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>A file in the server's override folder, or null when the server answers with something else (its web app's page, for a missing file).</summary>
    private static async Task<string?> ContentAsync(HttpClient http, string file, string mediaType, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(new Uri(file.TrimStart('/'), UriKind.Relative), cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType?.Contains(mediaType, StringComparison.OrdinalIgnoreCase) == true
            ? await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)
            : null;
    }
}

public sealed class TraccarBrandRefusedException(string message) : Exception(message);
