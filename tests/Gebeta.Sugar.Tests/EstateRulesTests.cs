using Gebeta.SharedKernel;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Tests;

public class EstateRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Section = Guid.NewGuid();
    private static readonly DateOnly Planted = new(2025, 1, 10);
    private static readonly Variety N14 = Variety.Create(Company, "N14", "N14", null);

    private static readonly FieldOperation Ploughing = FieldOperation.Create(Company, "PLG", "Ploughing", OperationStage.LandPreparation, WorkUnit.Hectare, true, 2_000m);
    private static readonly FieldOperation Fertiliser = FieldOperation.Create(Company, "FRT", "Fertiliser application", OperationStage.Cultivation, WorkUnit.Hectare, true, 900m);
    private static readonly FieldOperation Cutting = FieldOperation.Create(Company, "CUT", "Cane cutting", OperationStage.Harvesting, WorkUnit.Tonne, false, 45m);

    private static CaneField Field(decimal net = 20m, IrrigationMethod irrigation = IrrigationMethod.Furrow) =>
        CaneField.Create(Company, new FieldDetails("W-12", Section, net + 2m, net, null, irrigation, null, null, null, null, null, null));

    private static Machine Tractor() => Machine.Create(Company, "TR-07", "John Deere 6155", MachineKind.Tractor, null, null, 1_250m, 12m);

    private static Machine Disc() => Machine.Create(Company, "DH-02", "Disc harrow", MachineKind.Implement, null, null, 0m, null);

    private static OperationProcedure PlantCane() => OperationProcedure.Create(Company, "pc-std", "Plant cane, standard", ProcedureCrop.PlantCane, null,
    [
        new ProcedureLineInput(Ploughing, 1m, null, -30, 20),
        new ProcedureLineInput(Fertiliser, 1m, 1_000m, 60, 10),
        new ProcedureLineInput(Fertiliser, 1m, 1_000m, 120, 10),
        new ProcedureLineInput(Cutting, 150m, null, 540, 30),
    ]);

    private static FieldJobCard Card(CaneField field, FieldOperation operation, DateOnly date, decimal qty, string number, MachineRate? rate = null,
        Machine? implement = null, Machine? machine = null)
    {
        var card = FieldJobCard.Create(new JobCardDetails(field, operation, date, qty, machine ?? (operation.IsMachineWork ? Tractor() : null), operation.IsMachineWork ? 100m : null,
            operation.IsMachineWork ? 104m : null, 0m, 0m, [], [], null, null, Rate: rate, Implement: implement));
        card.AssignName(number);
        card.Submit();
        return card;
    }

    [Fact]
    public void A_procedure_plans_a_crop_from_its_start_by_its_area_and_the_harvest_comes_from_the_plan()
    {
        var procedure = PlantCane();
        var field = Field();
        var crop = field.Plant(N14, Planted, null, null);
        crop.ApplyPlan(procedure);

        Assert.Equal("PC-STD", crop.ProcedureCode);
        var plough = crop.Plan[0];
        Assert.Equal(Planted.AddDays(-30), plough.From);
        Assert.Equal(Planted.AddDays(-11), plough.To); // 20 days
        Assert.Equal(20m, plough.Qty);                  // 1 pass × 20 ha
        Assert.Equal(40_000m, plough.Cost);             // at the operation's standard rate
        Assert.Equal(3_000m, crop.Plan[3].Qty);         // 150 t a hectare to cut
        Assert.Equal(40_000m + 20_000m + 20_000m + 135_000m, crop.PlannedCost);
        Assert.Equal(Planted.AddDays(540), CropPlanning.PlannedHarvest(crop, 18, 12));

        crop.ClearPlan();
        Assert.Equal(Planted.AddMonths(18), CropPlanning.PlannedHarvest(crop, 18, 12));
    }

    [Fact]
    public void A_ratoon_procedure_does_not_plan_plant_cane_and_land_preparation_may_not_come_before_a_ratoon()
    {
        var crop = Field().Plant(N14, Planted, null, null);
        var ratoon = OperationProcedure.Create(Company, "R1", "Ratoon", ProcedureCrop.Ratoon, null, [new ProcedureLineInput(Fertiliser, 1m, null, 30, 10)]);

        Assert.Equal("sugar.procedure", Assert.Throws<DomainException>(() => crop.ApplyPlan(ratoon)).Code);
        Assert.Throws<DomainException>(() =>
            OperationProcedure.Create(Company, "R2", "Ratoon", ProcedureCrop.Ratoon, null, [new ProcedureLineInput(Ploughing, 1m, null, -10, 5)]));
    }

    [Fact]
    public void Job_cards_fill_the_planned_passes_in_order_and_what_is_past_its_days_and_not_done_is_late()
    {
        var field = Field();
        var crop = field.Plant(N14, Planted, null, null);
        crop.ApplyPlan(PlantCane());
        var cards = new[]
        {
            Card(field, Ploughing, Planted.AddDays(-25), 20m, "FJC-1"),                  // before planting: the bare field's land preparation counts
            Card(field, Fertiliser, Planted.AddDays(62), 20m, "FJC-2"),                  // the first pass
            Card(field, Fertiliser, Planted.AddDays(64), 5m, "FJC-3"),                   // 5 ha of the second
        };

        var (rows, unplanned) = CropPlanning.Progress(crop.Plan, CropPlanning.CardsOf(field, crop, cards), Planted.AddDays(200));

        Assert.Equal(PlanStatus.Done, rows[0].Status);
        Assert.Equal(PlanStatus.Done, rows[1].Status);
        Assert.Equal(5m, rows[2].DoneQty);
        Assert.Equal(PlanStatus.Late, rows[2].Status); // its days ended on day 129
        Assert.Equal(15m, rows[2].RemainingQty);
        Assert.Equal(PlanStatus.NotStarted, rows[3].Status);
        Assert.Empty(unplanned);
    }

    [Fact]
    public void A_machine_rate_with_its_implement_costs_the_hour_and_says_how_long_the_work_should_take()
    {
        var tractor = Tractor();
        var disc = Disc();
        var own = MachineRate.Create(tractor, Ploughing, null, 900m, 150m, 200m, 0.5m, 14m);
        var withDisc = MachineRate.Create(tractor, Ploughing, disc, 900m, 250m, 350m, 0.8m, 16m);
        var rates = new[] { own, withDisc };

        Assert.Same(withDisc, MachineRate.For(rates, tractor.Id, Ploughing.Id, disc.Id));
        Assert.Same(own, MachineRate.For(rates, tractor.Id, Ploughing.Id, null));
        Assert.Null(MachineRate.For(rates, tractor.Id, Fertiliser.Id, null));
        Assert.Equal(1_500m, withDisc.RatePerHour);
        Assert.Equal(1_875m, withDisc.RatePerHa);

        var field = Field();
        field.Plant(N14, Planted, null, null);
        var card = Card(field, Ploughing, Planted.AddDays(5), 4m, "FJC-3", withDisc, disc, tractor);
        Assert.Equal(1_500m, card.MachineRate);
        Assert.Equal(withDisc.Id, card.MachineRateId);
        Assert.Equal(5m, card.ExpectedHours); // 4 ha at 0.8 ha an hour
        Assert.Equal("DH-02", card.ImplementCode);
        Assert.Throws<DomainException>(() => Card(field, Ploughing, Planted.AddDays(6), 4m, "FJC-4", null, Tractor(), tractor)); // a tractor is no implement
    }

    [Fact]
    public void Down_time_is_split_by_kind_and_its_periods_may_not_overlap()
    {
        var tractor = Tractor();
        var day = new DateOnly(2026, 3, 2);
        var record = MachineDowntime.Create(tractor, day,
        [
            new DowntimeLine(DowntimeReason.Breakdown, new TimeOnly(8, 0), new TimeOnly(11, 30), "Hydraulic hose"),
            new DowntimeLine(DowntimeReason.Refuelling, new TimeOnly(13, 0), new TimeOnly(15, 0), null),
            new DowntimeLine(DowntimeReason.Weather, new TimeOnly(15, 0), new TimeOnly(16, 0), "Rain"),
        ], null);

        Assert.Equal(6.5m, record.Hours);
        Assert.Equal(3.5m, record.HoursOf(DowntimeKind.Mechanical));
        Assert.Equal(2m, record.HoursOf(DowntimeKind.Operational));
        Assert.Equal(1m, record.HoursOf(DowntimeKind.NonOperational));
        Assert.Throws<DomainException>(() => MachineDowntime.Create(tractor, day,
        [
            new DowntimeLine(DowntimeReason.Breakdown, new TimeOnly(8, 0), new TimeOnly(11, 0), null),
            new DowntimeLine(DowntimeReason.NoFuel, new TimeOnly(10, 0), new TimeOnly(12, 0), null),
        ], null));

        record.AssignName("MDT-1");
        record.Submit();
        var other = MachineDowntime.Create(tractor, day, [new DowntimeLine(DowntimeReason.NoWork, new TimeOnly(9, 0), new TimeOnly(10, 0), null)], null);
        Assert.Throws<DomainException>(() => other.CheckAgainst([record])); // 9–10 is already down for the breakdown
    }

    [Fact]
    public void A_canal_is_fed_by_one_higher_up()
    {
        var main = Canal.Create(Company, "mc", "Main canal", CanalLevel.Main, null, CanalBank.None, 32m, 10_000m);
        var secondary = Canal.Create(Company, "SC-3", "Secondary 3", CanalLevel.Secondary, main, CanalBank.Left, 6m, 1_200m);

        Assert.Equal("MC", main.Code);
        Assert.Equal(main.Id, secondary.ParentId);
        Assert.Throws<DomainException>(() => Canal.Create(Company, "X", "Wrong way", CanalLevel.Main, secondary, CanalBank.None, null, null));
    }

    [Fact]
    public void Irrigation_is_on_an_irrigated_field_within_its_net_area_and_its_sets_may_not_overlap()
    {
        var field = Field(20m);
        var crop = field.Plant(N14, Planted, null, null);
        var day = Planted.AddDays(30);
        var record = IrrigationRecord.Create(field,
        [
            new IrrigationLine(day, new TimeOnly(6, 0), new TimeOnly(14, 0), 8m),
            new IrrigationLine(day.AddDays(1), new TimeOnly(6, 0), new TimeOnly(18, 0), 12m),
        ], "Abebe", null);

        Assert.Equal(crop.Id, record.CropId);
        Assert.Equal(20m, record.AreaHa);
        Assert.Equal(20m, record.Hours);
        Assert.Equal(day.AddDays(1), record.LastDate);
        Assert.Throws<DomainException>(() => IrrigationRecord.Create(Field(20m, IrrigationMethod.Rainfed), [new IrrigationLine(day, new TimeOnly(6, 0), new TimeOnly(8, 0), 2m)], null, null));
        Assert.Throws<DomainException>(() => IrrigationRecord.Create(field, [new IrrigationLine(day, new TimeOnly(6, 0), new TimeOnly(8, 0), 21m)], null, null));
        Assert.Throws<DomainException>(() => IrrigationRecord.Create(field,
        [
            new IrrigationLine(day, new TimeOnly(6, 0), new TimeOnly(10, 0), 4m),
            new IrrigationLine(day, new TimeOnly(9, 0), new TimeOnly(12, 0), 4m),
        ], null, null));
    }

    [Fact]
    public void A_yield_sample_gives_tonnes_a_hectare_and_growth_pickets_their_average()
    {
        var field = Field();
        var crop = field.Plant(N14, Planted, null, null);
        // 3 rows of 10 m at 1.45 m: 43.5 m²; 520 stalks of 1.2 kg = 624 kg → 143.45 t a hectare.
        var sample = FieldObservation.Create(Company, new ObservationDetails(ObservationKind.YieldEstimate, Planted.AddDays(400), "Tigist", null,
            Yield: new YieldSample(1.45m, 10m, 3, 520, 1.2m)), field, null);
        Assert.Equal(crop.Id, sample.CropId);
        Assert.Equal(143.45m, sample.Tch);
        Assert.Equal(119_540m, sample.StalksPerHa);

        var growth = FieldObservation.Create(Company, new ObservationDetails(ObservationKind.Growth, Planted.AddDays(120), null, null,
            Growth: new GrowthReading([new GrowthPicket(1, 110m, 12), new GrowthPicket(2, 125m, 14), new GrowthPicket(3, 118m, null)], 120m)), field, null);
        Assert.Equal(117.7m, growth.AverageHeightCm);
        Assert.Equal(13m, growth.AverageStalks);

        Assert.Throws<DomainException>(() => FieldObservation.Create(Company, new ObservationDetails(ObservationKind.Growth, Planted.AddDays(120), null, null), field,
            null)); // a growth observation needs its pickets
        Assert.Throws<DomainException>(() => sample.Update(new ObservationDetails(ObservationKind.Smut, Planted.AddDays(400), null, null,
            Smut: new SmutReading(2m, 10, 30, 4)), field, null)); // the kind stays
    }
}
