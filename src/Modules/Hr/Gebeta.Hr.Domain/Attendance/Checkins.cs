using System.Globalization;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Attendance;

/// <summary>
/// A company's working time for reading the punches (replaces the shift and working-hours settings the old attendance screens relied on): when the day
/// starts, the grace allowed before someone is late, the normal hours on Monday to Friday and on Saturday, and the unpaid break. Normal hours are at most 8
/// a day and 48 a week (Labour Proclamation 1156/2019, Art. 61); Sunday is the weekly rest day.
/// </summary>
public sealed class AttendancePolicy : Entity
{
    public const decimal MaxHoursPerDay = 8m;
    public const decimal MaxHoursPerWeek = 48m;

    private AttendancePolicy()
    {
    }

    public Guid CompanyId { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public int GraceMinutes { get; private set; }
    public decimal WeekdayHours { get; private set; }
    public decimal SaturdayHours { get; private set; }
    public int BreakMinutes { get; private set; }

    /// <summary>The usual factory week: 8:00 start, 15 minutes' grace, 8 hours Monday to Saturday (48 a week), an hour's lunch.</summary>
    public static AttendancePolicy Default(Guid companyId) => new()
    {
        CompanyId = companyId, StartTime = new TimeOnly(8, 0), GraceMinutes = 15, WeekdayHours = 8m, SaturdayHours = 8m, BreakMinutes = 60,
    };

    public void Change(TimeOnly startTime, int graceMinutes, decimal weekdayHours, decimal saturdayHours, int breakMinutes)
    {
        if (graceMinutes is < 0 or > 120 || breakMinutes is < 0 or > 180)
        {
            throw new DomainException("hr.attendance_policy", "Grace is 0 to 120 minutes and the break 0 to 180 minutes.");
        }

        if (weekdayHours is <= 0 or > MaxHoursPerDay || saturdayHours is < 0 or > MaxHoursPerDay)
        {
            throw new DomainException("hr.attendance_policy", $"Normal hours are at most {MaxHoursPerDay} a day (Art. 61); Saturday may be 0.");
        }

        if ((5 * weekdayHours) + saturdayHours > MaxHoursPerWeek)
        {
            throw new DomainException("hr.attendance_policy", $"Five weekdays of {weekdayHours} and a Saturday of {saturdayHours} make {(5 * weekdayHours) + saturdayHours} hours; the week is at most {MaxHoursPerWeek} (Art. 61).");
        }

        (StartTime, GraceMinutes, WeekdayHours, SaturdayHours, BreakMinutes) = (startTime, graceMinutes, weekdayHours, saturdayHours, breakMinutes);
    }

    /// <summary>Normal hours of a day: none on Sunday and holidays.</summary>
    public decimal HoursOn(DateOnly date, bool holiday) =>
        holiday || date.DayOfWeek == DayOfWeek.Sunday ? 0m : date.DayOfWeek == DayOfWeek.Saturday ? SaturdayHours : WeekdayHours;
}

public enum PunchDirection
{
    Unknown,
    In,
    Out,
}

public enum PunchSource
{
    Device,
    Manual,
}

/// <summary>One punch: an employee at a fingerprint or card device (imported from its log) or recorded by HR (a forgotten punch, a field crew), in local time.</summary>
public sealed class Checkin : Entity
{
    private Checkin()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }

    /// <summary>Addis Ababa time, as the device shows it.</summary>
    public DateTime Time { get; private set; }

    public PunchDirection Direction { get; private set; }
    public PunchSource Source { get; private set; }
    public string? Device { get; private set; }
    public string? Reason { get; private set; }
    public Guid? BatchId { get; private set; }

    public static Checkin FromDevice(Guid companyId, Guid employeeId, DateTime time, PunchDirection direction, string? device, Guid batchId) => new()
    {
        CompanyId = companyId, EmployeeId = employeeId, Time = DateTime.SpecifyKind(time, DateTimeKind.Unspecified), Direction = direction, Source = PunchSource.Device,
        Device = Clip(device, 60), BatchId = batchId,
    };

    public static Checkin Manual(Guid companyId, Guid employeeId, DateTime time, PunchDirection direction, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 300)
        {
            throw new DomainException("hr.checkin_reason", "Say why the punch is recorded by hand (at most 300 characters), for example a forgotten card or work at a site.");
        }

