using Gebeta.Hr.Domain.Jobs;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Tests;

public class BranchOfficeTests
{
    private static readonly Guid Company = Guid.CreateVersion7();

    [Fact]
    public void Without_branches_any_location_is_kept() => Assert.Equal("Wonji farm", BranchOffice.Location([], "  Wonji farm "));

    [Fact]
    public void With_branches_the_location_is_an_active_one_in_its_own_spelling()
    {
        var head = BranchOffice.Create(Company, "Head Office", "Bole, Addis Ababa", null);
        var old = BranchOffice.Create(Company, "Metehara", null, null);
        old.Update("Metehara", null, null, false);
        Assert.Equal("Head Office", BranchOffice.Location([head, old], "head office"));
        Assert.Null(BranchOffice.Location([head, old], " "));
        Assert.Throws<DomainException>(() => BranchOffice.Location([head, old], "Metehara"));
        Assert.Throws<DomainException>(() => BranchOffice.Location([head, old], "Adama"));
    }
}
