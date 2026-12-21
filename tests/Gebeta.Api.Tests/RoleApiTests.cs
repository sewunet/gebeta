using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Core.Infrastructure.Persistence.Migrations;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Gebeta.Api.Tests;

/// <summary>Roles a company makes itself: each right covers one action on one kind of record, and managing roles is not a way to everything.</summary>
public class RoleApiTests(GebetaApiFactory factory)
{
    /// <summary>Asked for inside a use case or a screen instead of by an address.</summary>
    private static readonly string[] AskedInCode =
    [
        "accounting.invoices.accept-differences", "core.companies.access-all", "core.parties.credit-control", "documents.confidential.read", "restaurant.bills.discount",
        "restaurant.shifts.manage", "selling.orders.overcommit",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<RoleDto> RoleAsync(HttpClient admin, string name, params string[] permissions)
    {
        var response = await admin.PostAsJsonAsync(U("/api/core/roles"), new { name, permissions }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RoleDto>(Ct))!;
    }

    private static async Task<RoleDto> NamedAsync(HttpClient admin, string name) => (await admin.GetFromJsonAsync<List<RoleDto>>(U("/api/core/roles"), Ct))!.Single(r => r.Name == name);

    [Fact]
    public void Every_right_an_address_asks_for_is_on_offer_and_every_right_on_offer_is_used()
    {
        var offered = factory.Services.GetRequiredService<IPermissionCatalogue>().Permissions;
        var asked = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .SelectMany(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>()).SelectMany(a => AuthorizationExtensions.PermissionsOf(a.Policy)).ToHashSet();

        Assert.NotEmpty(asked);
        Assert.Empty(asked.Except(offered));
        Assert.Equal(AskedInCode.Order(), offered.Except(asked).Order());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("am")]
    public void Every_right_has_a_name_in_the_role_editor(string language)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Gebeta.slnx")))
        {
            folder = folder.Parent;
        }

        using var texts = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder!.FullName, "web", "src", "i18n", language + ".json")));
        var rights = texts.RootElement.GetProperty("rights");
        foreach (var permission in factory.Services.GetRequiredService<IPermissionCatalogue>().Permissions)
        {
            var p = permission.Split('.');
            Assert.True(rights.GetProperty("area").TryGetProperty(p[0], out _), permission);
            Assert.True(rights.GetProperty("of").GetProperty(p[0]).TryGetProperty(p[1], out _), permission);
            Assert.True(rights.GetProperty("action").TryGetProperty(p[2], out _), permission);
        }
    }

    [Fact]
    public async Task Creating_editing_and_cancelling_are_separate_rights()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Rights Trading", Ct);
        var (creator, _, role) = await factory.UserWithAsync(admin, "rights.creator", company.Id, "core.parties.read", "core.parties.create", BuyingPermissions.RfqEdit);

        var body = new { companyId = company.Id, name = "Awash Supplies", type = "Supplier" };
        var made = await creator.PostAsJsonAsync(U("/api/core/parties"), body, Ct);
        Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync(Ct));
        var party = (await made.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await creator.PutAsJsonAsync(U($"/api/core/parties/{party}"), new { name = "Awash", type = "Supplier" }, Ct)).StatusCode);

        // One address, several steps: sending is an edit, cancelling a right of its own. Not found means the right was enough.
        var rfq = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.NotFound, (await creator.PostAsync(U($"/api/buying/rfqs/{rfq}/open"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await creator.PostAsync(U($"/api/buying/rfqs/{rfq}/cancel"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await creator.PostAsync(U($"/api/buying/rfqs/{rfq}/CANCEL"), null, Ct)).StatusCode);

        // A change to the role counts from the next request.
        var changed = await admin.PutAsJsonAsync(U($"/api/core/roles/{role.Id}"), new { name = role.Name, permissions = new[] { "core.parties.read", "core.parties.edit", BuyingPermissions.RfqCancel } }, Ct);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await creator.PutAsJsonAsync(U($"/api/core/parties/{party}"), new { name = "Awash", type = "Supplier" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await creator.PostAsJsonAsync(U("/api/core/parties"), body, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await creator.PostAsync(U($"/api/buying/rfqs/{rfq}/cancel"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await creator.PostAsync(U($"/api/buying/rfqs/{rfq}/open"), null, Ct)).StatusCode);

        // The history says what was given and what was taken away.
        var history = (await admin.GetFromJsonAsync<List<ChangeRecord>>(U($"/api/history/{role.Id}"), Ct))!;
        var change = Assert.Single(history, h => h.Field == "permissions");
        Assert.Contains("core.parties.create", change.OldValue, StringComparison.Ordinal);
        Assert.Contains("core.parties.edit", change.NewValue, StringComparison.Ordinal);
        Assert.DoesNotContain("core.parties.read", change.NewValue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_role_is_renamed_and_deleted_only_when_nothing_depends_on_it()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var (_, me, role) = await factory.UserWithAsync(admin, "rights.holder", null, "core.items.read");

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/core/roles/{role.Id}"), new { name = role.Name, permissions = new[] { "core.items.reed" } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/core/roles"), new { name = "Rights Typo", permissions = new[] { "nowhere.*" } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(U($"/api/core/roles/{role.Id}"), new { name = "Cashier", permissions = new[] { "core.items.read" } }, Ct)).StatusCode);
        var renamed = await admin.PutAsJsonAsync(U($"/api/core/roles/{role.Id}"), new { name = "Rights Item Reader", description = "Looks at items", permissions = new[] { "core.items.read" } }, Ct);
        Assert.Equal("Rights Item Reader", (await renamed.Content.ReadFromJsonAsync<RoleDto>(Ct))!.Name);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync(U($"/api/core/roles/{role.Id}"), Ct)).StatusCode); // someone holds it
        (await admin.DeleteAsync(U($"/api/core/users/{me.Id}/roles/{role.Id}"), Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync(U($"/api/core/roles/{role.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(U($"/api/core/roles/{role.Id}"), Ct)).StatusCode);

        // Gebeta's own roles are copied, not changed.
        var cashier = await NamedAsync(admin, "Cashier");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(U($"/api/core/roles/{cashier.Id}"), new { name = "Cashier", permissions = new[] { "core.items.read" } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync(U($"/api/core/roles/{cashier.Id}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task An_alert_follows_the_new_name_of_the_role_it_tells_and_holds_it_from_deletion()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Rights Alerts", Ct);
        var role = await RoleAsync(admin, "Rights Told", "accounting.*", "core.*", "stock.*", "buying.*");
        var condition = (await admin.GetFromJsonAsync<List<JsonElement>>(U("/api/core/alerts/conditions"), Ct))![0].GetProperty("id").GetString();
        var rule = await admin.PostAsJsonAsync(U("/api/core/alerts/rules"), new { companyId = company.Id, conditionId = condition, roleNames = new[] { role.Name } }, Ct);
        Assert.True(rule.IsSuccessStatusCode, await rule.Content.ReadAsStringAsync(Ct));

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync(U($"/api/core/roles/{role.Id}"), Ct)).StatusCode);
        (await admin.PutAsJsonAsync(U($"/api/core/roles/{role.Id}"), new { name = "Rights Told Again", permissions = role.Permissions }, Ct)).EnsureSuccessStatusCode();
        var rules = (await admin.GetFromJsonAsync<List<JsonElement>>(U($"/api/core/alerts/rules?companyId={company.Id}"), Ct))!;
        Assert.Equal("Rights Told Again", Assert.Single(rules).GetProperty("roleNames")[0].GetString());
    }

    [Fact]
    public async Task Managing_users_and_roles_is_not_a_way_to_more_rights_for_oneself()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var (keeper, me, own) = await factory.UserWithAsync(admin, "rights.keeper", null, "core.users.*", "core.roles.*");
        var (_, other, _) = await factory.UserWithAsync(admin, "rights.other", null, "core.items.read");
        var manager = await NamedAsync(admin, "System Manager");
        var accountant = await NamedAsync(admin, "Accountant");
        var adminId = (await admin.GetFromJsonAsync<MeDto>(U("/api/me"), Ct))!.Id;

        Assert.Equal(HttpStatusCode.OK, (await keeper.PutAsync(U($"/api/core/users/{other.Id}/roles/{accountant.Id}"), null, Ct)).StatusCode); // their work
        Assert.Equal(HttpStatusCode.Conflict, (await keeper.PutAsync(U($"/api/core/users/{me.Id}/roles/{accountant.Id}"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await keeper.PutAsync(U($"/api/core/users/{other.Id}/roles/{manager.Id}"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await keeper.DeleteAsync(U($"/api/core/users/{adminId}/roles/{manager.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await keeper.PostAsync(U($"/api/core/users/{adminId}/deactivate"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await keeper.PostAsJsonAsync(U("/api/core/users"), new { username = "rights.friend", email = "friend@example.com", roles = new[] { "System Manager" } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await keeper.PostAsJsonAsync(U("/api/core/roles"), new { name = "Rights Everything", permissions = new[] { "*" } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await keeper.PutAsJsonAsync(U($"/api/core/roles/{own.Id}"), new { name = own.Name, permissions = new[] { "core.*", "payroll.*" } }, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_role_saved_before_the_rights_were_split_keeps_what_it_could_do()
    {
        var sql = Assert.Single(new RightsPerAction().UpOperations.OfType<SqlOperation>()).Sql;
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var old = new NpgsqlCommand("UPDATE core.role SET permissions = ARRAY['core.items.read', 'core.items.manage', 'accounting.invoices.submit', 'stock.*', 'hr.claims.pay'] WHERE name = 'Core Viewer'", connection, transaction);
        Assert.Equal(1, await old.ExecuteNonQueryAsync(Ct));
        await using var upgrade = new NpgsqlCommand(sql, connection, transaction);
        await upgrade.ExecuteNonQueryAsync(Ct);
        await using var read = new NpgsqlCommand("SELECT permissions FROM core.role WHERE name = 'Core Viewer'", connection, transaction);
        Assert.Equal(["core.items.read", "core.items.create", "core.items.edit", "accounting.invoices.submit", "accounting.invoices.cancel", "stock.*", "hr.claims.pay"], (string[])(await read.ExecuteScalarAsync(Ct))!);
        await transaction.RollbackAsync(Ct);

        // Every right the upgrade hands out exists.
        var offered = factory.Services.GetRequiredService<IPermissionCatalogue>().Permissions;
        var named = System.Text.RegularExpressions.Regex.Matches(sql, @"ARRAY\[('[^\]]+)\]\)").SelectMany(m => m.Groups[1].Value.Split(',')).Select(p => p.Trim(' ', '\'')).ToList();
        Assert.NotEmpty(named);
        Assert.Empty(named.Except(offered));
    }
}
