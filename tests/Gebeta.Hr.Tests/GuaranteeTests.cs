using Gebeta.Hr.Domain.Guarantees;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Tests;

public class GuaranteeTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly Guid Cashier = Guid.CreateVersion7();

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static Guarantor Person(DateOnly born) => new("Almaz Kebede", born, "Kirkos", "08", null, "1123", "0911000000", "Ethio Telecom", 18_000m);

    [Fact]
    public void A_guarantor_must_be_of_full_age_and_witnesses_are_other_employees_once_each()
    {
        var deed = CollateralType.Create(Company, "House title deed");

        // Turns 18 the day after the guarantee: refused; on the day: accepted.
        var minor = Assert.Throws<DomainException>(() => EmployeeGuarantee.OfEmployee(Company, Cashier, "Cashier", D(2026, 11, 27), Person(D(2008, 11, 28)), null, null, null, [], null));
        Assert.Contains("18", minor.Message, StringComparison.Ordinal);
        var witness = new GuaranteeWitness(Guid.CreateVersion7(), "Witness", D(2026, 11, 27));
        var g = EmployeeGuarantee.OfEmployee(Company, Cashier, "Cashier", D(2026, 11, 27), Person(D(2008, 11, 27)), deed, 2_500_000m, "Kirkos, house 1123", [witness], null);
        Assert.Equal(("House title deed", 1), (g.CollateralTypeName, g.Witnesses.Count));

        Assert.Throws<DomainException>(() => EmployeeGuarantee.OfEmployee(Company, Cashier, "Cashier", D(2026, 11, 27), Person(D(1980, 1, 1)), null, null, null,
            [new GuaranteeWitness(Cashier, "Cashier", D(2026, 11, 27))], null));
        Assert.Throws<DomainException>(() => EmployeeGuarantee.OfEmployee(Company, Cashier, "Cashier", D(2026, 11, 27), Person(D(1980, 1, 1)), null, null, null,
            [witness, witness], null));
        Assert.Throws<DomainException>(() => EmployeeGuarantee.OfEmployee(Company, Cashier, "Cashier", D(2026, 11, 27), Person(D(1980, 1, 1)), null, 100_000m, null, [], null));
    }

    [Fact]
    public void A_released_guarantee_stays_on_record_and_cannot_be_cancelled()
    {
        var g = EmployeeGuarantee.ForOthers(Company, Cashier, "Cashier", D(2026, 11, 2), "Awash Bank, Bole branch", null, "Kebede Alemu", 200_000m, null);
        Assert.Throws<DomainException>(() => g.Release(D(2026, 11, 3), "Loan repaid", "hr")); // a draft is not active
        g.AssignName("GUA-1");
        g.Submit();
        Assert.True(g.IsActive);
        Assert.Throws<DomainException>(() => g.Release(D(2026, 11, 1), "Loan repaid", "hr")); // before it was given
        g.Release(D(2026, 11, 20), "Loan repaid", "hr");
        Assert.False(g.IsActive);
        Assert.Throws<DomainException>(g.Cancel);
    }
}
