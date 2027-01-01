using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Infrastructure.Persistence;
using Gebeta.Messaging;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>
/// The fleet: a pickup with its papers and a driver, fuel paid in cash posted to the ledger and fuel on coupons not, readings that must rise, a service
/// that plans the next one, trips approved one at a time and completed with their readings, what is due, and what the vehicle cost per kilometre.
/// </summary>
public class FleetApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands the company's pending fleet journals to Accounting, as RabbitMQ would.</summary>
    private async Task DeliverJournalsAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var unitOfWork = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
            if (message.ClrType.Contains(nameof(FleetJournalRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<FleetJournalRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<FleetJournalRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(FleetJournalCancelled), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<FleetJournalCancelled>(message.Payload, MessagingModel.Json)!;
                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<FleetJournalCancelledConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else
            {
                continue;
            }

            message.ProcessedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(Ct);
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Fuel_services_and_trips_keep_the_vehicle_and_the_ledger_right()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Fleet Transport PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)); // Addis Ababa

        var driver = await OkAsync<DriverDto>(await admin.PostAsJsonAsync(U("/api/fleet/drivers"), new
        {
            companyId = id, driver = new { name = "Abebe Kebede", phone = "0911223344", licenceNumber = "aa-778899", licenceGrade = "Public 1", licenceExpiresOn = Iso(today.AddDays(5)) },
        }, Ct));
        Assert.Equal(("AA-778899", 5), (driver.LicenceNumber, driver.DaysLeft));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/fleet/drivers"), new
        {
            companyId = id, driver = new { name = "Someone else", licenceNumber = "AA-778899", licenceExpiresOn = Iso(today.AddYears(1)) },
        }, Ct)).StatusCode);

        var vehicleBody = new
        {
            plateNumber = "3 - a12345  aa", make = "Toyota", model = "Hilux", year = 2019, kind = "Pickup", fuelType = "Diesel", tankCapacityLitres = 80m,
            libreNumber = "LB-55501", defaultDriverId = driver.Id,
        };
        var hilux = await OkAsync<VehicleDto>(await admin.PostAsJsonAsync(U("/api/fleet/vehicles"), new { companyId = id, vehicle = vehicleBody, odometerKm = 50_000 }, Ct));
        Assert.Equal(("3-A12345 AA", 50_000, "Abebe Kebede"), (hilux.PlateNumber, hilux.OdometerKm, hilux.DefaultDriverName));
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync(U("/api/fleet/vehicles"), new { companyId = id, vehicle = vehicleBody with { plateNumber = "3-A12345 AA" }, odometerKm = 0 }, Ct)).StatusCode);

        // Papers: last year's insurance renewed; the current one expires in ten days, the inspection in seven months.
        async Task<VehicleDto> Paper(string kind, DateOnly expires, string reference) =>
            await OkAsync<VehicleDto>(await admin.PostAsJsonAsync(U($"/api/fleet/vehicles/{hilux.Id}/documents"),
                new { kind, reference, issuer = "Nyala Insurance", expiresOn = Iso(expires) }, Ct));
        await Paper("ThirdPartyInsurance", today.AddDays(-355), "TP-2025-001");
        await Paper("ThirdPartyInsurance", today.AddDays(10), "TP-2026-001");
        hilux = await Paper("AnnualInspection", today.AddDays(210), "BOLO-2026-7781");
        Assert.Equal([false, true], hilux.Documents.Where(d => d.Kind == "ThirdPartyInsurance").OrderBy(d => d.ExpiresOn).Select(d => d.Current));

        // Fuel: a cash fill, a fill on coupons from the station's account, and a reading that goes back.
        Task<HttpResponseMessage> Fuel(DateOnly date, decimal litres, decimal amount, int km, string payment = "Cash") =>
            admin.PostAsJsonAsync(U("/api/fleet/fuel"), new
            {
                companyId = id, vehicleId = hilux.Id, driverId = driver.Id, date = Iso(date), litres, amount, odometerKm = km, fullTank = true, station = "TotalEnergies Bole",
                receiptNumber = "R-1", payment,
            }, Ct);
        async Task<FuelEntryDto> Submit(FuelEntryDto f) => await OkAsync<FuelEntryDto>(await admin.PostAsync(U($"/api/fleet/fuel/{f.Id}/submit"), null, Ct));

        var first = await Submit(await OkAsync<FuelEntryDto>(await Fuel(today.AddDays(-20), 60m, 6_600m, 50_100)));
        Assert.Equal((110m, "Submitted"), (first.PricePerLitre, first.Status));
        Assert.Equal(HttpStatusCode.BadRequest, (await Fuel(today.AddDays(-19), 90m, 9_900m, 50_200)).StatusCode); // more than the 80 litre tank

        var draft = await OkAsync<FuelEntryDto>(await Fuel(today.AddDays(-10), 45m, 4_950m, 50_000));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/fleet/fuel/{draft.Id}/submit"), null, Ct)).StatusCode); // below the earlier 50,100
        var fixedDraft = await OkAsync<FuelEntryDto>(await admin.PutAsJsonAsync(U($"/api/fleet/fuel/{draft.Id}"), new
        {
            companyId = id, vehicleId = hilux.Id, driverId = driver.Id, date = Iso(today.AddDays(-10)), litres = 45m, amount = 4_950m, odometerKm = 50_550, fullTank = true,
            payment = "OnAccount", receiptNumber = "Coupon 0042",
        }, Ct));
        Assert.Equal((draft.Number, "OnAccount"), (fixedDraft.Number, fixedDraft.Payment)); // edited in place, same number
        var second = await Submit(fixedDraft);
        Assert.Equal((450, 10m), (second.KmSinceLast, second.KmPerLitre));

        var mistake = await OkAsync<FuelEntryDto>(await Fuel(today.AddDays(-9), 5m, 550m, 50_560));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/fleet/fuel/{mistake.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync(U($"/api/fleet/fuel/{first.Id}"), Ct)).StatusCode); // submitted: cancel instead

        await DeliverJournalsAsync(id);
        async Task<decimal> Balance(string code) =>
            (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf={Iso(today)}"), Ct))!
                .Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        Assert.Equal(6_600m, await Balance("6460")); // only the cash fill
        Assert.Equal(-6_600m, await Balance("1110"));

        // A wrong cash fill is cancelled (its journal reversed) and amended with the next number.
        var wrong = await Submit(await OkAsync<FuelEntryDto>(await Fuel(today.AddDays(-8), 30m, 3_000m, 50_800)));
        await DeliverJournalsAsync(id);
        Assert.Equal(9_600m, await Balance("6460"));
        var cancelled = await OkAsync<FuelEntryDto>(await admin.PostAsync(U($"/api/fleet/fuel/{wrong.Id}/cancel"), null, Ct));
        var amended = await Submit(await OkAsync<FuelEntryDto>(await admin.PostAsJsonAsync(U("/api/fleet/fuel"), new
        {
            companyId = id, vehicleId = hilux.Id, date = Iso(today.AddDays(-8)), litres = 30m, amount = 3_300m, odometerKm = 50_800, fullTank = true, payment = "Cash",
            amendedFromId = cancelled.Id,
        }, Ct)));
        Assert.Equal(cancelled.Number, amended.AmendedFromNumber);
        Assert.NotEqual(cancelled.Number, amended.Number);
        Assert.Equal(amended.Number, (await admin.GetFromJsonAsync<FuelEntryDto>(U($"/api/fleet/fuel/{cancelled.Id}"), Ct))!.AmendedByNumber);
        await DeliverJournalsAsync(id);
        Assert.Equal(9_900m, await Balance("6460")); // 6,600 + 3,300; the cancelled 3,000 reversed

        // A service paid from the bank plans the next one at 60,000 km.
        var service = await OkAsync<ServiceRecordDto>(await admin.PostAsJsonAsync(U("/api/fleet/services"), new
        {
            companyId = id, vehicleId = hilux.Id, date = Iso(today.AddDays(-5)), kind = "Service", garage = "Moenco Addis", odometerKm = 59_100,
            description = "Engine oil and filters", partsCost = 3_200m, labourCost = 800m, payment = "Cash", paidFromAccountCode = "1120", nextServiceKm = 60_000,
        }, Ct));
        await OkAsync<ServiceRecordDto>(await admin.PostAsync(U($"/api/fleet/services/{service.Id}/submit"), null, Ct));
        hilux = (await admin.GetFromJsonAsync<VehicleDto>(U($"/api/fleet/vehicles/{hilux.Id}"), Ct))!;
        Assert.Equal((59_100, 60_000), (hilux.OdometerKm, hilux.NextServiceKm));
        await DeliverJournalsAsync(id);
        Assert.Equal((4_000m, -4_000m), (await Balance("6500"), await Balance("1120")));

        // Trips: approved one at a time; the driver's licence must be valid on the day of departure.
        Task<HttpResponseMessage> Trip(DateOnly departure, string destination) => admin.PostAsJsonAsync(U("/api/fleet/trips"), new
        {
            companyId = id, vehicleId = hilux.Id, driverId = driver.Id, departure = Iso(departure), expectedReturn = Iso(departure.AddDays(1)),
            purpose = "Deliver goods to the branch", origin = "Addis Ababa", destination, requestedBy = "Sales",
        }, Ct);
        var adama = await OkAsync<TripDto>(await Trip(today, "Adama"));
        Assert.Equal("Requested", adama.State);
        adama = await OkAsync<TripDto>(await admin.PostAsync(U($"/api/fleet/trips/{adama.Id}/approve"), null, Ct));
        Assert.Equal("Approved", adama.State);
        var hawassa = await OkAsync<TripDto>(await Trip(today, "Hawassa"));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync(U($"/api/fleet/trips/{hawassa.Id}/approve"), null, Ct)).StatusCode); // the pickup is out
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/fleet/vehicles/{hilux.Id}/status"), new { status = "OutOfService" }, Ct)).StatusCode);

        adama = await OkAsync<TripDto>(await admin.PostAsJsonAsync(U($"/api/fleet/trips/{adama.Id}/complete"),
            new { returnedOn = Iso(today), odometerOut = 59_100, odometerIn = 59_300, remark = "Delivered" }, Ct));
        Assert.Equal(("Completed", 200), (adama.State, adama.DistanceKm));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/fleet/trips/{adama.Id}/cancel"), null, Ct)).StatusCode);
        hawassa = await OkAsync<TripDto>(await admin.PostAsync(U($"/api/fleet/trips/{hawassa.Id}/approve"), null, Ct)); // free again
        Assert.Equal("Cancelled", (await OkAsync<TripDto>(await admin.PostAsync(U($"/api/fleet/trips/{hawassa.Id}/cancel"), null, Ct))).State);
        var late = await OkAsync<TripDto>(await Trip(today.AddDays(6), "Hawassa"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/fleet/trips/{late.Id}/approve"), null, Ct)).StatusCode); // licence expired by then
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/fleet/trips/{late.Id}"), Ct)).StatusCode);

        // Due: the insurance in ten days, the licence in five, and the service 700 km away; not the inspection in seven months.
        var due = (await admin.GetFromJsonAsync<List<DueItemDto>>(U($"/api/fleet/due?companyId={id}&days=30"), Ct))!;
        Assert.Equal(["Licence:AA-778899", "Document:ThirdPartyInsurance", "Service:Service"], due.Select(d => $"{d.Kind}:{d.What}"));
        Assert.Equal(700, due.Single(d => d.Kind == "Service").KmLeft);

        // Costs over the period: fuel 6,600 + 4,950 (on coupons) + 3,300; service 4,000; from 50,100 to 59,300 km.
        var costs = (await admin.GetFromJsonAsync<FleetCostReportDto>(U($"/api/fleet/costs?companyId={id}&from={Iso(today.AddDays(-30))}&to={Iso(today)}"), Ct))!;
        var row = costs.Rows.Single();
        Assert.Equal((3, 135m, 14_850m, 4_000m, 18_850m, 9_200), (row.Fills, row.Litres, row.FuelCost, row.ServiceCost, row.TotalCost, row.DistanceKm));
        Assert.Equal((2.05m, 1), (row.CostPerKm, row.Trips));
        Assert.Equal(9.33m, row.KmPerLitre); // 700 km on the 75 litres after the first fill

        using var stranger = factory.ClientFor("fleet.stranger");
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync(U($"/api/fleet/vehicles?companyId={id}"), Ct)).StatusCode);
    }
}
