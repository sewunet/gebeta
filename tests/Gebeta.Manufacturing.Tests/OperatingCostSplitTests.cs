using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Tests;

public class OperatingCostSplitTests
{
    [Fact]
    public void Machine_time_is_split_over_the_components_accounts_and_the_cents_add_up()
    {
        var centre = Guid.CreateVersion7();
        var mill = Workstation.Create(Guid.CreateVersion7(), "MILL", "Mill", 1,
        [
            new("Electricity", CostComponentKind.Electricity, 250m, 2.29m, "kWh", "6300", centre), // 572.50 an hour
            new("Operators", CostComponentKind.Labour, 3m, 61.11m, null),                       // 183.33, to 5200
            new("Depreciation", CostComponentKind.Depreciation, 1m, 100m, null, " 6600 "),          // 100.00
        ]);
        Assert.Equal("6600", mill.Components[2].AccountCode);

        // 7 minutes: 855.83 × 7 / 60 = 99.85 in all, shared by cost per hour; the largest share (electricity) takes the rounding.
        var split = OperatingCostSplit.Split(mill, 7m);
        Assert.Equal(99.85m, split.Values.Sum());
        Assert.Equal((21.39m, 11.67m), (split[new AbsorptionAccount(null, null)], split[new AbsorptionAccount("6600", null)]));
        Assert.Equal(66.79m, split[new AbsorptionAccount("6300", centre)]);

        Assert.Throws<DomainException>(() => Workstation.Create(Guid.CreateVersion7(), "X", "X", 1, [new("Fuel", CostComponentKind.Fuel, 1m, 1m, null, "62-00")]));
    }
}
