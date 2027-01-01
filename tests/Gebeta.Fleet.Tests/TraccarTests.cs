using System.Net;
using System.Text;
using Gebeta.Fleet.Application;
using Gebeta.Fleet.Domain;
using Gebeta.Fleet.Infrastructure.Tracking;
using Gebeta.SharedKernel;
using Microsoft.Extensions.Options;

namespace Gebeta.Fleet.Tests;

/// <summary>The Traccar client against answers shaped as Traccar's REST API gives them, and the GPS rules of the vehicle and the trip.</summary>
public class TraccarTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Answers each path with a fixed body and keeps the requests it saw.</summary>
    private sealed class FakeTraccar(Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var (status, body) = answer(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static (TraccarClient Client, FakeTraccar Server) Client(Func<HttpRequestMessage, (HttpStatusCode, string)> answer, string? token = "secret-token")
    {
        var server = new FakeTraccar(answer);
#pragma warning disable CA2000 // the client owns the handler for the test's life
        var http = new HttpClient(server);
#pragma warning restore CA2000
        return (new TraccarClient(http, Options.Create(new TraccarOptions { BaseUrl = "http://traccar:8082", Token = token, WebUrl = "https://gps.example.et/" })), server);
    }

    private const string Positions = """
        [
          {"id":9001,"deviceId":11,"protocol":"gt06","serverTime":"2026-12-22T06:00:05.000+00:00","deviceTime":"2026-12-22T06:00:00.000+00:00",
           "fixTime":"2026-12-22T06:00:00.000+00:00","outdated":false,"valid":true,"latitude":9.0108,"longitude":38.7613,"altitude":2355.0,
           "speed":32.4,"course":185.0,"address":"Bole Road, Addis Ababa","accuracy":0.0,
           "attributes":{"ignition":true,"motion":true,"totalDistance":12345678.9,"batteryLevel":100}},
          {"id":9002,"deviceId":12,"fixTime":"2026-12-22T05:58:00.000+00:00","valid":true,"latitude":8.5410,"longitude":39.2700,"speed":0.0,"course":0.0,
           "address":null,"attributes":{"ignition":false,"motion":false,"odometer":187654321,"totalDistance":5000.0}}
        ]
        """;

    [Fact]
    public async Task Positions_come_in_kmh_and_km_with_the_vehicles_own_odometer_first()
    {
        var (client, server) = Client(_ => (HttpStatusCode.OK, Positions));
        var positions = await client.LatestPositionsAsync(Ct);

        var bole = positions.Single(p => p.DeviceId == 11);
        Assert.Equal((9.0108, 38.7613, 60.0m, "Bole Road, Addis Ababa"), (bole.Latitude, bole.Longitude, bole.SpeedKmh, bole.Address)); // 32.4 knots
        Assert.Equal((true, true, (decimal?)null, 12_345.7m, 12_346), (bole.Ignition, bole.Moving, bole.OdometerKm, bole.TotalDistanceKm, bole.GpsKm));

        var adama = positions.Single(p => p.DeviceId == 12);
        Assert.Equal((false, 0m, (string?)null), (adama.Ignition, adama.SpeedKmh, adama.Address));
        Assert.Equal(187_654, adama.GpsKm); // the odometer the tracker reads, not the server's 5 km

        var request = server.Requests.Single();
        Assert.Equal("http://traccar:8082/api/positions", request.RequestUri!.ToString());
        Assert.Equal(("Bearer", "secret-token"), (request.Headers.Authorization!.Scheme, request.Headers.Authorization.Parameter));
        Assert.Contains(request.Headers.Accept, h => h.MediaType == "application/json");
        Assert.Equal("https://gps.example.et", client.WebUrl);
    }

    [Fact]
    public async Task Devices_and_a_trips_summary_are_read()
    {
        var (client, server) = Client(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/devices" => (HttpStatusCode.OK, """[{"id":11,"name":"Hilux 3-A12345","uniqueId":"865432101234567","status":"online","disabled":false,"lastUpdate":"2026-12-22T06:00:05.000+00:00"},{"id":13,"name":"Old","uniqueId":"1","status":"offline","disabled":true,"lastUpdate":null}]"""),
            "/api/reports/summary" => (HttpStatusCode.OK, """[{"deviceId":11,"deviceName":"Hilux","maxSpeed":54.0,"averageSpeed":27.0,"distance":98765.4,"spentFuel":0.0,"engineHours":9000000,"startOdometer":12000000.0,"endOdometer":12098765.4}]"""),
            _ => (HttpStatusCode.NotFound, "{}"),
        });

        var devices = await client.DevicesAsync(Ct);
        Assert.Equal(("Hilux 3-A12345", "865432101234567", "online", false), (devices[0].Name, devices[0].UniqueId, devices[0].Status, devices[0].Disabled));
        Assert.True(devices[1].Disabled);

        var summary = await client.SummaryAsync(11, new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.FromHours(3)), new DateTimeOffset(2026, 12, 22, 23, 59, 59, TimeSpan.FromHours(3)), Ct);
        Assert.Equal((98.8m, 100.0m, 50.0m, 12_000.0m, 12_098.8m, 2.5m),
            (summary!.DistanceKm, summary.MaxSpeedKmh, summary.AverageSpeedKmh, summary.StartOdometerKm, summary.EndOdometerKm, summary.EngineHours));
        Assert.Equal("?deviceId=11&from=2026-12-21T21%3A00%3A00Z&to=2026-12-22T20%3A59%3A59Z", server.Requests[^1].RequestUri!.Query); // Addis time sent in UTC
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "refused")]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    public async Task A_refusal_or_a_failure_of_the_server_says_the_GPS_is_unavailable(HttpStatusCode status, string said)
    {
        var (client, _) = Client(_ => (status, "{}"));
        var ex = await Assert.ThrowsAsync<TrackingUnavailableException>(() => client.DevicesAsync(Ct));
        Assert.Contains(said, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_that_is_not_Traccars_says_the_GPS_is_unavailable()
    {
        var (client, _) = Client(_ => (HttpStatusCode.OK, "<html>sign in</html>"));
        await Assert.ThrowsAsync<TrackingUnavailableException>(() => client.LatestPositionsAsync(Ct));
    }

    [Fact]
    public void Without_a_token_the_client_signs_in_with_e_mail_and_password()
    {
        var server = new FakeTraccar(_ => (HttpStatusCode.OK, "[]"));
        using var http = new HttpClient(server);
        _ = new TraccarClient(http, Options.Create(new TraccarOptions { BaseUrl = "http://traccar:8082", Email = "gebeta@example.et", Password = "pw" }));
        Assert.Equal(("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("gebeta@example.et:pw"))),
            (http.DefaultRequestHeaders.Authorization!.Scheme, http.DefaultRequestHeaders.Authorization.Parameter));
    }

    [Fact]
    public void A_tracker_is_fitted_to_a_vehicle_in_the_fleet_and_given_up_when_it_retires()
    {
        var v = Vehicle.Create(Guid.NewGuid(), new VehicleDetails("3-A12345 AA", "Toyota", "Hilux", 2019, VehicleKind.Pickup, FuelType.Diesel, 80m, null, null, null, null, null, null, null), 0);
        Assert.Throws<DomainException>(() => v.LinkTracker(0));
        v.LinkTracker(11);
        Assert.Equal(11, v.TrackerDeviceId);
        v.ChangeStatus(VehicleStatus.Retired);
        Assert.Null(v.TrackerDeviceId);
        Assert.Throws<DomainException>(() => v.LinkTracker(11));
    }

    [Fact]
    public void A_trips_window_runs_from_its_departure_day_to_its_return_day_in_Addis_time_and_never_past_now()
    {
        var now = new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
        var (from, to) = FleetTrackingHandler.TripWindow(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 21), now);
        Assert.Equal((new DateTimeOffset(2026, 12, 19, 21, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 21, 21, 0, 0, TimeSpan.Zero)),
            (from.ToUniversalTime(), to.ToUniversalTime().AddTicks(1))); // the return day ends a tick before midnight
        Assert.Equal(now, FleetTrackingHandler.TripWindow(new DateOnly(2026, 12, 22), null, now).To); // still out
        Assert.Equal(now, FleetTrackingHandler.TripWindow(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), now).To); // a return day ahead
    }

    [Fact]
    public void A_long_route_is_thinned_evenly_keeping_its_ends()
    {
        var points = Enumerable.Range(0, 10_001).ToList();
        var thin = FleetTrackingHandler.Thin(points, 2000);
        Assert.Equal((2000, 0, 10_000), (thin.Count, thin[0], thin[^1]));
        Assert.Same(points, FleetTrackingHandler.Thin(points, 20_000));
    }

    [Fact]
    public async Task Events_are_read_for_the_trackers_asked_with_their_geofences_named()
    {
        var (client, server) = Client(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/reports/events" => (HttpStatusCode.OK, """
                [{"id":501,"type":"deviceOverspeed","eventTime":"2026-12-22T07:15:00.000+00:00","deviceId":11,"positionId":9001,"geofenceId":0,"maintenanceId":0,"attributes":{"speed":59.4,"speedLimit":43.2}},
                 {"id":502,"type":"alarm","eventTime":"2026-12-22T06:00:00.000+00:00","deviceId":11,"positionId":9000,"geofenceId":0,"attributes":{"alarm":"powerCut"}},
                 {"id":503,"type":"geofenceExit","eventTime":"2026-12-22T08:00:00.000+00:00","deviceId":12,"positionId":9002,"geofenceId":4,"attributes":{}}]
                """),
            "/api/geofences" => (HttpStatusCode.OK, """[{"id":4,"name":"Mill compound","area":"CIRCLE (9.0 38.7, 300)"}]"""),
            _ => (HttpStatusCode.NotFound, "{}"),
        });

        var events = await client.EventsAsync([11, 12], DateTimeOffset.Parse("2026-12-22T00:00:00+03:00", System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset.Parse("2026-12-22T23:59:59+03:00", System.Globalization.CultureInfo.InvariantCulture), Ct);
        Assert.Equal([502, 501, 503], events.Select(e => e.Id)); // oldest first
        var fast = events.Single(e => e.Id == 501);
        Assert.Equal((TrackerEventTypes.Overspeed, 110.0m, 80.0m), (fast.Type, fast.SpeedKmh, fast.LimitKmh)); // 59.4 and 43.2 knots
        Assert.Equal("powerCut", events.Single(e => e.Id == 502).Alarm);
        Assert.Equal("Mill compound", events.Single(e => e.Id == 503).Geofence);
        var query = server.Requests.Single(r => r.RequestUri!.AbsolutePath == "/api/reports/events").RequestUri!.Query;
        Assert.StartsWith("?deviceId=11&deviceId=12&type=deviceOverspeed&type=alarm&type=geofenceEnter&type=geofenceExit&from=", query, StringComparison.Ordinal);
        Assert.Empty(await client.EventsAsync([], DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow, Ct));
    }

    private static FuelEntry Fill(Vehicle v, DateOnly date, int km, decimal litres)
    {
        var entry = FuelEntry.Create(v, null, date, litres, litres * 110m, km, true, null, null, PaymentMethod.Cash, null, null, null);
        entry.AssignName($"FUE-{km}");
        return entry;
    }

    [Fact]
    public void Fuel_is_held_against_the_distance_the_tracker_counted_between_the_first_and_last_fill()
    {
        var v = Vehicle.Create(Guid.NewGuid(), new VehicleDetails("3-B11111 AA", "Isuzu", "FSR", 2018, VehicleKind.Truck, FuelType.Diesel, 200m, null, null, null, null, null, null, null), 0);
        var day = new DateOnly(2026, 12, 1);
        var fills = new[] { Fill(v, day, 100_000, 150m), Fill(v, day.AddDays(4), 100_600, 120m), Fill(v, day.AddDays(8), 101_200, 120m) };

        var agrees = FuelGpsCheck.Compare(fills, 1_180m); // 1,200 km by the readings, 1,180 by GPS
        Assert.Equal(("Ok", 1_200, 1.7m, 5m, 4.92m, 20.3m), (agrees.Finding, agrees.ReadingsKm, agrees.DifferencePercent, agrees.KmPerLitreByReadings, agrees.KmPerLitreByGps, agrees.LitresPer100KmByGps));
        Assert.Equal((3, 390m), (agrees.Fills, agrees.Litres));

        var differs = FuelGpsCheck.Compare(fills, 900m); // the readings claim a third more than the truck drove
        Assert.Equal(("ReadingsDiffer", 33.3m), (differs.Finding, differs.DifferencePercent));

        Assert.Equal("NoGps", FuelGpsCheck.Compare(fills, 40m).Finding);
        Assert.Equal("NoGps", FuelGpsCheck.Compare(fills, null).Finding);
        Assert.Equal("TooFewFills", FuelGpsCheck.Compare(fills.Take(1).ToList(), 1_000m).Finding);
    }

    [Fact]
    public async Task Drives_are_read_from_the_trips_report_in_km_and_kmh()
    {
        var (client, server) = Client(r => r.RequestUri!.AbsolutePath == "/api/reports/trips"
            ? (HttpStatusCode.OK, """
                [{"deviceId":11,"deviceName":"Truck","maxSpeed":59.4,"averageSpeed":30.1,"distance":42350.7,"spentFuel":0,"duration":3600000,
                  "startTime":"2026-12-20T18:05:00.000+00:00","startAddress":"Adama","startLat":8.54,"startLon":39.27,
                  "endTime":"2026-12-20T19:10:00.000+00:00","endAddress":"","endLat":8.98,"endLon":38.76,"driverUniqueId":null,"driverName":null}]
                """)
            : (HttpStatusCode.NotFound, "{}"));
        var drives = await client.DrivesAsync([11, 12], DateTimeOffset.Parse("2026-12-20T00:00:00+03:00", System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset.Parse("2026-12-21T00:00:00+03:00", System.Globalization.CultureInfo.InvariantCulture), Ct);
        var d = Assert.Single(drives);
        Assert.Equal((11L, 42.4m, 110.0m, "Adama", (string?)null, 8.98), (d.DeviceId, d.DistanceKm, d.MaxSpeedKmh, d.StartAddress, d.EndAddress, d.EndLatitude!.Value));
        Assert.StartsWith("?deviceId=11&deviceId=12&from=", server.Requests.Single().RequestUri!.Query, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.BadRequest, "Unique index or primary key violation: PUBLIC.IDX_DEVICES_UNIQUEID", "already has a tracker")]
    [InlineData(System.Net.HttpStatusCode.BadRequest, "ERROR: duplicate key value violates unique constraint", "already has a tracker")]
    [InlineData(System.Net.HttpStatusCode.BadRequest, "SecurityException: Manager access required\n at ...", "would not add")]
    [InlineData(System.Net.HttpStatusCode.Forbidden, "", "device limit")]
    [InlineData(System.Net.HttpStatusCode.BadRequest, "SecurityException: Account is readonly", "device limit")]
    public void Traccar_refusals_are_told_plainly(System.Net.HttpStatusCode status, string text, string expected) =>
        Assert.Contains(expected, Gebeta.Fleet.Infrastructure.Tracking.TraccarClient.RefusalText(status, text, "356307042441013"), StringComparison.Ordinal);

    [Theory]
    [InlineData(" 35630 70424 41013 ", "356307042441013")]
    [InlineData("TK-103-0042", "TK-103-0042")]
    [InlineData("", null)]
    [InlineData("3563/0704", null)]
    public void Tracker_identifiers_lose_the_spaces_from_labels(string typed, string? expected) =>
        Assert.Equal(expected, FleetTrackingHandler.TrackerIdentifier(typed));

    /// <summary>A Traccar for branding: its server settings, the files in its override folder, and the settings it was sent.</summary>
    private sealed class BrandServer(string settings, params string[] files) : HttpMessageHandler
    {
        public string? Saved { get; private set; }

        public HttpStatusCode SaveAnswer { get; init; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.TrimStart('/');
            if (path == "api/server" && request.Method == HttpMethod.Put)
            {
                Saved = await request.Content!.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(SaveAnswer) { Content = new StringContent(Saved, Encoding.UTF8, "application/json") };
            }

            return path == "api/server"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(settings, Encoding.UTF8, "application/json") }
                : files.Contains(path)
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = path.EndsWith(".css", StringComparison.Ordinal) ? new StringContent(".x{}", Encoding.UTF8, "text/css")
                            : path.EndsWith(".js", StringComparison.Ordinal) ? new StringContent("void 0;", Encoding.UTF8, "text/javascript")
                            : new StringContent("<svg/>", Encoding.UTF8, "image/svg+xml"),
                    }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>", Encoding.UTF8, "text/html") }; // the web app's fallback
        }
    }

    private static HttpClient BrandClient(BrandServer server) =>
#pragma warning disable CA2000 // the client owns the handler for the test's life
        new(server) { BaseAddress = new Uri("http://traccar:8082/") };
#pragma warning restore CA2000

    [Fact]
    public async Task The_GPS_server_is_branded_as_Gebeta_GPS_once()
    {
        var brand = new TraccarBrandOptions { GebetaUrl = "https://erp.abay.et" };
        string[] files = ["gebeta-gps-logo.svg", "gebeta-gps-logo-inverted.svg", "gebeta-gps.css", "gebeta-gps.js"];
        var server = new BrandServer("""{"id":1,"registration":false,"zoom":0,"latitude":0,"longitude":0,"attributes":{"timezone":"Africa/Addis_Ababa"}}""", files);
        using var http = BrandClient(server);
        Assert.True(await TraccarBranding.ApplyAsync(http, brand, Ct));

        var saved = System.Text.Json.Nodes.JsonNode.Parse(server.Saved!)!;
        var attributes = saved["attributes"]!;
        Assert.Equal(("Gebeta GPS", "#0070F2", "gebeta-gps-logo.svg", "gebeta-gps-logo-inverted.svg"),
            ((string)attributes["title"]!, (string)attributes["colorPrimary"]!, (string)attributes["logo"]!, (string)attributes["logoInverted"]!));
        Assert.Equal("Africa/Addis_Ababa", (string)attributes["timezone"]!); // what the administrator set stays
        var head = (string)attributes["customHead"]!;
        Assert.Matches("""^<link rel="stylesheet" href="gebeta-gps.css\?v=[0-9a-f]{10}"><script>window.gebetaGps=\{"name":"Gebeta GPS","home":"https://erp.abay.et/"\};</script>""", head);
        Assert.EndsWith("defer></script>", head, StringComparison.Ordinal);
        Assert.Equal((12, 9.0108), ((int)saved["zoom"]!, (double)saved["latitude"]!));
        Assert.False((bool)saved["registration"]!);

        // Run again on the branded settings: nothing to change, nothing sent.
        var again = new BrandServer(server.Saved!, files);
        using var http2 = BrandClient(again);
        Assert.False(await TraccarBranding.ApplyAsync(http2, brand, Ct));
        Assert.Null(again.Saved);
    }

    [Fact]
    public async Task Without_the_override_folder_the_server_keeps_its_logo_and_a_map_set_by_hand()
    {
        var server = new BrandServer("""{"id":1,"zoom":9,"latitude":7.05,"longitude":38.47,"attributes":{}}""");
        using var http = BrandClient(server);
        Assert.True(await TraccarBranding.ApplyAsync(http, new TraccarBrandOptions(), Ct));
        var saved = System.Text.Json.Nodes.JsonNode.Parse(server.Saved!)!;
        Assert.Null(saved["attributes"]!["logo"]);
        Assert.Null(saved["attributes"]!["customHead"]);
        Assert.Equal("Gebeta GPS", (string)saved["attributes"]!["title"]!);
        Assert.Equal((9, 7.05), ((int)saved["zoom"]!, (double)saved["latitude"]!)); // Hawassa, as the administrator chose
    }

    [Fact]
    public async Task Nothing_in_the_settings_can_break_out_of_the_pages_head()
    {
        var server = new BrandServer("""{"id":1,"zoom":5,"attributes":{}}""", "gebeta-gps.css", "gebeta-gps.js");
        using var http = BrandClient(server);
        await TraccarBranding.ApplyAsync(http, new TraccarBrandOptions { Title = "</script><script>alert(1)</script>", GebetaUrl = "javascript:alert(1)" }, Ct);
        var head = (string)System.Text.Json.Nodes.JsonNode.Parse(server.Saved!)!["attributes"]!["customHead"]!;
        Assert.Equal(3, head.Split("<script", StringSplitOptions.None).Length); // its own two script elements, nothing more
        Assert.Contains("\"home\":null", head, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_GPS_user_who_is_not_an_administrator_is_told_so()
    {
        var server = new BrandServer("""{"id":1,"zoom":0,"attributes":{}}""") { SaveAnswer = HttpStatusCode.BadRequest };
        using var http = BrandClient(server);
        var refused = await Assert.ThrowsAsync<TraccarBrandRefusedException>(() => TraccarBranding.ApplyAsync(http, new TraccarBrandOptions(), Ct));
        Assert.Contains("administrator", refused.Message, StringComparison.Ordinal);
    }
}
