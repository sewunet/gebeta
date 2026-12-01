using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Attendance;
using Gebeta.Hr.Domain.Leave;
using Gebeta.Payroll.Contracts;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record GetAttendancePolicyQuery(Guid CompanyId) : IQuery<AttendancePolicyDto>;

public sealed record SetAttendancePolicyCommand(Guid CompanyId, TimeOnly StartTime, int GraceMinutes, decimal WeekdayHours, decimal SaturdayHours, int BreakMinutes)
    : ICommand<AttendancePolicyDto>;

/// <summary>Imports a device log (ZKTeco attlog or CSV) as punches.</summary>
public sealed record ImportPunchesCommand(Guid CompanyId, string Text, string? Device) : ICommand<PunchImportDto>;

/// <summary>Punches recorded by hand for one or more employees at the same time (a forgotten card, a crew working at a site).</summary>
public sealed record RecordPunchesCommand(Guid CompanyId, IReadOnlyList<Guid> EmployeeIds, DateTime Time, PunchDirection Direction, string Reason) : ICommand<int>;

public sealed record DeletePunchCommand(Guid Id) : ICommand<bool>;

/// <summary>How each day reads from the punches, for the employees who punch; with <paramref name="EmployeeId"/>, one employee and their punches.</summary>
public sealed record AttendanceDaysQuery(Guid CompanyId, DateOnly From, DateOnly To, Guid? EmployeeId) : IQuery<AttendanceDaysDto>;

/// <summary>Records the absences and half days the punches show as attendance, which Payroll's payment days count.</summary>
public sealed record ProcessAttendanceCommand(Guid CompanyId, DateOnly From, DateOnly To) : ICommand<AttendanceProcessDto>;

