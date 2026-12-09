using System.Data.Common;
using Inventory.Application.Common.Abstractions;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Infrastructure;

public sealed class SqliteConnectionPragmaTests
{
    [Fact]
    public async Task Every_connection_opened_by_the_context_has_the_mandatory_pragmas()
    {
        using var database = TemporaryDatabase.CreateExisting();
        await using var provider = BuildProvider(database.FilePath);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var ct = TestContext.Current.CancellationToken;

        await context.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = context.Database.GetDbConnection();

            Assert.Equal("1", await PragmaAsync(connection, "foreign_keys", ct));
            Assert.Equal("wal", await PragmaAsync(connection, "journal_mode", ct));
            Assert.Equal("2", await PragmaAsync(connection, "synchronous", ct)); // 2 = FULL
            Assert.Equal("5000", await PragmaAsync(connection, "busy_timeout", ct));
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    [Fact]
    public async Task Health_probe_reports_true_for_an_existing_database()
    {
        using var database = TemporaryDatabase.CreateExisting();
        await using var provider = BuildProvider(database.FilePath);
        await using var scope = provider.CreateAsyncScope();

        var probe = scope.ServiceProvider.GetRequiredService<IDatabaseHealthProbe>();

        Assert.True(await probe.CanConnectAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Runtime_never_creates_a_missing_database()
    {
        using var database = TemporaryDatabase.CreateMissing();
        await using var provider = BuildProvider(database.FilePath);
        await using var scope = provider.CreateAsyncScope();

        var probe = scope.ServiceProvider.GetRequiredService<IDatabaseHealthProbe>();

        Assert.False(await probe.CanConnectAsync(TestContext.Current.CancellationToken));
        Assert.False(File.Exists(database.FilePath));
    }

    private static ServiceProvider BuildProvider(string databaseFile)
    {
        var services = new ServiceCollection();
        services.Configure<DatabaseOptions>(options => options.Path = databaseFile);
        services.AddInfrastructure(AppContext.BaseDirectory);
        services.AddScoped<Inventory.Application.Common.Abstractions.ICurrentUser, NoUser>(); // supplied by the host
        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed class NoUser : Inventory.Application.Common.Abstractions.ICurrentUser
    {
        public Guid? UserId => null;
    }

    private static async Task<string?> PragmaAsync(DbConnection connection, string name, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA {name};";
        var value = await command.ExecuteScalarAsync(ct);
        return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }
}
