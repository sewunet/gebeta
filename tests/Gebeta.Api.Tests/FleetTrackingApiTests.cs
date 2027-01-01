using System.Net;
using System.Net.Http.Json;
using Gebeta.Fleet.Application;
using Gebeta.Application;
using Gebeta.Fleet.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>
/// GPS tracking through Traccar (here a fake server): trackers fitted to vehicles one at a time, each company seeing only its own vehicles on the map,
/// the tracker's kilometres taken as a reading, and a trip's distance and route.
/// </summary>
public class FleetTrackingApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static FakeVehicleTracking Gps => FakeVehicleTracking.Instance;

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<VehicleDto> VehicleAsync(HttpClient admin, Guid companyId, string plate, int km) =>
        await OkAsync<VehicleDto>(await admin.PostAsJsonAsync(U("/api/fleet/vehicles"), new
        {
            companyId, odometerKm = km, vehicle = new { plateNumber = plate, make = "Isuzu", model = "FSR", kind = "Truck", fuelType = "Diesel", tankCapacityLitres = 200m },
        }, Ct));

    [Fact]
    public async Task Trackers_positions_readings_and_trip_routes_come_from_the_GPS_server()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var a = await admin.NewCompanyAsync("Tracked Transport PLC", Ct);
        var b = await admin.NewCompanyAsync("Sister Logistics PLC", Ct);
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime.AddHours(3));
        foreach (var id in new long[] { 7001, 7002, 7003 })
        {
            Gps.Devices[id] = new TrackerDevice(id, $"Tracker {id}", $"86543210000{id}", "online", now, false);
        }

        var status = await OkAsync<TrackingStatusDto>(await admin.GetAsync(U("/api/fleet/tracking/status"), Ct));
        Assert.Equal((true, "https://gps.example.et"), (status.Configured, status.WebUrl));

        var truck = await VehicleAsync(admin, a.Id, "3-B70001 AA", 120_000);
        var sister = await VehicleAsync(admin, b.Id, "3-B70002 AA", 80_000);

        // Fitting trackers: one vehicle each; a tracker the server does not have is refused.
        Task<HttpResponseMessage> Fit(Guid vehicleId, long? deviceId) => admin.PutAsJsonAsync(U($"/api/fleet/vehicles/{vehicleId}/tracker"), new { deviceId }, Ct);
        truck = await OkAsync<VehicleDto>(await Fit(truck.Id, 7001));
        Assert.Equal(7001, truck.TrackerDeviceId);
        Assert.Equal(HttpStatusCode.Conflict, (await Fit(sister.Id, 7001)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Fit(sister.Id, 999_999)).StatusCode);
        await OkAsync<VehicleDto>(await Fit(sister.Id, 7002));

        var devices = await OkAsync<List<TrackerDeviceDto>>(await admin.GetAsync(U($"/api/fleet/tracking/devices?companyId={a.Id}"), Ct));
        var mine = devices.Single(d => d.Id == 7001);
        var theirs = devices.Single(d => d.Id == 7002);
        Assert.Equal((truck.Id, "3-B70001 AA", false), (mine.VehicleId, mine.VehiclePlate, mine.Taken));
        Assert.Equal(((Guid?)null, (string?)null, true), (theirs.VehicleId, theirs.VehiclePlate, theirs.Taken)); // another company's: taken, not named
        Assert.False(devices.Single(d => d.Id == 7003).Taken);

        // The map: each company sees its own vehicles only.
        Gps.Positions[7001] = new TrackerPosition(7001, now.AddMinutes(-1), 9.0108, 38.7613, 62.5m, 180, "Bole Road, Addis Ababa", true, true, null, 120_400.4m);
        Gps.Positions[7002] = new TrackerPosition(7002, now.AddMinutes(-2), 8.5410, 39.2700, 0m, 0, "Adama", false, false, null, 80_100m);
        var positions = await OkAsync<List<VehiclePositionDto>>(await admin.GetAsync(U($"/api/fleet/tracking/positions?companyId={a.Id}"), Ct));
        var here = Assert.Single(positions);
        Assert.Equal((truck.Id, 9.0108, 38.7613, 62.5m, true, "Bole Road, Addis Ababa", 120_400, "online"),
            (here.VehicleId, here.Latitude, here.Longitude, here.SpeedKmh, here.Ignition, here.Address, here.GpsKm, here.Status));

        // The tracker's kilometres as the reading; never below the one recorded.
        truck = await OkAsync<VehicleDto>(await admin.PostAsync(U($"/api/fleet/vehicles/{truck.Id}/gps-reading"), null, Ct));
        Assert.Equal(120_400, truck.OdometerKm);
        Gps.Positions[7001] = Gps.Positions[7001] with { TotalDistanceKm = 900m };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/fleet/vehicles/{truck.Id}/gps-reading"), null, Ct)).StatusCode);

        // A trip's distance, readings and route, from its departure day until now while it is out.
        var driver = await OkAsync<DriverDto>(await admin.PostAsJsonAsync(U("/api/fleet/drivers"), new
        {
            companyId = a.Id, driver = new { name = "Kebede Alemu", licenceNumber = "AA-700100", licenceGrade = "Dry cargo 2", licenceExpiresOn = Iso(today.AddYears(2)) },
        }, Ct));
        var trip = await OkAsync<TripDto>(await admin.PostAsJsonAsync(U("/api/fleet/trips"), new
        {
            companyId = a.Id, vehicleId = truck.Id, driverId = driver.Id, departure = Iso(today), purpose = "Cement to Adama", origin = "Addis Ababa", destination = "Adama",
        }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(U($"/api/fleet/trips/{trip.Id}/gps"), Ct)).StatusCode); // not approved yet
        await OkAsync<TripDto>(await admin.PostAsync(U($"/api/fleet/trips/{trip.Id}/approve"), null, Ct));

        Gps.Summaries[7001] = new TrackerSummary(98.8m, 92.6m, 55.0m, 120_400m, 120_498.8m, 2.5m);
        Gps.Routes[7001] = Enumerable.Range(0, 5000)
            .Select(i => new TrackerPosition(7001, now.AddHours(-2).AddSeconds(i), 9.0 - i * 0.0001, 38.76 + i * 0.0001, 60m, 120, null, true, true, null, null)).ToList();
        var gps = await OkAsync<TripGpsDto>(await admin.GetAsync(U($"/api/fleet/trips/{trip.Id}/gps"), Ct));
        Assert.Equal((98.8m, 92.6m, 120_400, 120_499), (gps.DistanceKm, gps.MaxSpeedKmh, gps.StartKm, gps.EndKm));
        Assert.Equal(FleetTrackingHandler.MaxRoutePoints, gps.Route.Count);
        Assert.True(gps.To <= DateTimeOffset.UtcNow);

        positions = await OkAsync<List<VehiclePositionDto>>(await admin.GetAsync(U($"/api/fleet/tracking/positions?companyId={a.Id}"), Ct));
        Assert.Equal(trip.Id, positions.Single().OnTripId);

        Gps.Down[7001] = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await admin.GetAsync(U($"/api/fleet/trips/{trip.Id}/gps"), Ct)).StatusCode);
        Gps.Down.TryRemove(7001, out _);

        // Taking the tracker off frees it for another vehicle; someone without the right sees no map.
        truck = await OkAsync<VehicleDto>(await Fit(truck.Id, null));
        Assert.Null(truck.TrackerDeviceId);
        Assert.Empty(await OkAsync<List<VehiclePositionDto>>(await admin.GetAsync(U($"/api/fleet/tracking/positions?companyId={a.Id}"), Ct)));

        using var stranger = factory.ClientFor("fleet.gps.stranger");
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync(U($"/api/fleet/tracking/positions?companyId={a.Id}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_new_tracker_is_added_to_the_GPS_server_and_fitted_in_one_step()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("New Tracker Haulage PLC", Ct);
        var truck = await VehicleAsync(admin, company.Id, "3-71001 AA", 40_000);
        var second = await VehicleAsync(admin, company.Id, "3-71002 AA", 12_000);
        Task<HttpResponseMessage> Add(Guid vehicleId, string uniqueId, string? phone = null) =>
            admin.PostAsJsonAsync(U($"/api/fleet/vehicles/{vehicleId}/tracker"), new { uniqueId, phone, model = "Teltonika FMB920" }, Ct);

        // The IMEI as printed on the label, with its spaces: the tracker is added to Traccar under the vehicle's plate, with a truck's icon, and fitted.
        var imei = $"35{Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999)}";
        var spaced = $"{imei[..5]} {imei[5..10]} {imei[10..]}";
        var fitted = await OkAsync<VehicleDto>(await Add(truck.Id, spaced, "+251 911 234 567"));
        var deviceId = Assert.IsType<long>(fitted.TrackerDeviceId);
        var sent = Gps.Created[deviceId];
        Assert.Equal((imei, "3-71001 AA Isuzu FSR", "truck", "+251 911 234 567", "Teltonika FMB920"), (sent.UniqueId, sent.Name, sent.Category, sent.Phone, sent.Model));

        // Adding the same tracker to another vehicle is refused while the truck has it; one already on the server but free is fitted, not added twice.
        Assert.Equal(HttpStatusCode.Conflict, (await Add(second.Id, imei)).StatusCode);
        var onServer = new TrackerDevice(Random.Shared.NextInt64(500_000, 900_000), "Spare FMB920", $"86{Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999)}", "offline", null, false);
        Gps.Devices[onServer.Id] = onServer;
        Assert.Equal(onServer.Id, (await OkAsync<VehicleDto>(await Add(second.Id, onServer.UniqueId))).TrackerDeviceId);
        Assert.False(Gps.Created.ContainsKey(onServer.Id));

        Assert.Equal(HttpStatusCode.BadRequest, (await Add(second.Id, "not an imei!")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(second.Id, "")).StatusCode);
    }

    [Fact]
    public async Task Events_fuel_against_GPS_and_alerts_read_the_trackers()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var a = await admin.NewCompanyAsync("Checked Haulage PLC", Ct);
        var other = await admin.NewCompanyAsync("Other Haulage PLC", Ct);
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime.AddHours(3));
        Gps.Devices[7101] = new TrackerDevice(7101, "Truck", "7101", "online", now.AddMinutes(-3), false);
        Gps.Devices[7102] = new TrackerDevice(7102, "Pickup", "7102", "offline", now.AddDays(-3), false);
        Gps.Devices[7103] = new TrackerDevice(7103, "Other", "7103", "online", now, false);

        var truck = await VehicleAsync(admin, a.Id, "3-B71010 AA", 100_000);
        var pickup = await VehicleAsync(admin, a.Id, "3-B71020 AA", 40_000);
        var stranger = await VehicleAsync(admin, other.Id, "3-B71030 AA", 10_000);
        foreach (var (v, d) in new[] { (truck, 7101L), (pickup, 7102L), (stranger, 7103L) })
        {
            await OkAsync<VehicleDto>(await admin.PutAsJsonAsync(U($"/api/fleet/vehicles/{v.Id}/tracker"), new { deviceId = d }, Ct));
        }

        // Fills whose readings claim 1,200 km while the tracker counted 900.
        foreach (var (days, km, litres) in new[] { (-8, 100_000, 150m), (-4, 100_600, 120m), (-1, 101_200, 120m) })
        {
            var fill = await OkAsync<FuelEntryDto>(await admin.PostAsJsonAsync(U("/api/fleet/fuel"), new
            {
                companyId = a.Id, vehicleId = truck.Id, date = Iso(today.AddDays(days)), litres, amount = litres * 112m, odometerKm = km, fullTank = true, payment = "OnAccount",
            }, Ct));
            await OkAsync<FuelEntryDto>(await admin.PostAsync(U($"/api/fleet/fuel/{fill.Id}/submit"), null, Ct));
        }

        Gps.Summaries[7101] = new TrackerSummary(900m, 85m, 50m, null, null, null);
        var check = await OkAsync<List<FuelGpsRowDto>>(await admin.GetAsync(U($"/api/fleet/tracking/fuel-check?companyId={a.Id}&from={Iso(today.AddDays(-30))}&to={Iso(today)}"), Ct));
        var row = check[0];
        Assert.Equal((truck.Id, "ReadingsDiffer", 1_200, 900m, 33.3m, 26.7m), (row.VehicleId, row.Finding, row.ReadingsKm, row.GpsKm, row.DifferencePercent, row.LitresPer100KmByGps));
        Assert.Equal("TooFewFills", check.Single(r => r.VehicleId == pickup.Id).Finding);
        Assert.DoesNotContain(check, r => r.VehicleId == stranger.Id);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.GetAsync(U($"/api/fleet/tracking/fuel-check?companyId={a.Id}&from={Iso(today.AddDays(-200))}&to={Iso(today)}"), Ct)).StatusCode);

        // Events: overspeed and an alarm on the truck, a geofence on the pickup, one on another company's vehicle that is not shown.
        Gps.Events[7101] =
        [
            new TrackerEvent(910_001, 7101, "deviceOverspeed", now.AddHours(-2), 112m, 80m, null, null),
            new TrackerEvent(910_002, 7101, "alarm", now.AddHours(-1), null, null, "powerCut", null),
        ];
        Gps.Events[7102] = [new TrackerEvent(910_003, 7102, "geofenceExit", now.AddHours(-30), null, null, null, "Mill compound")];
        Gps.Events[7103] = [new TrackerEvent(910_004, 7103, "deviceOverspeed", now.AddHours(-1), 130m, 80m, null, null)];
        var events = await OkAsync<List<VehicleEventDto>>(await admin.GetAsync(U($"/api/fleet/tracking/events?companyId={a.Id}&from={Iso(today.AddDays(-2))}&to={Iso(today)}"), Ct));
        Assert.Equal([910_002L, 910_001L, 910_003L], events.Select(e => e.Id)); // newest first, this company's only
        Assert.Equal(("3-B71010 AA", 112m, 80m), (events[1].PlateNumber, events[1].SpeedKmh, events[1].LimitKmh));
        Assert.Equal("Mill compound", events[2].Geofence);

        // The morning alert run: overspeed and alarms of the last 24 hours (the power cut critical), and the pickup's tracker quiet for three days.
        await using var scope = factory.Services.CreateAsyncScope();
        var conditions = scope.ServiceProvider.GetServices<IAlertCondition>().ToDictionary(c => c.Id);
        var gpsItems = await conditions["fleet.gps-events"].EvaluateAsync(new AlertContext(a.Id, 24, today), Ct);
        Assert.Equal(["gps-event:910002", "gps-event:910001"], gpsItems.Select(i => i.Key));
        Assert.Equal(NotificationSeverity.Critical, gpsItems[0].Severity);
        Assert.Contains("112 km/h where the limit is 80", gpsItems[1].Title, StringComparison.Ordinal);
        var silent = await conditions["fleet.tracker-silent"].EvaluateAsync(new AlertContext(a.Id, 24, today), Ct);
        Assert.Equal((pickup.Id, "Vehicle"), (Assert.Single(silent).LinkId, silent[0].LinkKind));
        Assert.Empty(await conditions["fleet.tracker-silent"].EvaluateAsync(new AlertContext(a.Id, 96, today), Ct));

        Gps.Down[7101] = true;
        var down = await conditions["fleet.gps-events"].EvaluateAsync(new AlertContext(a.Id, 24, today), Ct);
        Assert.StartsWith("gps-unreachable:", Assert.Single(down).Key, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await admin.GetAsync(U($"/api/fleet/tracking/events?companyId={a.Id}&from={Iso(today)}&to={Iso(today)}"), Ct)).StatusCode);
        Gps.Down.TryRemove(7101, out _);
    }

    [Fact]
    public async Task Use_outside_trips_driver_scores_incidents_and_the_fuel_quota()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var c = await admin.NewCompanyAsync("Watched Fleet PLC", Ct);
        DateTimeOffset At(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(3)); // Mon 30 Nov – Sun 6 Dec, Addis time
        var now = DateTimeOffset.UtcNow;
        Gps.Devices[7201] = new TrackerDevice(7201, "Truck", "7201", "online", now, false);
        Gps.Devices[7202] = new TrackerDevice(7202, "Pickup", "7202", "online", now, false);

        async Task<DriverDto> Driver(string name, string licence) => await OkAsync<DriverDto>(await admin.PostAsJsonAsync(U("/api/fleet/drivers"), new
        {
            companyId = c.Id, driver = new { name, licenceNumber = licence, licenceExpiresOn = "2030-01-01" },
        }, Ct));
        var usual = await Driver("Getachew Tadesse", "AA-3-118402");
        var relief = await Driver("Mulugeta Haile", "AA-3-077503");
        var truck = await OkAsync<VehicleDto>(await admin.PostAsJsonAsync(U("/api/fleet/vehicles"), new
        {
            companyId = c.Id, odometerKm = 1_000,
            vehicle = new { plateNumber = "3-B72010 AA", make = "Isuzu", model = "FSR", kind = "Truck", fuelType = "Diesel", tankCapacityLitres = 200m, defaultDriverId = usual.Id, monthlyFuelLitres = 250m },
        }, Ct));
        Assert.Equal(250m, truck.MonthlyFuelLitres);
        var pickup = await VehicleAsync(admin, c.Id, "3-B72020 AA", 5_000);
        await OkAsync<VehicleDto>(await admin.PutAsJsonAsync(U($"/api/fleet/vehicles/{truck.Id}/tracker"), new { deviceId = 7201L }, Ct));
        await OkAsync<VehicleDto>(await admin.PutAsJsonAsync(U($"/api/fleet/vehicles/{pickup.Id}/tracker"), new { deviceId = 7202L }, Ct));

        // The relief driver takes the truck to Addis on Tuesday and Wednesday, approved; it comes back at 1,400 km.
        var trip = await OkAsync<TripDto>(await admin.PostAsJsonAsync(U("/api/fleet/trips"), new
        {
            companyId = c.Id, vehicleId = truck.Id, driverId = relief.Id, departure = "2026-12-01", expectedReturn = "2026-12-02", purpose = "Flour to the depot", destination = "Addis Ababa",
        }, Ct));
        await OkAsync<TripDto>(await admin.PostAsync(U($"/api/fleet/trips/{trip.Id}/approve"), null, Ct));
        await OkAsync<TripDto>(await admin.PostAsJsonAsync(U($"/api/fleet/trips/{trip.Id}/complete"), new { returnedOn = "2026-12-02", odometerOut = 1_000, odometerIn = 1_400 }, Ct));

        TrackerDrive Drive(long device, DateTimeOffset start, int minutes, decimal km) => new(device, start, start.AddMinutes(minutes), km, 70m, "Adama", "Mojo", 8.54, 39.27, 8.6, 39.1);
        Gps.Drives[7201] =
        [
            Drive(7201, At(1, 10), 60, 40m),   // on the approved trip
            Drive(7201, At(1, 22), 60, 30m),   // late, but on the trip's day
            Drive(7201, At(3, 21), 90, 55m),   // Thursday night, no trip
            Drive(7201, At(3, 21, 30), 5, 1m), // moved in the compound: too short to show
            Drive(7201, At(5, 10), 60, 20m),   // Saturday, a working day for now
            Drive(7201, At(6, 9), 60, 25m),    // Sunday
        ];
        Gps.Drives[7202] = [Drive(7202, At(2, 10), 60, 30m)]; // a weekday in working hours
        var period = "from=2026-11-30&to=2026-12-06";
        var outside = await OkAsync<List<OutsideUseDto>>(await admin.GetAsync(U($"/api/fleet/tracking/outside-use?companyId={c.Id}&{period}"), Ct));
        Assert.Equal([("Sunday", 25m), ("Night", 55m)], outside.Select(o => (o.Reason, o.DistanceKm)));
        Assert.All(outside, o => Assert.Equal(("3-B72010 AA", "Getachew Tadesse"), (o.PlateNumber, o.DefaultDriverName)));

        // The company does not work on Saturdays and only drives from 07:00.
        var settings = await OkAsync<FleetSettingsDto>(await admin.PutAsJsonAsync(U("/api/fleet/settings"), new
        {
            companyId = c.Id, workStart = "07:00", workEnd = "19:00", saturdayWorking = false, minimumKm = 2m,
        }, Ct));
        Assert.Equal((new TimeOnly(7, 0), false), (settings.WorkStart, settings.SaturdayWorking));
        Assert.False((await OkAsync<FleetSettingsDto>(await admin.GetAsync(U($"/api/fleet/settings?companyId={c.Id}"), Ct))).SaturdayWorking);
        outside = await OkAsync<List<OutsideUseDto>>(await admin.GetAsync(U($"/api/fleet/tracking/outside-use?companyId={c.Id}&{period}"), Ct));
        Assert.Equal(["Sunday", "Saturday", "Night"], outside.Select(o => o.Reason));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U("/api/fleet/settings"), new
        {
            companyId = c.Id, workStart = "19:00", workEnd = "07:00", saturdayWorking = true, minimumKm = 2m,
        }, Ct)).StatusCode);

        // Incidents: a fine the usual driver pays back, and an accident on the trip whose claim is lodged.
        var fine = await OkAsync<IncidentDto>(await admin.PostAsJsonAsync(U("/api/fleet/incidents"), new
        {
            companyId = c.Id, incident = new { kind = "TrafficFine", vehicleId = truck.Id, driverId = usual.Id, occurredOn = "2026-12-03", occurredAt = "21:40", place = "Adama ring road",
                description = "Speeding, 82 km/h in a 60 zone", policeReference = "TP-0091", fineAmount = 1_000m, recoverFromDriver = 1_000m, claimStatus = "None" },
        }, Ct));
        Assert.Equal((0m, false), (fine.NetCost, fine.IsClosed));
        Assert.StartsWith("INC-", fine.Number, StringComparison.Ordinal);
        var accident = await OkAsync<IncidentDto>(await admin.PostAsJsonAsync(U("/api/fleet/incidents"), new
        {
            companyId = c.Id, incident = new { kind = "Accident", vehicleId = truck.Id, driverId = relief.Id, occurredOn = "2026-12-01", description = "Side mirror and door hit at Mojo",
                policeReference = "AR-MJ-551", repairCost = 18_000m, insurer = "Nyala Insurance", claimNumber = "NY-CL-7781", claimStatus = "Lodged", claimedAmount = 18_000m },
        }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/fleet/incidents/{accident.Id}/close"), new { }, Ct)).StatusCode); // the claim is pending
        accident = await OkAsync<IncidentDto>(await admin.PutAsJsonAsync(U($"/api/fleet/incidents/{accident.Id}"), new
        {
            kind = "Accident", vehicleId = truck.Id, driverId = relief.Id, occurredOn = "2026-12-01", description = "Side mirror and door hit at Mojo", policeReference = "AR-MJ-551",
            repairCost = 18_000m, insurer = "Nyala Insurance", claimNumber = "NY-CL-7781", claimStatus = "Settled", claimedAmount = 18_000m, settledAmount = 15_000m,
        }, Ct));
        Assert.Equal(3_000m, accident.NetCost);
        accident = await OkAsync<IncidentDto>(await admin.PostAsJsonAsync(U($"/api/fleet/incidents/{accident.Id}/close"), new { on = "2026-12-20" }, Ct));
        Assert.Equal((true, new DateOnly(2026, 12, 20)), (accident.IsClosed, accident.ClosedOn));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync(U($"/api/fleet/incidents/{accident.Id}"), Ct)).StatusCode); // closed: reopen first
        var open = await OkAsync<List<IncidentDto>>(await admin.GetAsync(U($"/api/fleet/incidents?companyId={c.Id}&open=true"), Ct));
        Assert.Equal([fine.Id], open.Select(i => i.Id));
        Assert.Equal(2, (await OkAsync<List<IncidentDto>>(await admin.GetAsync(U($"/api/fleet/incidents?companyId={c.Id}&vehicleId={truck.Id}"), Ct))).Count);

        // Scores: the overspeed on the trip is the relief driver's; the harsh braking off any trip is the usual driver's.
        Gps.Events[7201] =
        [
            new TrackerEvent(920_001, 7201, "deviceOverspeed", At(1, 11), 104m, 80m, null, null),
            new TrackerEvent(920_002, 7201, "alarm", At(3, 21, 45), null, null, "hardBraking", null),
        ];
        var scores = await OkAsync<List<DriverScoreDto>>(await admin.GetAsync(U($"/api/fleet/driver-scores?companyId={c.Id}&{period}"), Ct));
        var r = scores.Single(s => s.DriverId == relief.Id);
        Assert.Equal((1, 400, 1, 104m, 0, 2.5m, 75m, 1, 0), (r.Trips, r.TripKm, r.Overspeed, r.TopSpeedKmh, r.HarshDriving, r.EventsPer1000Km, r.Score, r.Incidents, r.Fines));
        var u = scores.Single(s => s.DriverId == usual.Id);
        Assert.Equal((0, 1, 3, (decimal?)null, 1), (u.TripKm, u.HarshDriving, u.OutsideUse, u.Score, u.Fines));

        // Fuel: two fills in Hidar with the times on the receipts, 300 litres against a 250-litre quota.
        foreach (var (date, time, kmReading) in new[] { ("2026-12-01", "08:05", 1_000), ("2026-12-03", "18:20", 1_520) })
        {
            var fill = await OkAsync<FuelEntryDto>(await admin.PostAsJsonAsync(U("/api/fleet/fuel"), new
            {
                companyId = c.Id, vehicleId = truck.Id, date, time, litres = 150m, amount = 17_640m, odometerKm = kmReading, fullTank = true, payment = "OnAccount",
            }, Ct));
            Assert.Equal(TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture), fill.Time);
            await OkAsync<FuelEntryDto>(await admin.PostAsync(U($"/api/fleet/fuel/{fill.Id}/submit"), null, Ct));
        }

        Gps.Summaries[7201] = new TrackerSummary(510m, 90m, 50m, null, null, null);
        var check = await OkAsync<List<FuelGpsRowDto>>(await admin.GetAsync(U($"/api/fleet/tracking/fuel-check?companyId={c.Id}&{period}"), Ct));
        Assert.Equal(("Ok", true), (check.Single(x => x.VehicleId == truck.Id).Finding, check.Single(x => x.VehicleId == truck.Id).ExactTimes));
        var quota = await OkAsync<FuelQuotaReportDto>(await admin.GetAsync(U($"/api/fleet/fuel-quota?companyId={c.Id}&on=2026-12-01"), Ct));
        Assert.Equal(("Hidar 2019", new DateOnly(2026, 11, 10), new DateOnly(2026, 12, 9)), (quota.Month, quota.From, quota.To));
        var row = quota.Rows[0];
        Assert.Equal((truck.Id, 250m, 300m, -50m, 120m, true, 2), (row.VehicleId, row.QuotaLitres, row.Litres, row.LeftLitres, row.PercentUsed, row.Over, row.Fills));
        Assert.DoesNotContain(quota.Rows, x => x.VehicleId == pickup.Id); // no quota and no fuel

        // The morning alert: drives outside work over the last day.
        var lateLastNight = new DateTimeOffset(now.ToOffset(TimeSpan.FromHours(3)).Date.AddDays(-1).AddHours(23), TimeSpan.FromHours(3)); // always within the last 48 hours
        Gps.Drives[7202] = [Drive(7202, lateLastNight, 30, 18m)];
        await using var scope = factory.Services.CreateAsyncScope();
        var condition = scope.ServiceProvider.GetServices<IAlertCondition>().Single(x => x.Id == "fleet.outside-use");
        var items = await condition.EvaluateAsync(new AlertContext(c.Id, 48, DateOnly.FromDateTime(now.UtcDateTime)), Ct);
        Assert.Contains(items, i => i.LinkId == pickup.Id && i.Title.Contains("18 km", StringComparison.Ordinal));
    }
}
