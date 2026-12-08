using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Inventory.IntegrationTests.Api;

/// <summary>
/// Hosts the real API in-process against a specific SQLite file.
/// </summary>
internal sealed class InventoryApiFactory(string databaseFile, string environment) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("Database:Path", databaseFile);
    }
}
