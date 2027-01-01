using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gebeta.Fleet.Application;
using Microsoft.Extensions.Options;

namespace Gebeta.Fleet.Infrastructure.Tracking;

/// <summary>
/// Settings of the GPS server (section <c>Fleet:Traccar</c>). <see cref="BaseUrl"/> is the address Gebeta's server calls (inside Docker
/// <c>http://traccar:8082</c>); <see cref="WebUrl"/> the one people's browsers open. Sign in with an API token of a Traccar user that sees every tracker
/// (Traccar: Settings, Preferences, Token), or else with that user's e-mail and password.
/// </summary>
public sealed class TraccarOptions
{
    public const string Section = "Fleet:Traccar";

    public string? BaseUrl { get; set; }
    public string? WebUrl { get; set; }
    public string? Token { get; set; }
    public string? Email { get; set; }
    public string? Password { get; set; }
    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>How the GPS server's own pages present themselves; Gebeta applies it when it starts.</summary>
    public TraccarBrandOptions Brand { get; set; } = new();

    public bool Configured => !string.IsNullOrWhiteSpace(BaseUrl);
}

/// <summary>No GPS server set up: Fleet works without GPS.</summary>
internal sealed class NoVehicleTracking : IVehicleTracking
{
    public bool Configured => false;
    public string? WebUrl => null;

    public Task<IReadOnlyList<TrackerDevice>> DevicesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TrackerDevice>>([]);

    public Task<IReadOnlyList<TrackerPosition>> LatestPositionsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TrackerPosition>>([]);

    public Task<TrackerDevice> CreateDeviceAsync(NewTrackerDevice device, CancellationToken cancellationToken) =>
        throw new TrackingUnavailableException("No GPS server is set up (Fleet:Traccar:BaseUrl).");

    public Task<TrackerSummary?> SummaryAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<TrackerSummary?>(null);

    public Task<IReadOnlyList<TrackerPosition>> RouteAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TrackerPosition>>([]);

    public Task<IReadOnlyList<TrackerEvent>> EventsAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TrackerEvent>>([]);

    public Task<IReadOnlyList<TrackerDrive>> DrivesAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TrackerDrive>>([]);
}

/// <summary>
/// Reads Traccar's REST API (https://www.traccar.org/api-reference/): <c>/api/devices</c>, <c>/api/positions</c> and <c>/api/reports/summary</c>.
/// Traccar gives speeds in knots and distances in metres; Gebeta shows km/h and km.
/// </summary>
public sealed class TraccarClient : IVehicleTracking
{
    public const decimal KmhPerKnot = 1.852m;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    private readonly HttpClient _http;
    private readonly TraccarOptions _options;

