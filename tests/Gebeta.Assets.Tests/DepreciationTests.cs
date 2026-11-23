using Gebeta.Assets.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Assets.Tests;

public class DepreciationTests
{
    private static readonly Guid Company = Guid.NewGuid();

    private static AssetCategory Category(DepreciationMethod method = DepreciationMethod.StraightLine, int life = 60, decimal? rate = null) =>
        AssetCategory.Create(Company, "VEH", "Vehicles", method, life, rate, TaxDepreciationClass.OtherBusinessAssets, null, null, null);

    private static Asset InUse(decimal cost, decimal residual, int life, DateOnly start, decimal opening = 0m, DepreciationMethod method = DepreciationMethod.StraightLine,
        decimal? rate = null)
    {
        var asset = Asset.Create(Company, "Isuzu truck", Category(method, life, rate), start, cost, residual, method, life, rate, start, opening, null, null, null, null, null);
        asset.AssignName("AST-2019-00001");
        asset.Submit();
        return asset;
    }

    /// <summary>Charges month by month from the asset's start, as the runs would, until nothing is due.</summary>
    private static List<decimal> Run(Asset asset, bool ethiopian, int months)
    {
        var charges = new List<decimal>();
        var period = AssetPeriod.Containing(asset.DepreciationStart, ethiopian);
        for (var i = 0; i < months; i++, period = period.Next(ethiopian))
        {
            var charge = asset.ChargeFor(period, ethiopian);
            if (charge > 0m)
            {
                asset.Depreciate(charge, period.End);
            }

            charges.Add(charge);
        }

        return charges;
    }

    [Fact]
    public void Straight_line_spreads_cost_less_residual_evenly_and_ends_exactly_at_the_residual_value()
    {
        var truck = InUse(1_200_000m, 120_000m, 36, new DateOnly(2026, 7, 8)); // Hamle 1, 2018
        var charges = Run(truck, ethiopian: true, months: 40);

        Assert.All(charges.Take(36), c => Assert.Equal(30_000m, c));
        Assert.All(charges.Skip(36), c => Assert.Equal(0m, c));
        Assert.Equal(120_000m, truck.BookValue);
        Assert.True(truck.IsFullyDepreciated);
    }

    [Fact]
    public void Rounding_never_leaves_a_cent_over_or_short()
    {
        // Each month spreads what is left over the months left, so the cents even out and the total is exact.
        var laptop = InUse(100_000m, 0m, 3, new DateOnly(2026, 1, 15));
        var charges = Run(laptop, ethiopian: false, months: 4);
        Assert.Equal([33_333.33m, 33_333.34m, 33_333.33m, 0m], charges);
        Assert.Equal(100_000m, charges.Sum());
        Assert.Equal(0m, laptop.BookValue);
    }

    [Fact]
    public void Pagume_belongs_to_Nehase_so_an_Ethiopian_year_has_twelve_charges()
    {
        var mill = InUse(240_000m, 0m, 12, new DateOnly(2025, 7, 8)); // Hamle 1, 2017
        var period = AssetPeriod.Containing(new DateOnly(2025, 9, 8), ethiopian: true); // Pagume 3, 2017
        Assert.Equal(("Nehase 2017", new DateOnly(2025, 9, 10)), (period.Label, period.End));
        Assert.Equal(2, period.MonthNumberFrom(mill.DepreciationStart, ethiopian: true)); // Hamle, then Nehase with Pagume

        var charges = Run(mill, ethiopian: true, months: 13);
        Assert.Equal(12, charges.Count(c => c > 0m));
        Assert.All(charges.Take(12), c => Assert.Equal(20_000m, c));
    }

    [Fact]
    public void An_asset_brought_in_at_cut_over_spreads_what_is_left_over_the_rest_of_its_life()
    {
        // Bought Hamle 2015 for 120,000 over 60 months; 2 years (24 months) depreciated in the old system as 50,000 (not exactly straight line).
        var asset = InUse(120_000m, 0m, 60, new DateOnly(2023, 7, 8), opening: 50_000m);
        var cutOver = AssetPeriod.Containing(new DateOnly(2025, 7, 8), ethiopian: true); // Hamle 2017, two years on: month 25
        Assert.Equal(25, cutOver.MonthNumberFrom(asset.DepreciationStart, ethiopian: true));

        // 70,000 left over 36 months.
        Assert.Equal(1_944.44m, asset.ChargeFor(cutOver, ethiopian: true));
    }

