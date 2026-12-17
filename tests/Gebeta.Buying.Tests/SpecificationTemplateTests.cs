using Gebeta.Buying.Domain.Tenders;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Tests;

public class SpecificationTemplateTests
{
    private static SpecificationTemplate Bag() => SpecificationTemplate.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "PP-BAG-50", "Woven PP bag, 50 kg",
        [new SpecificationComponent(" Fabric weight ", "At least 80 g/m²", 40m), new SpecificationComponent("Tensile strength", " ", 35.5m)]);

    [Fact]
    public void Components_are_trimmed_and_totalled_and_become_tender_criteria_named_by_item_when_the_tender_has_several_items()
    {
        var bag = Bag();
        Assert.Equal(75.5m, bag.TotalPoints);
        Assert.Equal(("Fabric weight", (string?)null), (bag.Components[0].Component, bag.Components[1].RecommendedSpec));
        Assert.Equal(["Fabric weight", "Tensile strength"], bag.Criteria(prefixWithItem: false).Select(c => c.Name));
        Assert.Equal(["PP-BAG-50: Fabric weight", "PP-BAG-50: Tensile strength"], bag.Criteria(prefixWithItem: true).Select(c => c.Name));
    }

    [Theory]
    [InlineData("Fabric weight", "fabric WEIGHT", 10)] // duplicate name
    [InlineData("Fabric weight", "", 10)] // blank name
    [InlineData("Fabric weight", "Width", 0)] // no points
    [InlineData("Fabric weight", "Width", 2.555)] // more than two decimals
    public void Names_must_be_unique_and_points_positive(string first, string second, double points)
    {
        var bag = Bag();
        Assert.Throws<DomainException>(() => bag.Change([new SpecificationComponent(first, null, 10m), new SpecificationComponent(second, null, (decimal)points)]));
        Assert.Throws<DomainException>(() => bag.Change([]));
        Assert.Equal(2, bag.Components.Count); // unchanged
    }
}