        return new()
        {
            CompanyId = companyId, EmployeeId = employeeId, Time = DateTime.SpecifyKind(time, DateTimeKind.Unspecified), Direction = direction, Source = PunchSource.Manual,
            Reason = reason.Trim(),
        };
    }

    private static string? Clip(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}

/// <summary>A punch read from a device log line, before it is matched to an employee.</summary>
public sealed record DevicePunch(int Line, string Badge, DateTime Time, PunchDirection Direction);

/// <summary>
/// Reads device logs: the ZKTeco <c>attlog.dat</c> export (tab-separated: user id, time, verify mode, state where 0 and 4 are in, 1 and 5 out) and plain CSV
/// (badge, time, optionally IN or OUT). Times are <c>yyyy-MM-dd HH:mm[:ss]</c> or <c>dd/MM/yyyy HH:mm[:ss]</c>, Gregorian, as devices keep them.
/// </summary>
public static class DeviceLog
{
    public const int MaxLines = 50_000;

    private static readonly string[] Formats = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy/MM/dd HH:mm:ss", "yyyy/MM/dd HH:mm", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm",
        "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm"];

    public static (IReadOnlyList<DevicePunch> Punches, IReadOnlyList<(int Line, string Problem)> Problems) Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var punches = new List<DevicePunch>();
        var problems = new List<(int, string)>();
        var lines = text.Split('\n');
        if (lines.Length > MaxLines)
        {
            throw new DomainException("hr.device_log_size", $"A log of at most {MaxLines:N0} lines is imported at a time; split the file by month.");
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var fields = (line.Contains('\t', StringComparison.Ordinal) ? line.Split('\t') : line.Split(',', ';')).Select(f => f.Trim().Trim('"')).ToArray();
            if (fields.Length < 2)
            {
                problems.Add((i + 1, "expected a badge and a time"));
                continue;
            }

            if (!DateTime.TryParseExact(fields[1], Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                if (i == 0)
                {
                    continue; // a heading
                }

                problems.Add((i + 1, $"unreadable time \"{fields[1]}\""));
                continue;
            }

            punches.Add(new DevicePunch(i + 1, fields[0], time, DirectionOf(fields)));
        }

        return (punches, problems);
    }

    private static PunchDirection DirectionOf(string[] fields)
    {
        if (fields.Length > 2)
        {
            switch (fields[2].ToUpperInvariant())
            {
                case "IN" or "I" or "CHECK IN" or "C/IN": return PunchDirection.In;
                case "OUT" or "O" or "CHECK OUT" or "C/OUT": return PunchDirection.Out;
            }
        }

        // ZKTeco attlog: the fourth field is the punch state.
        return fields.Length > 3 ? fields[3] switch { "0" or "4" => PunchDirection.In, "1" or "5" => PunchDirection.Out, _ => PunchDirection.Unknown } : PunchDirection.Unknown;
    }

    /// <summary>A badge matches an employee number exactly, or by its digits (devices usually hold 42 for EMP-00042).</summary>
    public static string? Digits(string s)
    {
        var digits = new string(s.Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
        return digits.Length == 0 ? null : digits;
    }
}

public enum AttendanceDayStatus
{
    Present,
    Late,
    HalfDay,
    MissingPunch,
    Absent,
    OnLeave,
    RestDay,
    Holiday,
}

/// <summary>How a day reads from the punches.</summary>
public sealed record AttendanceDay(Guid EmployeeId, DateOnly Date, DateTime? FirstIn, DateTime? LastOut, int Punches, decimal Hours, decimal NormalHours, int LateMinutes,
    decimal ExtraHours, string? ExtraKind, AttendanceDayStatus Status);

