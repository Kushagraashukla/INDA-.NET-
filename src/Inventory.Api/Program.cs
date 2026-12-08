using System.Net;
using Inventory.Api.Endpoints;
using Inventory.Api.ErrorHandling;
using Inventory.Api.Health;
using Inventory.Api.Hosting;
using Inventory.Application;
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

// Error handling: RFC 9457 problem details; no exception details leave the process.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Health.
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(DatabaseHealthCheck.Name);

// OpenAPI document (served in Development only; generated locally, no external resources).
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthEndpoint();

await app.RunAsync().ConfigureAwait(false);
