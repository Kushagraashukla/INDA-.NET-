using System.Net;
using Inventory.Api.Endpoints;
using Inventory.Api.ErrorHandling;
using Inventory.Api.Health;
using Inventory.Api.Hosting;
using Inventory.Api.Security;
using Inventory.Application;
using Inventory.Application.Common.Abstractions;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Host binding: loopback only, never a network interface (ADR-13).
var hostOptions = builder.Configuration.GetSection(ApiHostOptions.SectionName).Get<ApiHostOptions>()
    ?? new ApiHostOptions();
hostOptions.Validate();
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Listen(IPAddress.Loopback, hostOptions.Port);
});

// Layers.
builder.Services.AddOptions<DatabaseOptions>()
    .Bind(builder.Configuration.GetSection(DatabaseOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.Path),
        $"Configuration value '{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.Path)}' is required.")
    .ValidateOnStart();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Environment.ContentRootPath);

// Sessions: the transport (Bearer header or cookie) is configuration, not code (OQ-26).
var sessionTransport = builder.Configuration.GetSection(SessionTransportOptions.SectionName).Get<SessionTransportOptions>()
    ?? new SessionTransportOptions();
sessionTransport.Validate();
builder.Services.AddSingleton(sessionTransport);
builder.Services.AddScoped<SessionCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<SessionCurrentUser>());

// Error handling: RFC 9457 problem details; no exception details leave the process.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Database startup step (create only if allowed, migrate only if allowed, seed) and automatic backups.
builder.Services.AddSingleton(TimeProvider.System);
if (builder.Configuration.GetValue("Verification:AutomaticGeneration", true))
{
    builder.Services.AddHostedService<VerificationSchedulerService>();
}

if (builder.Configuration.GetValue("Backup:Automatic", true))
{
    builder.Services.AddHostedService<AutomaticBackupService>();
}

if (builder.Configuration.GetValue("Transfers:AcknowledgementSweep", true))
{
    builder.Services.AddHostedService<TransferReminderService>();
}

// Health.
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(DatabaseHealthCheck.Name);

// OpenAPI document (served in Development only; generated locally, no external resources).
builder.Services.AddOpenApi();

var app = builder.Build();

await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None).ConfigureAwait(false);

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseMiddleware<SessionMiddleware>();
app.UseMiddleware<IdempotencyMiddleware>();
app.MapHealthEndpoint();
app.MapSessionEndpoints();
app.MapDevQuickLoginEndpoints();
app.MapApiEndpoints();

await app.RunAsync().ConfigureAwait(false);

/// <summary>Entry point; public so integration tests can host the API in-process.</summary>
public partial class Program;
