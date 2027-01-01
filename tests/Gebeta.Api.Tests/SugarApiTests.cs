using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Sugar.Application;
using Gebeta.Sugar.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// The cane estate (docs/modules/sugar.md): a field planted, fertilised on a job card that issues urea from Stock, a machine that cannot work the same hours twice,
/// a card cancelled (urea back in the store) and amended, cane weighed and a load cancelled, the harvest finished and the ratoon started, and the yield and costs.
/// </summary>
public class SugarApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_crop_from_planting_to_ratoon_with_its_costs_and_yield()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var id = (await admin.NewCompanyAsync("Wonji Estate Test", Ct)).Id;

        // Setup.
        var campaign = await OkAsync<CampaignDto>(await admin.PostAsJsonAsync(U("/api/sugar/campaigns"),
            new { companyId = id, name = "2018/19", startsOn = "2025-09-11", endsOn = "2026-09-10", isCurrent = true }, Ct));
        Assert.True(campaign.IsCurrent);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/campaigns"),
            new { companyId = id, name = "2019/20", startsOn = "2026-09-01", endsOn = "2027-09-10", isCurrent = false }, Ct)).StatusCode); // overlaps
        var section = await OkAsync<FarmSectionDto>(await admin.PostAsJsonAsync(U("/api/sugar/sections"), new { companyId = id, code = "s1", name = "Section 1" }, Ct));
        var variety = await OkAsync<VarietyDto>(await admin.PostAsJsonAsync(U("/api/sugar/varieties"), new { companyId = id, code = "n14", name = "N14" }, Ct));
        var fertilise = await OkAsync<FieldOperationDto>(await admin.PostAsJsonAsync(U("/api/sugar/operations"),
            new { companyId = id, code = "FRT", name = "Fertiliser application", stage = "Cultivation", unit = "Hectare", isMachineWork = true, standardRate = 900m }, Ct));
        var tractor = await OkAsync<MachineDto>(await admin.PostAsJsonAsync(U("/api/sugar/machines"),
            new { companyId = id, code = "tr-07", name = "John Deere 6155", kind = "Tractor", ratePerHour = 1_250m, fuelLitresPerHour = 12m }, Ct));
        Assert.Equal("TR-07", tractor.Code);
        await OkAsync<SugarSettingsDto>(await admin.PutAsJsonAsync(U("/api/sugar/settings"), new { companyId = id, fuelPricePerLitre = 95m, staleAfterHours = 48 }, Ct));
        var setup = await admin.GetFromJsonAsync<SugarSetupDto>(U($"/api/sugar/setup?companyId={id}"), Ct);
        Assert.True(setup!.StockInstalled);
        Assert.Equal(("1350", 95m), (setup.Settings.MaterialsAccountCode, setup.Settings.FuelPricePerLitre));

        // The field, planted.
        var fieldBody = new { number = "w-12", sectionId = section.Id, grossHa = 22m, netHa = 20m, irrigation = "Furrow", canal = "C3" };
        var field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U("/api/sugar/fields"), new { companyId = id, field = fieldBody }, Ct));
        Assert.Equal("W-12", field.Number);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/sugar/fields"), new { companyId = id, field = fieldBody with { number = "W-12" } }, Ct)).StatusCode);
        field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U($"/api/sugar/fields/{field.Id}/plant"),
            new { varietyId = variety.Id, plantedOn = "2025-01-10", areaHa = 0.5m, estimatedTch = 130m }, Ct));
        Assert.Equal(("Plant cane", "Growing", 0.5m), (field.CurrentCrop!.Label, field.CurrentCrop.Status, field.CurrentCrop.AreaHa));

        // Urea in the store.
        var urea = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "UREA", name = "Urea 50 kg", uom = "bag", isStockItem = true }, Ct));
        var store = await OkAsync<Gebeta.Stock.Contracts.WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "AGRI", name = "Agri store" }, Ct));
        var receipt = await OkAsync<Gebeta.Stock.Contracts.StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-03-01", lines = new[] { new { itemId = urea.Id, qty = 100m, rate = 3_400m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<Gebeta.Stock.Contracts.StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));

        // A job card: 7.5 tractor hours, 40 litres, a gang of six and ten bags of urea issued from the store.
        object Card(decimal start, decimal end, string date = "2026-03-02", Guid? amends = null) => new
        {
            companyId = id, fieldId = field.Id, operationId = fertilise.Id, date, quantity = 0.5m, machineId = tractor.Id, meterStart = start, meterEnd = end, fuelLitres = 40m,
            labour = new[] { new { description = "Gang 4", workers = 6, quantity = 1m, basis = "Day", rate = 150m } },
            materials = new[] { new { itemId = urea.Id, qty = 10m, warehouseId = store.Id } }, amendedFromId = amends,
        };
        async Task<FieldJobCardDto> Submit(FieldJobCardDto c) => await OkAsync<FieldJobCardDto>(await admin.PostAsync(U($"/api/sugar/job-cards/{c.Id}/submit"), null, Ct));

        var card = await OkAsync<FieldJobCardDto>(await admin.PostAsJsonAsync(U("/api/sugar/job-cards"), Card(1_200m, 1_207.5m), Ct));
        Assert.StartsWith("FJC-", card.Number, StringComparison.Ordinal);
        Assert.Equal((7.5m, 9_375m, 3_800m, 900m, 0m), (card.Hours, card.MachineCost, card.FuelCost, card.LabourCost, card.MaterialCost)); // urea valued on submit
        card = await Submit(card);
        Assert.Equal(("Submitted", 34_000m, 48_075m), (card.Status, card.MaterialCost, card.TotalCost));
        Assert.NotNull(card.StockEntryNumber);
        field = (await admin.GetFromJsonAsync<CaneFieldDto>(U($"/api/sugar/fields/{field.Id}"), Ct))!;
        Assert.Equal(48_075m, field.CurrentCrop!.TotalCost);

        var overlapping = await OkAsync<FieldJobCardDto>(await admin.PostAsJsonAsync(U("/api/sugar/job-cards"), Card(1_205m, 1_210m), Ct));
        var refused = await admin.PostAsync(U($"/api/sugar/job-cards/{overlapping.Id}/submit"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("overlap", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/sugar/job-cards/{overlapping.Id}"), Ct)).StatusCode);

        // Cancelled: the cost leaves the crop and the urea goes back; amended under the next number.
        var cancelled = await OkAsync<FieldJobCardDto>(await admin.PostAsync(U($"/api/sugar/job-cards/{card.Id}/cancel"), null, Ct));
        Assert.Equal("Cancelled", cancelled.Status);
        var issue = await admin.GetFromJsonAsync<Gebeta.Stock.Contracts.StockEntryDto>(U($"/api/stock/entries/{card.StockEntryId}"), Ct);
        Assert.Equal("Cancelled", issue!.Status);
        field = (await admin.GetFromJsonAsync<CaneFieldDto>(U($"/api/sugar/fields/{field.Id}"), Ct))!;
        Assert.Equal(0m, field.CurrentCrop!.TotalCost);
        var amended = await Submit(await OkAsync<FieldJobCardDto>(await admin.PostAsJsonAsync(U("/api/sugar/job-cards"), Card(1_200m, 1_207.5m, amends: card.Id), Ct)));
        Assert.Equal((card.Number, 48_075m), (amended.AmendedFromNumber, amended.TotalCost));
        Assert.NotEqual(card.Number, amended.Number);

        // Cane weighed: three loads, one cancelled; the first starts the harvest.
        object Load(string weighedAt, decimal gross, string? burntAt = "2026-06-30T14:00:00+03:00") => new
        {
            companyId = id, fieldId = field.Id, weighedAt, method = "BurntManual", burntAt, truckPlate = "3-a5555 aa", driver = "Kebede", grossKg = gross, tareKg = 12_000m,
        };
        async Task<WeighbridgeTicketDto> Weigh(object body)
        {
            var draft = await OkAsync<WeighbridgeTicketDto>(await admin.PostAsJsonAsync(U("/api/sugar/tickets"), body, Ct));
            return await OkAsync<WeighbridgeTicketDto>(await admin.PostAsync(U($"/api/sugar/tickets/{draft.Id}/submit"), null, Ct));
        }

        var first = await Weigh(Load("2026-07-01T09:00:00+03:00", 47_000m));
        Assert.Equal((35m, false, "Plant cane"), (first.NetTonnes, first.IsStale, first.CropLabel));
        var stale = await Weigh(Load("2026-07-03T10:00:00+03:00", 46_750m));
        Assert.True(stale.IsStale); // 68 hours after burning
        var mistake = await Weigh(Load("2026-07-03T11:00:00+03:00", 42_000m));
        await OkAsync<WeighbridgeTicketDto>(await admin.PostAsync(U($"/api/sugar/tickets/{mistake.Id}/cancel"), null, Ct));
        field = (await admin.GetFromJsonAsync<CaneFieldDto>(U($"/api/sugar/fields/{field.Id}"), Ct))!;
        Assert.Equal(("Harvesting", 69.75m, 2, 139.5m), (field.CurrentCrop!.Status, field.CurrentCrop.Tonnes, field.CurrentCrop.Loads, field.CurrentCrop.Tch));

        // Harvest finished and the first ratoon started.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/sugar/fields/{field.Id}/finish-harvest"), new { endedOn = "2026-07-02" }, Ct)).StatusCode);
        field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U($"/api/sugar/fields/{field.Id}/finish-harvest"), new { endedOn = "2026-07-04" }, Ct));
        Assert.Null(field.CurrentCrop);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/tickets"), Load("2026-07-05T09:00:00+03:00", 30_000m), Ct)).StatusCode);
        field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U($"/api/sugar/fields/{field.Id}/ratoon"), new { }, Ct));
        Assert.Equal(("Ratoon 1", "2026-07-04", 130m), (field.CurrentCrop!.Label, field.CurrentCrop.StartedOn.ToString("yyyy-MM-dd", null), field.CurrentCrop.EstimatedTch));

        // The yield and what it cost.
        var yield = (await admin.GetFromJsonAsync<YieldReportDto>(U($"/api/sugar/reports/yield?companyId={id}"), Ct))!;
        var row = Assert.Single(yield.Rows);
        Assert.Equal(("2018/19", "Harvested", 139.5m, 9.5m, 48_075m, 689.25m), (yield.CampaignName, row.Status, row.Tch, row.TchDifference, row.TotalCost, row.CostPerTonne));
        Assert.Equal(("N14", 69.75m), (yield.ByVariety[0].Group, yield.ByVariety[0].Tonnes));

        var supply = (await admin.GetFromJsonAsync<CaneSupplyReportDto>(U($"/api/sugar/reports/cane-supply?companyId={id}&from=2026-07-01&to=2026-07-31"), Ct))!;
        Assert.Equal((2, 69.75m, 34.75m), (supply.Loads, supply.Tonnes, supply.StaleTonnes));

        var costs = (await admin.GetFromJsonAsync<FieldCostReportDto>(U($"/api/sugar/reports/field-costs?companyId={id}&campaignId={campaign.Id}"), Ct))!;
        Assert.Equal((48_075m, 34_000m), (costs.TotalCost, costs.MaterialCost));
    }
}
