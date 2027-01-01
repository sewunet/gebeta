using System.Globalization;
using System.Text.Json;

namespace Gebeta.Demo;

/// <summary>
/// The mill's fleet (docs/demo-data.md): the Isuzu truck of the asset register, the pickup bought after the old one was sold, the manager's Land Cruiser and
/// the staff minibus; four drivers; their papers (one insurance expiring in nine days, the minibus's bolo expired); four weeks of fuel paid in cash and on
/// TotalEnergies coupons; services; and trips: back, out now and waiting for approval. The same every time, apart from the dates, which follow the day it is
/// loaded. Without a GPS server the tracking stays switched off.
/// </summary>
internal static class DemoFleet
{
    private const decimal DieselPrice = 117.6m;
    private const decimal BenzinePrice = 121.4m;

    private static readonly (string Plate, string Make, string Model, int Year, string Kind, string Fuel, decimal Tank, string Department, string? Tag, int Km, decimal? Quota)[] Vehicles =
    [
        ("3-45678 AA", "Isuzu", "FSR", 2023, "Truck", "Diesel", 200m, "Sales", "AFC-V-002", 61_240, null),
        ("3-B55120 AA", "Toyota", "Hilux", 2024, "Pickup", "Diesel", 80m, "Mechanical maintenance", null, 18_905, 150m),
        ("3-A88214 AA", "Toyota", "Land Cruiser 79", 2021, "StationWagon", "Diesel", 130m, "Management", null, 97_410, 200m), // the general manager's allowance
        ("3-A40021 AA", "Bishoftu", "Minibus 27-seat", 2019, "Minibus", "Diesel", 100m, "Human resources", null, 143_660, null),
    ];

    private static readonly (string Name, string Phone, string Licence, string Grade, int ExpiresInDays)[] Drivers =
    [
        ("Getachew Tadesse", "+251 911 402 118", "AA-3-118402", "Dry cargo 2", 640),
        ("Mulugeta Haile", "+251 912 775 031", "AA-3-077503", "Automobile", 410),
        ("Biniyam Assefa", "+251 913 220 964", "AA-2-022096", "Public 1", 220),
        ("Yared Girma", "+251 914 551 207", "AA-3-055120", "Public 2", 12), // renews within the fortnight
    ];

    public static async Task<string> AddAsync(Api api, TextWriter log, DemoClock? clock)
    {
        var demo = (await api.Get("/api/core/companies")).EnumerateArray().FirstOrDefault(c => c.Str("abbreviation") == DemoScript.Abbreviation);
        return demo.ValueKind == JsonValueKind.Undefined
            ? throw new InvalidOperationException($"The demo company ({DemoScript.Abbreviation}) is not in this database; load it first, without --fleet.")
            : await LoadAsync(api, log, demo.Id(), clock);
    }

