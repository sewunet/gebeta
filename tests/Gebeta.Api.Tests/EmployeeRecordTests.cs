using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>An employee's personal record: age and retirement, Fayda number, Ethiopian phone numbers, children, verified education, earlier work counted once.</summary>
public class EmployeeRecordTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_personal_record_is_kept_the_Ethiopian_way()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Records PLC", Ct);
        var e = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = company.Id, firstName = "Meseret", fatherName = "Alemu", gender = "Female", dateOfJoining = "2020-07-08" }, Ct));
        var path = $"/api/hr/employees/{e.Id}/record";

        var empty = await OkAsync<EmployeeRecordDto>(await admin.GetAsync(U(path), Ct));
        Assert.Equal(("Ethiopian", (int?)null), (empty.Nationality, empty.Age));

        object Personal(string dob, string fayda, string marital, string? spouse) => new
        {
            dateOfBirth = dob, birthPlace = new { region = "Oromia", subCity = "East Shewa", woreda = "Adama", kebele = "04", town = "Adama" },
            maritalStatus = marital, motherName = "Tsehay Bekele", spouseName = spouse, faydaNumber = fayda, pensionNumber = "POESSA-0012345",
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"{path}/personal"), Personal("2010-01-01", "123456789012", "NeverMarried", null), Ct)).StatusCode); // 10 on joining
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"{path}/personal"), Personal("1990-03-15", "12345678901", "NeverMarried", null), Ct)).StatusCode); // 11 digits
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"{path}/personal"), Personal("1990-03-15", "123456789012", "NeverMarried", "Dawit"), Ct)).StatusCode); // a spouse, never married
        var r = await OkAsync<EmployeeRecordDto>(await admin.PutAsJsonAsync(U($"{path}/personal"), Personal("1990-03-15", "1234 5678 9012", "Married", "Dawit Kebede"), Ct));
        Assert.Equal(("123456789012", new DateOnly(2050, 3, 15), "Married"), (r.FaydaNumber, r.RetiresOn, r.MaritalStatus));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"{path}/contact"), new { phone = "0811234567" }, Ct)).StatusCode); // not a mobile number
        r = await OkAsync<EmployeeRecordDto>(await admin.PutAsJsonAsync(U($"{path}/contact"), new
        {
            phone = "+251 911 234 567", personalEmail = "meseret@example.com", address = new { region = "Oromia", subCity = "Adama", woreda = "03", kebele = "11", houseNumber = "456" },
            emergency = new { name = "Dawit Kebede", relationship = "Husband", phone = "0722 123 456" },
        }, Ct));
        Assert.Equal(("0911234567", "0722123456"), (r.Phone, r.Emergency!.Phone));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"{path}/children"), new[] { new { name = "Abel", sex = "Male", dateOfBirth = "2099-01-01" } }, Ct)).StatusCode);
        r = await OkAsync<EmployeeRecordDto>(await admin.PutAsJsonAsync(U($"{path}/children"),
            new[] { new { name = "Liya", sex = "Female", dateOfBirth = "2021-05-02" }, new { name = "Abel", sex = "Male", dateOfBirth = "2018-09-11" } }, Ct));
        Assert.Equal(["Abel", "Liya"], r.Children.Select(c => c.Name)); // oldest first

        object Degree = new { level = "Degree", field = "Accounting", institution = "Addis Ababa University", yearCompleted = 2012, cgpa = 3.2m };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"{path}/education"), new[] { new { level = "Bachelor", field = "x", institution = "y", yearCompleted = 2012 } }, Ct)).StatusCode);
        await OkAsync<EmployeeRecordDto>(await admin.PutAsJsonAsync(U($"{path}/education"), new[] { Degree }, Ct));
        r = await OkAsync<EmployeeRecordDto>(await admin.PostAsync(U($"{path}/education/0/verify"), null, Ct));
        Assert.True(r.Education[0].Verified);
        r = await OkAsync<EmployeeRecordDto>(await admin.PutAsJsonAsync(U($"{path}/education"),
            new object[] { Degree, new { level = "Masters", field = "Finance", institution = "Addis Ababa University", yearCompleted = 2018, cgpa = (decimal?)null } }, Ct));
        Assert.Equal([true, false], r.Education.Select(x => x.Verified)); // the unchanged degree stays verified
        Assert.Equal("Masters", r.HighestEducation);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"{path}/experience"),
            new[] { new { employer = "Awash Bank", position = "Clerk", from = "2019-01-01", to = "2021-01-01" } }, Ct)).StatusCode); // ends after joining
        r = await OkAsync<EmployeeRecordDto>(await admin.PutAsJsonAsync(U($"{path}/experience"), new[]
        {
            new { employer = "Awash Bank", position = "Clerk", from = "2012-01-01", to = "2015-12-31" },
            new { employer = "Dashen Bank", position = "Accountant", from = "2015-01-01", to = "2019-12-31" }, // a year overlaps; counted once
        }, Ct));
        Assert.Equal(8.0m, r.PriorYears);

        var list = await OkAsync<List<EmployeeRecordSummaryDto>>(await admin.GetAsync(U($"/api/hr/employee-records?companyId={company.Id}"), Ct));
        var row = Assert.Single(list);
        Assert.Equal(("Masters", 1, 2), (row.HighestEducation, row.UnverifiedEducation, row.Children));
        Assert.Empty(row.Missing);
    }
}
