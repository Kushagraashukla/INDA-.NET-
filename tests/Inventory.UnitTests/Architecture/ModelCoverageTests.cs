using System.Reflection;
using Inventory.Application;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Queries;
using Inventory.Application.Modules.Reporting;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.UnitTests.Architecture;

/// <summary>
/// Every Domain entity is mapped by the single DbContext, to a table carrying its module prefix,
/// and every use-case service can be resolved from the composition used by the hosts.
/// </summary>
public sealed class ModelCoverageTests
{
    private static readonly Dictionary<string, string> ModulePrefixes = new(StringComparer.Ordinal)
    {
        ["Administration"] = "adm_",
        ["Organization"] = "org_",
        ["Personnel"] = "per_",
        ["Identity"] = "idn_",
        ["Inventory"] = "inv_",
        ["Transactions"] = "trx_",
        ["Assignments"] = "asg_",
        ["Approvals"] = "apr_",
        ["Maintenance"] = "mnt_",
        ["Reconciliation"] = "rec_",
        ["Audit"] = "aud_",
        ["Reporting"] = "rpt_",
        ["Demands"] = "dmd_",
        ["Receipts"] = "rcp_",
        ["Inspections"] = "ver_",
        ["Ammunition"] = "amm_",
    };

    private static InventoryDbContext NewContext() =>
        new(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite("Data Source=:memory:").Options);

    private static IEnumerable<Type> DomainEntityTypes() =>
        DomainAssembly.Reference.GetTypes().Where(t =>
            t is { IsClass: true, IsAbstract: false, IsPublic: true }
            && t.Namespace?.StartsWith("Inventory.Domain.Modules.", StringComparison.Ordinal) == true
            && t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(p => p.CanWrite)
            && t.GetProperty("EqualityContract", BindingFlags.NonPublic | BindingFlags.Instance) is null); // value records such as StockFacets are not entities

    [Fact]
    public void Every_domain_entity_is_mapped_to_a_table_with_its_module_prefix()
    {
        using var context = NewContext();
        var model = context.Model;

        foreach (var type in DomainEntityTypes())
        {
            var entity = model.FindEntityType(type);
            Assert.True(entity is not null, $"{type.FullName} is not mapped.");
            var module = type.Namespace!.Split('.')[^1];
            Assert.StartsWith(ModulePrefixes[module], entity.GetTableName(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_mapped_entity_has_a_dbset()
    {
        using var context = NewContext();
        var dbSetTypes = typeof(InventoryDbContext).GetProperties()
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(p => p.PropertyType.GetGenericArguments()[0])
            .ToHashSet();

        Assert.All(context.Model.GetEntityTypes(), e => Assert.Contains(e.ClrType, dbSetTypes));
        Assert.Equal(132, context.Model.GetEntityTypes().Count());
    }

    [Fact]
    public void Use_case_services_resolve_from_the_host_composition()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(Path.GetTempPath());
        services.Configure<DatabaseOptions>(o => o.Path = "inventory.db"); // never opened: resolving does not connect
        services.AddScoped<ICurrentUser, NoUser>();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        Type[] useCases =
        [
            typeof(OrganizationService), typeof(PersonnelService), typeof(AuthenticationService), typeof(UserAccountService),
            typeof(RoleService), typeof(PermissionCatalogSeeder), typeof(CatalogueService), typeof(StockPositionQueries), typeof(IAccessControl),
            typeof(SessionService), typeof(ApprovalService), typeof(DocumentService), typeof(PostingEngine), typeof(LedgerIntegrityService),
            typeof(AccountingPeriodService), typeof(AssignmentService), typeof(MaintenanceService), typeof(ReconciliationService),
            typeof(ReportService), typeof(AdministrationService), typeof(SystemSeeder), typeof(InstallationService), typeof(BackupService),
            typeof(ListQueries), typeof(DatabaseInitializer), typeof(DemandService), typeof(WorkflowQueries), typeof(TechnicalAcceptanceGate),
        ];
        Assert.All(useCases, t => Assert.NotNull(scope.ServiceProvider.GetRequiredService(t)));
    }

    private sealed class NoUser : ICurrentUser
    {
        public Guid? UserId => null;
    }
}
