using Gebeta.Api;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddExceptionHandler<ConcurrencyExceptionHandler>();
builder.Services.AddHealthChecks();

// Sign-in is done by Keycloak; the API only validates its access tokens. One realm ("gebeta"), or one per institution.
builder.AddGebetaAuthentication();
builder.Services.AddGebetaAuthorization();

// Integration events between modules go through RabbitMQ (docs/messaging.md).
builder.Services.AddGebetaMessaging(builder.Configuration);

// Every module the image contains. Which of them run is decided by Modules:Enabled.
builder.AddGebetaModules(Gebeta.Composition.ModuleCatalogue.All());

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.UseInstitutions();
app.MapOpenApi().AllowAnonymous();
app.MapInstitutionSignIn(); // which realm the web app signs in with

// Liveness: the process answers. Readiness: dependencies (database, RabbitMQ) are reachable.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { ResultStatusCodes = { [HealthStatus.Degraded] = StatusCodes.Status200OK } }).AllowAnonymous();

app.MapGebetaModules();
app.MapChangeHistory();
app.MapRelatedDocuments();

// "--migrate": update every module's schema and exit (the migrate container).
// Database:MigrateOnStartup: update, then keep running (development).
if (await app.RunMigrationsIfRequestedAsync(args).ConfigureAwait(false))
{
    return;
}

await app.RunAsync().ConfigureAwait(false);

/// <summary>Entry point, visible to integration tests.</summary>
public partial class Program;
