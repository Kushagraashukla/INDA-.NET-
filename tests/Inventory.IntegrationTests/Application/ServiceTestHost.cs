using Inventory.Application;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Identity;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Security;
using Inventory.IntegrationTests.Persistence;
using Inventory.IntegrationTests.Persistence.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Application;

internal sealed class TestCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }
}

internal sealed class TestClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 1, 15, 6, 0, 0, DateTimeKind.Utc);
}

/// <summary>
/// The real Application + Infrastructure registrations over a temporary SQLite file. Each
/// <see cref="RunAsync{TService}"/> call uses a fresh DI scope (fresh DbContext), like one API
/// request. An administrator with every permission, granted at the top-level unit including
/// sub-units, is signed in by default.
/// </summary>
internal sealed class ServiceTestHost : IDisposable
{
    public const string AdminPassword = "Admin-Pass-1";

    private readonly ServiceProvider _provider;

    private ServiceTestHost(SchemaTestDatabase database, CoreWorld world)
    {
        Database = database;
        World = world;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(Path.GetTempPath());
        services.Configure<DatabaseOptions>(o => o.Path = database.FilePath);
        services.AddSingleton<ICurrentUser>(CurrentUser);
        services.AddSingleton<IClock>(Clock);
        services.AddSingleton<IPasswordHasher>(Hasher);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public SchemaTestDatabase Database { get; }

    public CoreWorld World { get; }

    public TestCurrentUser CurrentUser { get; } = new();

    public TestClock Clock { get; } = new();

    /// <summary>Low iteration count keeps tests fast; production uses the default.</summary>
    public Pbkdf2PasswordHasher Hasher { get; } = new(2_000);

    public Guid AdminUserId { get; private set; }

    public static DateOnly GrantStart => new(2026, 1, 1);

    public static async Task<ServiceTestHost> CreateAsync()
    {
        var database = await SchemaTestDatabase.CreateAsync(TestContext.Current.CancellationToken);
        var host = new ServiceTestHost(database, await CoreWorld.CreateAsync(database));
        await host.RunAsync<PermissionCatalogSeeder>(s => s.SeedAsync(TestContext.Current.CancellationToken));
        host.AdminUserId = await host.CreateUserWithGrantAsync("admin", host.World.Battalion.Id, includeSubunits: true, [.. PermissionCatalog.All.Select(p => p.Code)]);
        host.CurrentUser.UserId = host.AdminUserId;
        return host;
    }

    public async Task<T> RunAsync<TService, T>(Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = _provider.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task RunAsync<TService>(Func<TService, Task> action)
        where TService : notnull
    {
        await using var scope = _provider.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public InventoryDbContext NewContext() => Database.NewContext();

    /// <summary>Creates an active user (password already changed) holding the permissions through a new role and grant.</summary>
    public async Task<Guid> CreateUserWithGrantAsync(
        string username,
        Guid scopeUnitId,
        bool includeSubunits,
        string[] permissionCodes,
        DateOnly? validTo = null)
    {
        await using var context = NewContext();
        var ct = TestContext.Current.CancellationToken;
        var user = new User
        {
            Username = username,
            DisplayName = username,
            PasswordHash = Hasher.Hash(AdminPassword),
            MustChangePassword = false,
            CreatedAt = Clock.UtcNow,
        };
        var role = new Role { RoleCode = "ROLE_" + username.ToUpperInvariant(), Name = username };
        context.AddRange(user, role);
        foreach (var permission in await context.Permissions.Where(p => permissionCodes.Contains(p.PermissionCode)).ToListAsync(ct))
        {
            context.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        }

        context.Add(new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = scopeUnitId, IncludeSubunits = includeSubunits, ValidFrom = GrantStart, ValidTo = validTo });
        await context.SaveChangesAsync(ct);
        return user.Id;
    }

    public async Task SetSettingAsync(string key, string value)
    {
        await using var context = NewContext();
        context.Settings.Add(new Setting { SettingKey = key, SettingValue = value, ValueTypeCode = SettingValueTypes.Integer });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        _provider.Dispose();
        Database.Dispose();
    }
}
