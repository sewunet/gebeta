using Gebeta.Payroll.Domain.Salary;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Tests;

public class SalaryPaymentDistributionTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Fact]
    public void A_request_applies_only_once_approved_and_only_to_slips_in_its_period()
    {
        var d = SalaryPaymentDistribution.Create(Guid.CreateVersion7(), "SPD-1", Guid.CreateVersion7(), "X", D(2026, 11, 10), null, 2_000.004m, null);
        Assert.Equal(2_000m, d.CashAmount);
        Assert.False(d.AppliesTo(D(2026, 11, 1), D(2026, 11, 30))); // a draft
        d.Approve("hr", DateTimeOffset.UtcNow);
        Assert.True(d.AppliesTo(D(2026, 11, 1), D(2026, 11, 30)));  // starts within the month
        Assert.False(d.AppliesTo(D(2026, 10, 1), D(2026, 10, 31)));
        Assert.True(d.AppliesTo(D(2030, 1, 1), D(2030, 1, 31)));    // open-ended
        Assert.Throws<DomainException>(() => d.Reject("hr", DateTimeOffset.UtcNow, "late"));
        d.Cancel();
        Assert.False(d.IsLive);

        Assert.Throws<DomainException>(() => SalaryPaymentDistribution.Create(Guid.CreateVersion7(), "SPD-2", Guid.CreateVersion7(), "X", D(2026, 11, 10), D(2026, 11, 9), 1m, null));
        Assert.Throws<DomainException>(() => SalaryPaymentDistribution.Create(Guid.CreateVersion7(), "SPD-2", Guid.CreateVersion7(), "X", D(2026, 11, 10), null, 0m, null));
    }
}