    [Fact]
    public void Declining_balance_charges_a_twelfth_of_the_yearly_rate_on_the_book_value()
    {
        var computers = InUse(100_000m, 0m, 1, new DateOnly(2026, 1, 1), method: DepreciationMethod.DecliningBalance, rate: 25m);
        var charges = Run(computers, ethiopian: false, months: 2);
        Assert.Equal([2_083.33m, 2_039.93m], charges);
    }

    [Fact]
    public void Nothing_is_charged_before_the_start_for_a_draft_or_twice_for_a_month()
    {
        var draft = Asset.Create(Company, "Generator", Category(), new DateOnly(2026, 3, 1), 50_000m, 0m, null, null, null, new DateOnly(2026, 4, 1), 0m, null, null, null, null, null);
        var march = AssetPeriod.Containing(new DateOnly(2026, 3, 10), ethiopian: false);
        Assert.Equal(0m, draft.ChargeFor(march, ethiopian: false));

        draft.AssignName("AST-2018-00002");
        draft.Submit();
        Assert.Equal(0m, draft.ChargeFor(march, ethiopian: false));       // starts in April
        var april = march.Next(ethiopian: false);
        draft.Depreciate(draft.ChargeFor(april, ethiopian: false), april.End);
        Assert.Equal(0m, draft.ChargeFor(april, ethiopian: false));       // April is done
        Assert.True(draft.ChargeFor(april.Next(ethiopian: false), ethiopian: false) > 0m);
    }

    [Fact]
    public void Selling_below_book_value_books_a_loss_and_above_it_a_gain()
    {
        var category = Category();
        var period = AssetPeriod.Containing(new DateOnly(2026, 12, 15), ethiopian: false);

        var sold = InUse(120_000m, 0m, 60, new DateOnly(2025, 1, 1), opening: 48_000m); // book value 72,000
        sold.Dispose(new DateOnly(2026, 12, 15), DisposalMethod.Sale, 80_000m, "1120", "Sold to a contractor", period, depreciationDue: false);
        Assert.Equal([("1590", 48_000m, 0m), ("1120", 80_000m, 0m), ("1500", 0m, 120_000m), ("4250", 0m, 8_000m)], sold.DisposalLines(category, "4250", "6950"));

        var scrapped = InUse(120_000m, 0m, 60, new DateOnly(2025, 1, 1), opening: 48_000m);
        scrapped.Dispose(new DateOnly(2026, 12, 15), DisposalMethod.Scrap, 0m, null, "Burnt out", period, depreciationDue: false);
        var lines = scrapped.DisposalLines(category, "4250", "6950");
        Assert.Equal([("1590", 48_000m, 0m), ("1500", 0m, 120_000m), ("6950", 72_000m, 0m)], lines);
        Assert.Equal(lines.Sum(l => l.Debit), lines.Sum(l => l.Credit));
    }

    [Fact]
    public void Disposal_waits_for_depreciation_and_cannot_fall_in_a_month_already_charged()
    {
        var asset = InUse(60_000m, 0m, 12, new DateOnly(2026, 1, 1));
        var march = AssetPeriod.Containing(new DateOnly(2026, 3, 5), ethiopian: false);
        Assert.Throws<DomainException>(() => asset.Dispose(new DateOnly(2026, 3, 5), DisposalMethod.Scrap, 0m, null, null, march, depreciationDue: true));

        var january = AssetPeriod.Containing(new DateOnly(2026, 1, 1), ethiopian: false);
        asset.Depreciate(asset.ChargeFor(january, ethiopian: false), january.End);
        Assert.Throws<DomainException>(() => asset.Dispose(new DateOnly(2026, 1, 20), DisposalMethod.Scrap, 0m, null, null, january, depreciationDue: false));
        Assert.Throws<DomainException>(() => asset.Dispose(new DateOnly(2026, 3, 5), DisposalMethod.Scrap, 1_000m, "1120", null, march, depreciationDue: false)); // scrap has no proceeds
        Assert.Throws<DomainException>(() => asset.Cancel()); // depreciated: dispose of it instead
    }
}
