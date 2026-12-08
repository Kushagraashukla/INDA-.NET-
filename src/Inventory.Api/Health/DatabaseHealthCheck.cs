using Inventory.Application.Common.Abstractions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Inventory.Api.Health;

/// <summary>
/// Reports whether the database can be opened. The result carries no description or data,
/// so neither the file location nor provider details can leak through the health endpoint.
/// </summary>
internal sealed class DatabaseHealthCheck(IDatabaseHealthProbe probe) : IHealthCheck
{
    public const string Name = "database";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var canConnect = await probe.CanConnectAsync(cancellationToken).ConfigureAwait(false);
        return canConnect ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
    }
}
