using System.Security.Claims;
using Gebeta.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Gebeta.Modularity;

public static class AuthorizationExtensions
{
    private const string PolicyPrefix = "perm:";

    /// <summary>
    /// Requires the signed-in user to hold <paramref name="permission"/> (e.g. <c>core.companies.create</c>).
    /// Returns 401 when not signed in and 403 when the permission is missing.
    /// </summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(PolicyPrefix + permission);

    /// <summary>Either permission is enough, for what both a create and an edit screen need (a suggestion, a list to choose from).</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission, string orPermission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization($"{PolicyPrefix}{permission}|{orPermission}");

    /// <summary>Any one of the permissions is enough, for a list several screens choose from.</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission, string orPermission, params string[] orMore)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization($"{PolicyPrefix}{string.Join('|', new[] { permission, orPermission }.Concat(orMore))}");

    /// <summary>
    /// For an address whose <c>{action}</c> part names the step: the steps listed need their own permission, any other step needs
    /// <paramref name="permission"/>. So cancelling can be given apart from the rest.
    /// </summary>
    public static TBuilder RequirePermissionByAction<TBuilder>(this TBuilder builder, string permission, params (string Action, string Permission)[] steps)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization($"{PolicyPrefix}{permission};{string.Join(';', steps.Select(s => $"{s.Action}={s.Permission}"))}");

    /// <summary>Every permission a policy name can ask for (none when the policy is not a permission policy).</summary>
    public static IReadOnlyList<string> PermissionsOf(string? policyName) =>
        policyName?.StartsWith(PolicyPrefix, StringComparison.Ordinal) != true
            ? []
            : policyName[PolicyPrefix.Length..].Split(';').SelectMany(part => part[(part.IndexOf('=', StringComparison.Ordinal) + 1)..].Split('|')).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Permission policies, the current user from the token, and "signed in" as the default for every endpoint.</summary>
    public static IServiceCollection AddGebetaAuthorization(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    /// <summary><c>a.b.read</c>, <c>a.b.create|a.b.edit</c> (either) or <c>a.b.edit;cancel=a.b.cancel</c> (by the step in the address).</summary>
    private sealed class PermissionRequirement(string rule) : IAuthorizationRequirement
    {
        private readonly string[] _parts = rule.Split(';');

        public string[] For(object? resource)
        {
            var action = _parts.Length > 1 ? (resource as HttpContext)?.GetRouteValue("action") as string : null;
            var step = action is null ? null : _parts.Skip(1).FirstOrDefault(p => p.StartsWith(action + "=", StringComparison.OrdinalIgnoreCase));
            return (step is null ? _parts[0] : step[(step.IndexOf('=', StringComparison.Ordinal) + 1)..]).Split('|');
        }
    }

    private sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
    {
        public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            if (policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
            {
                return new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .AddRequirements(new PermissionRequirement(policyName[PolicyPrefix.Length..]))
                    .Build();
            }

            return await base.GetPolicyAsync(policyName).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The checker is taken only for a signed-in user: every request makes the handlers, and the checker opens Core's database, which
    /// a request without a token has none of when the installation serves several institutions (docs/institutions.md).
    /// </summary>
    private sealed class PermissionHandler(IServiceProvider services) : AuthorizationHandler<PermissionRequirement>
    {
        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (context.User.Identity?.IsAuthenticated != true)
            {
                return;
            }

            var checker = services.GetRequiredService<IPermissionChecker>();

            foreach (var permission in requirement.For(context.Resource))
            {
                if (await checker.HasPermissionAsync(permission, CancellationToken.None).ConfigureAwait(false))
                {
                    context.Succeed(requirement);
                    return;
                }
            }
        }
    }

    /// <summary>Reads the Keycloak claims (raw names: sub, preferred_username, email, name).</summary>
    private sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
    {
        private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

        public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
        public string? ExternalId => Claim("sub");
        public string? Username => Claim("preferred_username") ?? ExternalId;
        public string? Email => Claim("email");
        public string? FullName => Claim("name");
        public DateTimeOffset? SignedInAt => long.TryParse(Claim("auth_time"), System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds is > 0 and < 253402300800
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

        private string? Claim(string type) => Principal?.FindFirst(type)?.Value;
    }
}