    public static async Task<string> LoadAsync(Api api, TextWriter log, Guid company, DemoClock? clock)
    {
        clock?.Now();
        if ((await api.Get($"/api/fleet/vehicles?companyId={company}")).EnumerateArray().Any(v => v.Str("plateNumber") == Vehicles[0].Plate))
        {
            throw new InvalidOperationException("The demo fleet is already in this database; nothing was changed.");
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        string D(int days) => today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        log.WriteLine("• Fleet: four vehicles and their papers, four drivers, four weeks of fuel and services, and trips back, out and waiting");

        var drivers = new List<Guid>();
        foreach (var d in Drivers)
        {
            var driver = await api.Post("/api/fleet/drivers", new
            {
                companyId = company, driver = new { name = d.Name, phone = d.Phone, licenceNumber = d.Licence, licenceGrade = d.Grade, licenceExpiresOn = D(d.ExpiresInDays) },
            });
            drivers.Add(driver.Id());
        }

        var vehicles = new List<Guid>();
        for (var i = 0; i < Vehicles.Length; i++)
        {
            var v = Vehicles[i];
            var vehicle = await api.Post("/api/fleet/vehicles", new
            {
                companyId = company, odometerKm = v.Km - 1_400,
                vehicle = new
                {
                    plateNumber = v.Plate, make = v.Make, model = v.Model, year = v.Year, kind = v.Kind, fuelType = v.Fuel, tankCapacityLitres = v.Tank,
                    libreNumber = $"LB-{v.Year}-{4100 + i * 37}", department = v.Department, assetNumber = v.Tag, defaultDriverId = drivers[i],
                    monthlyFuelLitres = v.Quota,
                },
            });
            vehicles.Add(vehicle.Id());
        }

        // Papers: the bolo (annual inspection) and the compulsory third-party insurance for each; comprehensive cover on the truck and the Land Cruiser.
        async Task Paper(int vehicle, string kind, string reference, string issuer, int expiresIn, decimal cost) =>
            await api.Post($"/api/fleet/vehicles/{vehicles[vehicle]}/documents", new
            {
                kind, reference, issuer, issuedOn = D(expiresIn - 365), expiresOn = D(expiresIn), cost,
            });
        string[] insurers = ["Nyala Insurance", "Awash Insurance", "Ethiopian Insurance Corporation", "Nile Insurance"];
        int[] boloIn = [150, 238, 61, -3]; // the minibus's inspection ran out three days ago
        int[] insuranceIn = [205, 9, 120, 290]; // the pickup's insurance renews in nine days
        for (var i = 0; i < vehicles.Count; i++)
        {
            await Paper(i, "AnnualInspection", $"BOLO-{today.Year}-{7781 + i}", "Addis Ababa Transport Bureau", boloIn[i], 1_350m);
            await Paper(i, "ThirdPartyInsurance", $"TP-{today.Year}-{2210 + i}", insurers[i], insuranceIn[i], 2_900m);
        }

        await Paper(0, "ComprehensiveInsurance", $"CMP-{today.Year}-0412", "Nyala Insurance", 205, 68_400m);
        await Paper(2, "ComprehensiveInsurance", $"CMP-{today.Year}-0977", "Awash Insurance", 120, 41_250m);
        await Paper(0, "OperatingLicence", $"FTA-{today.Year}-1180", "Federal Transport Authority", 330, 2_000m);

        // Fuel: four weeks of fills, rising readings, cash from the cash on hand or coupons on the station's account (its invoice books them with VAT).
        var fills = 0;
        (int Day, int Km, decimal Litres, bool Coupon)[][] plan =
        [
            [(-27, 60_120, 165m, true), (-20, 60_540, 150m, true), (-13, 60_980, 158m, true), (-6, 61_230, 92m, false)],
            [(-25, 17_760, 58m, false), (-15, 18_330, 61m, false), (-4, 18_890, 60m, false)],
            [(-26, 96_220, 110m, true), (-17, 96_790, 98m, true), (-8, 97_400, 104m, true)],
            [(-24, 142_520, 84m, true), (-16, 142_930, 80m, true), (-9, 143_310, 77m, true), (-2, 143_650, 76m, true)],
        ];
        foreach (var (vehicle, i) in vehicles.Select((v, i) => (v, i)))
        {
            foreach (var f in plan[i])
            {
                var fill = await api.Post("/api/fleet/fuel", new
                {
                    companyId = company, vehicleId = vehicle, driverId = drivers[i], date = D(f.Day), litres = f.Litres, amount = Math.Round(f.Litres * DieselPrice, 2),
                    time = $"{7 + (fills * 5 % 11):00}:{fills * 17 % 60:00}", // the time on the pump receipt, so the fuel check runs fill to fill
                    odometerKm = f.Km, fullTank = true, station = f.Coupon ? "TotalEnergies Kality" : "NOC Adama road", receiptNumber = f.Coupon ? $"CPN-{30_000 + fills}" : $"R-{8_800 + fills}",
                    payment = f.Coupon ? "OnAccount" : "Cash",
                });
                await api.Post($"/api/fleet/fuel/{fill.Id()}/submit");
                fills++;
            }
        }

        // A draft fill the clerk has not finished: the receipt is still to be found.
        await api.Post("/api/fleet/fuel", new
        {
            companyId = company, vehicleId = vehicles[1], driverId = drivers[1], date = D(0), litres = 20m, amount = Math.Round(20m * BenzinePrice, 2), odometerKm = 18_905,
            fullTank = false, station = "Libya Oil Bole", payment = "Cash", remark = "Jerrycan for the generator; receipt to follow",
        });

        // Services: the truck's 10,000 km service at the dealer on account, a puncture paid in cash, the minibus's brakes.
        async Task Service(int vehicle, int day, string kind, string garage, int km, string description, decimal parts, decimal labour, string payment, int? nextKm)
        {
            var record = await api.Post("/api/fleet/services", new
            {
                companyId = company, vehicleId = vehicles[vehicle], date = D(day), kind, garage, odometerKm = km, description, partsCost = parts, labourCost = labour, payment,
                receiptNumber = payment == "Cash" ? $"G-{1_200 + day * -1}" : $"MOE-INV-{5_400 - day}", nextServiceKm = nextKm,
            });
            await api.Post($"/api/fleet/services/{record.Id()}/submit");
        }

        await Service(0, -19, "Service", "Moenco Addis Ababa", 60_560, "60,000 km service: engine oil, filters, brake check", 14_800m, 3_500m, "OnAccount", 70_500);
        await Service(1, -11, "Tyres", "Kality tyre shop", 18_400, "Front left puncture repaired, wheel balanced", 300m, 150m, "Cash", null);
        await Service(3, -7, "Repair", "Company workshop", 143_330, "Rear brake shoes and drums", 9_600m, 0m, "Cash", 150_000);

        // Trips: two back with their readings, the truck out to Hawassa now, and a trip to Dire Dawa waiting for approval.
        async Task<Guid> Trip(int vehicle, int day, int? back, string destination, string purpose, string passengers)
        {
            var trip = await api.Post("/api/fleet/trips", new
            {
                companyId = company, vehicleId = vehicles[vehicle], driverId = drivers[vehicle], departure = D(day), expectedReturn = D(back ?? day + 1), purpose,
                origin = "Adama, the mill", destination, requestedBy = Vehicles[vehicle].Department, passengers,
            });
            return trip.Id();
        }

        var addis = await Trip(0, -12, -12, "Addis Ababa depot", "Flour and pasta to the depot", "200 bags flour, 120 cartons pasta");
        await api.Post($"/api/fleet/trips/{addis}/approve");
        await api.Post($"/api/fleet/trips/{addis}/complete", new { returnedOn = D(-12), odometerOut = 60_980, odometerIn = 61_186, remark = "Delivered; two cartons short, signed by the driver" });

        var bishoftu = await Trip(2, -5, -5, "Bishoftu", "Bank and the regional revenue office", "General manager, finance manager");
        await api.Post($"/api/fleet/trips/{bishoftu}/approve");
        await api.Post($"/api/fleet/trips/{bishoftu}/complete", new { returnedOn = D(-5), odometerOut = 97_400, odometerIn = 97_498, remark = (string?)null });

        var hawassa = await Trip(0, -1, 1, "Hawassa distributor", "Pasta to the southern distributor", "180 cartons pasta");
        await api.Post($"/api/fleet/trips/{hawassa}/approve");

        await Trip(2, 3, 6, "Dire Dawa", "Meet the eastern distributors", "Sales officer, general manager");

        // Incidents: the truck rear-ended at Mojo with its claim lodged; a speeding fine the minibus driver pays back; a windscreen settled and closed.
        async Task<Guid> Incident(object incident) => (await api.Post("/api/fleet/incidents", new { companyId = company, incident })).Id();
        await Incident(new
        {
            kind = "Accident", vehicleId = vehicles[0], driverId = drivers[0], occurredOn = D(-12), occurredAt = "16:40", place = "Mojo junction, Adama–Addis expressway",
            description = "Rear-ended by a minibus while slowing for the junction; tail lift and rear lights damaged", policeReference = "MJ-TP-2019-0481",
            thirdParty = "3-A51207 OR, minibus, insured with Nile Insurance", injuries = false, repairCost = 48_500m, insurer = "Nyala Insurance",
            claimNumber = "NY-MV-19-03317", claimStatus = "Lodged", claimedAmount = 48_500m,
        });
        await Incident(new
        {
            kind = "TrafficFine", vehicleId = vehicles[3], driverId = drivers[3], occurredOn = D(-9), occurredAt = "07:55", place = "Adama, Franko area",
            description = "Overtaking on a solid line with staff on board", policeReference = "AD-PN-77120", fineAmount = 1_000m, claimStatus = "None", recoverFromDriver = 1_000m,
            remark = "To deduct from Yared's Tahsas pay",
        });
        var windscreen = await Incident(new
        {
            kind = "Damage", vehicleId = vehicles[2], driverId = drivers[2], occurredOn = D(-40), place = "Bishoftu road", description = "Windscreen cracked by a stone from a truck",
            repairCost = 14_200m, insurer = "Awash Insurance", claimNumber = "AW-GL-19-1182", claimStatus = "Settled", claimedAmount = 14_200m, settledAmount = 12_700m,
            remark = "1,500 birr excess paid by the company",
        });
        await api.Post($"/api/fleet/incidents/{windscreen}/close", new { on = D(-25) });

        return $"Fleet: {Vehicles.Length} vehicles, {Drivers.Length} drivers, {fills} fuel fills, 3 services, 4 trips (one out, one waiting) and 3 incidents.";
    }
}
