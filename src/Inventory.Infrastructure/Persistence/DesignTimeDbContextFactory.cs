using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Used only by the EF Core tools (<c>dotnet ef</c>). The target database file is taken from
/// the <c>INVENTORY_DB_PATH</c> environment variable, defaulting to
/// <c>.data/inventory.design.db</c> under the current directory. Migrations are generated into
/// <c>Persistence/Migrations</c>:
/// <code>
/// dotnet ef migrations add &lt;Name&gt; --project src/Inventory.Infrastructure --output-dir Persistence/Migrations
/// </code>
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    public const string DatabasePathVariable = "INVENTORY_DB_PATH";

    public InventoryDbContext CreateDbContext(string[] args)
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var configuredPath = Environment.GetEnvironmentVariable(DatabasePathVariable);

        var options = new DatabaseOptions
        {
            Path = string.IsNullOrWhiteSpace(configuredPath)
                ? System.IO.Path.Combine(".data", "inventory.design.db")
                : configuredPath,
        };

        var databaseFile = options.ResolveFullPath(currentDirectory);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(databaseFile)!);

        var dbOptions = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlite(SqliteConnectionStrings.ForMigrationTool(databaseFile))
            .AddInterceptors(new SqlitePragmaInterceptor())
            .Options;

        return new InventoryDbContext(dbOptions);
    }
}
