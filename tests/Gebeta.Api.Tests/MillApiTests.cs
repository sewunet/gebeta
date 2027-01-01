using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;
using Gebeta.Sugar.Application;
using Gebeta.Sugar.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// The crushing season (docs/modules/sugar.md, step 3): the season and its plan, the mill's products, two days of mill reports (the cane from the weighbridge, the
/// yard carried from day to day, the stoppages, the sugar received into Stock at standard cost), the season to date, and the days cancelled from the last back.
/// </summary>
public class MillApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Two_days_of_crushing_put_sugar_in_stock_build_the_season_to_date_and_are_cancelled_from_the_last_day_back()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var id = (await admin.NewCompanyAsync("Wonji Mill Test", Ct)).Id;
        async Task<decimal> InStock() =>
            (await admin.GetFromJsonAsync<StockBalanceDto>(U($"/api/stock/reports/balance?companyId={id}&asOf=2026-12-31"), Ct))!.Rows
                .Where(r => r.ItemCode == "SUG-W50").Sum(r => r.Qty);

        // The estate: a campaign and a field in cane.
        var campaign = await OkAsync<CampaignDto>(await admin.PostAsJsonAsync(U("/api/sugar/campaigns"),
            new { companyId = id, name = "2019/20", startsOn = "2026-09-11", endsOn = "2027-09-10", isCurrent = true }, Ct));
        var section = await OkAsync<FarmSectionDto>(await admin.PostAsJsonAsync(U("/api/sugar/sections"), new { companyId = id, code = "S1", name = "Section 1" }, Ct));
        var variety = await OkAsync<VarietyDto>(await admin.PostAsJsonAsync(U("/api/sugar/varieties"), new { companyId = id, code = "N14", name = "N14" }, Ct));
        var field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U("/api/sugar/fields"),
            new { companyId = id, field = new { number = "W-12", sectionId = section.Id, grossHa = 22m, netHa = 20m, irrigation = "Furrow" } }, Ct));
        await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U($"/api/sugar/fields/{field.Id}/plant"), new { varietyId = variety.Id, plantedOn = "2025-01-10" }, Ct));

        // The mill's products: white sugar in 50 kg bags into the sugar store, molasses only reported.
        var bag = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "SUG-W50", name = "White sugar 50 kg", uom = "bag", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "SUGAR", name = "Sugar store" }, Ct));
        var white = await OkAsync<MillProductDto>(await admin.PostAsJsonAsync(U("/api/sugar/products"),
            new { companyId = id, code = "pw50", name = "Plantation white, 50 kg", kind = "Sugar", unitKg = 50m, standardCost = 2_900m, itemId = bag.Id, warehouseId = store.Id }, Ct));
        var molasses = await OkAsync<MillProductDto>(await admin.PostAsJsonAsync(U("/api/sugar/products"),
            new { companyId = id, code = "MOL", name = "Final molasses", kind = "Molasses", unitKg = 1000m, standardCost = 0m }, Ct));
        Assert.Equal(("PW50", "SUG-W50"), (white.Code, white.ItemCode));

        // No report before the season is set up.
        object Report(string date, decimal crushed, decimal hours, object[] stoppages, object[] outputs, decimal? openingYard = null, Guid? amends = null) => new
        {
            companyId = id, date, caneCrushed = crushed, hoursCrushed = hours, stoppages, polPercentCane = 13.2m, purity = 85.5m, fibrePercent = 15.1m, outputs,
            openingYard, amendedFromId = amends,
        };
        object[] firstDayStops = [new { cause = "Mechanical", hours = 2.5m, remark = "Mill 2 bearing" }, new { cause = "NoCane", hours = 1.5m }];
        object[] firstDayMade = [new { productId = white.Id, qty = 84m }, new { productId = molasses.Id, qty = 1.4m }];
        var refused = await admin.PostAsJsonAsync(U("/api/sugar/mill-reports"), Report("2026-12-01", 38m, 20m, firstDayStops, firstDayMade, 1.75m), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("no crushing season", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        var season = await OkAsync<CrushingSeasonDto>(await admin.PostAsJsonAsync(U("/api/sugar/seasons"),
            new { companyId = id, campaignId = campaign.Id, startedOn = "2026-11-01", planCaneTonnes = 1_200_000m, planSugarTonnes = 132_000m, planDays = 200 }, Ct));
        Assert.Equal((11m, 6_000m), (season.PlanRecovery, season.PlanTcd));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/sugar/seasons"),
            new { companyId = id, campaignId = campaign.Id, startedOn = "2026-11-02", planCaneTonnes = 1m, planSugarTonnes = 0m, planDays = 1 }, Ct)).StatusCode);

        // Cane weighed on the first day: 20.25 t and 18 t.
        foreach (var (gross, tare) in new[] { (32_400m, 12_150m), (30_000m, 12_000m) })
        {
            var ticket = await OkAsync<WeighbridgeTicketDto>(await admin.PostAsJsonAsync(U("/api/sugar/tickets"), new
            {
                companyId = id, fieldId = field.Id, weighedAt = "2026-12-01T08:00:00+03:00", method = "GreenManual", truckPlate = "3-A5555", grossKg = gross, tareKg = tare,
            }, Ct));
            await OkAsync<WeighbridgeTicketDto>(await admin.PostAsync(U($"/api/sugar/tickets/{ticket.Id}/submit"), null, Ct));
        }

        var day = await admin.GetFromJsonAsync<MillDayDto>(U($"/api/sugar/mill-reports/day?companyId={id}&date=2026-12-01"), Ct);
        Assert.Equal((38.25m, 0m, (string?)null, season.Id), (day!.CaneReceived, day.OpeningYard, day.OpeningFrom, day.SeasonId));

        // Day one: 1.75 t in the yard to start, 38 t crushed in 20 hours, 84 bags and 1.4 t of molasses.
        var first = await OkAsync<DailyMillReportDto>(await admin.PostAsJsonAsync(U("/api/sugar/mill-reports"),
            Report("2026-12-01", 38m, 20m, firstDayStops, firstDayMade, 1.75m), Ct));
        Assert.StartsWith("DMR-", first.Number, StringComparison.Ordinal);
        Assert.Equal((38.25m, 1.75m, 2m, 4m), (first.CaneReceived, first.OpeningYard, first.ClosingYard, first.StoppageHours));
        Assert.Equal((45.6m, 83.3m, 4.2m, 11.05m, 9.05m, 3.68m), (first.Tcd, first.TimeEfficiency, first.SugarTonnes, first.Recovery, first.TcTs, first.MolassesPercent));
        Assert.Equal(243_600m, first.Value); // 84 bags × 2,900
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/sugar/mill-reports"),
            Report("2026-12-01", 1m, 1m, [], []), Ct)).StatusCode); // one report a day
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/mill-reports"),
            Report("2026-12-02", 50m, 20m, [], [], 0m), Ct)).StatusCode); // 50 t crushed from no cane

        first = await OkAsync<DailyMillReportDto>(await admin.PostAsync(U($"/api/sugar/mill-reports/{first.Id}/submit"), null, Ct));
        Assert.Equal("Submitted", first.Status);
        Assert.NotNull(first.StockEntryNumber);
        Assert.Equal(84m, await InStock());

        // Day two starts from what day one left in the yard; no cane came in.
        day = await admin.GetFromJsonAsync<MillDayDto>(U($"/api/sugar/mill-reports/day?companyId={id}&date=2026-12-02"), Ct);
        Assert.Equal((0m, 2m, first.Number), (day!.CaneReceived, day.OpeningYard, day.OpeningFrom));
        var second = await OkAsync<DailyMillReportDto>(await admin.PostAsJsonAsync(U("/api/sugar/mill-reports"),
            Report("2026-12-02", 2m, 1m, [new { cause = "NoCane", hours = 23m }], [new { productId = white.Id, qty = 4m }], 99m), Ct));
        Assert.Equal((2m, 0m), (second.OpeningYard, second.ClosingYard)); // the yard typed is ignored after the first day
        second = await OkAsync<DailyMillReportDto>(await admin.PostAsync(U($"/api/sugar/mill-reports/{second.Id}/submit"), null, Ct));
        Assert.Equal(88m, await InStock());

        // The season to date: cumulated, against the plan, the stoppages ranked.
        var report = (await admin.GetFromJsonAsync<SeasonReportDto>(U($"/api/sugar/reports/season/{season.Id}"), Ct))!;
        Assert.Equal(2, report.Days.Count);
        Assert.Equal((40m, 4.4m, 11m, 21m), (report.CaneCrushed, report.SugarTonnes, report.Recovery, report.HoursCrushed));
        Assert.Equal(["NoCane", "Mechanical"], report.Stoppages.Select(s => s.Cause));
        Assert.Equal((24.5m, 2), (report.Stoppages[0].Hours, report.Stoppages[0].Days));
        Assert.Equal(192_000m, report.Days[^1].PlanCaneToDate); // 6,000 t a day for the 32 days since 1 November
        Assert.Equal((88m, 4.4m), (report.Products.Single(p => p.Code == "PW50").Qty, report.Products.Single(p => p.Code == "PW50").Tonnes));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/sugar/seasons/{season.Id}"),
            new { companyId = id, campaignId = campaign.Id, startedOn = "2026-11-01", endedOn = "2026-12-01", planCaneTonnes = 1_200_000m, planSugarTonnes = 132_000m, planDays = 200 },
            Ct)).StatusCode); // a report for the 2nd

        // Cancelled from the last day back; the sugar leaves the store again; day one is corrected under a new number.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/sugar/mill-reports/{first.Id}/cancel"), null, Ct)).StatusCode);
        await OkAsync<DailyMillReportDto>(await admin.PostAsync(U($"/api/sugar/mill-reports/{second.Id}/cancel"), null, Ct));
        var cancelled = await OkAsync<DailyMillReportDto>(await admin.PostAsync(U($"/api/sugar/mill-reports/{first.Id}/cancel"), null, Ct));
        Assert.Equal(("Cancelled", 0m), (cancelled.Status, await InStock()));
        var amended = await OkAsync<DailyMillReportDto>(await admin.PostAsJsonAsync(U("/api/sugar/mill-reports"),
            Report("2026-12-01", 38m, 20m, firstDayStops, [new { productId = white.Id, qty = 86m }], 1.75m, first.Id), Ct));
        Assert.Equal(first.Number, amended.AmendedFromNumber);
        Assert.NotEqual(first.Number, amended.Number);
    }
}
