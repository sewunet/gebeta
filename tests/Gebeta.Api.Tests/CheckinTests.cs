using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A fingerprint device log imported and read into days: late, half day, missing punch, absent, extra hours, Sunday work; absences recorded for Payroll.</summary>
public class CheckinTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_device_log_is_read_into_days_and_absences_go_to_attendance()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Punch PLC", Ct);
        var id = company.Id;
        async Task<EmployeeDto> Hire(string first) => await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = first, fatherName = "Kebede", gender = "Male", dateOfJoining = "2025-07-08" }, Ct));
        var abebe = await Hire("Abebe");
        var hana = await Hire("Hana");
        var digits = int.Parse(abebe.Number.Where(char.IsAsciiDigit).ToArray(), System.Globalization.CultureInfo.InvariantCulture); // the device holds 42 for EMP-00042

        // Working time: 8:00, 15 minutes' grace, 8 hours Monday to Friday and 4 on Saturday (44 a week), an hour's lunch. A 9-hour weekday is refused (Art. 61).
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U("/api/hr/attendance-policy"),
            new { companyId = id, startTime = "08:00", graceMinutes = 15, weekdayHours = 9m, saturdayHours = 4m, breakMinutes = 60 }, Ct)).StatusCode);
        var policy = await OkAsync<AttendancePolicyDto>(await admin.PutAsJsonAsync(U("/api/hr/attendance-policy"),
            new { companyId = id, startTime = "08:00", graceMinutes = 15, weekdayHours = 8m, saturdayHours = 4m, breakMinutes = 60 }, Ct));
        Assert.Equal(44m, policy.WeeklyHours);

        // ZKTeco attlog for the week of Monday 2026-11-16 (state 0 in, 1 out), with a CSV line for Hana, an unknown badge, a bad line and a repeat.
        var log = string.Join('\n',
            $"{digits}\t2026-11-16 07:55:10\t1\t0\t1\t0", $"{digits}\t2026-11-16 17:00:00\t1\t1\t1\t0", // 9 h less lunch = 8: present
            $"{digits}\t2026-11-17 08:40:00\t1\t0\t1\t0", $"{digits}\t2026-11-17 17:00:00\t1\t1\t1\t0", // 40 minutes late, 7.33 h
            $"{digits}\t2026-11-18 08:00:00\t1\t0\t1\t0", $"{digits}\t2026-11-18 11:00:00\t1\t1\t1\t0", // 3 h: half day
            $"{digits}\t2026-11-19 07:58:00\t1\t0\t1\t0",                                                 // no out: missing punch
            // 2026-11-20: nothing: absent
            $"{digits}\t2026-11-21 08:00:00\t1\t0\t1\t0", $"{digits}\t2026-11-21 14:00:00\t1\t1\t1\t0", // Saturday 6 h less lunch = 5: 1 extra
            $"{digits}\t2026-11-22 08:00:00\t1\t0\t1\t0", $"{digits}\t2026-11-22 12:00:00\t1\t1\t1\t0", // Sunday 4 h: rest-day hours
            $"{hana.Number},2026-11-16 08:05,IN", $"{hana.Number},2026-11-16 20:00,OUT",                 // 11.92 h less lunch = 10.92: 2.92 extra
            "9999\t2026-11-16 08:00:00\t1\t0\t1\t0", "9999\t2026-11-17 08:00:00\t1\t0\t1\t0",            // nobody
            $"{digits}\tyesterday\t1\t0",
            $"{digits}\t2026-11-16 07:55:10\t1\t0\t1\t0");                                               // the same punch again
        var import = await OkAsync<PunchImportDto>(await admin.PostAsJsonAsync(U("/api/hr/checkins/import"), new { companyId = id, text = log, device = "Gate 1" }, Ct));
        Assert.Equal((13, 1, 2), (import.Imported, import.Duplicates, import.UnmatchedPunches));
        Assert.Equal("9999", Assert.Single(import.Unmatched).Badge);
        Assert.Equal(16, Assert.Single(import.Problems).Line);
        var again = await OkAsync<PunchImportDto>(await admin.PostAsJsonAsync(U("/api/hr/checkins/import"), new { companyId = id, text = log, device = "Gate 1" }, Ct));
        Assert.Equal((0, 14), (again.Imported, again.Duplicates)); // importing the same log twice adds nothing

        var week = await OkAsync<AttendanceDaysDto>(await admin.GetAsync(U($"/api/hr/attendance-days?companyId={id}&from=2026-11-16&to=2026-11-22&employeeId={abebe.Id}"), Ct));
        Assert.Equal(["Present", "Late", "HalfDay", "MissingPunch", "Absent", "Present", "RestDay"], week.Days.Select(d => d.Status));
        Assert.Equal(40, week.Days[1].LateMinutes);
        Assert.Equal((5m, 1m, "Day"), (week.Days[5].Hours, week.Days[5].ExtraHours, week.Days[5].ExtraKind));
        Assert.Equal((4m, "RestDay"), (week.Days[6].ExtraHours, week.Days[6].ExtraKind));
        Assert.Equal(11, week.Punches.Count);

        var all = await OkAsync<AttendanceDaysDto>(await admin.GetAsync(U($"/api/hr/attendance-days?companyId={id}&from=2026-11-16&to=2026-11-16"), Ct));
        Assert.Equal(2.92m, all.Days.Single(d => d.EmployeeId == hana.Id).ExtraHours);

        // Today is not judged until someone punches: no absence for a day still going on.
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
        var now = await OkAsync<AttendanceDaysDto>(await admin.GetAsync(U($"/api/hr/attendance-days?companyId={id}&from={today.AddDays(-1):yyyy-MM-dd}&to={today:yyyy-MM-dd}&employeeId={abebe.Id}"), Ct));
        Assert.DoesNotContain(now.Days, d => d.Date == today);

        // A forgotten punch is added by hand (with a reason), and Thursday reads as present.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/hr/checkins"),
            new { companyId = id, employeeIds = new[] { abebe.Id }, time = "2026-11-19T17:00", direction = "Out", reason = "" }, Ct)).StatusCode);
        Assert.Equal(1, await OkAsync<int>(await admin.PostAsJsonAsync(U("/api/hr/checkins"),
            new { companyId = id, employeeIds = new[] { abebe.Id }, time = "2026-11-19T17:00", direction = "Out", reason = "Card left at home; seen by the supervisor" }, Ct)));
        week = await OkAsync<AttendanceDaysDto>(await admin.GetAsync(U($"/api/hr/attendance-days?companyId={id}&from=2026-11-16&to=2026-11-22&employeeId={abebe.Id}"), Ct));
        Assert.Equal("Present", week.Days[3].Status);
        var device = week.Punches.First(p => p.Source == "Device");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync(U($"/api/hr/checkins/{device.Id}"), Ct)).StatusCode); // a device punch stays

        // Processing records Friday's absence and Wednesday's half day; HR's own record of a day is kept; Hana, punching only Monday, is absent the rest of the week.
        await OkAsync<AttendanceDto>(await admin.PutAsJsonAsync(U("/api/hr/attendance"), new { employeeId = abebe.Id, date = "2026-11-18", status = "Present" }, Ct));
        var processed = await OkAsync<AttendanceProcessDto>(await admin.PostAsJsonAsync(U("/api/hr/attendance-days/process"), new { companyId = id, from = "2026-11-16", to = "2026-11-22" }, Ct));
        Assert.Equal((1 + 5, 0, 1), (processed.Absences, processed.HalfDays, processed.AlreadyRecorded));
        var records = await OkAsync<List<AttendanceDto>>(await admin.GetAsync(U($"/api/hr/attendance?companyId={id}&from=2026-11-16&to=2026-11-22"), Ct));
        Assert.Equal(("Absent", "Present"), (records.Single(r => r.EmployeeId == abebe.Id && r.Date == new DateOnly(2026, 11, 20)).Status,
            records.Single(r => r.EmployeeId == abebe.Id && r.Date == new DateOnly(2026, 11, 18)).Status));
        Assert.Equal(0, (await OkAsync<AttendanceProcessDto>(await admin.PostAsJsonAsync(U("/api/hr/attendance-days/process"), new { companyId = id, from = "2026-11-16", to = "2026-11-22" }, Ct))).Absences);
    }
}
