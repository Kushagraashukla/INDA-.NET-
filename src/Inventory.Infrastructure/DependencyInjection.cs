using Inventory.Application.Common.Abstractions;
using Inventory.Application.Installation;
using Inventory.Application.Queries;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Receipts;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Reporting;
using Inventory.Application.Modules.Transactions;
using Inventory.Infrastructure.Audit;
using Inventory.Infrastructure.Common;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.DataAccess;
using Inventory.Infrastructure.Reporting;
using Inventory.Infrastructure.Security;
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
        services.AddSingleton(provider => new DatabaseFileLocation(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ResolveFullPath(baseDirectory)));
        services.AddSingleton<IInstallationSecret>(provider => new FileInstallationSecret(provider.GetRequiredService<DatabaseFileLocation>().SetupTokenFile));
        services.AddSingleton<DatabaseInitializer>();
        services.AddSingleton<SqlitePragmaInterceptor>();
        services.AddScoped<AuditContext>();
        services.AddScoped<AuditInterceptor>();
        services.AddDbContext<InventoryDbContext>((provider, options) =>
        {
            var databaseFile = provider.GetRequiredService<DatabaseFileLocation>().FullPath;
            options
                .UseSqlite(SqliteConnectionStrings.ForRuntime(databaseFile))
                .AddInterceptors(provider.GetRequiredService<SqlitePragmaInterceptor>(), provider.GetRequiredService<AuditInterceptor>());
        });

        services.AddScoped<IDatabaseHealthProbe, DatabaseHealthProbe>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddSingleton<Inventory.Application.Modules.Inventory.IBarcodeEncoder, Inventory.Infrastructure.Barcodes.ZXingCode128Encoder>();
        services.AddScoped<IAdministrationReader, AdministrationReader>();
        services.AddScoped<IAdministrationData, AdministrationData>();
        services.AddScoped<IBackupStore, SqliteBackupStore>();
        services.AddScoped<IListQueryData, ListQueryData>();
        services.AddScoped<IDetailQueryData, DetailQueryData>();
        services.AddScoped<IWorkflowQueryData, WorkflowQueryData>();
        services.AddScoped<IRecordQueryData, RecordQueryData>();
        services.AddScoped<IDemandData, DemandData>();
        services.AddScoped<PermanentIssueData>();
        services.AddScoped<IPermanentIssueData>(sp => sp.GetRequiredService<PermanentIssueData>());
        services.AddScoped<IDutyData, DutyData>();
        services.AddScoped<Inventory.Application.Modules.Inspections.IVerificationData, VerificationData>();
        services.AddScoped<Inventory.Application.Modules.Ammunition.IAmmunitionData, AmmunitionData>();
        services.AddScoped<IReturnData, ReturnData>();
        services.AddScoped<TransferData>();
        services.AddScoped<ITransferData>(sp => sp.GetRequiredService<TransferData>());
        services.AddScoped<Inventory.Application.Modules.Transactions.IDispatchReceiptGuard>(sp => sp.GetRequiredService<TransferData>());
        services.AddScoped<Inventory.Application.Modules.Transactions.IPermanentIssueControls>(sp => sp.GetRequiredService<PermanentIssueData>());
        services.AddScoped<IAcceptanceData, AcceptanceData>();
        services.AddScoped<IOrganizationData, OrganizationData>();
        services.AddScoped<IPersonnelData, PersonnelData>();
        services.AddScoped<IIdentityData, IdentityData>();
        services.AddScoped<IInventoryData, InventoryData>();
        services.AddScoped<IWeaponData, WeaponData>();
        services.AddScoped<IReceiptData, ReceiptData>();
        services.AddScoped<IWeaponRegistrationData, WeaponRegistrationData>();
        services.AddScoped<ITransactionData, TransactionData>();
        services.AddScoped<IAssignmentData, AssignmentData>();
        services.AddScoped<IApprovalData, ApprovalData>();
        services.AddScoped<IMaintenanceData, MaintenanceData>();
        services.AddScoped<FaultyItemData>();
        services.AddScoped<IFaultyItemData>(sp => sp.GetRequiredService<FaultyItemData>());
        services.AddScoped<IRepairOutwardClearance>(sp => sp.GetRequiredService<FaultyItemData>());
        services.AddScoped<IRepairFlowData, RepairFlowData>();
        services.AddScoped<IRepairLegData, RepairLegData>();
        services.AddScoped<IRepairDispatchData, RepairDispatchData>();
        services.AddScoped<IRepairLegConsistencyData, RepairLegConsistencyData>();
        services.AddScoped<IRepairLinkCleanupData, RepairLinkCleanupData>();
        services.AddScoped<IReconciliationData, ReconciliationData>();
        services.AddSingleton<IObservationEvidenceStore, FileObservationEvidenceStore>();
        services.AddScoped<IRecordNumbers, RecordNumbers>();
        services.AddScoped<IReportingData, ReportingData>();
        services.AddSingleton<IReportRenderer, PdfReportRenderer>();
        services.AddSingleton<IReportRenderer, XlsxReportRenderer>();
        services.AddScoped<ISecurityEventLog, SecurityEventLog>();
        services.AddSingleton<ISessionStore, InMemorySessionStore>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        return services;
    }
}
