using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Disciplinary measures: a warning on record for its months, a lapsed dismissal refused, and a suspension without pay taken off the slip's payment days.</summary>
public class DisciplineApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Measures_are_taken_within_the_law_and_a_suspension_reduces_payment_days()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Work Rules PLC", Ct);
        var id = company.Id;
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Dereje", fatherName = "Tolosa", gender = "Male", dateOfJoining = "2024-01-01" }, Ct));
        (await admin.PostAsJsonAsync(U("/api/payroll/assignments"), new { employeeId = employee.Id, structureId = structure.Id, @base = 6_000m, fromDate = "2024-01-01" }, Ct))
            .EnsureSuccessStatusCode();

        async Task<DisciplinaryActionTypeDto> Type(string name, string kind, int? validityMonths) =>
            await OkAsync<DisciplinaryActionTypeDto>(await admin.PostAsJsonAsync(U("/api/hr/disciplinary-types"), new { companyId = id, type = new { name, kind, validityMonths } }, Ct));
        var warning = await Type("Written warning", "WrittenWarning", 12);
        var suspension = await Type("Suspension without pay", "SuspensionWithoutPay", 12);
        var dismissal = await Type("Dismissal", "Dismissal", null);

        async Task<DisciplinaryActionDto> Take(object body)
        {
            var draft = await OkAsync<DisciplinaryActionDto>(await admin.PostAsJsonAsync(U("/api/hr/disciplinary-actions"), body, Ct));
            return await OkAsync<DisciplinaryActionDto>(await admin.PostAsync(U($"/api/hr/disciplinary-actions/{draft.Id}/submit"), null, Ct));
        }

        var w = await Take(new { employeeId = employee.Id, typeId = warning.Id, date = "2026-11-03", incidentDate = "2026-11-02", knownOn = "2026-11-02", description = "Left the machine running unattended" });
        Assert.Equal(("DIS-2019-00001", "InForce", new DateOnly(2027, 11, 3)), (w.Number, w.State, w.ExpiresOn));

        // Suspended 16–20 November: five days fewer paid in November.
        await Take(new
        {
            employeeId = employee.Id, typeId = suspension.Id, date = "2026-11-13", incidentDate = "2026-11-12", knownOn = "2026-11-12",
            description = "Repeated the fault after a written warning", suspensionFrom = "2026-11-16", suspensionTo = "2026-11-20",
        });
        var slip = await OkAsync<SalarySlipDto>(await admin.PostAsJsonAsync(U("/api/payroll/salary-slips"),
            new { employeeId = employee.Id, periodStart = "2026-11-01", periodEnd = "2026-11-30" }, Ct));
        Assert.Equal(slip.TotalWorkingDays - 5m, slip.PaymentDays);

        // Learned of the fault on 1 October: on 20 November the right to dismiss has lapsed.
        var lapsed = await admin.PostAsJsonAsync(U("/api/hr/disciplinary-actions"), new
        {
            employeeId = employee.Id, typeId = dismissal.Id, date = "2026-11-20", incidentDate = "2026-10-01", knownOn = "2026-10-01", description = "Fighting at work",
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, lapsed.StatusCode);
        Assert.Contains("Art. 27(3)", await lapsed.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        Assert.Equal(2, (await admin.GetFromJsonAsync<List<DisciplinaryActionDto>>(U($"/api/hr/disciplinary-actions?companyId={id}"), Ct))!.Count);
    }
}
