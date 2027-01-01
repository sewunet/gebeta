using Gebeta.SharedKernel;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Tests;

public class SugarRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Section = Guid.NewGuid();
    private static readonly DateOnly Planted = new(2025, 1, 10);
    private static readonly TimeSpan Eat = TimeSpan.FromHours(3);

    private static readonly Variety N14 = Variety.Create(Company, "n14", "N14", null);

    private static CaneField Field(decimal net = 20m) =>
        CaneField.Create(Company, new FieldDetails(" w-12 ", Section, net + 2m, net, "Vertisol", IrrigationMethod.Furrow, "C3", null, 8.54m, 39.27m, null, null));

    private static FieldOperation Operation(OperationStage stage = OperationStage.Cultivation, bool machine = true, WorkUnit unit = WorkUnit.Hectare) =>
        FieldOperation.Create(Company, "FRT", "Fertiliser application", stage, unit, machine, 900m);

    private static Machine Tractor(string code = "TR-07") => Machine.Create(Company, code, "John Deere 6155", MachineKind.Tractor, "3-12345", "FA-0091", 1_250m, 12m);

    private static FieldJobCard Card(CaneField field, DateOnly date, decimal start, decimal end, Machine? machine = null, string number = "FJC-1")
    {
        var card = FieldJobCard.Create(new JobCardDetails(field, Operation(), date, 5m, machine ?? Tractor(), start, end, 40m, 95m,
            [new LabourLine("Gang 4", 6, 1m, LabourBasis.Day, 150m)], [], null, null));
        card.AssignName(number);
        return card;
    }

    private static WeighbridgeTicket Ticket(CaneField field, DateTimeOffset weighed, decimal gross = 32_400m, decimal tare = 12_150m, DateTimeOffset? burnt = null,
        HarvestMethod method = HarvestMethod.BurntManual)
    {
        var ticket = WeighbridgeTicket.Create(new TicketDetails(field, weighed, method, method == HarvestMethod.BurntManual ? burnt ?? weighed.AddHours(-20) : null, null,
            "3-a5555 aa", "TL-2", "Kebede", gross, tare, SugarSettings.DefaultStaleAfterHours, null));
        ticket.AssignName("WBT-1");
        return ticket;
    }

    private static DateTimeOffset At(int year, int month, int day, int hour = 10) => new(year, month, day, hour, 0, 0, Eat);

    [Fact]
    public void A_field_number_is_kept_in_upper_case_and_the_net_area_may_not_pass_the_gross()
    {
        Assert.Equal("W-12", Field().Number);
        Assert.Throws<DomainException>(() => CaneField.Create(Company, new FieldDetails("W-1", Section, 10m, 11m, null, IrrigationMethod.Furrow, null, null, null, null, null, null)));
    }

    [Fact]
    public void A_field_has_one_crop_at_a_time_and_plant_cane_is_cycle_0()
    {
        var field = Field();
        var crop = field.Plant(N14, Planted, null, 140m);

        Assert.Equal(0, crop.Cycle);
        Assert.Equal(20m, crop.AreaHa);
        Assert.Same(crop, field.CurrentCrop);
        Assert.Equal("sugar.field_in_crop", Assert.Throws<DomainException>(() => field.Plant(N14, Planted.AddDays(5), null, null)).Code);
        Assert.Throws<DomainException>(() => Field().Plant(N14, Planted, 25m, null)); // more than the net area
    }

    [Fact]
    public void The_first_load_starts_the_harvest_and_the_yield_is_tonnes_over_the_area()
    {
        var field = Field();
        var crop = field.Plant(N14, Planted, null, 140m);
        var ticket = Ticket(field, At(2026, 7, 1));

        Assert.Equal(crop.Id, ticket.CropId);
        Assert.Equal(20.25m, ticket.NetTonnes);
        crop.AddLoad(ticket.NetTonnes, ticket.PostingDate);
        crop.AddLoad(2_779.75m, new DateOnly(2026, 7, 9));

        Assert.Equal(CropStatus.Harvesting, crop.Status);
        Assert.Equal(new DateOnly(2026, 7, 1), crop.HarvestStartedOn);
        Assert.Equal(140m, crop.Tch); // 2,800 t over 20 ha
        Assert.Null(crop.Tchm);       // not until the harvest is finished
    }

    [Fact]
    public void Finishing_the_harvest_gives_tchm_and_the_ratoon_carries_on_the_stools()
    {
        var field = Field();
        var crop = field.Plant(N14, Planted, null, null);
        crop.AddLoad(2_800m, new DateOnly(2026, 7, 9));

        Assert.Throws<DomainException>(() => field.FinishHarvest(new DateOnly(2026, 7, 8), new DateOnly(2026, 7, 9))); // before the last load
        field.FinishHarvest(new DateOnly(2026, 7, 10), new DateOnly(2026, 7, 9));

        Assert.Equal(CropStatus.Harvested, crop.Status);
        Assert.Equal(17.9m, crop.AgeMonths(new DateOnly(2027, 1, 1))); // age stops at the harvest
        Assert.Equal(7.80m, crop.Tchm); // 140 TCH over 17.94 months (546 days)

        var ratoon = field.Ratoon(null, 120m);
        Assert.Equal(1, ratoon.Cycle);
        Assert.Equal("N14", ratoon.VarietyCode);
        Assert.Equal(new DateOnly(2026, 7, 10), ratoon.StartedOn);
        Assert.Equal("ratoon 1", ratoon.Label);
        Assert.Throws<DomainException>(() => crop.AddLoad(10m, new DateOnly(2026, 7, 11))); // a harvested crop takes no more cane
    }

    [Fact]
    public void A_harvest_is_taken_back_only_while_no_ratoon_has_started()
    {
        var field = Field();
        var crop = field.Plant(N14, Planted, null, null);
        crop.AddLoad(100m, new DateOnly(2026, 7, 9));
        field.FinishHarvest(new DateOnly(2026, 7, 10), null);
        field.ReopenHarvest();
        Assert.Equal(CropStatus.Harvesting, crop.Status);

        field.FinishHarvest(new DateOnly(2026, 7, 10), null);
        field.Ratoon(null, null);
        Assert.Throws<DomainException>(() => field.ReopenHarvest());
    }

    [Fact]
    public void Cancelling_the_only_load_sets_the_crop_growing_again()
    {
        var field = Field();
        var crop = field.Plant(N14, Planted, null, null);
        crop.AddLoad(20m, new DateOnly(2026, 7, 1));
        crop.RemoveLoad(20m, () => null);

        Assert.Equal(CropStatus.Growing, crop.Status);
        Assert.Null(crop.HarvestStartedOn);
        Assert.Equal(0m, crop.Tonnes);
    }

    [Fact]
    public void A_job_card_costs_machine_hours_fuel_and_labour()
    {
        var field = Field();
        field.Plant(N14, Planted, null, null);
        var card = Card(field, new DateOnly(2025, 3, 1), 1_200m, 1_207.5m);

        Assert.Equal(7.5m, card.Hours);
        Assert.Equal(9_375m, card.MachineCost); // 7.5 h × 1,250
        Assert.Equal(3_800m, card.FuelCost);    // 40 l × 95
        Assert.Equal(900m, card.LabourCost);    // 6 workers × 1 day × 150
        Assert.Equal(14_075m, card.TotalCost);
        Assert.Equal(field.CurrentCrop!.Id, card.CropId);
    }

    [Theory]
    [InlineData(1_200, 1_200)] // no hours
    [InlineData(1_200, 1_190)] // meter backwards
    [InlineData(1_200, 1_225)] // more than a day
    public void The_hour_meter_must_rise_by_at_most_a_day(int start, int end)
    {
        var field = Field();
        field.Plant(N14, Planted, null, null);
        Assert.Equal("sugar.meter", Assert.Throws<DomainException>(() => Card(field, new DateOnly(2025, 3, 1), start, end)).Code);
    }

    [Fact]
    public void One_machine_cannot_work_the_same_hours_on_two_cards()
    {
        var field = Field();
        field.Plant(N14, Planted, null, null);
        var tractor = Tractor();
        var first = Card(field, new DateOnly(2025, 3, 1), 1_200m, 1_208m, tractor, "FJC-1");
        first.Submit();

        var overlapping = Card(field, new DateOnly(2025, 3, 1), 1_206m, 1_212m, tractor, "FJC-2");
        Assert.Equal("sugar.meter_overlap", Assert.Throws<DomainException>(() => overlapping.CheckMeterAgainst([first])).Code);

        var after = Card(field, new DateOnly(2025, 3, 2), 1_208m, 1_214m, tractor, "FJC-3");
        after.CheckMeterAgainst([first]); // starts where the other ended
    }

    [Fact]
    public void Only_land_preparation_is_done_on_a_bare_field_and_machine_work_needs_a_machine()
    {
        var bare = Field();
        Assert.Equal("sugar.no_crop", Assert.Throws<DomainException>(() =>
            FieldJobCard.Create(new JobCardDetails(bare, Operation(), new DateOnly(2025, 1, 1), 5m, Tractor(), 10m, 15m, 0m, 0m, [], [], null, null))).Code);

        var ploughing = FieldJobCard.Create(new JobCardDetails(bare, Operation(OperationStage.LandPreparation), new DateOnly(2025, 1, 1), 5m, Tractor(), 10m, 15m, 0m, 0m,
            [], [], null, null));
        Assert.Null(ploughing.CropId);

        Assert.Equal("sugar.machine_required", Assert.Throws<DomainException>(() =>
            FieldJobCard.Create(new JobCardDetails(bare, Operation(OperationStage.LandPreparation), new DateOnly(2025, 1, 1), 5m, null, null, null, 0m, 0m,
                [new LabourLine("Gang 1", 4, 1m, LabourBasis.Day, 150m)], [], null, null))).Code);
    }

    [Fact]
    public void Materials_issued_from_stock_take_the_stock_valuation()
    {
        var field = Field();
        field.Plant(N14, Planted, null, null);
        var urea = Guid.NewGuid();
        var card = FieldJobCard.Create(new JobCardDetails(field, Operation(machine: false), new DateOnly(2025, 3, 1), 5m, null, null, null, 0m, 0m, [],
            [new MaterialLine(urea, "UREA", "Urea 50 kg", "Bag", 10m, 0m, Guid.NewGuid())], null, null));

        Assert.True(card.IssuesStock);
        card.RecordIssue(Guid.NewGuid(), "STE-2025-00001", new Dictionary<Guid, decimal> { [urea] = 3_400m });
        Assert.Equal(34_000m, card.MaterialCost);
    }

    [Fact]
    public void A_ticket_needs_gross_over_tare_and_burnt_cane_weighed_late_is_stale()
    {
        var field = Field();
        field.Plant(N14, Planted, null, null);
        Assert.Equal("sugar.weights", Assert.Throws<DomainException>(() => Ticket(field, At(2026, 7, 1), 12_000m, 12_150m)).Code);

        var fresh = Ticket(field, At(2026, 7, 1), burnt: At(2026, 6, 30));
        Assert.Equal(24m, fresh.HoursSinceBurn);
        Assert.False(fresh.IsStale);

        var stale = Ticket(field, At(2026, 7, 3, 12), burnt: At(2026, 7, 1, 6));
        Assert.Equal(54m, stale.HoursSinceBurn);
        Assert.True(stale.IsStale);

        var green = Ticket(field, At(2026, 7, 3), method: HarvestMethod.GreenManual);
        Assert.Null(green.HoursSinceBurn);
        Assert.False(green.IsStale);
    }

    [Fact]
    public void A_ticket_falls_on_the_day_in_addis_ababa_time()
    {
        var field = Field();
        field.Plant(N14, Planted, null, null);
        var lateNight = Ticket(field, new DateTimeOffset(2026, 6, 30, 22, 30, 0, TimeSpan.Zero), method: HarvestMethod.GreenManual); // 01:30 on 1 July in Addis Ababa
        Assert.Equal(new DateOnly(2026, 7, 1), lateNight.PostingDate);
        Assert.Equal("3-A5555 AA", lateNight.Haulage);
    }

    [Fact]
    public void A_ticket_needs_a_crop_on_the_field()
    {
        Assert.Equal("sugar.no_crop", Assert.Throws<DomainException>(() => Ticket(Field(), At(2026, 7, 1))).Code);
    }

    [Fact]
    public void An_abandoned_crop_frees_the_field_for_replanting()
    {
        var field = Field();
        field.Plant(N14, Planted, null, null);
        field.Abandon(new DateOnly(2025, 6, 1), "Burnt by a grass fire");

        Assert.Null(field.CurrentCrop);
        Assert.Throws<DomainException>(() => field.Ratoon(null, null)); // nothing was harvested
        Assert.Throws<DomainException>(() => field.Plant(N14, new DateOnly(2025, 5, 30), null, null)); // before the loss
        Assert.Equal(1, field.Plant(N14, new DateOnly(2025, 7, 1), null, null).Cycle + 1);
    }

    [Fact]
    public void Campaigns_overlap_when_their_dates_meet()
    {
        var first = Campaign.Create(Company, "2017/18", new DateOnly(2024, 9, 11), new DateOnly(2025, 9, 10));
        var next = Campaign.Create(Company, "2018/19", new DateOnly(2025, 9, 11), new DateOnly(2026, 9, 10));
        var wrong = Campaign.Create(Company, "2018/19b", new DateOnly(2025, 9, 1), new DateOnly(2026, 9, 10));

        Assert.False(first.Overlaps(next));
        Assert.True(first.Overlaps(wrong));
        Assert.Throws<DomainException>(() => Campaign.Create(Company, "x", new DateOnly(2025, 1, 1), new DateOnly(2024, 1, 1)));
    }
}
