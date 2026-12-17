using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Employee guarantees: at most two given for others at a time, a guarantor of full age with collateral and witnesses, and both settled on leaving.</summary>
public class GuaranteeApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Guarantees_are_limited_witnessed_and_must_be_released_before_the_employee_leaves()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Guarantee PLC", Ct);
        var id = company.Id;
        async Task<EmployeeDto> Employee(string first, string father) => await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = first, fatherName = father, gender = "Male", dateOfJoining = "2023-07-08" }, Ct));
        var cashier = await Employee("Yonas", "Girma");
        var witness = await Employee("Abebe", "Tadesse");

        var deed = await OkAsync<CollateralTypeDto>(await admin.PostAsJsonAsync(U("/api/hr/collateral-types"), new { companyId = id, type = new { name = "House title deed" } }, Ct));
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.PostAsJsonAsync(U("/api/hr/collateral-types"), new { companyId = id, type = new { name = "house title deed" } }, Ct)).StatusCode);

        async Task<HttpResponseMessage> Submit(EmployeeGuaranteeDto g) => await admin.PostAsync(U($"/api/hr/guarantees/{g.Id}/submit"), null, Ct);
        async Task<EmployeeGuaranteeDto> ForOthers(string person) => await OkAsync<EmployeeGuaranteeDto>(await admin.PostAsJsonAsync(U("/api/hr/guarantees"), new
        {
            employeeId = cashier.Id, kind = "ForOthers", date = "2026-11-02", beneficiary = "Awash Bank, Bole branch", guaranteedPerson = person, amount = 150_000m,
        }, Ct));

        // The cashier stands for two people; a third is refused until one is released.
        var first = await ForOthers("Kebede Alemu");
        Assert.Equal(("GUA-2019-00001", "Draft"), (first.Number, first.State));
        Assert.Equal("Active", (await OkAsync<EmployeeGuaranteeDto>(await Submit(first))).State);
        await OkAsync<EmployeeGuaranteeDto>(await Submit(await ForOthers("Hana Alemu")));
        var third = await ForOthers("Dawit Alemu");
        var refused = await Submit(third);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("at most 2", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // A guarantor stands for the cashier with a house as collateral, witnessed by a colleague; a minor guarantor is refused.
        object Guarantor(string born) => new
        {
            employeeId = cashier.Id, kind = "OfEmployee", date = "2026-11-03",
            guarantor = new { fullName = "Almaz Kebede", dateOfBirth = born, subCity = "Kirkos", woreda = "08", houseNumber = "1123", placeOfWork = "Ethio Telecom", monthlyIncome = 18_000m },
            collateralTypeId = deed.Id, collateralValue = 2_500_000m, collateralDescription = "Kirkos woreda 08, house 1123",
            witnesses = new[] { new { employeeId = witness.Id } },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/hr/guarantees"), Guarantor("2010-01-01"), Ct)).StatusCode);
        var own = await OkAsync<EmployeeGuaranteeDto>(await admin.PostAsJsonAsync(U("/api/hr/guarantees"), Guarantor("1985-04-12"), Ct));
        own = await OkAsync<EmployeeGuaranteeDto>(await Submit(own));
        Assert.Equal(("House title deed", "Abebe Tadesse", new DateOnly(2026, 11, 3)), (own.CollateralTypeName, own.Witnesses.Single().EmployeeName, own.Witnesses[0].Date));

        // The cashier leaves: completing waits until the guarantees given for others are released.
        var s = await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U("/api/hr/separations"), new
        {
            employeeId = cashier.Id, noticeDate = "2026-11-01", reason = "Resignation", lastWorkingDay = "2026-11-30", monthlyWage = 9_000m,
        }, Ct));
        s = await OkAsync<SeparationDto>(await admin.PostAsync(U($"/api/hr/separations/{s.Id}/submit"), null, Ct));
        foreach (var c in s.Clearance)
        {
            await OkAsync<SeparationDto>(await admin.PostAsJsonAsync(U($"/api/hr/separations/{s.Id}/clear"), new { department = c.Department }, Ct));
        }

        var blocked = await admin.PostAsync(U($"/api/hr/separations/{s.Id}/complete"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains("Awash Bank", await blocked.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        var list = (await admin.GetFromJsonAsync<List<EmployeeGuaranteeDto>>(U($"/api/hr/guarantees?companyId={id}&employeeId={cashier.Id}"), Ct))!;
        foreach (var g in list.Where(g => g.State == "Active" && g.Kind == "ForOthers"))
        {
            await OkAsync<EmployeeGuaranteeDto>(await admin.PostAsJsonAsync(U($"/api/hr/guarantees/{g.Id}/release"),
                new { date = "2026-11-25", reason = "The bank was told the guarantor is leaving" }, Ct));
        }

        // With both released the third can be given, and a mistake is cancelled.
        Assert.Equal("Active", (await OkAsync<EmployeeGuaranteeDto>(await Submit(third))).State);
        Assert.Equal("Cancelled", (await OkAsync<EmployeeGuaranteeDto>(await admin.PostAsync(U($"/api/hr/guarantees/{third.Id}/cancel"), null, Ct))).State);
        s = await OkAsync<SeparationDto>(await admin.PostAsync(U($"/api/hr/separations/{s.Id}/complete"), null, Ct));
        Assert.Equal("Completed", s.State);

        // The guarantor standing for the cashier is released by the completed clearance.
        own = (await admin.GetFromJsonAsync<List<EmployeeGuaranteeDto>>(U($"/api/hr/guarantees?companyId={id}"), Ct))!.Single(g => g.Id == own.Id);
        Assert.Equal(("Released", new DateOnly(2026, 11, 30)), (own.State, own.ReleasedOn));
        Assert.Contains("SEP-", own.ReleaseReason, StringComparison.Ordinal);
    }
}
