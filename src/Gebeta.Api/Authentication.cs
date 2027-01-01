using Gebeta.Application;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace Gebeta.Api;

internal static class AuthenticationSetup
{
    /// <summary>
    /// With one institution: the realm in <c>Authentication:Authority</c>. With several (docs/institutions.md): a scheme per active institution,
    /// each trusting only its own realm. The issuer a token claims chooses the scheme; the scheme verifies issuer and signature, and only then
    /// is the request tied to the institution. A token of a suspended or unknown realm fits no scheme and is refused (401).
    /// </summary>
    public static void AddGebetaAuthentication(this WebApplicationBuilder builder)
    {
        var institutions = InstitutionConfiguration.Read(builder.Configuration);
        if (!institutions.IsMultiple)
        {
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options => Configure(builder, options));
            return;
        }

        const string Chooser = "institution";
        var authentication = builder.Services.AddAuthentication(Chooser);
        authentication.AddPolicyScheme(Chooser, null, options => options.ForwardDefaultSelector = context =>
            SchemeOf(institutions.FindByIssuer(InstitutionHosting.ClaimedIssuer(context.Request.Headers.Authorization)) ?? institutions.Active[0]));

        foreach (var key in institutions.Active.Select(i => i.Key))
        {
            var institution = institutions.Find(key)!;
            authentication.AddJwtBearer(SchemeOf(institution), options =>
            {
                Configure(builder, options);
                options.Authority = institution.Authority;
                if (!string.IsNullOrEmpty(institution.MetadataAddress))
                {
                    options.MetadataAddress = institution.MetadataAddress;
                }

                options.TokenValidationParameters.ValidateIssuer = true;
                options.TokenValidationParameters.ValidIssuer = institution.Issuer;
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        // The host's own catalogue, so every service compares the same objects.
                        var own = context.HttpContext.RequestServices.GetRequiredService<IInstitutions>().Find(institution.Key)!;
                        context.HttpContext.RequestServices.GetRequiredService<ICurrentInstitution>().Use(own);
                        return Task.CompletedTask;
                    },
                };
            });
        }
    }

    private static string SchemeOf(Institution institution) => $"institution-{institution.Key}";

    private static void Configure(WebApplicationBuilder builder, JwtBearerOptions options)
    {
        builder.Configuration.GetSection("Authentication").Bind(options);
        // Keycloak is reached over plain HTTP inside the Docker network; HTTPS is required elsewhere unless configured.
        options.RequireHttpsMetadata = builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", !builder.Environment.IsDevelopment());
        options.MapInboundClaims = false; // keep Keycloak's claim names: sub, preferred_username, email, name
        options.TokenValidationParameters.NameClaimType = "preferred_username";
    }
}
