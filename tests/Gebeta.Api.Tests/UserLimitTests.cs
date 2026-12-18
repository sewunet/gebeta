using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>A company's limit of active users, set in the deployment's configuration (Users:Companies:CAPT = 3 in the test factory).</summary>
public class UserLimitTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_company_cannot_get_more_active_users_than_its_limit()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await OkAsync<CompanyDto>(await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Capped Users PLC", abbreviation = "CAPT", legalForm = "PrivateLimitedCompany", tin = TestData.Tin() }, Ct)); // the creator holds it: 1
        async Task<HttpResponseMessage> Invite(string name, params Guid[] companies) => await admin.PostAsJsonAsync(U("/api/core/users"),
            new { username = name, email = $"{name}@capped.et", companyIds = companies }, Ct);

        var abel = await OkAsync<UserDto>(await Invite("cap.abel", company.Id));   // 2
        await OkAsync<UserDto>(await Invite("cap.beti", company.Id));               // 3
        var full = await Invite("cap.chala", company.Id);
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
        Assert.Contains("at most 3 active users", await full.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Without the company the user is fine, but cannot be given it while the company is full.
        var chala = await OkAsync<UserDto>(await Invite("cap.chala"));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsync(U($"/api/core/users/{chala.Id}/companies/{company.Id}"), null, Ct)).StatusCode);

        // Two people for one free seat, at the same moment: one gets it.
        await OkAsync<UserDto>(await admin.PostAsync(U($"/api/core/users/{abel.Id}/deactivate"), null, Ct));
        var race = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Invite($"cap.race{i}", company.Id)));
        var winner = await OkAsync<UserDto>(Assert.Single(race, r => r.IsSuccessStatusCode));
        Assert.All(race.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        await OkAsync<UserDto>(await admin.PostAsync(U($"/api/core/users/{winner.Id}/deactivate"), null, Ct));
        await OkAsync<UserDto>(await admin.PostAsync(U($"/api/core/users/{abel.Id}/activate"), null, Ct));

        // Deactivating Abel frees a seat; reactivating him then is refused.
        await OkAsync<UserDto>(await admin.PostAsync(U($"/api/core/users/{abel.Id}/deactivate"), null, Ct));
        await OkAsync<UserDto>(await admin.PutAsync(U($"/api/core/users/{chala.Id}/companies/{company.Id}"), null, Ct));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync(U($"/api/core/users/{abel.Id}/activate"), null, Ct)).StatusCode);

        var limit = (await admin.GetFromJsonAsync<List<UserLimitDto>>(U("/api/core/users/limits"), Ct))!.Single(l => l.CompanyId == company.Id);
        Assert.Equal((3, (int?)3), (limit.ActiveUsers, limit.MaxUsers));
        Assert.All((await admin.GetFromJsonAsync<List<UserLimitDto>>(U("/api/core/users/limits"), Ct))!.Where(l => l.CompanyId != company.Id),
            l => Assert.Null(l.MaxUsers)); // no default limit
    }

    /// <summary>The companies a user holds are one list on their record: companies created at the same moment must not overwrite each other there.</summary>
    [Fact]
    public async Task Companies_created_at_the_same_moment_all_stay_with_their_creator()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var created = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => admin.NewCompanyAsync("Same Moment PLC", Ct)));
        var me = (await admin.GetFromJsonAsync<MeDto>(U("/api/me"), Ct))!;
        Assert.Empty(created.Select(c => c.Id).Except(me.CompanyIds));
    }
}
