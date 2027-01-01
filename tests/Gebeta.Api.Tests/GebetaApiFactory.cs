using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;

namespace Gebeta.Api.Tests;

/// <summary>
/// Starts the real API against a real, throw-away PostgreSQL in Docker (same major version as
/// production), applies every module's migrations, and replaces Keycloak with a test sign-in:
/// the <c>X-Test-User</c> header names the signed-in user. "admin" is a bootstrap System Manager.
/// Without Docker, set <c>GEBETA_TEST_DB</c> to the connection string of an empty PostgreSQL database instead (it is used as it is, not created).
/// </summary>
public sealed class GebetaApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminUser = "admin";

    private static readonly string? ExistingDatabase = Environment.GetEnvironmentVariable("GEBETA_TEST_DB") is { Length: > 0 } db ? db : null;

    // Building the container already talks to Docker, so it is made only when no database is given.
    private readonly PostgreSqlContainer? _postgres = ExistingDatabase is null
        ? new PostgreSqlBuilder("postgres:18.3").WithDatabase("gebeta_test").WithUsername("gebeta").WithPassword("gebeta_test").Build()
        : null;

    public async ValueTask InitializeAsync()
    {
        if (_postgres is not null)
        {
            await _postgres.StartAsync();
        }

        _ = Server; // build the host once, before test classes start using it in parallel (it migrates and seeds on startup)
    }

    /// <summary>The test database, for tools that run next to the API (the migration).</summary>
    public string ConnectionString => ExistingDatabase ?? _postgres!.GetConnectionString();

    /// <summary>An HTTP client signed in as <paramref name="username"/>, or anonymous when null.</summary>
    public HttpClient ClientFor(string? username)
    {
        var client = CreateClient();
        if (username is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.Header, username);
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Main", ConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Security:BootstrapAdmins:0", AdminUser);
        builder.UseSetting("Messaging:Enabled", "false"); // events stay in the outbox; delivery is tested in Gebeta.Messaging.Tests
        builder.UseSetting("Users:Companies:CAPT", "3"); // the user limit of the company UserLimitTests makes
        builder.UseSetting("Alerts:Enabled", "false");   // the daily alert schedule stays off so it cannot run a rule in the middle of a test; "run now" is tested

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<Gebeta.Application.IAlertCondition>(ControllableAlertCondition.Instance); // a condition the tests steer
            services.AddSingleton<Gebeta.Fleet.Application.IVehicleTracking>(FakeVehicleTracking.Instance); // a GPS server the tests steer, for Traccar
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.SchemeName;
                o.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                o.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            });
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }
}

/// <summary>Signs in the user named in the <c>X-Test-User</c> header, with Keycloak-style claims.</summary>
internal sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string Header = "X-Test-User";

    /// <summary>How many minutes ago the user typed their password; without it Keycloak's <c>auth_time</c> claim is missing.</summary>
    public const string SignedInHeader = "X-Test-Signed-In-Minutes-Ago";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(Header, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var username = value.ToString();
        var identity = new ClaimsIdentity(
        [
            new Claim("sub", $"kc-{username}"),
            new Claim("preferred_username", username),
            new Claim("email", $"{username}@example.et"),
            new Claim("name", $"Test {username}"),
        ], SchemeName, "preferred_username", "role");
        if (Request.Headers.TryGetValue(SignedInHeader, out var minutes))
        {
            var at = DateTimeOffset.UtcNow.AddMinutes(-int.Parse(minutes.ToString(), System.Globalization.CultureInfo.InvariantCulture));
            identity.AddClaim(new Claim("auth_time", at.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
