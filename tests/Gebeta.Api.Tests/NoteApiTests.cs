using System.Net;
using System.Net.Http.Json;
using Gebeta.Application;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Notes on a record (the side panel of a form): whoever may read the record reads and writes them; nobody else sees that it exists.</summary>
public class NoteApiTests(GebetaApiFactory factory)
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
    public async Task A_note_is_written_and_read_by_whoever_may_read_the_record_newest_first()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Notes PLC", Ct);
        var employee = (await (await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = company.Id, firstName = "Abebe", fatherName = "Note", gender = "Male", dateOfJoining = "2024-01-01" }, Ct)).Content.ReadFromJsonAsync<EmployeeDto>(Ct))!;

        var first = await admin.PostAsJsonAsync(U("/api/notes"), new { companyId = company.Id, entityId = employee.Id, text = "  Asked for his diploma.  " }, Ct);
        Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Asked for his diploma.", (await first.Content.ReadFromJsonAsync<NoteDto>(Ct))!.Text);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/notes"), new { companyId = company.Id, entityId = employee.Id, text = " " }, Ct)).StatusCode);

        // May read the employee, and nothing more: still writes a note, as a note does not change the record.
        using var reader = await UserWithAsync(admin, "note.reader", company.Id, "core.employees.read");
        (await reader.PostAsJsonAsync(U("/api/notes"), new { companyId = company.Id, entityId = employee.Id, text = "Diploma received." }, Ct)).EnsureSuccessStatusCode();
        var notes = (await reader.GetFromJsonAsync<List<NoteDto>>(U($"/api/notes?companyId={company.Id}&entityId={employee.Id}"), Ct))!;
        Assert.Equal(["Diploma received.", "Asked for his diploma."], notes.Select(n => n.Text));
        Assert.Equal("note.reader", notes[0].By);

        // May not read employees: refused as if the record were not there. An unknown record is refused too.
        using var stranger = await UserWithAsync(admin, "note.stranger", company.Id, "core.items.read");
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(U($"/api/notes?companyId={company.Id}&entityId={employee.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsJsonAsync(U("/api/notes"), new { companyId = company.Id, entityId = employee.Id, text = "x" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U($"/api/notes?companyId={company.Id}&entityId={Guid.NewGuid()}"), Ct)).StatusCode);
    }
}
