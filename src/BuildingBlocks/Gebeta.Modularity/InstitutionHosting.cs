using System.Text;
using System.Text.Json;
using Gebeta.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gebeta.Modularity;

/// <summary>The realm the web app signs in with (docs/institutions.md).</summary>
public sealed record SignInInstitution(string Key, string Name, string Authority, string? ClientId);

public sealed record SignInChoice(string Key, string Name);

/// <summary>
/// What the web app needs before signing in. <see cref="Multiple"/> false: its own default realm. Otherwise the institution asked for (by its
/// code or by the web address), or none: then the web app asks for the code, and <see cref="Unknown"/> says that a code given fits none.
/// </summary>
public sealed record SignInAnswer(bool Multiple, SignInInstitution? Institution = null, IReadOnlyList<SignInChoice>? Choices = null, bool Unknown = false);

/// <summary>Marks an endpoint of a public page (see <see cref="InstitutionHosting.ForPublicPage{TBuilder}"/>).</summary>
public sealed class PublicPageMetadata;

public static class InstitutionHosting
{
    /// <summary>The query value a public page names its institution with, as its QR address does (/t/alpha/{code}).</summary>
    public const string InstitutionQuery = "institution";

    /// <summary>
    /// Open to anyone with a code: a guest at a table, whoever holds a letter. They have no token, so with several institutions the
    /// institution comes from the address instead: <c>?institution=</c>, or else the web address (<c>Hosts</c>). Only such endpoints
    /// take it from there; what they accept is the code, and a code of another institution is simply not found.
    /// </summary>
    public static TBuilder ForPublicPage<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new PublicPageMetadata()).AllowAnonymous();

    /// <summary>The one API path open before an institution is known: it tells the web app where to sign in.</summary>
    public const string SignInPath = "/api/sign-in";

    /// <summary><c>SignIn:ListInstitutions</c>: show every active institution's name to choose from. Off by default: a SACCO's customers need not see the others.</summary>
    public const string ListInstitutionsKey = "SignIn:ListInstitutions";

    /// <summary>
    /// The code given wins over the web address. A suspended institution answers as unknown. Only what Keycloak's own pages show anyway
    /// (the realm's address) and the name are given; never a database.
    /// </summary>
    public static SignInAnswer DescribeSignIn(IInstitutions institutions, string? key, string? host, bool list)
    {
        ArgumentNullException.ThrowIfNull(institutions);
        if (!institutions.IsMultiple)
        {
            return new SignInAnswer(false);
        }

        var asked = !string.IsNullOrWhiteSpace(key);
        var found = asked ? institutions.Find(key!.Trim().ToLowerInvariant()) : institutions.FindByHost(host);
        if (found is { IsActive: false })
        {
            found = null;
        }

        return new SignInAnswer(true,
            found is null ? null : new SignInInstitution(found.Key, found.Name, found.Authority!, found.ClientId),
            list ? [.. institutions.Active.Select(i => new SignInChoice(i.Key, i.Name)).OrderBy(c => c.Name, StringComparer.CurrentCulture)] : null,
            asked && found is null);
    }

    /// <summary>
    /// <c>GET /api/sign-in?institution=&amp;host=</c>, open to anyone. The web app sends its own host name, because a proxy in front of the API
    /// may change the request's; trusting it gives nothing more than the code would.
    /// </summary>
    public static IEndpointConventionBuilder MapInstitutionSignIn(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(SignInPath, (string? institution, string? host, HttpContext context, IInstitutions institutions, IConfiguration configuration) =>
                Results.Ok(DescribeSignIn(institutions, institution, string.IsNullOrWhiteSpace(host) ? context.Request.Host.Host : host,
                    configuration.GetValue<bool>(ListInstitutionsKey))))
            .WithName("SignIn")
            .AllowAnonymous();

    /// <summary>
    /// With several institutions, an API request that no token tied to one goes no further (404), except the sign-in question and the
    /// public pages, whose address names the institution (<see cref="ForPublicPage{TBuilder}"/>). Place it after authorization, so a
    /// request without a needed sign-in still gets 401.
    /// </summary>
    public static IApplicationBuilder UseInstitutions(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var institutions = context.RequestServices.GetRequiredService<IInstitutions>();
            var current = context.RequestServices.GetRequiredService<ICurrentInstitution>();
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                && !context.Request.Path.StartsWithSegments(SignInPath, StringComparison.OrdinalIgnoreCase)
                && institutions.IsMultiple && current.Value is null)
            {
                if (context.GetEndpoint()?.Metadata.GetMetadata<PublicPageMetadata>() is null || PublicPageInstitution(context.Request, institutions) is not { } named)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                current.Use(named);
            }

            await next(context).ConfigureAwait(false);
        });

    /// <summary>The active institution a public page's request names: by <c>?institution=</c>, or else by the web address. Suspended: none.</summary>
    public static Institution? PublicPageInstitution(HttpRequest request, IInstitutions institutions)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(institutions);
        var named = request.Query[InstitutionQuery];
        var found = named.Count == 1 && !string.IsNullOrWhiteSpace(named[0]) ? institutions.Find(named[0]!.Trim().ToLowerInvariant()) : institutions.FindByHost(request.Host.Host);
        return found is { IsActive: true } ? found : null;
    }

    /// <summary>A scope for background work of one institution.</summary>
    public static AsyncServiceScope CreateInstitutionScope(this IServiceScopeFactory scopes, Institution institution)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentInstitution>().Use(institution);
        return scope;
    }

    /// <summary>
    /// The issuer a bearer token claims, NOT verified: only to choose which realm must verify it. A false claim is sent to a realm that
    /// did not sign it, and refused there.
    /// </summary>
    public static string? ClaimedIssuer(string? authorizationHeader)
    {
        const string Bearer = "Bearer ";
        if (authorizationHeader?.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        var parts = authorizationHeader[Bearer.Length..].Trim().Split('.');
        if (parts.Length != 3)
        {
            return null;
        }

        try
        {
            var body = parts[1].Replace('-', '+').Replace('_', '/');
            using var json = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(body.PadRight((body.Length + 3) / 4 * 4, '='))));
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("iss", out var issuer)
                && issuer.ValueKind == JsonValueKind.String ? issuer.GetString() : null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Asks every active institution's database. One that does not answer makes the server Degraded, not Unhealthy: a load balancer must not
    /// take the server away from the others.
    /// </summary>
    public static async Task<HealthCheckResult> CheckInstitutionsAsync(this IServiceScopeFactory scopes, IInstitutions institutions, string database,
        Func<IServiceProvider, CancellationToken, Task<bool>> canConnect, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(institutions);
        ArgumentNullException.ThrowIfNull(canConnect);
        Exception? error = null;
        var down = new List<string>();
        foreach (var institution in institutions.Active)
        {
            try
            {
                await using var scope = scopes.CreateInstitutionScope(institution);
                if (!await canConnect(scope.ServiceProvider, cancellationToken).ConfigureAwait(false))
                {
                    down.Add(institution.Key);
                }
            }
#pragma warning disable CA1031 // a health check reports any failure instead of throwing
            catch (Exception ex)
#pragma warning restore CA1031
            {
                down.Add(institution.Key);
                error = ex;
            }
        }

        var text = $"Cannot connect to the {database} database of: {string.Join(", ", down)}.";
        return down.Count == 0 ? HealthCheckResult.Healthy()
            : down.Count < institutions.Active.Count ? HealthCheckResult.Degraded(text, error)
            : HealthCheckResult.Unhealthy(text, error);
    }
}
