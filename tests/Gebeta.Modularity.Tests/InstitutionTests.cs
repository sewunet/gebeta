using System.Text;
using Gebeta.Application;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

namespace Gebeta.Modularity.Tests;

public class InstitutionTests
{
    private static Dictionary<string, string?> Two() => new()
    {
        ["Modules:Enabled:0"] = "core",
        ["Institutions:alpha:Name"] = "Alpha SACCO",
        ["Institutions:alpha:Authority"] = "https://id.test/realms/alpha",
        ["Institutions:beta:Authority"] = "https://id.test/realms/beta",
        ["ConnectionStrings:alpha"] = "Host=db;Database=alpha;Username=alpha;Password=one",
        ["ConnectionStrings:beta"] = "Host=db;Database=beta;Username=beta;Password=two",
    };

    private static IConfiguration Config(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static ServiceProvider Services(Dictionary<string, string?> values, List<string>? migrated = null, string? failsFor = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        ModuleLoader.Load(services, Config(values), [new CoreStub(migrated ?? [], failsFor)]);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static string Refused(string key, string? value)
    {
        var values = Two();
        values[key] = value;
        return Assert.Throws<ModuleLoadException>(() => InstitutionConfiguration.Read(Config(values))).Message;
    }

    [Fact]
    public void Without_institutions_the_main_database_serves_everyone()
    {
        using var services = Services(new() { ["Modules:Enabled:0"] = "core", ["ConnectionStrings:Main"] = "Host=db;Database=gebeta" });
        using var scope = services.CreateScope();
        Assert.False(services.GetRequiredService<IInstitutions>().IsMultiple);
        Assert.Equal("Host=db;Database=gebeta", scope.ServiceProvider.GetRequiredService<ICurrentInstitution>().Required.MainConnection);
    }

    [Fact]
    public void A_module_with_a_database_needs_a_connection_string() =>
        Assert.Throws<ModuleLoadException>(() => Services(new() { ["Modules:Enabled:0"] = "core" }));

    [Fact]
    public void With_institutions_there_is_no_default_even_when_Main_is_set()
    {
        var values = Two();
        values["ConnectionStrings:Main"] = "Host=db;Database=gebeta";
        using var services = Services(values);
        using var scope = services.CreateScope();
        var current = scope.ServiceProvider.GetRequiredService<ICurrentInstitution>();
        Assert.Null(current.Value);
        Assert.Throws<InstitutionRequiredException>(() => current.Required);
    }

    [Fact]
    public void Each_scope_opens_its_own_institution_and_cannot_move()
    {
        using var services = Services(Two());
        var institutions = services.GetRequiredService<IInstitutions>();
        using var one = services.CreateScope();
        using var two = services.CreateScope();
        var current = one.ServiceProvider.GetRequiredService<ICurrentInstitution>();
        current.Use(institutions.Find("alpha")!);
        two.ServiceProvider.GetRequiredService<ICurrentInstitution>().Use(institutions.Find("beta")!);

        Assert.Contains("Database=alpha", current.Required.MainConnection);
        Assert.Contains("Database=beta", two.ServiceProvider.GetRequiredService<ICurrentInstitution>().Required.MainConnection);
        Assert.Throws<InvalidOperationException>(() => current.Use(institutions.Find("beta")!));
        Assert.Equal("alpha", current.Required.Key);
    }

    [Fact]
    public void Mistakes_that_could_mix_institutions_stop_the_start()
    {
        Assert.Contains("missing", Refused("ConnectionStrings:beta", null));
        Assert.Contains("same database", Refused("ConnectionStrings:beta", "Server=DB;Port=5432;Database=alpha;Username=other"));
        Assert.Contains("same database", Refused("ConnectionStrings:beta", "Host=db;Database=alpha_files"));
        Assert.Contains("same database", Refused("ConnectionStrings:beta_files", "Host=db;Database=alpha"));
        Assert.Contains("same Keycloak realm", Refused("Institutions:beta:Authority", "https://id.test/realms/alpha/"));
        Assert.Contains("Keycloak realm", Refused("Institutions:beta:Authority", null + ""));
        Assert.Contains("Database", Refused("ConnectionStrings:beta", "Host=db"));
        Assert.Contains("key", Refused("Institutions:be-ta:Authority", "https://id.test/realms/c"));
    }

    [Fact]
    public void Passwords_never_show_in_text_or_errors()
    {
        Assert.Equal("alpha", InstitutionConfiguration.Read(Config(Two())).Find("alpha")!.ToString());
        Assert.DoesNotContain("secret", Refused("ConnectionStrings:beta", "Host=db;;=secret"));
    }

    [Fact]
    public void A_suspended_institution_cannot_sign_in_but_is_still_known()
    {
        var values = Two();
        values["Institutions:beta:Suspended"] = "true";
        var institutions = InstitutionConfiguration.Read(Config(values));
        Assert.Null(institutions.FindByIssuer("https://id.test/realms/beta"));
        Assert.NotNull(institutions.Find("beta"));
        Assert.Equal("alpha", institutions.FindByIssuer("https://id.test/realms/alpha")!.Key);
        Assert.Null(institutions.Find(null));
        Assert.Null(institutions.Find("gamma"));
    }

    [Fact]
    public void Reads_the_claimed_issuer_and_survives_rubbish()
    {
        static string Token(string body) => $"Bearer h.{Convert.ToBase64String(Encoding.UTF8.GetBytes(body)).TrimEnd('=').Replace('+', '-').Replace('/', '_')}.s";
        Assert.Equal("https://id.test/realms/alpha", InstitutionHosting.ClaimedIssuer(Token("""{"iss":"https://id.test/realms/alpha","name":"አበበ"}""")));
        foreach (var bad in new[] { null, "", "Basic abc", "Bearer x", "Bearer a.%%%.c", Token("[]"), Token("{}"), Token("""{"iss":5}"""), Token("no json") })
        {
            Assert.Null(InstitutionHosting.ClaimedIssuer(bad));
        }
    }

    [Fact]
    public async Task Migrates_each_institution_in_turn_and_stops_at_a_failure()
    {
        var done = new List<string>();
        await using (var services = Services(Two(), done))
        {
            await services.MigrateModulesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(["alpha", "beta"], done);

        done.Clear();
        await using var failing = Services(Two(), done, failsFor: "alpha");
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.MigrateModulesAsync(TestContext.Current.CancellationToken));
        Assert.Empty(done);
    }

    [Fact]
    public async Task One_database_down_degrades_the_server_and_all_down_is_unhealthy()
    {
        await using var services = Services(Two());
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var institutions = services.GetRequiredService<IInstitutions>();
        async Task<HealthStatus> Check(Func<string, bool> up) => (await scopes.CheckInstitutionsAsync(institutions, "Core",
            (sp, _) => up(sp.GetRequiredService<ICurrentInstitution>().Required.Key) ? Task.FromResult(true) : throw new InvalidOperationException("down"), default)).Status;

        Assert.Equal(HealthStatus.Healthy, await Check(_ => true));
        Assert.Equal(HealthStatus.Degraded, await Check(k => k == "alpha"));
        Assert.Equal(HealthStatus.Unhealthy, await Check(_ => false));
    }

    [Fact]
    public async Task An_api_request_without_an_institution_goes_no_further()
    {
        await using var services = Services(Two());
        async Task<(int Status, bool Reached)> Send(string path, string? institution)
        {
            await using var scope = services.CreateAsyncScope();
            if (institution is not null)
            {
                scope.ServiceProvider.GetRequiredService<ICurrentInstitution>().Use(services.GetRequiredService<IInstitutions>().Find(institution)!);
            }

            var reached = false;
            var app = new ApplicationBuilder(services);
            app.UseInstitutions();
            app.Run(_ => { reached = true; return Task.CompletedTask; });
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            context.Request.Path = path;
            await app.Build()(context);
            return (context.Response.StatusCode, reached);
        }

        Assert.Equal((404, false), await Send("/api/restaurant/guest/x", null));
        Assert.Equal((200, true), await Send("/api/core/companies", "beta"));
        Assert.Equal((200, true), await Send("/health/live", null));
        Assert.Equal((200, true), await Send("/api/sign-in", null));
    }

    [Fact]
    public void The_web_app_learns_which_realm_to_sign_in_with()
    {
        var values = Two();
        values["Institutions:alpha:Hosts"] = "Alpha.Gebeta.et, alpha.local";
        values["Institutions:beta:ClientId"] = "beta-web";
        values["Institutions:beta:Name"] = "Beta MFI";
        var institutions = InstitutionConfiguration.Read(Config(values));

        var byHost = InstitutionHosting.DescribeSignIn(institutions, null, "alpha.gebeta.ET", list: false);
        Assert.Equal(new SignInInstitution("alpha", "Alpha SACCO", "https://id.test/realms/alpha", null), byHost.Institution);
        Assert.Null(byHost.Choices);

        // The code given wins over the address; it ignores case and spaces.
        var byCode = InstitutionHosting.DescribeSignIn(institutions, " BETA ", "alpha.gebeta.et", list: false);
        Assert.Equal(("beta", "beta-web"), (byCode.Institution!.Key, byCode.Institution.ClientId));

        var unknown = InstitutionHosting.DescribeSignIn(institutions, "gamma", null, list: true);
        Assert.True(unknown is { Multiple: true, Institution: null, Unknown: true });
        Assert.Equal(["Alpha SACCO", "Beta MFI"], unknown.Choices!.Select(c => c.Name));

        var nothing = InstitutionHosting.DescribeSignIn(institutions, null, "elsewhere.et", list: false);
        Assert.True(nothing is { Institution: null, Unknown: false, Choices: null });

        values["Institutions:beta:Suspended"] = "true";
        var suspended = InstitutionHosting.DescribeSignIn(InstitutionConfiguration.Read(Config(values)), "beta", null, list: true);
        Assert.True(suspended is { Institution: null, Unknown: true });
        Assert.Equal(["alpha"], suspended.Choices!.Select(c => c.Key));

        Assert.False(InstitutionHosting.DescribeSignIn(InstitutionConfiguration.Read(Config(new() { ["ConnectionStrings:Main"] = "Host=db;Database=g" })), "alpha", null, true).Multiple);
    }

    [Fact]
    public async Task A_public_page_opens_the_institution_its_address_names_and_nothing_else_does()
    {
        var values = Two();
        values["Institutions:beta:Hosts"] = "beta.gebeta.et";
        await using var services = Services(values);
        async Task<(int Status, string? Opened)> Send(string query, string host = "erp.gebeta.et", bool publicPage = true)
        {
            await using var scope = services.CreateAsyncScope();
            string? opened = null;
            var app = new ApplicationBuilder(services);
            app.UseInstitutions();
            app.Run(c => { opened = c.RequestServices.GetRequiredService<ICurrentInstitution>().Required.Key; return Task.CompletedTask; });
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            context.Request.Path = "/api/restaurant/guest/Abc_defghijklmnopqrst-";
            context.Request.QueryString = new QueryString(query);
            context.Request.Host = new HostString(host);
            context.SetEndpoint(new Endpoint(null, publicPage ? new EndpointMetadataCollection(new PublicPageMetadata()) : EndpointMetadataCollection.Empty, "page"));
            await app.Build()(context);
            return (context.Response.StatusCode, opened);
        }

        Assert.Equal((200, "alpha"), await Send("?institution=Alpha"));
        Assert.Equal((200, "beta"), await Send("", host: "beta.gebeta.et"));
        Assert.Equal((200, "alpha"), await Send("?institution=alpha", host: "beta.gebeta.et")); // the code printed on the card wins
        Assert.Equal((404, null), await Send("?institution=gamma"));
        Assert.Equal((404, null), await Send(""));
        Assert.Equal((404, null), await Send("?institution=alpha", publicPage: false)); // any other endpoint: only a token names it

        values["Institutions:alpha:Suspended"] = "true";
        Assert.Null(InstitutionHosting.PublicPageInstitution(new DefaultHttpContext { Request = { QueryString = new QueryString("?institution=alpha") } }.Request,
            InstitutionConfiguration.Read(Config(values))));
    }

    [Fact]
    public void A_public_address_names_the_institution_only_when_there_are_several()
    {
        using var two = Services(Two());
        using var scope = two.CreateScope();
        var current = scope.ServiceProvider.GetRequiredService<ICurrentInstitution>();
        current.Use(two.GetRequiredService<IInstitutions>().Find("beta")!);
        Assert.Equal("beta/", PublicPages.InstitutionPart(two.GetRequiredService<IInstitutions>(), current));

        using var one = Services(new() { ["Modules:Enabled:0"] = "core", ["ConnectionStrings:Main"] = "Host=db;Database=gebeta" });
        using var single = one.CreateScope();
        Assert.Equal("", PublicPages.InstitutionPart(one.GetRequiredService<IInstitutions>(), single.ServiceProvider.GetRequiredService<ICurrentInstitution>()));
    }

    /// <summary>The authorization step makes its handlers for every request; one without a token must get 401, not a 500 from Core's database.</summary>
    [Fact]
    public async Task A_request_without_a_token_is_refused_without_opening_a_database()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGebetaAuthorization();
        ModuleLoader.Load(services, Config(Two()), [new CoreStub([], null)]);
        services.AddScoped<IPermissionChecker>(sp => sp.GetRequiredService<ICurrentInstitution>().Required is var _ ? throw new InvalidOperationException("opened a database") : null!);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var policy = await scope.ServiceProvider.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync("perm:core.companies.read");
        var result = await scope.ServiceProvider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity()), null, policy!);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public void Two_institutions_cannot_share_a_web_address()
    {
        var values = Two();
        values["Institutions:alpha:Hosts"] = "sacco.et";
        values["Institutions:beta:Hosts"] = "Sacco.et";
        Assert.Contains("both served at", Assert.Throws<ModuleLoadException>(() => InstitutionConfiguration.Read(Config(values))).Message);
        Assert.Contains("not a host name", Refused("Institutions:beta:Hosts", "https://beta.et/"));
    }

    private sealed class CoreStub(List<string> migrated, string? failsFor) : IErpModule
    {
        public ModuleInfo Info { get; } = new("core", "Core", new Version(1, 0));
        public IReadOnlyList<string> Requires { get; } = [];
        public IReadOnlyList<string> Enhances { get; } = [];
        public IReadOnlyList<Type> PermissionNames { get; } = [];

        public void Register(ModuleRegistrationContext context)
        {
            context.RequireInstitutions();
            context.Services.AddScoped<IModuleMigrator>(sp => new Migrator(sp.GetRequiredService<ICurrentInstitution>().Required.Key, migrated, failsFor));
        }

        public void MapEndpoints(IEndpointRouteBuilder endpoints)
        {
        }
    }

    private sealed class Migrator(string institution, List<string> migrated, string? failsFor) : IModuleMigrator
    {
        public string ModuleId => "core";

        public Task MigrateAsync(CancellationToken cancellationToken)
        {
            if (institution == failsFor)
            {
                throw new InvalidOperationException("The migration failed.");
            }

            migrated.Add(institution);
            return Task.CompletedTask;
        }
    }
}
