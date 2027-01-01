using System.Net;
using System.Net.Http.Json;
using Gebeta.Sugar.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// The estate step (docs/modules/sugar.md, section 5): a crop planned from a procedure at planting, a job card costed at the machine's rate with its implement,
/// down time refused when it overlaps and amended, irrigation rounds on a canal, a yield estimate made the crop's, and the plantation, machinery, irrigation,
/// dry list and observation reports.
/// </summary>
public class SugarEstateApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_planned_crop_with_its_machines_water_and_observations()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var id = (await admin.NewCompanyAsync("Metahara Estate Test", Ct)).Id;

        // Setup: a section, a variety, three operations, a tractor and its disc, the estate settings.
        var section = await OkAsync<FarmSectionDto>(await admin.PostAsJsonAsync(U("/api/sugar/sections"), new { companyId = id, code = "S2", name = "Section 2" }, Ct));
        var variety = await OkAsync<VarietyDto>(await admin.PostAsJsonAsync(U("/api/sugar/varieties"), new { companyId = id, code = "B52", name = "B52/298" }, Ct));
        async Task<FieldOperationDto> Operation(string code, string stage, string unit, bool machine, decimal rate) =>
            await OkAsync<FieldOperationDto>(await admin.PostAsJsonAsync(U("/api/sugar/operations"),
                new { companyId = id, code, name = code, stage, unit, isMachineWork = machine, standardRate = rate }, Ct));
        var plough = await Operation("PLG", "LandPreparation", "Hectare", true, 2_000m);
        var fertilise = await Operation("FRT", "Cultivation", "Hectare", true, 900m);
        var cut = await Operation("CUT", "Harvesting", "Tonne", false, 45m);
        var tractor = await OkAsync<MachineDto>(await admin.PostAsJsonAsync(U("/api/sugar/machines"),
            new { companyId = id, code = "TR-11", name = "Tractor 11", kind = "Tractor", ratePerHour = 1_250m, fuelLitresPerHour = 12m }, Ct));
        var disc = await OkAsync<MachineDto>(await admin.PostAsJsonAsync(U("/api/sugar/machines"),
            new { companyId = id, code = "DH-02", name = "Disc harrow", kind = "Implement", ratePerHour = 0m }, Ct));
        var settings = await OkAsync<SugarSettingsDto>(await admin.PutAsJsonAsync(U("/api/sugar/settings"), new
        {
            companyId = id, fuelPricePerLitre = 95m, staleAfterHours = 48,
            estate = new { machineHoursPerDay = 10, dryOffDays = 42, plantCaneMonths = 13, ratoonMonths = 12 },
        }, Ct));
        Assert.Equal((10, 42, 13), (settings.MachineHoursPerDay, settings.DryOffDays, settings.PlantCaneMonths));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U("/api/sugar/settings"), new
        {
            companyId = id, fuelPricePerLitre = 95m, staleAfterHours = 48, estate = new { machineHoursPerDay = 30, dryOffDays = 42, plantCaneMonths = 13, ratoonMonths = 12 },
        }, Ct)).StatusCode); // more than a day

        // The estate setup: a procedure, a machine rate with the disc, two canals and a station.
        var procedure = await OkAsync<OperationProcedureDto>(await admin.PostAsJsonAsync(U("/api/sugar/procedures"), new
        {
            companyId = id, code = "pc-std", name = "Plant cane", forCrop = "PlantCane",
            lines = new object[]
            {
                new { operationId = plough.Id, qtyPerHa = 1m, startDay = -30, days = 20 },
                new { operationId = fertilise.Id, qtyPerHa = 1m, costPerUnit = 1_000m, startDay = 45, days = 10 },
                new { operationId = cut.Id, qtyPerHa = 150m, startDay = 380, days = 30 },
            },
        }, Ct));
        Assert.Equal(("PC-STD", 2_000m + 1_000m + 6_750m), (procedure.Code, procedure.CostPerHa));
        var rate = await OkAsync<MachineRateDto>(await admin.PostAsJsonAsync(U("/api/sugar/machine-rates"), new
        {
            companyId = id, machineId = tractor.Id, operationId = fertilise.Id, implementId = disc.Id, machinePart = 900m, consumablePart = 250m, maintenancePart = 350m,
            haPerHour = 0.8m, fuelLitresPerHour = 14m,
        }, Ct));
        Assert.Equal((1_500m, 1_875m), (rate.RatePerHour, rate.RatePerHa));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/sugar/machine-rates"), new
        {
            companyId = id, machineId = tractor.Id, operationId = fertilise.Id, implementId = disc.Id, machinePart = 1m, consumablePart = 0m, maintenancePart = 0m,
        }, Ct)).StatusCode);
        var main = await OkAsync<CanalDto>(await admin.PostAsJsonAsync(U("/api/sugar/canals"), new { companyId = id, code = "MC", name = "Main canal", level = "Main", bank = "None" }, Ct));
        var secondary = await OkAsync<CanalDto>(await admin.PostAsJsonAsync(U("/api/sugar/canals"),
            new { companyId = id, code = "SC-3", name = "Secondary 3", level = "Secondary", parentId = main.Id, bank = "Left" }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/sugar/canals/{main.Id}"),
            new { companyId = id, code = "MC", name = "Main canal", level = "Tertiary", bank = "None" }, Ct)).StatusCode); // SC-3 below it would then feed it
        var station = await OkAsync<WeatherStationDto>(await admin.PostAsJsonAsync(U("/api/sugar/stations"), new { companyId = id, code = "MET-1", name = "Main station" }, Ct));

        // A field on the canal, planted with the procedure.
        var field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U("/api/sugar/fields"), new
        {
            companyId = id, field = new { number = "M-7", sectionId = section.Id, grossHa = 22m, netHa = 20m, irrigation = "Furrow", canalId = secondary.Id },
        }, Ct));
        Assert.Equal((secondary.Id, "SC-3"), (field.CanalId, field.Canal));
        field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U($"/api/sugar/fields/{field.Id}/plant"),
            new { varietyId = variety.Id, plantedOn = "2026-01-10", areaHa = 20m, procedureId = procedure.Id }, Ct));
        var crop = field.CurrentCrop!;
        Assert.Equal(("PC-STD", 20m * 9_750m), (crop.ProcedureCode, crop.PlannedCost));

        // A job card on the tractor with the disc: costed at the rate, with the hours it should have taken.
        var card = await OkAsync<FieldJobCardDto>(await admin.PostAsJsonAsync(U("/api/sugar/job-cards"), new
        {
            companyId = id, fieldId = field.Id, operationId = fertilise.Id, date = "2026-03-02", quantity = 8m, machineId = tractor.Id, implementId = disc.Id,
            meterStart = 500m, meterEnd = 509m, fuelLitres = 120m,
        }, Ct));
        Assert.Equal((1_500m, 10m, "DH-02", rate.Id), (card.MachineRate, card.ExpectedHours, card.ImplementCode, card.MachineRateId));
        await OkAsync<FieldJobCardDto>(await admin.PostAsync(U($"/api/sugar/job-cards/{card.Id}/submit"), null, Ct));

        var plan = await OkAsync<CropPlanDto>(await admin.GetAsync(U($"/api/sugar/fields/{field.Id}/crops/{crop.Id}/plan"), Ct));
        Assert.Equal(3, plan.Operations.Count);
        var fert = plan.Operations.Single(o => o.OperationCode == "FRT");
        Assert.Equal((8m, "Late"), (fert.DoneQty, fert.Status)); // its days ended in March, 12 of the 20 ha still to do
        Assert.Equal("Late", plan.Operations.Single(o => o.OperationCode == "PLG").Status);
        Assert.Equal(new DateOnly(2027, 1, 25), plan.PlannedHarvest); // day 380 of the plan

        // Down time: a breakdown and refuelling; another record over the same hours is refused; one cancelled and amended.
        object Downtime(string from, string to, Guid? amends = null) => new
        {
            companyId = id, machineId = tractor.Id, date = "2026-03-02", amendedFromId = amends,
            lines = new object[] { new { reason = "Breakdown", from, to, note = "Hose" }, new { reason = "Refuelling", from = "16:00:00", to = "16:30:00" } },
        };
        var down = await OkAsync<MachineDowntimeDto>(await admin.PostAsJsonAsync(U("/api/sugar/machine-downtime"), Downtime("13:00:00", "15:00:00"), Ct));
        Assert.StartsWith("MDT-", down.Number, StringComparison.Ordinal);
        Assert.Equal((2.5m, 2m, 0.5m, 9m), (down.Hours, down.MechanicalHours, down.OperationalHours, down.WorkedHours));
        down = await OkAsync<MachineDowntimeDto>(await admin.PostAsync(U($"/api/sugar/machine-downtime/{down.Id}/submit"), null, Ct));
        var twice = await OkAsync<MachineDowntimeDto>(await admin.PostAsJsonAsync(U("/api/sugar/machine-downtime"), Downtime("14:00:00", "15:30:00"), Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/sugar/machine-downtime/{twice.Id}/submit"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/sugar/machine-downtime/{twice.Id}"), Ct)).StatusCode);
        await OkAsync<MachineDowntimeDto>(await admin.PostAsync(U($"/api/sugar/machine-downtime/{down.Id}/cancel"), null, Ct));
        var amended = await OkAsync<MachineDowntimeDto>(await admin.PostAsJsonAsync(U("/api/sugar/machine-downtime"), Downtime("13:00:00", "14:00:00", down.Id), Ct));
        Assert.NotEqual(down.Number, amended.Number);
        Assert.Equal(down.Number, amended.AmendedFromNumber);
        await OkAsync<MachineDowntimeDto>(await admin.PostAsync(U($"/api/sugar/machine-downtime/{amended.Id}/submit"), null, Ct));

        // Irrigation: two rounds, the second counted with the days since the first; a third over the same hours refused.
        object Water(string date, string start, string end, decimal area) => new
        {
            companyId = id, fieldId = field.Id, irrigator = "Abebe", lines = new[] { new { date, start, end, areaHa = area } },
        };
        var first = await OkAsync<IrrigationRecordDto>(await admin.PostAsJsonAsync(U("/api/sugar/irrigation"), Water("2026-03-05", "06:00:00", "18:00:00", 20m), Ct));
        first = await OkAsync<IrrigationRecordDto>(await admin.PostAsync(U($"/api/sugar/irrigation/{first.Id}/submit"), null, Ct));
        Assert.Equal((1, "SC-3", 12m), (first.Round, first.CanalCode, first.Hours));
        var second = await OkAsync<IrrigationRecordDto>(await admin.PostAsJsonAsync(U("/api/sugar/irrigation"), Water("2026-03-19", "06:00:00", "16:00:00", 20m), Ct));
        second = await OkAsync<IrrigationRecordDto>(await admin.PostAsync(U($"/api/sugar/irrigation/{second.Id}/submit"), null, Ct));
        Assert.Equal((2, 14), (second.Round, second.DaysSincePrevious));
        var clash = await OkAsync<IrrigationRecordDto>(await admin.PostAsJsonAsync(U("/api/sugar/irrigation"), Water("2026-03-19", "15:00:00", "17:00:00", 2m), Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/sugar/irrigation/{clash.Id}/submit"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/irrigation"), Water("2026-03-20", "06:00:00", "08:00:00", 25m), Ct)).StatusCode);

        // Observations: a yield sample made the crop's estimate, the weather at the station.
        var yield = await OkAsync<FieldObservationDto>(await admin.PostAsJsonAsync(U("/api/sugar/observations"), new
        {
            companyId = id, kind = "YieldEstimate", date = "2026-11-20", fieldId = field.Id, observedBy = "Tigist", updateCropEstimate = true,
            yield = new { rowSpacingM = 1.45m, sampleLengthM = 10m, rows = 3, stalkCount = 520, stalkWeightKg = 1.2m },
        }, Ct));
        Assert.Equal((143.45m, crop.Id), (yield.Tch, yield.CropId));
        field = (await admin.GetFromJsonAsync<CaneFieldDto>(U($"/api/sugar/fields/{field.Id}"), Ct))!;
        Assert.Equal(143.45m, field.CurrentCrop!.EstimatedTch);
        foreach (var (date, rain) in new[] { ("2026-07-01", 12.5m), ("2026-07-02", 0m), ("2026-07-03", 30m) })
        {
            await OkAsync<FieldObservationDto>(await admin.PostAsJsonAsync(U("/api/sugar/observations"), new
            {
                companyId = id, kind = "Weather", date, stationId = station.Id, weather = new { rainfallMm = rain, tempMaxC = 34m, tempMinC = 18m },
            }, Ct));
        }

        var growth = await OkAsync<FieldObservationDto>(await admin.PostAsJsonAsync(U("/api/sugar/observations"), new
        {
            companyId = id, kind = "Growth", date = "2026-06-01", fieldId = field.Id,
            growth = new { pickets = new[] { new { number = 1, heightCm = 150m, stalks = 11 }, new { number = 2, heightCm = 160m, stalks = 13 } } },
        }, Ct));
        Assert.Equal((155m, 12m), (growth.AverageHeightCm, growth.AverageStalks));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/sugar/observations/{growth.Id}"), Ct)).StatusCode);

        // The reports.
        var plantation = await OkAsync<PlantationReportDto>(await admin.GetAsync(U($"/api/sugar/reports/plantation?companyId={id}&from=2026-03-01&to=2026-03-31"), Ct));
        Assert.Equal(8m, plantation.Weeks.Sum(w => w.DoneHa));
        Assert.Contains(plantation.Late, l => l.OperationCode == "FRT" && l.RemainingQty == 12m);

        var machinery = await OkAsync<MachineryReportDto>(await admin.GetAsync(U($"/api/sugar/reports/machinery?companyId={id}&from=2026-03-01&to=2026-03-10"), Ct));
        var row = machinery.Machines.Single(m => m.MachineCode == "TR-11");
        Assert.Equal((9m, 10m, 120m, 13.33m, 100m), (row.Hours, row.ExpectedHours, row.FuelLitres, row.LitresPerHour, row.PlannedHours));
        Assert.Equal((1m, 0.5m, 9m, 99m), (row.MechanicalHours, row.OperationalHours, row.Utilization, row.Availability));
        Assert.DoesNotContain(machinery.Machines, m => m.MachineCode == "DH-02"); // an implement is not a machine of its own
        Assert.Equal(0.8m, machinery.Operations.Single(o => o.OperationCode == "FRT").StandardQtyPerHour);

        var irrigation = await OkAsync<IrrigationReportDto>(await admin.GetAsync(U($"/api/sugar/reports/irrigation?companyId={id}&from=2026-03-01&to=2026-03-31"), Ct));
        var watered = irrigation.Fields.Single(f => f.FieldNumber == "M-7");
        Assert.Equal((2, 40m, 14m, "SC-3"), (watered.Rounds, watered.AreaHa, watered.AverageIntervalDays, watered.Canal));

        var dry = await OkAsync<DryListDto>(await admin.GetAsync(U($"/api/sugar/reports/dry-list?companyId={id}&asOf=2026-12-20&daysAhead=7"), Ct));
        var dryRow = dry.Rows.Single(r => r.FieldNumber == "M-7");
        Assert.Equal((new DateOnly(2027, 1, 25), true, new DateOnly(2026, 12, 14), "DryingOff"), (dryRow.PlannedHarvest, dryRow.HarvestFromPlan, dryRow.DryOffFrom, dryRow.Status));

        var observed = await OkAsync<ObservationReportDto>(await admin.GetAsync(U($"/api/sugar/reports/observations?companyId={id}&from=2026-01-01&to=2026-12-31"), Ct));
        var july = observed.WeatherMonths.Single(m => m.Month == "2026-07");
        Assert.Equal((3, 42.5m, 2, "MET-1"), (july.Readings, july.RainfallMm, july.RainDays, july.Station));
        Assert.Equal(2_869m, observed.Yield.Single().EstimatedTonnes);
        Assert.Empty(observed.Growth);

        // The plan taken off the crop.
        field = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U($"/api/sugar/fields/{field.Id}/crops/{crop.Id}/plan"), new { procedureId = (Guid?)null }, Ct));
        // The history says the procedure's code went, not the id beside it. A move to another section, which keeps no code
        // beside its id, shows the two sections by name.
        var north = await OkAsync<FarmSectionDto>(await admin.PostAsJsonAsync(U("/api/sugar/sections"), new { companyId = id, code = "S3", name = "Section 3" }, Ct));
        await OkAsync<CaneFieldDto>(await admin.PutAsJsonAsync(U($"/api/sugar/fields/{field.Id}"), new
        {
            number = "M-7", sectionId = north.Id, grossHa = 22m, netHa = 20m, irrigation = "Furrow", canalId = secondary.Id,
        }, Ct));
        var history = (await admin.GetFromJsonAsync<List<Gebeta.Application.ChangeRecord>>(U($"/api/history/{field.Id}"), Ct))!;
        Assert.Contains(history, h => h.Field == "ProcedureCode" && h.OldValue == "PC-STD");
        Assert.DoesNotContain(history, h => h.Field is "ProcedureId" or "CanalId");
        Assert.Contains(history, h => h.Field == "SectionId" && h.OldValue == "S2 · Section 2" && h.NewValue == "S3 · Section 3");
        Assert.Equal((null, 0m), (field.CurrentCrop!.ProcedureCode, field.CurrentCrop.PlannedCost));
        var estate = await OkAsync<EstateSetupDto>(await admin.GetAsync(U($"/api/sugar/estate-setup?companyId={id}"), Ct));
        Assert.Equal((1, 1, 2, 1), (estate.Procedures.Count, estate.MachineRates.Count, estate.Canals.Count, estate.Stations.Count));
        Assert.Equal((1, 20m), (estate.Canals.Single(c => c.Code == "SC-3").Fields, estate.Canals.Single(c => c.Code == "SC-3").FieldsNetHa));
    }
}
