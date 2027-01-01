using System.Net;
using System.Net.Http.Json;
using Gebeta.Application;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Print designs (Core): kept with the print-design rights, read by anyone in the company, one default per document.</summary>
public class PrintDesignApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private async Task<HttpClient> UserWithAsync(HttpClient admin, string username, Guid companyId, params string[] permissions)
    {
        var client = factory.ClientFor(username);
        var me = (await client.GetFromJsonAsync<MeDto>(U("/api/me"), Ct))!;
        var role = (await (await admin.PostAsJsonAsync(U("/api/core/roles"), new { name = $"Role of {username}", permissions }, Ct)).Content.ReadFromJsonAsync<RoleDto>(Ct))!;
        (await admin.PutAsync(U($"/api/core/users/{me.Id}/roles/{role.Id}"), null, Ct)).EnsureSuccessStatusCode();
        (await admin.PutAsync(U($"/api/core/users/{me.Id}/companies/{companyId}"), null, Ct)).EnsureSuccessStatusCode();
        return client;
    }

    [Fact]
    public async Task Designs_are_kept_with_the_right_read_by_the_company_and_one_is_the_default_per_document()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Prints PLC", Ct);

        var all = await admin.PostAsJsonAsync(U("/api/print-designs"),
            new { companyId = company.Id, name = " House style ", documentKind = "", isDefault = true, design = """{"style":"boxed","primary":"#1f4e79"}""" }, Ct);
        Assert.True(all.IsSuccessStatusCode, await all.Content.ReadAsStringAsync(Ct));
        var house = (await all.Content.ReadFromJsonAsync<PrintDesignDto>(Ct))!;
        Assert.Equal("House style", house.Name);

        var first = (await (await admin.PostAsJsonAsync(U("/api/print-designs"),
            new { companyId = company.Id, name = "Order A", documentKind = "Purchase-Order", isDefault = true, design = "{}" }, Ct)).Content.ReadFromJsonAsync<PrintDesignDto>(Ct))!;
        Assert.Equal("purchase-order", first.DocumentKind);
        var second = (await (await admin.PostAsJsonAsync(U("/api/print-designs"),
            new { companyId = company.Id, name = "Order B", documentKind = "purchase-order", isDefault = true, design = "{}" }, Ct)).Content.ReadFromJsonAsync<PrintDesignDto>(Ct))!;

        // A design for the purchase order and one for every document are offered for a purchase order; B took the default from A, not from the house style.
        var forOrder = (await admin.GetFromJsonAsync<List<PrintDesignDto>>(U($"/api/print-designs?companyId={company.Id}&kind=purchase-order"), Ct))!;
        Assert.Equal(["House style", "Order A", "Order B"], forOrder.Select(d => d.Name));
        Assert.Equal([true, false, true], forOrder.Select(d => d.IsDefault));
        Assert.Single((await admin.GetFromJsonAsync<List<PrintDesignDto>>(U($"/api/print-designs?companyId={company.Id}&kind=payment"), Ct))!);

        // Not a JSON object, markup in the kind, no name: refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/print-designs"), new { companyId = company.Id, name = "X", documentKind = "", isDefault = false, design = "[1]" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/print-designs"), new { companyId = company.Id, name = "X", documentKind = "<b>", isDefault = false, design = "{}" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/print-designs/{first.Id}"), new { name = " ", documentKind = "", isDefault = false, design = "{}" }, Ct)).StatusCode);

        // Anyone in the company reads them to print; changing them needs the right.
        using var clerk = await UserWithAsync(admin, "print.clerk", company.Id, "core.items.read");
        Assert.Equal(3, (await clerk.GetFromJsonAsync<List<PrintDesignDto>>(U($"/api/print-designs?companyId={company.Id}&kind=purchase-order"), Ct))!.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await clerk.PutAsJsonAsync(U($"/api/print-designs/{first.Id}"), new { name = "Mine", documentKind = "", isDefault = false, design = "{}" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await clerk.DeleteAsync(U($"/api/print-designs/{first.Id}"), Ct)).StatusCode);

        using var designer = await UserWithAsync(admin, "print.designer", company.Id, "core.print-designs.edit", "core.print-designs.delete");
        var renamed = await designer.PutAsJsonAsync(U($"/api/print-designs/{first.Id}"), new { name = "Order A2", documentKind = "purchase-order", isDefault = true, design = """{"style":"bold"}""" }, Ct);
        Assert.True(renamed.IsSuccessStatusCode, await renamed.Content.ReadAsStringAsync(Ct));
        Assert.False((await admin.GetFromJsonAsync<PrintDesignDto>(U($"/api/print-designs/{second.Id}"), Ct))!.IsDefault);
        (await designer.DeleteAsync(U($"/api/print-designs/{second.Id}"), Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U($"/api/print-designs/{second.Id}"), Ct)).StatusCode);

        // Someone outside the company does not see them.
        var other = await admin.NewCompanyAsync("Elsewhere PLC", Ct);
        using var outsider = await UserWithAsync(admin, "print.outsider", other.Id, "core.print-designs.edit");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(U($"/api/print-designs/{first.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(U($"/api/print-designs?companyId={company.Id}"), Ct)).StatusCode);
    }
}
