using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Piece-rate pay from the units operators completed on job cards, paid with the month's slip and never twice.</summary>
public class PieceworkApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Units_on_job_cards_are_paid_at_the_piece_rate_as_a_taxable_additional_salary_and_not_twice()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Garment PLC", Ct);
        var id = company.Id;
        var tigist = (await (await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Tigist", fatherName = "Alemu", gender = "Female", dateOfJoining = "2025-01-01" }, Ct)).Content.ReadFromJsonAsync<EmployeeDto>(Ct))!;

        var sewingRate = await OkAsync<PieceRateDto>(await admin.PostAsJsonAsync(U("/api/payroll/piece-rates"), new { companyId = id, operation = "Sewing", uom = "pcs", rate = 2.5m }, Ct));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/payroll/piece-rates"), new { companyId = id, operation = "sewing", uom = "pcs", rate = 3m }, Ct)).StatusCode);

        // A shirt order: cutting (no piece rate) and sewing.
        var shirt = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "SHIRT", name = "Shirt", uom = "pcs", isStockItem = false }, Ct));
        var cloth = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "CLOTH", name = "Cloth", uom = "m", isStockItem = false }, Ct));
        var line = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new { companyId = id, code = "SEW", name = "Sewing line", machines = 1 }, Ct));
        var bom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = shirt.Id, quantity = 1m, materials = new[] { new { itemId = cloth.Id, qty = 1.5m, rate = (decimal?)80m } },
            operations = new[] { new { sequence = 10, name = "Cutting", workstationId = line.Id, minutes = 2m }, new { sequence = 20, name = "Sewing", workstationId = line.Id, minutes = 6m } },
        }, Ct));
        await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{bom.Id}/submit"), null, Ct));
        var order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), new { companyId = id, bomId = bom.Id, quantity = 500m, plannedStart = "2026-11-16" }, Ct));
        order = await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/submit"), null, Ct));
        var addis = TimeSpan.FromHours(3);
        async Task Log(string operation, int day, decimal qty) => await OkAsync<JobCardDto>(await admin.PostAsJsonAsync(
            U($"/api/manufacturing/job-cards/{order.JobCards.Single(c => c.OperationName == operation).Id}/time-logs"),
            new { employeeId = tigist.Id, from = new DateTimeOffset(2026, 11, day, 8, 0, 0, addis), to = new DateTimeOffset(2026, 11, day, 16, 0, 0, addis), completedQty = qty }, Ct));
        await Log("Sewing", 17, 120m);
        await Log("Sewing", 18, 135m);
        await Log("Cutting", 18, 300m);

        var suggestion = await OkAsync<PieceworkSuggestionDto>(await admin.GetAsync(U($"/api/payroll/piecework/suggest?companyId={id}&from=2026-11-16&to=2026-11-22"), Ct));
        Assert.Equal([(17, 120m, 300m), (18, 135m, 337.5m)], suggestion.Lines.Select(l => (l.Date.Day, l.Quantity, l.Amount)));
        Assert.Equal(("Cutting", 300m), (suggestion.Unrated.Single().Operation, suggestion.Unrated.Single().Quantity));

        var lines = suggestion.Lines.Select(l => new { employeeId = l.EmployeeId, date = l.Date, operation = l.Operation, quantity = l.Quantity, source = l.Source }).ToList();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/payroll/piecework"), new
        {
            companyId = id, payrollDate = "2026-11-30", lines = new[] { new { employeeId = tigist.Id, date = new DateOnly(2026, 11, 18), operation = "Cutting", quantity = 300m } },
        }, Ct)).StatusCode); // no rate for cutting
        var sheet = await OkAsync<PieceworkSheetDto>(await admin.PostAsJsonAsync(U("/api/payroll/piecework"), new { companyId = id, payrollDate = "2026-11-30", lines }, Ct));
        Assert.Equal(637.5m, sheet.Total);
        Assert.StartsWith("PW-", sheet.Number, StringComparison.Ordinal);

        // The same day and operation cannot go on a second sheet, and the suggestion leaves it out.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/payroll/piecework"), new { companyId = id, payrollDate = "2026-12-30", lines }, Ct)).StatusCode);
        suggestion = await OkAsync<PieceworkSuggestionDto>(await admin.GetAsync(U($"/api/payroll/piecework/suggest?companyId={id}&from=2026-11-16&to=2026-11-22"), Ct));
        Assert.Equal((0, 2), (suggestion.Lines.Count, suggestion.AlreadyPaid));

        var (reader, _, _) = await factory.UserWithAsync(admin, "pw.reader", id, PayrollPermissions.PieceworkRead);
        using var readerClient = reader;
        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.PostAsync(U($"/api/payroll/piecework/{sheet.Id}/submit"), null, Ct)).StatusCode);

        sheet = await OkAsync<PieceworkSheetDto>(await admin.PostAsync(U($"/api/payroll/piecework/{sheet.Id}/submit"), null, Ct));
        var pay = await admin.GetFromJsonAsync<AdditionalSalaryDto>(U($"/api/payroll/additional-salaries/{sheet.AdditionalSalaryId}"), Ct);
        Assert.Equal(("Piece Work", "PW", true, "Submitted", 637.5m), (pay!.Component, pay.Abbreviation, pay.IsTaxable, pay.Status, pay.Total));

        // A rate change does not touch a submitted sheet; cancelling frees the units for a new sheet.
        await OkAsync<PieceRateDto>(await admin.PutAsJsonAsync(U($"/api/payroll/piece-rates/{sewingRate.Id}"), new { operation = "Sewing", uom = "pcs", rate = 3m, isActive = true }, Ct));
        Assert.Equal(637.5m, (await admin.GetFromJsonAsync<PieceworkSheetDto>(U($"/api/payroll/piecework/{sheet.Id}"), Ct))!.Total);
        await OkAsync<PieceworkSheetDto>(await admin.PostAsync(U($"/api/payroll/piecework/{sheet.Id}/cancel"), null, Ct));
        Assert.Equal(2, (await OkAsync<PieceworkSuggestionDto>(await admin.GetAsync(U($"/api/payroll/piecework/suggest?companyId={id}&from=2026-11-16&to=2026-11-22"), Ct))).Lines.Count);
    }
}
