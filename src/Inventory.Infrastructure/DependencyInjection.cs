using Inventory.Application.Common.Abstractions;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Inventory.Infrastructure;

/// <summary>
/// Registration entry point for the Infrastructure layer.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence (single SQLite database, ADR-04) and other adapters.
    /// <see cref="DatabaseOptions"/> must be configured by the host (for example bound from the
    /// <c>Database</c> configuration section); it is read when a context is created.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="baseDirectory">Directory used to resolve a relative database path (the host content root).</param>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        services.AddOptions<DatabaseOptions>();
        services.AddSingleton<SqlitePragmaInterceptor>();
        services.AddDbContext<InventoryDbContext>((provider, options) =>
        {
            var databaseFile = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ResolveFullPath(baseDirectory);
            options
                .UseSqlite(SqliteConnectionStrings.ForRuntime(databaseFile))
                .AddInterceptors(provider.GetRequiredService<SqlitePragmaInterceptor>());
        });

        services.AddScoped<IDatabaseHealthProbe, DatabaseHealthProbe>();

        return services;
    }
}
