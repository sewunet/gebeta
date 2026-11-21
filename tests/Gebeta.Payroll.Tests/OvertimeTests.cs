using Gebeta.Payroll.Domain.Overtime;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Tests;

public class OvertimeTests
{
    private static readonly Guid Abebe = Guid.CreateVersion7();
    private static readonly DateOnly Meskel = new(2026, 9, 27); // a Sunday in 2026, but a public holiday wins
    private static bool NoHoliday(DateOnly _) => false;

    private static DateTime At(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0);

    [Fact]
    public void Hours_after_eight_on_a_working_day_are_overtime_and_the_part_after_22_is_at_the_night_rate()
    {
        // Wednesday 18 November 2026: 06:00–17:30 (11.5 h) → 3.5 h day overtime.
        var day = OvertimeCalculator.FromWork([new WorkPeriod(Abebe, At(11, 18, 6), At(11, 18, 17, 30))], NoHoliday);
        Assert.Equal([(OvertimeKind.Day, 3.5m)], day.Select(h => (h.Kind, h.Hours)));

        // Thursday: 14:00–00:30 (10.5 h): the first 8 to 22:00 are normal; 22:00–00:00 is night overtime, and 00:00–00:30 belongs to Friday (normal there).
        var late = OvertimeCalculator.FromWork([new WorkPeriod(Abebe, At(11, 19, 14), At(11, 20, 0, 30))], NoHoliday);
        Assert.Equal([(new DateOnly(2026, 11, 19), OvertimeKind.Night, 2m)], late.Select(h => (h.Date, h.Kind, h.Hours)));
    }

    [Fact]
    public void A_night_shift_is_normal_work_and_only_its_hours_beyond_eight_count()
    {
        // Monday 16 November: 22:00–23:59 and Tuesday 00:00–08:00 split at midnight: each day has less than 8 hours, so no overtime.
        var shift = OvertimeCalculator.FromWork([new WorkPeriod(Abebe, At(11, 16, 22), At(11, 17, 8))], NoHoliday);
        Assert.Empty(shift);
        // Tuesday 00:00–11:00: 8 normal to 08:00, then 3 h day overtime.
        Assert.Equal([(OvertimeKind.Day, 3m)], OvertimeCalculator.FromWork([new WorkPeriod(Abebe, At(11, 17, 0), At(11, 17, 11))], NoHoliday).Select(h => (h.Kind, h.Hours)));
    }

    [Fact]
    public void Every_hour_on_sunday_is_rest_day_overtime_and_every_hour_on_a_public_holiday_is_holiday_overtime()
    {
        var sunday = OvertimeCalculator.FromWork([new WorkPeriod(Abebe, At(11, 22, 8), At(11, 22, 12))], NoHoliday);
        Assert.Equal([(OvertimeKind.RestDay, 4m)], sunday.Select(h => (h.Kind, h.Hours)));
        var meskel = OvertimeCalculator.FromWork([new WorkPeriod(Abebe, At(9, 27, 7), At(9, 27, 13))], d => d == Meskel);
        Assert.Equal([(OvertimeKind.Holiday, 6m)], meskel.Select(h => (h.Kind, h.Hours)));
    }

    [Fact]
    public void Each_kind_has_its_legal_multiplier_and_the_limits_are_flagged()
    {
        Assert.Equal([1.5m, 1.75m, 2m, 2.5m], Enum.GetValues<OvertimeKind>().Select(OvertimeRules.Multiplier));
        var line = new OvertimeLine(Abebe, "EMP-1", "Abebe", new DateOnly(2026, 11, 18), OvertimeKind.Night, 2m, 43.27m, null);
        Assert.Equal(151.45m, line.Amount); // 2 h × 43.27 × 1.75

        var week = Enumerable.Range(16, 5).Select(d => (Abebe, new DateOnly(2026, 11, d), 3m)).Append((Abebe, new DateOnly(2026, 11, 18), 2m)); // 17 h; Wednesday 5 h
        var over = OvertimeRules.OverLimits(week);
        Assert.Contains(over, o => !o.Weekly && o.Date == new DateOnly(2026, 11, 18) && o.Hours == 5m);
        Assert.Contains(over, o => o.Weekly && o.Date == new DateOnly(2026, 11, 16) && o.Hours == 17m);
    }

    [Fact]
    public void A_sheet_has_one_line_per_employee_day_and_kind_and_rest_day_overtime_only_on_sunday()
    {
        OvertimeLine L(DateOnly d, OvertimeKind k, decimal h = 2m) => new(Abebe, "EMP-1", "Abebe", d, k, h, 40m, null);
        var wednesday = new DateOnly(2026, 11, 18);
        Assert.Throws<DomainException>(() => OvertimeSheet.Create(Guid.CreateVersion7(), wednesday, [L(wednesday, OvertimeKind.Day), L(wednesday, OvertimeKind.Day)], null));
        Assert.Throws<DomainException>(() => OvertimeSheet.Create(Guid.CreateVersion7(), wednesday, [L(wednesday, OvertimeKind.RestDay)], null));
        var sheet = OvertimeSheet.Create(Guid.CreateVersion7(), wednesday, [L(wednesday, OvertimeKind.Day), L(wednesday, OvertimeKind.Night, 1m), L(new DateOnly(2026, 11, 22), OvertimeKind.RestDay, 4m)], null);
        Assert.Equal((120m + 70m + 320m, 7m), (sheet.Totals().Single().Amount, sheet.Totals().Single().Hours));
    }
}
