using Gebeta.SharedKernel;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Tests;

public class MillRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Campaign Campaign2019 = Campaign.Create(Company, "2019/20", new DateOnly(2026, 9, 11), new DateOnly(2027, 9, 10));

    /// <summary>Crushing from 1 November: 1,200,000 t of cane to make 132,000 t of sugar in 200 days.</summary>
    private static CrushingSeason Season(DateOnly? ended = null) =>
        CrushingSeason.Create(Campaign2019, new DateOnly(2026, 11, 1), ended, new SeasonPlan(1_200_000m, 132_000m, 200), null);

    private static MillOutput White(decimal bags) => new(Guid.NewGuid(), "PW50", "Plantation white, 50 kg", ProductKind.Sugar, 50m, bags, Guid.NewGuid(), Guid.NewGuid(), 2_900m);

    private static MillOutput Molasses(decimal tonnes) => new(Guid.NewGuid(), "MOL", "Final molasses", ProductKind.Molasses, 1000m, tonnes, null, null, 0m);

    private static MillReportDetails Day(decimal crushed = 5_600m, decimal hours = 21m, decimal received = 5_800m, decimal opening = 1_200m, IReadOnlyList<Stoppage>? stops = null,
        IReadOnlyList<MillOutput>? outputs = null, DateOnly? date = null) =>
        new(Season(), Campaign2019, date ?? new DateOnly(2026, 12, 20), received, opening, crushed, hours,
            stops ?? [new Stoppage(StoppageCause.Mechanical, 2m, "Mill 2 bearing"), new Stoppage(StoppageCause.NoCane, 1m, null)],
            13.2m, 85.5m, 15.1m, outputs ?? [White(12_320m), Molasses(196m)], null);

    [Fact]
    public void A_day_works_out_tcd_time_efficiency_recovery_and_tc_ts_and_what_is_left_in_the_yard()
    {
        var report = DailyMillReport.Create(Company, Day());

        Assert.Equal(1_400m, report.ClosingYard);      // 1,200 + 5,800 − 5,600
        Assert.Equal(6_400m, report.Tcd);              // 5,600 ÷ 21 × 24
        Assert.Equal(87.5m, report.TimeEfficiency);    // 21 ÷ 24
        Assert.Equal(3m, report.StoppageHours);
        Assert.Equal(616m, report.SugarTonnes);        // 12,320 bags × 50 kg
        Assert.Equal(11m, report.Recovery);            // 616 ÷ 5,600
        Assert.Equal(9.09m, report.TcTs);
        Assert.Equal(3.5m, report.MolassesPercent);    // 196 ÷ 5,600
        Assert.Equal(0m, report.BagassePercent);     // none reported
        Assert.True(report.ReceivesStock);             // the white sugar has an item and a warehouse; molasses is only reported
    }

    [Fact]
    public void The_mill_cannot_crush_more_cane_than_it_had_nor_work_more_than_a_day()
    {
        Assert.Throws<DomainException>(() => DailyMillReport.Create(Company, Day(crushed: 7_001m)));                    // 1,200 + 5,800 = 7,000
        Assert.Throws<DomainException>(() => DailyMillReport.Create(Company, Day(hours: 22m)));                         // 22 + 3 stopped
        Assert.Throws<DomainException>(() => DailyMillReport.Create(Company, Day(hours: 0m, stops: [])));               // crushed with no hours
        Assert.Throws<DomainException>(() => DailyMillReport.Create(Company, Day(stops: [new Stoppage(StoppageCause.Cleaning, 0m, null)])));
        Assert.Throws<DomainException>(() => DailyMillReport.Create(Company, Day(outputs: [White(200_000m)])));         // 10,000 t of sugar from 5,600 t of cane
        var twice = White(10m);
        Assert.Throws<DomainException>(() => DailyMillReport.Create(Company, Day(outputs: [twice, twice with { Qty = 5m }])));
        var idle = DailyMillReport.Create(Company, Day(crushed: 0m, hours: 0m, stops: [new Stoppage(StoppageCause.NoPowerOrSteam, 24m, "Boiler down")], outputs: []));
        Assert.Equal((7_000m, (decimal?)null, 0m), (idle.ClosingYard, idle.Tcd, idle.TimeEfficiency));
    }

    [Fact]
    public void A_report_is_made_only_for_a_day_of_crushing()
    {
        Assert.Throws<DomainException>(() => DailyMillReport.Create(Company, Day(date: new DateOnly(2026, 10, 31))));
        var ended = Season(new DateOnly(2027, 5, 31));
        Assert.Throws<DomainException>(() => ended.EnsureCrushingOn(new DateOnly(2027, 6, 1), Campaign2019));
        ended.EnsureCrushingOn(new DateOnly(2027, 5, 31), Campaign2019);
        var notStarted = CrushingSeason.Create(Campaign2019, null, null, new SeasonPlan(0m, 0m, 0), null);
        Assert.Throws<DomainException>(() => notStarted.EnsureCrushingOn(new DateOnly(2026, 12, 1), Campaign2019));
    }

    [Fact]
    public void The_season_plan_gives_the_recovery_and_tcd_to_compare_with()
    {
        var season = Season();
        Assert.Equal((11m, 6_000m), (season.PlanRecovery, season.PlanTcd));
        Assert.Throws<DomainException>(() => CrushingSeason.Create(Campaign2019, new DateOnly(2026, 9, 1), null, new SeasonPlan(1m, 0m, 1), null)); // before the campaign
        Assert.Throws<DomainException>(() => CrushingSeason.Create(Campaign2019, null, new DateOnly(2027, 5, 1), new SeasonPlan(1m, 0m, 1), null)); // ended, never started
        Assert.Throws<DomainException>(() => CrushingSeason.Create(Campaign2019, new DateOnly(2026, 11, 1), new DateOnly(2026, 10, 1), new SeasonPlan(1m, 0m, 1), null));
        Assert.Throws<DomainException>(() => CrushingSeason.Create(Campaign2019, null, null, new SeasonPlan(100m, 200m, 10), null)); // more sugar than cane
    }

    [Fact]
    public void A_submitted_report_keeps_its_yard_and_a_draft_is_worked_out_again()
    {
        var report = DailyMillReport.Create(Company, Day());
        report.Restate(6_000m, 1_000m);
        Assert.Equal(1_400m, report.ClosingYard);
        Assert.Throws<DomainException>(() => report.Restate(100m, 0m)); // 5,600 t crushed from 100 t
        report.AssignName("DMR-1");
        report.Submit();
        Assert.Throws<DomainException>(() => report.Restate(6_000m, 1_000m));
    }

    [Fact]
    public void A_product_is_received_into_a_warehouse_only_through_its_item()
    {
        Assert.Throws<DomainException>(() => MillProduct.Create(Company, new MillProductDetails("PW50", "White", ProductKind.Sugar, 50m, 2_900m, Guid.NewGuid()), null, null));
        Assert.Throws<DomainException>(() => MillProduct.Create(Company, new MillProductDetails("PW50", "White", ProductKind.Sugar, 0m, 2_900m, null), null, null));
        var molasses = MillProduct.Create(Company, new MillProductDetails(" mol ", "Final molasses", ProductKind.Molasses, 1000m, 0m, null), null, null);
        Assert.Equal(("MOL", (Guid?)null), (molasses.Code, molasses.WarehouseId));
    }
}
