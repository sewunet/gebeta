using Gebeta.Hr.Domain.Leaving;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Tests;

public class SeveranceTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Theory]
    [InlineData(0.5, 15)]      // under a year: in proportion
    [InlineData(1, 30)]        // the first year: 30 days
    [InlineData(4, 60)]        // 30 + 3 × 10
    [InlineData(10.5, 125)]    // 30 + 9.5 × 10
    [InlineData(40, 360)]      // at most 12 months
    public void Severance_days_are_30_for_the_first_year_and_10_for_each_further_year_up_to_12_months(double years, double days) =>
        Assert.Equal((decimal)days, EthiopianSeverance.Days((decimal)years));

    [Theory]
    [InlineData(SeparationReason.Redundancy, 2, true)]
    [InlineData(SeparationReason.DismissalForMisconduct, 20, false)]
    [InlineData(SeparationReason.Resignation, 4.9, false)]
    [InlineData(SeparationReason.Resignation, 5, true)]
    [InlineData(SeparationReason.EndOfContract, 3, false)]
    public void Whether_severance_is_paid_depends_on_the_reason_and_for_resignation_on_service(SeparationReason reason, double years, bool payable) =>
        Assert.Equal(payable, EthiopianSeverance.IsPayable(reason, (decimal)years));

    [Fact]
    public void Redundancy_after_four_years_pays_severance_with_30_more_days_and_unused_leave()
    {
        // Joined 8 July 2022, last day 30 November 2026: 4.40 years; 9,000 a month is 300 a day.
        var s = Separation.Start(Guid.CreateVersion7(), Guid.CreateVersion7(), "Abebe Kebede", D(2022, 7, 8), D(2026, 11, 1), SeparationReason.Redundancy,
            D(2026, 11, 30), 9_000m, ["Store", "Finance"], null, null, null);
        Assert.Equal(4.40m, s.ServiceYears);
        s.Calculate(annualLeaveBalance: 12m, advancesOutstanding: 1_000m);
        Assert.Equal((64m, 30m, 28_200m), (s.SeveranceDays, s.AdditionalDays, s.SeveranceAmount)); // (30 + 3.4 × 10 + 30) × 300
        Assert.Equal((12m, 3_600m, 30_800m), (s.LeaveDays, s.LeavePay, s.NetSettlement));
    }

    [Fact]
    public void Departing_from_the_law_needs_a_reason_and_completion_needs_every_department()
    {
        Assert.Throws<DomainException>(() => Separation.Start(Guid.CreateVersion7(), Guid.CreateVersion7(), "X", D(2024, 1, 1), D(2026, 11, 1),
            SeparationReason.DismissalForMisconduct, D(2026, 11, 30), 5_000m, ["Store"], severanceOverride: true, overrideNote: null, null));
        var s = Separation.Start(Guid.CreateVersion7(), Guid.CreateVersion7(), "X", D(2024, 1, 1), D(2026, 11, 1), SeparationReason.DismissalForMisconduct,
            D(2026, 11, 30), 5_000m, ["Store", "Finance"], severanceOverride: true, overrideNote: "Settlement agreed at the labour court", null);
        Assert.True(s.SeverancePayable);
        s.AssignName("SEP-1");
        s.Submit();
        s.Clear("store", "kebede", DateTimeOffset.UtcNow, "Tools returned");
        var ex = Assert.Throws<DomainException>(() => s.Complete("hr", DateTimeOffset.UtcNow, 0m, 0m));
        Assert.Contains("Finance", ex.Message, StringComparison.Ordinal);
        s.Clear("Finance", "almaz", DateTimeOffset.UtcNow, null);
        s.Complete("hr", DateTimeOffset.UtcNow, 0m, 0m);
        Assert.True(s.IsCompleted);
        Assert.Throws<DomainException>(() => s.Cancel());
    }
}