/// <summary>
/// One employee's day from their punches: worked from the first in to the last out (or first to last punch when the device does not say), less the break when
/// the span is long enough to include it. Late after the start time plus grace; less than half the normal hours is a half day; one punch alone is missing its
/// pair. Hours beyond the normal hours are extra (overtime to be approved in Payroll); on Sunday or a holiday every hour is (Art. 68: × 2 and × 2.5).
/// </summary>
public static class AttendanceReader
{
    public static AttendanceDay Read(Guid employeeId, DateOnly date, IReadOnlyList<Checkin> punches, AttendancePolicy policy, bool holiday, bool onLeave)
    {
        ArgumentNullException.ThrowIfNull(punches);
        ArgumentNullException.ThrowIfNull(policy);
        var normal = policy.HoursOn(date, holiday);
        var ordered = punches.OrderBy(p => p.Time).ToList();
        var restKind = holiday ? "Holiday" : date.DayOfWeek == DayOfWeek.Sunday ? "RestDay" : null;
        if (ordered.Count == 0)
        {
            var status = onLeave ? AttendanceDayStatus.OnLeave : holiday ? AttendanceDayStatus.Holiday : normal == 0 ? AttendanceDayStatus.RestDay : AttendanceDayStatus.Absent;
            return new AttendanceDay(employeeId, date, null, null, 0, 0m, normal, 0, 0m, null, status);
        }

        var first = ordered.FirstOrDefault(p => p.Direction == PunchDirection.In) ?? ordered[0];
        var last = ordered.LastOrDefault(p => p.Direction == PunchDirection.Out && p.Time > first.Time) ?? (ordered[^1].Time > first.Time ? ordered[^1] : null);
        if (last is null || (last.Time - first.Time).TotalMinutes < 1)
        {
            return new AttendanceDay(employeeId, date, first.Time, null, ordered.Count, 0m, normal, LateMinutes(first.Time, date, policy, normal), 0m, null,
                onLeave ? AttendanceDayStatus.OnLeave : AttendanceDayStatus.MissingPunch);
        }

        var minutes = (last.Time - first.Time).TotalMinutes;
        if (minutes >= 300)
        {
            minutes -= policy.BreakMinutes; // the lunch break is not working time
        }

        var hours = Math.Round((decimal)Math.Max(0, minutes) / 60m, 2);
        var late = LateMinutes(first.Time, date, policy, normal);
        var extra = Math.Max(0m, hours - normal);
        var kind = extra > 0 ? restKind ?? "Day" : null;
        var read = restKind is not null ? (holiday ? AttendanceDayStatus.Holiday : AttendanceDayStatus.RestDay)
            : onLeave ? AttendanceDayStatus.OnLeave
            : normal > 0 && hours < normal / 2 ? AttendanceDayStatus.HalfDay
            : late > 0 ? AttendanceDayStatus.Late
            : AttendanceDayStatus.Present;
        return new AttendanceDay(employeeId, date, first.Time, last.Time, ordered.Count, hours, normal, late, extra, kind, read);
    }

    /// <summary>
    /// The part of a working day's extra hours worked between 22:00 and 6:00 (night overtime, Art. 68: × 1.75). Extra hours are the last ones worked, so
    /// they run back from the last out; the part of that span at night is night overtime. Not for rest days and holidays, whose rate does not change by night.
    /// </summary>
    public static decimal NightExtraHours(AttendanceDay day)
    {
        ArgumentNullException.ThrowIfNull(day);
        if (day.ExtraKind != "Day" || day.ExtraHours <= 0m || day.LastOut is not { } end)
        {
            return 0m;
        }

        var start = end.AddMinutes(-(double)(day.ExtraHours * 60m));
        var midnight = day.Date.ToDateTime(TimeOnly.MinValue);
        double Overlap(DateTime a, DateTime b) => Math.Max(0, ((end < b ? end : b) - (start > a ? start : a)).TotalMinutes);
        var minutes = Overlap(midnight, midnight.AddHours(6)) + Overlap(midnight.AddHours(22), midnight.AddHours(30));
        return Math.Min(day.ExtraHours, Math.Round((decimal)minutes / 60m, 2));
    }

    private static int LateMinutes(DateTime firstIn, DateOnly date, AttendancePolicy policy, decimal normal)
    {
        if (normal == 0)
        {
            return 0;
        }

        var late = (int)(firstIn - date.ToDateTime(policy.StartTime)).TotalMinutes;
        return late > policy.GraceMinutes ? late : 0;
    }
}

public interface ICheckinRepository
{
    Task<AttendancePolicy?> PolicyAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(AttendancePolicy policy);

    Task<IReadOnlyList<Checkin>> ListAsync(Guid companyId, DateTime from, DateTime to, CancellationToken cancellationToken);
    Task<Checkin?> GetAsync(Guid id, CancellationToken cancellationToken);
    void Add(Checkin checkin);
    void AddRange(IEnumerable<Checkin> checkins);
    void Remove(Checkin checkin);
}
