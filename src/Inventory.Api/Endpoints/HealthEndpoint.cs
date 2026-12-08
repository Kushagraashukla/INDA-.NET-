using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Inventory.Api.Endpoints;

internal static class HealthEndpoint
{
    public const string Route = "/api/health";

    /// <summary>
    /// <c>GET /api/health</c>: 200 <c>{"status":"Healthy"}</c> when the database can be
    /// reached, otherwise 503 <c>{"status":"Unhealthy"}</c>. Only the overall status is returned.
    /// </summary>
    public static IEndpointRouteBuilder MapHealthEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route, async (HealthCheckService healthChecks, CancellationToken cancellationToken) =>
            {
                var report = await healthChecks.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
                var response = new HealthResponse(report.Status.ToString());

                return report.Status == HealthStatus.Unhealthy
                    ? Results.Json(response, statusCode: StatusCodes.Status503ServiceUnavailable)
                    : Results.Ok(response);
            })
            .WithName("GetHealth")
            .WithTags("Health")
            .Produces<HealthResponse>(StatusCodes.Status200OK)
            .Produces<HealthResponse>(StatusCodes.Status503ServiceUnavailable);

        return endpoints;
    }
}

internal sealed record HealthResponse(string Status);
