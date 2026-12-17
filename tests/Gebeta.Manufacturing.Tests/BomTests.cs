using Gebeta.Manufacturing.Domain.Boms;
using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Tests;

/// <summary>A sugar factory in miniature: cane → juice (milling) → sugar (boiling), with molasses and filter cake.</summary>
public class BomTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly Guid Cane = Guid.CreateVersion7();
    private static readonly Guid Juice = Guid.CreateVersion7();
    private static readonly Guid Sugar = Guid.CreateVersion7();
    private static readonly Guid Lime = Guid.CreateVersion7();
    private static readonly Guid Molasses = Guid.CreateVersion7();
    private static readonly Guid FilterCake = Guid.CreateVersion7();
    private static readonly Guid Mill = Guid.CreateVersion7();
    private static readonly Guid Pan = Guid.CreateVersion7();

    private static Bom JuiceBom() => Bom.Create(Company, Juice, "JUICE", "Mixed juice", "m3", 1, 10m,
        [new BomMaterial(Cane, "CANE", "Sugar cane", "t", 12m, 600m)], [new BomOperation(10, "Milling", Mill, 30m)],
        [new BomOutput(FilterCake, "CAKE", "Filter cake", "t", 0.5m, BomOutputKind.Scrap, 0m)], null);

    // 10 quintals of sugar from 10 m3 of juice and 20 kg of lime, boiled 60 minutes; 3 quintals of molasses at 500.
    private static Bom SugarBom() => Bom.Create(Company, Sugar, "SUGAR", "White sugar", "qt", 1, 10m,
        [new BomMaterial(Juice, "JUICE", "Mixed juice", "m3", 10m, null), new BomMaterial(Lime, "LIME", "Lime", "kg", 20m, 15m)],
        [new BomOperation(10, "Boiling", Pan, 60m)], [new BomOutput(Molasses, "MOL", "Molasses", "qt", 3m, BomOutputKind.ByProduct, 500m)], null);

    [Fact]
    public void A_workstations_hourly_rate_is_the_sum_of_its_components()
    {
        var mill = Workstation.Create(Company, "mill-a", "Mill tandem A", 2,
        [
            new WorkstationCostComponent("Electricity", CostComponentKind.Electricity, 250m, 1.25m, "kWh"), // EEU industrial tariff, per kWh
            new WorkstationCostComponent("Operators", CostComponentKind.Labour, 3m, 60m, "person"),
            new WorkstationCostComponent("Depreciation", CostComponentKind.Depreciation, 1m, 400m, null),
        ]);
        Assert.Equal(("MILL-A", 892.50m), (mill.Code, mill.HourRate));
        Assert.Throws<DomainException>(() => Workstation.Create(Company, "X", "X", 0, []));
    }

    [Fact]
    public void Cost_rolls_up_through_sub_assemblies_and_by_products_are_credited()
    {
        var juice = JuiceBom();
        var sugar = SugarBom();
        decimal? NoValuation(Guid _) => null;
        decimal Rate(Guid w) => w == Mill ? 1_200m : 900m;
        var cost = BomCosting.Roll(sugar, i => i == Juice ? juice : null, NoValuation, Rate);

        // Juice: 12 t cane × 600 = 7,200 + milling 30 min × 1,200/h = 600 − cake 0 = 7,800 for 10 m3 → 780 a m3.
        Assert.Equal((780m, CostSource.SubAssembly, 7_800m), (cost.Materials[0].Rate, cost.Materials[0].Source, cost.Materials[0].Amount));
        Assert.Equal((CostSource.Estimate, 300m), (cost.Materials[1].Source, cost.Materials[1].Amount));
        Assert.Equal(900m, cost.OperatingTotal);  // 60 min × 900/h
        Assert.Equal(1_500m, cost.OutputCreditTotal); // molasses 3 × 500
        Assert.Equal(7_500m, cost.Total);        // 7,800 + 300 + 900 − 1,500
        Assert.Equal(750m, BomCosting.UnitCost(sugar, cost)); // a quintal
    }

    [Fact]
    public void Stock_valuation_comes_before_the_estimate()
    {
        var cost = BomCosting.Roll(SugarBom(), _ => null, i => i == Lime ? 18m : null, _ => 0m);
        Assert.Equal((CostSource.Valuation, 18m), (cost.Materials[1].Source, cost.Materials[1].Rate));
        Assert.Equal(CostSource.None, cost.Materials[0].Source); // juice: no BOM, no valuation, no estimate
    }

    [Fact]
    public void A_bom_that_contains_itself_through_its_materials_is_refused()
    {
        var juice = Bom.Create(Company, Juice, "JUICE", "Mixed juice", "m3", 1, 1m, [new BomMaterial(Sugar, "SUGAR", "White sugar", "qt", 1m, null)], [], [], null);
        Assert.Throws<DomainException>(() => BomCosting.Roll(SugarBom(), i => i == Juice ? juice : i == Sugar ? SugarBom() : null, _ => null, _ => 0m));
    }

    [Fact]
    public void A_bom_is_checked_and_locked_once_submitted()
    {
        Assert.Throws<DomainException>(() => Bom.Create(Company, Sugar, "SUGAR", "Sugar", "qt", 1, 10m, [], [], [], null));
        Assert.Throws<DomainException>(() => Bom.Create(Company, Sugar, "SUGAR", "Sugar", "qt", 1, 10m, [new BomMaterial(Sugar, "SUGAR", "Sugar", "qt", 1m, null)], [], [], null));
        Assert.Throws<DomainException>(() => Bom.Create(Company, Sugar, "SUGAR", "Sugar", "qt", 1, 10m, [new BomMaterial(Lime, "LIME", "Lime", "kg", 1m, null)], [],
            [new BomOutput(Lime, "LIME", "Lime", "kg", 1m, BomOutputKind.Scrap, 0m)], null));

        var sugar = SugarBom();
        Assert.Equal("BOM-SUGAR-001", sugar.Name);
        Assert.Throws<DomainException>(() => sugar.MakeDefault()); // a draft cannot be the default
        sugar.Submit();
        sugar.MakeDefault();
        Assert.Throws<DomainException>(() => sugar.Define(5m, sugar.Materials, sugar.Operations, sugar.Outputs, null));
        var next = sugar.NextVersion(2);
        Assert.Equal(("BOM-SUGAR-002", BomStatus.Draft, false), (next.Name, next.Status, next.IsDefault));
        sugar.Deactivate();
        Assert.False(sugar.IsDefault);
    }
}
