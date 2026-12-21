using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gebeta.Demo;

/// <summary>
/// The real API, in this process, against the given database: migrations run, and every request is signed in as <see cref="User"/>, a bootstrap System
/// Manager with no password (it cannot sign in through Keycloak). Events stay in each module's outbox; the running server's dispatchers deliver them
/// (stock, production and payroll postings reach the ledger then), exactly as after the ERPNext migration tool.
/// </summary>
internal sealed class DemoHost : WebApplicationFactory<Program>
{
    public const string User = "gebeta.demo";

    private readonly string connectionString;

    /// <summary>The time this API believes it is.</summary>
    public DemoClock Clock { get; } = new();

    public DemoHost(string connectionString)
    {
        this.connectionString = connectionString;
        // The API's settings are copied next to this tool; without this the factory looks for a Gebeta.Api folder at the repository root.
        Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_GEBETA_API", AppContext.BaseDirectory);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development"); // as the API tests: no HTTPS redirect inside this process
        builder.UseSetting("ConnectionStrings:Main", connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Security:BootstrapAdmins:0", User);
        builder.UseSetting("Messaging:Enabled", "false");
        builder.UseSetting("Alerts:Enabled", "false");
        // Printed in the QR code of the signed letter: where the web app of the demo runs.
        builder.UseSetting("Documents:PublicUrl", Environment.GetEnvironmentVariable("GEBETA_PUBLIC_URL") ?? "http://localhost:5173");
        builder.ConfigureLogging(l => l.SetMinimumLevel(LogLevel.Warning));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddAuthentication(DemoAuth.SchemeName).AddScheme<AuthenticationSchemeOptions, DemoAuth>(DemoAuth.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = DemoAuth.SchemeName;
                o.DefaultAuthenticateScheme = DemoAuth.SchemeName;
                o.DefaultChallengeScheme = DemoAuth.SchemeName;
            });
        });
    }
}

/// <summary>The real time, or a moment the loader chooses: what was sold last week is entered as it was then.</summary>
internal sealed class DemoClock : TimeProvider
{
    private DateTimeOffset? chosen;

    public override DateTimeOffset GetUtcNow() => chosen ?? base.GetUtcNow();

    public void Set(DateTimeOffset at) => chosen = at.ToUniversalTime();

    public void Forward(int minutes) => chosen = GetUtcNow().AddMinutes(minutes);

    public void Now() => chosen = null;
}

/// <summary>Every request is the demo user, or the person the loader lets act (<see cref="Api.As"/>), who has just typed a password: this API is in this process and serves nobody else.</summary>
internal sealed class DemoAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Demo";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var person = Request.Headers[Api.PersonHeader].ToString();
        var identity = new ClaimsIdentity(
        [
            new Claim("sub", person.Length > 0 ? $"gebeta-{person}" : "gebeta-demo"), new Claim("preferred_username", person.Length > 0 ? person : DemoHost.User),
            new Claim("name", person.Length > 0 ? Request.Headers[Api.NameHeader].ToString() : "Demo data"),
            new Claim("auth_time", TimeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ], SchemeName, "preferred_username", "role");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

/// <summary>Calls that stop the load with the API's own message when it refuses something.</summary>
internal sealed class Api(HttpClient http)
{
    public const string PersonHeader = "X-Demo-Person", NameHeader = "X-Demo-Name";

    public int Calls { get; private set; }

    /// <summary>From now on this person acts; null is the demo user again.</summary>
    public Action<string?, string?> SignIn { get; init; } = (person, name) =>
    {
        http.DefaultRequestHeaders.Remove(PersonHeader);
        http.DefaultRequestHeaders.Remove(NameHeader);
        if (person is not null)
        {
            http.DefaultRequestHeaders.Add(PersonHeader, person);
            http.DefaultRequestHeaders.Add(NameHeader, name);
        }
    };

    public void As(string? person, string? name = null) => SignIn(person, name);

    /// <summary>Sends a picture of this tool (Letters/) as a form.</summary>
    public async Task<JsonElement> Upload(string path, string picture, Dictionary<string, string> fields)
    {
        Calls++;
        using var stream = typeof(Api).Assembly.GetManifestResourceStream(picture) ?? throw new InvalidOperationException($"{picture} is not in the program.");
        using var form = new MultipartFormDataContent { { new StreamContent(stream), "file", picture } };
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value), name);
        }

        using var response = await http.PostAsync(new Uri(path, UriKind.Relative), form);
        return await Read(response, "POST", path);
    }

    public async Task<JsonElement> Post(string path, object? body = null)
    {
        Calls++;
        using var response = body is null ? await http.PostAsync(new Uri(path, UriKind.Relative), null) : await http.PostAsJsonAsync(new Uri(path, UriKind.Relative), body);
        return await Read(response, "POST", path);
    }

    public async Task<JsonElement> Put(string path, object body)
    {
        Calls++;
        using var response = await http.PutAsJsonAsync(new Uri(path, UriKind.Relative), body);
        return await Read(response, "PUT", path);
    }

    public async Task<JsonElement> Get(string path)
    {
        Calls++;
        using var response = await http.GetAsync(new Uri(path, UriKind.Relative));
        return await Read(response, "GET", path);
    }

    /// <summary>A call whose refusal with 409 (it is already there) is fine.</summary>
    public async Task PostIfNew(string path, object body)
    {
        Calls++;
        using var response = await http.PostAsJsonAsync(new Uri(path, UriKind.Relative), body);
        if (response.StatusCode != System.Net.HttpStatusCode.Conflict)
        {
            await Read(response, "POST", path);
        }
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response, string verb, string path)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{verb} {path} → {(int)response.StatusCode}: {text}");
        }

        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }
}

internal static class Json
{
    public static Guid Id(this JsonElement e) => e.GetProperty("id").GetGuid();

    public static string Str(this JsonElement e, string name) => e.GetProperty(name).GetString() ?? string.Empty;

    public static Guid G(this JsonElement e, string name) => e.GetProperty(name).GetGuid();
}