    public TraccarClient(HttpClient http, IOptions<TraccarOptions> options)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(options);
        _http = http;
        _options = options.Value;
        Prepare(_http, _options);
    }

    /// <summary>Points a client at the GPS server and signs it in with Gebeta's GPS user.</summary>
    internal static void Prepare(HttpClient http, TraccarOptions options)
    {
        if (options.Configured && http.BaseAddress is null)
        {
            http.BaseAddress = new Uri(options.BaseUrl!.TrimEnd('/') + "/");
        }

        http.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 2, 120));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json")); // the reports otherwise come as spreadsheets
        if (!string.IsNullOrWhiteSpace(options.Token))
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
        }
        else if (!string.IsNullOrWhiteSpace(options.Email))
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Email}:{options.Password}")));
        }
    }

    public bool Configured => _options.Configured;

    public string? WebUrl => string.IsNullOrWhiteSpace(_options.WebUrl) ? null : _options.WebUrl.TrimEnd('/');

    public async Task<IReadOnlyList<TrackerDevice>> DevicesAsync(CancellationToken cancellationToken)
    {
        var devices = await GetAsync<List<DeviceJson>>("api/devices", cancellationToken).ConfigureAwait(false);
        return devices.Select(d => new TrackerDevice(d.Id, d.Name ?? d.UniqueId ?? d.Id.ToString(CultureInfo.InvariantCulture), d.UniqueId ?? string.Empty,
            d.Status ?? "unknown", d.LastUpdate, d.Disabled)).ToList();
    }

    public async Task<TrackerDevice> CreateDeviceAsync(NewTrackerDevice device, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var body = JsonSerializer.Serialize(new { name = device.Name, uniqueId = device.UniqueId, phone = device.Phone, model = device.Model, category = device.Category }, Json);
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(new Uri("api/devices", UriKind.Relative), content, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new TrackingUnavailableException("The GPS server cannot be reached.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TrackingUnavailableException("The GPS server did not answer in time.", ex);
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.Unauthorized)
            {
                throw new TrackingUnavailableException("The GPS server refused Gebeta's sign-in (Fleet:Traccar:Token).");
            }

            if (!response.IsSuccessStatusCode)
            {
                // Traccar answers 400 with its exception's text: a duplicate identifier, a read-only user or the user's device limit.
                var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new TrackingRefusedException(RefusalText(response.StatusCode, text, device.UniqueId));
            }

            DeviceJson? created;
            try
            {
                created = await JsonSerializer.DeserializeAsync<DeviceJson>(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), Json,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException ex)
            {
                throw new TrackingUnavailableException("The GPS server sent an answer Gebeta does not understand.", ex);
            }

            return created is { Id: > 0 }
                ? new TrackerDevice(created.Id, created.Name ?? device.Name, created.UniqueId ?? device.UniqueId, created.Status ?? "unknown", created.LastUpdate, created.Disabled)
                : throw new TrackingUnavailableException("The GPS server did not say which tracker it added.");
        }
    }

    /// <summary>What to tell the user when Traccar will not add a tracker.</summary>
    public static string RefusalText(HttpStatusCode status, string? text, string uniqueId)
    {
        var said = (text ?? string.Empty).Trim();
        if (said.Contains("duplicate", StringComparison.OrdinalIgnoreCase) || said.Contains("unique", StringComparison.OrdinalIgnoreCase))
        {
            return $"The GPS server already has a tracker {uniqueId}, but Gebeta's GPS user cannot see it. Share it with that user on the GPS server's own pages, then fit it.";
        }

        if (status == HttpStatusCode.Forbidden || said.Contains("readonly", StringComparison.OrdinalIgnoreCase) || said.Contains("limit", StringComparison.OrdinalIgnoreCase)
            || said.Contains("permission", StringComparison.OrdinalIgnoreCase))
        {
            return "The GPS server does not let Gebeta's GPS user add trackers. On the GPS server's own pages, give that user a device limit (or make it an administrator), or add the tracker there.";
        }

        var first = said.Split('\n', 2)[0];
        return $"The GPS server would not add the tracker ({(int)status}{(first.Length > 0 ? ": " + (first.Length > 200 ? first[..200] : first) : string.Empty)}).";
    }

    public async Task<IReadOnlyList<TrackerPosition>> LatestPositionsAsync(CancellationToken cancellationToken) =>
        (await GetAsync<List<PositionJson>>("api/positions", cancellationToken).ConfigureAwait(false)).Select(ToPosition).ToList();

    public async Task<TrackerSummary?> SummaryAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var rows = await GetAsync<List<SummaryJson>>($"api/reports/summary?deviceId={deviceId}&from={Iso(from)}&to={Iso(to)}", cancellationToken).ConfigureAwait(false);
        var row = rows.FirstOrDefault(r => r.DeviceId == deviceId) ?? rows.FirstOrDefault();
        return row is null
            ? null
            : new TrackerSummary(Km(row.Distance) ?? 0m, Kmh(row.MaxSpeed), Kmh(row.AverageSpeed), Km(row.StartOdometer), Km(row.EndOdometer),
                row.EngineHours is { } ms and > 0 ? Math.Round((decimal)ms / 3_600_000m, 2) : null);
    }

    public async Task<IReadOnlyList<TrackerPosition>> RouteAsync(long deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        (await GetAsync<List<PositionJson>>($"api/positions?deviceId={deviceId}&from={Iso(from)}&to={Iso(to)}", cancellationToken).ConfigureAwait(false))
            .Where(p => p.Valid != false).Select(ToPosition).OrderBy(p => p.FixTime).ToList();

    public async Task<IReadOnlyList<TrackerEvent>> EventsAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(deviceIds);
        if (deviceIds.Count == 0)
        {
            return [];
        }

        var query = string.Join("&", deviceIds.Select(id => $"deviceId={id}").Concat(TrackerEventTypes.All.Select(t => $"type={t}")));
        var eventsTask = GetAsync<List<EventJson>>($"api/reports/events?{query}&from={Iso(from)}&to={Iso(to)}", cancellationToken);
        var geofencesTask = GetAsync<List<GeofenceJson>>("api/geofences", cancellationToken);
        await Task.WhenAll(eventsTask, geofencesTask).ConfigureAwait(false);
        var geofences = (await geofencesTask.ConfigureAwait(false)).GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.First().Name);
        return (await eventsTask.ConfigureAwait(false)).Select(e =>
        {
            var attributes = e.Attributes ?? new Dictionary<string, JsonElement>();
            var alarm = attributes.TryGetValue("alarm", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            var speed = Number(attributes, "speed");
            var limit = Number(attributes, "speedLimit");
            return new TrackerEvent(e.Id, e.DeviceId, e.Type ?? string.Empty, e.EventTime ?? DateTimeOffset.MinValue, speed is null ? null : Kmh(speed),
                limit is null ? null : Kmh(limit), alarm, e.GeofenceId is { } g && g > 0 ? geofences.GetValueOrDefault(g) ?? $"#{g}" : null);
        }).OrderBy(e => e.Time).ToList();
    }

    public async Task<IReadOnlyList<TrackerDrive>> DrivesAsync(IReadOnlyCollection<long> deviceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(deviceIds);
        if (deviceIds.Count == 0)
        {
            return [];
        }

        var query = string.Join("&", deviceIds.Select(id => $"deviceId={id}"));
        return (await GetAsync<List<DriveJson>>($"api/reports/trips?{query}&from={Iso(from)}&to={Iso(to)}", cancellationToken).ConfigureAwait(false))
            .Where(d => d.StartTime is not null && d.EndTime is not null)
            .Select(d => new TrackerDrive(d.DeviceId, d.StartTime!.Value, d.EndTime!.Value, Km(d.Distance) ?? 0m, Kmh(d.MaxSpeed),
                string.IsNullOrWhiteSpace(d.StartAddress) ? null : d.StartAddress, string.IsNullOrWhiteSpace(d.EndAddress) ? null : d.EndAddress,
                d.StartLat, d.StartLon, d.EndLat, d.EndLon))
            .OrderBy(d => d.Start).ToList();
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new TrackingUnavailableException("The GPS server cannot be reached.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TrackingUnavailableException("The GPS server did not answer in time.", ex);
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new TrackingUnavailableException("The GPS server refused Gebeta's sign-in (Fleet:Traccar:Token).");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new TrackingUnavailableException($"The GPS server answered {(int)response.StatusCode}.");
            }

            try
            {
                var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    return await JsonSerializer.DeserializeAsync<T>(stream, Json, cancellationToken).ConfigureAwait(false)
                        ?? throw new TrackingUnavailableException("The GPS server sent an empty answer.");
                }
            }
            catch (JsonException ex)
            {
                throw new TrackingUnavailableException("The GPS server sent an answer Gebeta does not understand.", ex);
            }
        }
    }

    internal static TrackerPosition ToPosition(PositionJson p)
    {
        var attributes = p.Attributes ?? new Dictionary<string, JsonElement>();
        return new TrackerPosition(p.DeviceId, p.FixTime ?? p.DeviceTime ?? p.ServerTime ?? DateTimeOffset.MinValue, p.Latitude, p.Longitude, Kmh(p.Speed), p.Course,
            string.IsNullOrWhiteSpace(p.Address) ? null : p.Address, Flag(attributes, "ignition"), Flag(attributes, "motion"), Km(Number(attributes, "odometer")),
            Km(Number(attributes, "totalDistance")));
    }

    /// <summary>Knots to km/h, to one decimal.</summary>
    public static decimal Kmh(double? knots) => knots is { } k && double.IsFinite(k) && k > 0 ? Math.Round((decimal)k * KmhPerKnot, 1) : 0m;

    /// <summary>Metres to km, to one decimal; null when not reported.</summary>
    public static decimal? Km(double? metres) => metres is { } m && double.IsFinite(m) && m >= 0 ? Math.Round((decimal)m / 1000m, 1) : null;

    private static string Iso(DateTimeOffset at) => Uri.EscapeDataString(at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));

    private static bool? Flag(Dictionary<string, JsonElement> attributes, string name) =>
        attributes.TryGetValue(name, out var v) ? v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;

    private static double? Number(Dictionary<string, JsonElement> attributes, string name) =>
        attributes.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : null;

    internal sealed record DeviceJson(long Id, string? Name, string? UniqueId, string? Status, DateTimeOffset? LastUpdate, bool Disabled);

    internal sealed record PositionJson(long DeviceId, DateTimeOffset? FixTime, DateTimeOffset? DeviceTime, DateTimeOffset? ServerTime, bool? Valid, double Latitude,
        double Longitude, double? Speed, double Course, string? Address, Dictionary<string, JsonElement>? Attributes);

    internal sealed record EventJson(long Id, string? Type, DateTimeOffset? EventTime, long DeviceId, long? GeofenceId, Dictionary<string, JsonElement>? Attributes);

    internal sealed record GeofenceJson(long Id, string? Name);

    internal sealed record DriveJson(long DeviceId, DateTimeOffset? StartTime, DateTimeOffset? EndTime, double? Distance, double? MaxSpeed, string? StartAddress,
        string? EndAddress, double? StartLat, double? StartLon, double? EndLat, double? EndLon);

    internal sealed record SummaryJson(long DeviceId, double? Distance, double? MaxSpeed, double? AverageSpeed, double? StartOdometer, double? EndOdometer, long? EngineHours);
}
