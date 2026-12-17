using Gebeta.Hr.Domain.Discipline;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Tests;

public class DisciplineTests
{
    private static readonly Guid Company = Guid.CreateVersion7();

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Fact]
    public void A_dismissal_must_be_decided_within_30_working_days_of_learning_of_the_fault()
    {
        var dismissal = DisciplinaryActionType.Create(Company, "Dismissal for theft", DisciplinaryKind.Dismissal, null);

        // Learned on 2 November 2026; 20 November is 16 working days later (Sundays not counted): in time.
        var inTime = DisciplinaryAction.Take(Company, Guid.CreateVersion7(), "X", dismissal, D(2026, 11, 20), D(2026, 11, 1), D(2026, 11, 2), "Took cement from the store", null, null);
        Assert.Null(inTime.ExpiresOn);

        // Learned on 1 October: by 20 November more than 30 working days have passed and the right has lapsed.
        var ex = Assert.Throws<DomainException>(() => DisciplinaryAction.Take(Company, Guid.CreateVersion7(), "X", dismissal, D(2026, 11, 20), D(2026, 9, 30), D(2026, 10, 1),
            "Took cement from the store", null, null));
        Assert.Contains("lapsed", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_warning_expires_after_its_months_and_a_suspension_counts_its_days_in_a_period()
    {
        var warning = DisciplinaryActionType.Create(Company, "Written warning", DisciplinaryKind.WrittenWarning, 6);
        var w = DisciplinaryAction.Take(Company, Guid.CreateVersion7(), "X", warning, D(2026, 11, 20), D(2026, 11, 18), D(2026, 11, 18), "Late five times", null, null);
        Assert.Equal(D(2027, 5, 20), w.ExpiresOn);
        Assert.Throws<DomainException>(() => DisciplinaryAction.Take(Company, Guid.CreateVersion7(), "X", warning, D(2026, 11, 20), D(2026, 11, 18), D(2026, 11, 18),
            "Late", D(2026, 11, 21), D(2026, 11, 22)));

        var suspension = DisciplinaryActionType.Create(Company, "Suspension without pay", DisciplinaryKind.SuspensionWithoutPay, 12);
        var s = DisciplinaryAction.Take(Company, Guid.CreateVersion7(), "X", suspension, D(2026, 11, 27), D(2026, 11, 25), D(2026, 11, 25), "Absent three days",
            D(2026, 11, 28), D(2026, 12, 4));
        Assert.Equal(0, s.SuspensionDaysBetween(D(2026, 11, 1), D(2026, 11, 30))); // a draft does not count
        s.AssignName("DIS-1");
        s.Submit();
        Assert.Equal((3, 4), (s.SuspensionDaysBetween(D(2026, 11, 1), D(2026, 11, 30)), s.SuspensionDaysBetween(D(2026, 12, 1), D(2026, 12, 31))));
    }
}
