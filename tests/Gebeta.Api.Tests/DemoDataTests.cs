using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Assets.Contracts;
using Gebeta.Demo;
using Gebeta.Payroll.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The demo loader (src/Tools/Gebeta.Demo) still loads end to end through today's API, and refuses a second time.</summary>
public class DemoDataTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_demo_company_loads_through_the_api_with_payroll_assets_requests_and_vat()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var api = new Gebeta.Demo.Api(admin)
        {
            SignIn = (person, _) =>
            {
                admin.DefaultRequestHeaders.Remove(TestAuthHandler.Header);
                admin.DefaultRequestHeaders.Remove(TestAuthHandler.SignedInHeader);
                admin.DefaultRequestHeaders.Add(TestAuthHandler.Header, person ?? GebetaApiFactory.AdminUser);
                admin.DefaultRequestHeaders.Add(TestAuthHandler.SignedInHeader, "0");
            },
        };
        var summary = await DemoScript.RunAsync(api, TextWriter.Null);
        Assert.Contains("Abay Food Complex PLC", summary, StringComparison.Ordinal);

        var runs = await admin.GetFromJsonAsync<List<PayrollRunDto>>(new Uri($"/api/payroll/runs?companyId={DemoScript.CompanyId}", UriKind.Relative), Ct);
        Assert.NotNull(runs);
        Assert.Equal(["Submitted", "Submitted"], runs.Select(r => r.Status));
        Assert.All(runs, r => Assert.Equal(12, r.SlipCount));

        // The register agrees with the opening balances less the pickup sold; depreciation is posted Hamle–Tikimt.
        Uri U(string path) => new(path.Replace("{id}", DemoScript.CompanyId.ToString(), StringComparison.Ordinal), UriKind.Relative);
        var register = await admin.GetFromJsonAsync<AssetRegisterDto>(U("/api/assets/register?companyId={id}"), Ct);
        Assert.Equal((6, 21_300_000m), (register!.Rows.Sum(r => r.Count), register.Cost));
        var depreciation = await admin.GetFromJsonAsync<List<DepreciationRunDto>>(U("/api/assets/depreciation?companyId={id}"), Ct);
        Assert.Equal(["Tikimt 2019", "Meskerem 2019", "Nehase 2018", "Hamle 2018"], depreciation!.Select(r => r.Label));

        var requests = await admin.GetFromJsonAsync<List<MaterialRequestDto>>(U("/api/stock/material-requests?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct);
        Assert.Equal(["AwaitingApproval", "ToFulfil", "PartlyFulfilled"], requests!.Select(r => r.State));
        var plan = Assert.Single((await admin.GetFromJsonAsync<List<SupplyPlanDto>>(U("/api/stock/supply-plans?companyId={id}"), Ct))!);
        Assert.Equal([(6m, false), (4m, true)], plan.Lines.Select(l => (l.RequestedQty, l.OverPlan))); // bearings 6 of 12; belts 4 of 3

        var lounge = Assert.Single((await admin.GetFromJsonAsync<List<Gebeta.Restaurant.Contracts.OutletDto>>(U("/api/restaurant/outlets?companyId={id}"), Ct))!);
        Assert.Equal((12, "VAT", true), (lounge.Rooms.Sum(r => r.Tables.Count), lounge.TaxName, lounge.MenuId is not null));
        var orders = await admin.GetFromJsonAsync<List<Gebeta.Restaurant.Contracts.OrderDto>>(new Uri($"/api/restaurant/outlets/{lounge.Id}/orders", UriKind.Relative), Ct);
        Assert.Equal([1201.75m, 439.30m], orders!.Select(o => o.Total)); // (480 + 380 + 90) and 320, with 10% service charge and 15% VAT; two boxes at 15 for the second
        var bill = Assert.Single((await admin.GetFromJsonAsync<List<Gebeta.Restaurant.Contracts.BillDto>>(new Uri($"/api/restaurant/outlets/{lounge.Id}/bills", UriKind.Relative), Ct))!);
        Assert.Equal(("Telebirr", bill.Total, 10m), (Assert.Single(bill.Payments).Method, bill.Payments[0].Amount, bill.Packaging));

        var costs = await admin.GetFromJsonAsync<List<Gebeta.Restaurant.Contracts.DishCostDto>>(new Uri($"/api/restaurant/outlets/{lounge.Id}/dish-costs", UriKind.Relative), Ct);
        Assert.All(costs!, c => Assert.True(c.HasRecipe));
        Assert.Equal((51.20m, 8.59m), (costs!.Single(c => c.Name == "Shiro").Cost, costs!.Single(c => c.Name == "Coffee").Cost)); // 80 g of flour and two injera; 12 g of beans and 10 g of sugar
        Assert.Equal("5", Assert.Single((await admin.GetFromJsonAsync<List<Gebeta.Restaurant.Contracts.GuestRequestDto>>(new Uri($"/api/restaurant/outlets/{lounge.Id}/guest-requests", UriKind.Relative), Ct))!).Table);
        var restaurantAgain = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoRestaurant.AddAsync(api, TextWriter.Null, null));
        Assert.Contains("already", restaurantAgain.Message, StringComparison.Ordinal);

        var overdue = (await admin.GetFromJsonAsync<List<Gebeta.Documents.Contracts.OverdueLetterDto>>(U("/api/letters/overdue?companyId={id}"), Ct))!;
        Assert.Equal([5, 2, 1], overdue.Select(l => l.DaysLate));
        var sent = (await admin.GetFromJsonAsync<Gebeta.Documents.Contracts.OutgoingLetterPageDto>(U("/api/letters/outgoing?companyId={id}&show=all&kind=Letter"), Ct))!;
        Assert.Equal((4, 1), (sent.Total, sent.Items.Count(l => l.DeliveredOn is not null)));
        var lettersAgain = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoLetters.AddAsync(api, TextWriter.Null, null));
        Assert.Contains("already", lettersAgain.Message, StringComparison.Ordinal);

        var fleet = (await admin.GetFromJsonAsync<List<Gebeta.Fleet.Contracts.VehicleDto>>(U("/api/fleet/vehicles?companyId={id}"), Ct))!;
        Assert.Equal(4, fleet.Count);
        var truck = fleet.Single(v => v.PlateNumber == "3-45678 AA");
        Assert.Equal(("AFC-V-002", 61_230), (truck.AssetNumber, truck.OdometerKm));
        Assert.NotNull(truck.OnTripId); // out to Hawassa
        var due = (await admin.GetFromJsonAsync<List<Gebeta.Fleet.Contracts.DueItemDto>>(U("/api/fleet/due?companyId={id}&days=14"), Ct))!;
        Assert.Contains(due, d => d.VehiclePlate == "3-A40021 AA" && d.Overdue); // the minibus's bolo
        Assert.Contains(due, d => d.VehiclePlate == "3-B55120 AA" && d.DaysLeft == 9); // the pickup's insurance
        Assert.Contains(due, d => d.DriverName == "Yared Girma"); // his licence
        var trips = (await admin.GetFromJsonAsync<List<Gebeta.Fleet.Contracts.TripDto>>(U("/api/fleet/trips?companyId={id}"), Ct))!;
        Assert.Equal(4, trips.Count);
        var incidents = (await admin.GetFromJsonAsync<List<Gebeta.Fleet.Contracts.IncidentDto>>(U("/api/fleet/incidents?companyId={id}"), Ct))!;
        Assert.Equal((3, 2), (incidents.Count, incidents.Count(i => !i.IsClosed)));
        var fuelTimes = (await admin.GetFromJsonAsync<List<Gebeta.Fleet.Contracts.FuelEntryDto>>(U("/api/fleet/fuel?companyId={id}"), Ct))!;
        Assert.All(fuelTimes.Where(f => f.Status == "Submitted"), f => Assert.NotNull(f.Time));
        var quota = (await admin.GetFromJsonAsync<Gebeta.Fleet.Contracts.FuelQuotaReportDto>(U("/api/fleet/fuel-quota?companyId={id}"), Ct))!;
        Assert.Contains(quota.Rows, r => r.PlateNumber == "3-A88214 AA" && r.QuotaLitres == 200m);
        var fleetAgain = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoFleet.AddAsync(api, TextWriter.Null, null));
        Assert.Contains("already", fleetAgain.Message, StringComparison.Ordinal);

        var vat = await admin.GetFromJsonAsync<List<VatClosingDto>>(U("/api/accounting/vat-closings?companyId={id}"), Ct);
        Assert.Equal(4, vat!.Count);
        Assert.Equal("Tikimt 2019", vat[0].Label);
        Assert.DoesNotContain(vat, v => v.Status == "Cancelled");

        var again = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoScript.RunAsync(api, TextWriter.Null));
        Assert.Contains("already", again.Message, StringComparison.Ordinal);
    }
}
