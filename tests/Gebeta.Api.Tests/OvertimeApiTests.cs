using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Overtime from shop-floor time, at the rates of Labour Proclamation 1156/2019, paid with the month's slip.</summary>
public class OvertimeApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Job_card_time_beyond_eight_hours_sundays_and_holidays_become_overtime_paid_as_a_taxable_additional_salary()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Overtime Factory", Ct);
        var id = company.Id;
        var abebe = (await (await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Abebe", fatherName = "Kebede", gender = "Male", dateOfJoining = "2025-01-01" }, Ct)).Content.ReadFromJsonAsync<EmployeeDto>(Ct))!;
        var structure = (await (await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Factory" }, Ct)).Content.ReadFromJsonAsync<SalaryStructureDto>(Ct))!;
        (await admin.PostAsJsonAsync(U("/api/payroll/assignments"), new { employeeId = abebe.Id, structureId = structure.Id, @base = 20_800m, fromDate = "2025-01-01" }, Ct))
            .EnsureSuccessStatusCode(); // 20,800 ÷ 208 hours = 100 birr an hour

        // A job card to log time on.
        var sugar = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "SUGAR", name = "Sugar", uom = "qt", isStockItem = false }, Ct));
        var raw = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "JUICE", name = "Juice", uom = "m3", isStockItem = false }, Ct));
        var pan = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new { companyId = id, code = "PAN", name = "Pan", machines = 1 }, Ct));
        var bom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = sugar.Id, quantity = 1m, materials = new[] { new { itemId = raw.Id, qty = 1m, rate = (decimal?)1m } },
            operations = new[] { new { sequence = 10, name = "Boiling", workstationId = pan.Id, minutes = 60m } },
        }, Ct));
        await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{bom.Id}/submit"), null, Ct));
        var order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), new { companyId = id, bomId = bom.Id, quantity = 1000m, plannedStart = "2026-11-16" }, Ct));
        order = await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/submit"), null, Ct));
        var card = order.JobCards.Single();
        var addis = TimeSpan.FromHours(3);
        async Task Log(DateTimeOffset from, DateTimeOffset to) => await OkAsync<JobCardDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/job-cards/{card.Id}/time-logs"),
            new { employeeId = abebe.Id, from, to, completedQty = 0m }, Ct));
        await Log(new DateTimeOffset(2026, 11, 18, 6, 0, 0, addis), new DateTimeOffset(2026, 11, 18, 17, 30, 0, addis)); // Wednesday, 11.5 h → 3.5 h day overtime
        await Log(new DateTimeOffset(2026, 11, 19, 14, 0, 0, addis), new DateTimeOffset(2026, 11, 20, 0, 30, 0, addis)); // Thursday to midnight: 2 h night overtime
        await Log(new DateTimeOffset(2026, 11, 22, 8, 0, 0, addis), new DateTimeOffset(2026, 11, 22, 12, 0, 0, addis));  // Sunday: 4 h rest day

        var suggested = await OkAsync<List<OvertimeLineDto>>(await admin.GetAsync(U($"/api/payroll/overtime/suggest?companyId={id}&from=2026-11-16&to=2026-11-22"), Ct));
        Assert.Equal([("2026-11-18", "Day", 3.5m, 525m), ("2026-11-19", "Night", 2m, 350m), ("2026-11-22", "RestDay", 4m, 800m)],
            suggested.Select(l => (l.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), l.Kind, l.Hours, l.Amount)));
        Assert.All(suggested, l => Assert.Equal(100m, l.HourlyRate));

        // The sheet: what the job cards show, plus Friday's 4.5 h entered by hand and two hours on Meskel (a public holiday).
        var lines = suggested.Select(l => new { employeeId = l.EmployeeId, date = l.Date, kind = l.Kind, hours = l.Hours, source = l.Source }).ToList();
        lines.Add(new { employeeId = abebe.Id, date = new DateOnly(2026, 11, 20), kind = "Day", hours = 4.5m, source = (string?)"Supervisor" });
        lines.Add(new { employeeId = abebe.Id, date = new DateOnly(2026, 9, 27), kind = "Holiday", hours = 2m, source = (string?)null });
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/payroll/overtime"), new
        {
            companyId = id, payrollDate = "2026-11-30", lines = new[] { new { employeeId = abebe.Id, date = new DateOnly(2026, 11, 18), kind = "RestDay", hours = 1m } },
        }, Ct)).StatusCode); // rest-day overtime on a Wednesday
        var sheet = await OkAsync<OvertimeSheetDto>(await admin.PostAsJsonAsync(U("/api/payroll/overtime"), new { companyId = id, payrollDate = "2026-11-30", lines, remark = "Week 47" }, Ct));
        Assert.Equal((2_850m, 16m), (sheet.Total, sheet.TotalHours)); // 525 + 350 + 800 + 675 + 500
        Assert.Contains(sheet.Warnings, w => !w.Weekly && w.Hours == 4.5m);            // over 4 hours on Friday
        Assert.Contains(sheet.Warnings, w => w.Weekly && w.Hours == 14m);              // over 12 hours in the week of the 16th
        Assert.StartsWith("OT-", sheet.Number, StringComparison.Ordinal);

        var (reader, _, _) = await factory.UserWithAsync(admin, "ot.reader", id, PayrollPermissions.OvertimeRead);
        using var readerClient = reader;
        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.PostAsync(U($"/api/payroll/overtime/{sheet.Id}/submit"), null, Ct)).StatusCode);

        sheet = await OkAsync<OvertimeSheetDto>(await admin.PostAsync(U($"/api/payroll/overtime/{sheet.Id}/submit"), null, Ct));
        Assert.Equal("Submitted", sheet.Status);
        var pay = await admin.GetFromJsonAsync<AdditionalSalaryDto>(U($"/api/payroll/additional-salaries/{sheet.AdditionalSalaryId}"), Ct);
        Assert.Equal(("Overtime", "OT", true, "Submitted", 2_850m), (pay!.Component, pay.Abbreviation, pay.IsTaxable, pay.Status, pay.Total));

        sheet = await OkAsync<OvertimeSheetDto>(await admin.PostAsync(U($"/api/payroll/overtime/{sheet.Id}/cancel"), null, Ct));
        Assert.Equal("Cancelled", sheet.Status);
        Assert.Equal("Cancelled", (await admin.GetFromJsonAsync<AdditionalSalaryDto>(U($"/api/payroll/additional-salaries/{sheet.AdditionalSalaryId}"), Ct))!.Status);
    }

    [Fact]
    public async Task Time_clock_extra_hours_become_overtime_lines_split_into_day_and_night_and_are_not_suggested_twice()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Overtime Clock PLC", Ct);
        var id = company.Id;
        var hana = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Hana", fatherName = "Tesfaye", gender = "Female", dateOfJoining = "2025-01-01" }, Ct));
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Plant" }, Ct));
        (await admin.PostAsJsonAsync(U("/api/payroll/assignments"), new { employeeId = hana.Id, structureId = structure.Id, @base = 20_800m, fromDate = "2025-01-01" }, Ct))
            .EnsureSuccessStatusCode(); // 100 birr an hour
        await OkAsync<Gebeta.Hr.Contracts.AttendancePolicyDto>(await admin.PutAsJsonAsync(U("/api/hr/attendance-policy"),
            new { companyId = id, startTime = "07:00", graceMinutes = 15, weekdayHours = 8m, saturdayHours = 8m, breakMinutes = 60 }, Ct));

        var log = string.Join('\n',
            $"{hana.Number},2026-11-18 07:00,IN", $"{hana.Number},2026-11-18 23:00,OUT",  // Wednesday 16 h less lunch = 15: 7 extra, 22:00–23:00 at night
            $"{hana.Number},2026-11-22 08:00,IN", $"{hana.Number},2026-11-22 12:00,OUT"); // Sunday 4 h: rest day
        await OkAsync<Gebeta.Hr.Contracts.PunchImportDto>(await admin.PostAsJsonAsync(U("/api/hr/checkins/import"), new { companyId = id, text = log, device = "Gate" }, Ct));

        async Task<List<OvertimeLineDto>> Suggest(string extra = "") => await OkAsync<List<OvertimeLineDto>>(
            await admin.GetAsync(U($"/api/payroll/overtime/suggest?companyId={id}&from=2026-11-16&to=2026-11-22&source=Attendance{extra}"), Ct));
        var suggested = await Suggest();
        Assert.Equal([("2026-11-18", "Day", 6m, 900m), ("2026-11-18", "Night", 1m, 175m), ("2026-11-22", "RestDay", 4m, 800m)],
            suggested.Select(l => (l.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), l.Kind, l.Hours, l.Amount))
                .OrderBy(l => l.Item1, StringComparer.Ordinal).ThenBy(l => l.Kind, StringComparer.Ordinal));
        Assert.All(suggested, l => Assert.Equal("Time clock", l.Source));

        // Sunday goes on a sheet; it is not suggested again, except to the sheet that holds it.
        var sunday = suggested.Single(l => l.Kind == "RestDay");
        var sheet = await OkAsync<OvertimeSheetDto>(await admin.PostAsJsonAsync(U("/api/payroll/overtime"), new
        {
            companyId = id, payrollDate = "2026-11-30", lines = new[] { new { employeeId = sunday.EmployeeId, date = sunday.Date, kind = sunday.Kind, hours = sunday.Hours, source = sunday.Source } },
        }, Ct));
        Assert.DoesNotContain(await Suggest(), l => l.Kind == "RestDay");
        Assert.Contains(await Suggest($"&exceptSheetId={sheet.Id}"), l => l.Kind == "RestDay");

        // Once cancelled, the hours are free to go on another sheet.
        await OkAsync<OvertimeSheetDto>(await admin.PostAsync(U($"/api/payroll/overtime/{sheet.Id}/submit"), null, Ct));
        await OkAsync<OvertimeSheetDto>(await admin.PostAsync(U($"/api/payroll/overtime/{sheet.Id}/cancel"), null, Ct));
        Assert.Equal(3, (await Suggest()).Count);
    }
}
