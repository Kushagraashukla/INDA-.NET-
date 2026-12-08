using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Application;

/// <summary>
/// Registration entry point for the Application layer. Each module adds its use-case
/// services here as the module is implemented (P4 onwards).
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