/// <summary>Punches from attendance devices and by hand, read into days against the company's working time (docs/modules/hr.md).</summary>
public sealed class CheckinHandler(
    ICheckinRepository checkins,
    IAttendanceRepository attendance,
    ILeaveRepository leave,
    IEmployeeDirectory employees,
    IEmployeeList employeeList,
    IHolidayCalendar holidays,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<GetAttendancePolicyQuery, AttendancePolicyDto>,
      ICommandHandler<SetAttendancePolicyCommand, AttendancePolicyDto>,
      ICommandHandler<ImportPunchesCommand, PunchImportDto>,
      ICommandHandler<RecordPunchesCommand, int>,
      ICommandHandler<DeletePunchCommand, bool>,
      IQueryHandler<AttendanceDaysQuery, AttendanceDaysDto>,
      ICommandHandler<ProcessAttendanceCommand, AttendanceProcessDto>
{
    public const int MaxDays = 62;

    public async Task<Result<AttendancePolicyDto>> Handle(GetAttendancePolicyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return ToDto(await PolicyAsync(query.CompanyId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<AttendancePolicyDto>> Handle(SetAttendancePolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var policy = await checkins.PolicyAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (policy is null)
        {
            policy = AttendancePolicy.Default(command.CompanyId);
            policy.CreatedAt = clock.GetUtcNow();
            policy.CreatedBy = currentUser.Username;
            checkins.Add(policy);
        }

        try
        {
            policy.Change(command.StartTime, command.GraceMinutes, command.WeekdayHours, command.SaturdayHours, command.BreakMinutes);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        policy.ModifiedAt = clock.GetUtcNow();
        policy.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(policy);
    }

    public async Task<Result<PunchImportDto>> Handle(ImportPunchesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        IReadOnlyList<DevicePunch> punches;
        List<(int Line, string Problem)> problems;
        try
        {
            var parsed = DeviceLog.Parse(command.Text ?? string.Empty);
            (punches, problems) = (parsed.Punches, parsed.Problems.ToList());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (punches.Count == 0)
        {
            return Error.Validation(problems.Count > 0 ? $"No punch could be read; line {problems[0].Line}: {problems[0].Problem}." : "The log is empty.");
        }

        var staff = await employeeList.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        var byNumber = staff.ToDictionary(e => e.Number, StringComparer.OrdinalIgnoreCase);
        var byDigits = staff.Where(e => DeviceLog.Digits(e.Number) is not null).GroupBy(e => DeviceLog.Digits(e.Number)!).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.First());
        var from = punches.Min(p => p.Time);
        var to = punches.Max(p => p.Time);
        var existing = (await checkins.ListAsync(command.CompanyId, from, to, cancellationToken).ConfigureAwait(false)).Select(c => (c.EmployeeId, c.Time)).ToHashSet();
        var now = Now();
        var batch = Guid.NewGuid();
        var unmatched = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var added = new List<Checkin>();
        var duplicates = 0;
        foreach (var p in punches)
        {
            var employee = byNumber.GetValueOrDefault(p.Badge) ?? (DeviceLog.Digits(p.Badge) is { } d ? byDigits.GetValueOrDefault(d) : null);
            if (employee is null)
            {
                unmatched[p.Badge] = unmatched.GetValueOrDefault(p.Badge) + 1;
                continue;
            }

            var day = DateOnly.FromDateTime(p.Time);
            if (p.Time > now.AddHours(1) || day < employee.DateOfJoining || (employee.DateOfLeaving is { } left && day > left))
            {
                problems.Add((p.Line, p.Time > now ? "a time in the future (check the device clock)" : $"{employee.Number} was not employed on {day:yyyy-MM-dd}"));
                continue;
            }

            var time = new DateTime(p.Time.Year, p.Time.Month, p.Time.Day, p.Time.Hour, p.Time.Minute, p.Time.Second, DateTimeKind.Unspecified);
            if (!existing.Add((employee.Id, time)))
            {
                duplicates++; // imported before, or twice in the file
                continue;
            }

            var checkin = Checkin.FromDevice(command.CompanyId, employee.Id, time, p.Direction, command.Device, batch);
            checkin.CreatedAt = clock.GetUtcNow();
            checkin.CreatedBy = currentUser.Username;
            added.Add(checkin);
        }

        checkins.AddRange(added);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new PunchImportDto(added.Count, duplicates, DateOnly.FromDateTime(from), DateOnly.FromDateTime(to),
            unmatched.OrderByDescending(u => u.Value).Take(50).Select(u => new UnmatchedBadgeDto(u.Key, u.Value)).ToList(), unmatched.Values.Sum(),
            problems.OrderBy(p => p.Line).Take(50).Select(p => new PunchProblemDto(p.Line, p.Problem)).ToList(), problems.Count);
    }

    public async Task<Result<int>> Handle(RecordPunchesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var ids = (command.EmployeeIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > 500)
        {
            return Error.Validation("Record punches for 1 to 500 employees at a time.");
        }

        if (command.Time > Now().AddHours(1))
        {
            return Error.Validation("A punch is recorded once it has happened, not for the future.");
        }

        var time = DateTime.SpecifyKind(new DateTime(command.Time.Year, command.Time.Month, command.Time.Day, command.Time.Hour, command.Time.Minute, 0), DateTimeKind.Unspecified);
        var existing = (await checkins.ListAsync(command.CompanyId, time, time, cancellationToken).ConfigureAwait(false)).Select(c => c.EmployeeId).ToHashSet();
        var count = 0;
        foreach (var id in ids)
        {
            var employee = await employees.GetAsync(id, cancellationToken).ConfigureAwait(false);
            if (employee is null || employee.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Employee", id);
            }

            var day = DateOnly.FromDateTime(time);
            if (day < employee.DateOfJoining || (employee.DateOfLeaving is { } left && day > left))
            {
                return Error.Validation($"{employee.FullName} was not employed on {day:yyyy-MM-dd}.");
            }

            if (existing.Contains(id))
            {
                continue;
            }

            Checkin checkin;
            try
            {
                checkin = Checkin.Manual(command.CompanyId, id, time, command.Direction, command.Reason);
            }
            catch (DomainException ex)
            {
                return Error.Validation(ex.Message);
            }

            checkin.CreatedAt = clock.GetUtcNow();
            checkin.CreatedBy = currentUser.Username;
            checkins.Add(checkin);
            count++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return count;
    }

    public async Task<Result<bool>> Handle(DeletePunchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var checkin = await checkins.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (checkin is null || !await access.CanAccessAsync(checkin.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Punch", command.Id);
        }

        if (checkin.Source != PunchSource.Manual)
        {
            return Error.Validation("A punch from a device is what the device recorded and stays; add a punch by hand to correct a day.");
        }

        checkins.Remove(checkin);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<Result<AttendanceDaysDto>> Handle(AttendanceDaysQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var read = await ReadAsync(query.CompanyId, query.From, query.To, query.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        var (days, punches, names) = read.Value;
        var rows = days.Select(d => new AttendanceDayDto(d.EmployeeId, names[d.EmployeeId].Number, names[d.EmployeeId].FullName, d.Date, d.FirstIn, d.LastOut, d.Punches, d.Hours,
            d.NormalHours, d.LateMinutes, d.ExtraHours, d.ExtraKind, d.Status.ToString())).ToList();
        var detail = query.EmployeeId is null ? [] : punches.OrderBy(p => p.Time)
            .Select(p => new PunchDto(p.Id, p.EmployeeId, p.Time, p.Direction.ToString(), p.Source.ToString(), p.Device, p.Reason)).ToList();
        var summary = days.GroupBy(d => d.EmployeeId).Select(g => new AttendanceSummaryDto(g.Key, names[g.Key].Number, names[g.Key].FullName,
            g.Count(d => d.Status is AttendanceDayStatus.Present or AttendanceDayStatus.Late), g.Count(d => d.Status == AttendanceDayStatus.Late), g.Sum(d => d.LateMinutes),
            g.Count(d => d.Status == AttendanceDayStatus.HalfDay), g.Count(d => d.Status == AttendanceDayStatus.Absent), g.Count(d => d.Status == AttendanceDayStatus.MissingPunch),
            g.Sum(d => d.Hours), g.Where(d => d.ExtraKind == "Day").Sum(d => d.ExtraHours), g.Where(d => d.ExtraKind is "RestDay" or "Holiday").Sum(d => d.ExtraHours)))
            .OrderBy(s => s.EmployeeNumber, StringComparer.Ordinal).ToList();
        return new AttendanceDaysDto(query.From, query.To, summary, rows, detail);
    }

    public async Task<Result<AttendanceProcessDto>> Handle(ProcessAttendanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var yesterday = DateOnly.FromDateTime(Now()).AddDays(-1);
        var to = command.To > yesterday ? yesterday : command.To;
        if (to < command.From)
        {
            return Error.Validation("Days are processed once they are over: choose days up to yesterday.");
        }

        var read = await ReadAsync(command.CompanyId, command.From, to, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        var recorded = (await attendance.ListAsync(command.CompanyId, command.From, to, cancellationToken).ConfigureAwait(false)).Select(r => (r.EmployeeId, r.Date)).ToHashSet();
        int absent = 0, half = 0, kept = 0;
        foreach (var day in read.Value.Days.Where(d => d.Status is AttendanceDayStatus.Absent or AttendanceDayStatus.HalfDay))
        {
            if (recorded.Contains((day.EmployeeId, day.Date)))
            {
                kept++; // HR already recorded the day; their word stands
                continue;
            }

            var record = AttendanceRecord.Create(command.CompanyId, day.EmployeeId, day.Date, day.Status == AttendanceDayStatus.Absent ? AttendanceStatus.Absent : AttendanceStatus.HalfDay);
            record.CreatedAt = clock.GetUtcNow();
            record.CreatedBy = currentUser.Username;
            attendance.Add(record);
            if (day.Status == AttendanceDayStatus.Absent)
            {
                absent++;
            }
            else
            {
                half++;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new AttendanceProcessDto(command.From, to, absent, half, kept, read.Value.Days.Count(d => d.Status == AttendanceDayStatus.MissingPunch));
    }

    /// <summary>
    /// Extra hours by the punches between two dates (for Payroll's overtime), read a month at a time: on working days split into day and night overtime,
    /// on Sundays and holidays every hour. Company access is the caller's to check.
    /// </summary>
    public async Task<IReadOnlyList<AttendanceExtraHours>> ExtraHoursAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var result = new List<AttendanceExtraHours>();
        for (var start = from; start <= to; start = start.AddDays(31))
        {
            var end = start.AddDays(30) < to ? start.AddDays(30) : to;
            var read = await ReadAsync(companyId, start, end, null, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure)
            {
                break;
            }

            foreach (var day in read.Value.Days.Where(d => d.ExtraHours > 0m && d.ExtraKind is not null))
            {
                var night = AttendanceReader.NightExtraHours(day);
                if (day.ExtraHours - night > 0m)
                {
                    result.Add(new AttendanceExtraHours(day.EmployeeId, day.Date, day.ExtraKind!, day.ExtraHours - night));
                }

                if (night > 0m)
                {
                    result.Add(new AttendanceExtraHours(day.EmployeeId, day.Date, "Night", night));
                }
            }
        }

        return result;
    }

    /// <summary>Reads every day of the employees who punched in the period (someone who never punches is not marked absent for it).</summary>
    private async Task<Result<(IReadOnlyList<AttendanceDay> Days, IReadOnlyList<Checkin> Punches, IReadOnlyDictionary<Guid, EmployeeInfo> Names)>> ReadAsync(Guid companyId,
        DateOnly from, DateOnly to, Guid? employeeId, CancellationToken cancellationToken)
    {
        if (to < from || to.DayNumber - from.DayNumber >= MaxDays)
        {
            return Error.Validation($"Choose a period of up to {MaxDays} days.");
        }

        var policy = await PolicyAsync(companyId, cancellationToken).ConfigureAwait(false);
        var punches = (await checkins.ListAsync(companyId, from.ToDateTime(TimeOnly.MinValue), to.ToDateTime(TimeOnly.MaxValue), cancellationToken).ConfigureAwait(false))
            .Where(p => employeeId is null || p.EmployeeId == employeeId).ToList();
        var daysOff = await holidays.HolidaysAsync(companyId, from, to, cancellationToken).ConfigureAwait(false);
        var onLeave = (await leave.ListAsync(companyId, from, to, cancellationToken).ConfigureAwait(false)).Where(l => l.DocStatus == DocStatus.Submitted)
            .ToLookup(l => l.EmployeeId);
        var staff = (await employeeList.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.Id);
        var today = DateOnly.FromDateTime(Now());
        var days = new List<AttendanceDay>();
        foreach (var group in punches.GroupBy(p => p.EmployeeId))
        {
            if (!staff.TryGetValue(group.Key, out var employee))
            {
                continue;
            }

            var byDay = group.ToLookup(p => DateOnly.FromDateTime(p.Time));
            var start = employee.DateOfJoining > from ? employee.DateOfJoining : from;
            var end = new[] { to, today, employee.DateOfLeaving ?? DateOnly.MaxValue }.Min();
            for (var d = start; d <= end; d = d.AddDays(1))
            {
                if (d == today && !byDay[d].Any())
                {
                    continue; // the day is not over: nobody is absent yet
                }

                var leaveToday = onLeave[group.Key].Any(l => l.Overlaps(d, d));
                days.Add(AttendanceReader.Read(group.Key, d, byDay[d].ToList(), policy, daysOff.Contains(d), leaveToday));
            }
        }

        return (days.OrderBy(d => staff[d.EmployeeId].Number, StringComparer.Ordinal).ThenBy(d => d.Date).ToList(), punches, staff);
    }

    private async Task<AttendancePolicy> PolicyAsync(Guid companyId, CancellationToken cancellationToken) =>
        await checkins.PolicyAsync(companyId, cancellationToken).ConfigureAwait(false) ?? AttendancePolicy.Default(companyId);

    private DateTime Now() => TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime;

    private static AttendancePolicyDto ToDto(AttendancePolicy p) => new(p.StartTime, p.GraceMinutes, p.WeekdayHours, p.SaturdayHours, p.BreakMinutes,
        (5 * p.WeekdayHours) + p.SaturdayHours);
}

/// <summary>HR's time-clock extra hours for Payroll's overtime sheets (docs/plugin-architecture.md).</summary>
public sealed class HrAttendanceExtraHours(CheckinHandler checkins) : IAttendanceExtraHoursLookup
{
    public Task<IReadOnlyList<AttendanceExtraHours>> ExtraHoursAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        checkins.ExtraHoursAsync(companyId, from, to, cancellationToken);
}
