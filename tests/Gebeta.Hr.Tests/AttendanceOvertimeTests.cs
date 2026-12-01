using Gebeta.Hr.Domain.Attendance;

namespace Gebeta.Hr.Tests;

/// <summary>Night overtime (Art. 68: × 1.75) out of a day's extra hours, which run back from the last out.</summary>
public class AttendanceOvertimeTests
{
    private static readonly Guid Employee = Guid.CreateVersion7();
    private static readonly DateOnly Wednesday = new(2026, 11, 18);

    private static AttendanceDay Day(DateTime lastOut, decimal extra, string? kind = "Day") =>
        new(Employee, Wednesday, Wednesday.ToDateTime(new TimeOnly(7, 0)), lastOut, 2, 8m + extra, 8m, 0, extra, kind, AttendanceDayStatus.Present);

    [Fact]
    public void Extra_hours_ending_before_ten_at_night_are_all_day_overtime() =>
        Assert.Equal(0m, AttendanceReader.NightExtraHours(Day(Wednesday.ToDateTime(new TimeOnly(21, 0)), 4m)));

    [Fact]
    public void The_part_after_ten_at_night_is_night_overtime() =>
        Assert.Equal(1.5m, AttendanceReader.NightExtraHours(Day(Wednesday.ToDateTime(new TimeOnly(23, 30)), 7m)));

    [Fact]
    public void Extra_hours_all_after_ten_are_all_night_overtime() =>
        Assert.Equal(1m, AttendanceReader.NightExtraHours(Day(Wednesday.ToDateTime(new TimeOnly(23, 59)), 1m)));

    [Fact]
    public void Rest_days_and_holidays_keep_their_own_rate_at_night()
    {
        Assert.Equal(0m, AttendanceReader.NightExtraHours(Day(Wednesday.ToDateTime(new TimeOnly(23, 30)), 7m, "RestDay")));
        Assert.Equal(0m, AttendanceReader.NightExtraHours(Day(Wednesday.ToDateTime(new TimeOnly(23, 30)), 7m, "Holiday")));
    }
}
