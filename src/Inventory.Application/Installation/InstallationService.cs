using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Installation;

/// <summary>
/// One-time secret that authorizes the first-administrator setup. The host creates it while no
/// administrator exists and keeps it on the local machine only; it is consumed by a successful setup.
/// </summary>
public interface IInstallationSecret
{
    bool Verify(string? token);

    void Consume();
}

/// <summary>Explicit first-run configuration: the root of the hierarchy, the first administrator and the first accounting period.</summary>
public sealed record InitialSetup(
    string SetupToken,
    string RootLevelCode,
    string RootLevelName,
    string RootUnitCode,
    string RootUnitName,
    string AdministratorUsername,
    string AdministratorDisplayName,
    string AdministratorPassword,
    DateOnly AccountingStartDate,
    DateOnly FirstPeriodEndDate);

public sealed record SetupCompleted(Guid AdministratorUserId, Guid RootUnitId, Guid PeriodId);

/// <summary>
/// Secure first-administrator setup. There is no default account or password: setup is possible only
/// while no user other than the System actor exists, and only with the one-time local setup secret.
/// The administrator receives administrative permissions only — not the operational maker/checker
/// permissions (documents, approvals, assignments, records), which are granted explicitly later
/// and are audited like every grant.
/// </summary>
public sealed class InstallationService(
    IAdministrationData data,
    IIdentityData identity,
    IOrganizationData organization,
    IPasswordHasher hasher,
    IInstallationSecret secret,
    ISecurityEventLog securityEvents,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public const string AdministratorRoleCode = "SYSTEM_ADMINISTRATOR";

    /// <summary>Administrative permissions of the first administrator (configuration, users, audit, backup).</summary>
    public static readonly IReadOnlyList<string> AdministratorPermissions =
    [
        PermissionCatalog.SettingsManage, PermissionCatalog.BackupRestore, PermissionCatalog.OrganizationManage, PermissionCatalog.PersonnelManage,
        PermissionCatalog.UserManage, PermissionCatalog.RoleManage, PermissionCatalog.CatalogueManage, PermissionCatalog.AuthorizationManage,
        PermissionCatalog.PeriodManage, PermissionCatalog.LedgerIntegrity, PermissionCatalog.ApprovalRuleManage, PermissionCatalog.MaintenanceManage,
        PermissionCatalog.AuditView, PermissionCatalog.StockView, PermissionCatalog.ReportGenerate,
        PermissionCatalog.VerificationAuthority, // records the inspection appointment orders; it confers no right to inspect, review or verify
    ];

    public Task<bool> IsSetupPendingAsync(CancellationToken cancellationToken) => NotSetUpAsync(cancellationToken);

    public async Task<SetupCompleted> SetUpAsync(InitialSetup command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                Guard.Rule(await NotSetUpAsync(ct).ConfigureAwait(false), "setup.completed", "The system has already been set up.");
                if (!secret.Verify(command.SetupToken))
                {
                    throw new AccessDeniedException("setup");
                }

                var username = Guard.Required(command.AdministratorUsername, "Username");
                Guard.Rule(!string.Equals(username, User.SystemUsername, StringComparison.OrdinalIgnoreCase), "idn.user.reserved", $"The username '{username}' is reserved.");
                PasswordRules.Validate(command.AdministratorPassword);
                Guard.Rule(command.FirstPeriodEndDate >= command.AccountingStartDate, "trx.period.dates", "The period cannot end before it starts.");

                var level = new LevelType { LevelCode = Guard.Required(command.RootLevelCode, "Level code").ToUpperInvariant(), Name = Guard.Required(command.RootLevelName, "Level name"), RankOrder = 1 };
                var unit = new Unit { LevelTypeId = level.Id, UnitCode = Guard.Required(command.RootUnitCode, "Unit code").ToUpperInvariant(), Name = Guard.Required(command.RootUnitName, "Unit name") };
                organization.Add(level);
                organization.Add(unit);

                var now = clock.UtcNow;
                var user = new User
                {
                    Username = username,
                    DisplayName = Guard.Required(command.AdministratorDisplayName, "Display name"),
                    PasswordHash = hasher.Hash(command.AdministratorPassword),
                    MustChangePassword = false, // chosen by the administrator during setup, never a default
                    PasswordChangedAt = now,
                    CreatedAt = now,
                };
                var role = new Role { RoleCode = AdministratorRoleCode, Name = "System administrator", Description = "Administrative permissions (setup)", IsSystem = true };
                identity.Add(user);
                identity.Add(role);
                foreach (var code in AdministratorPermissions)
                {
                    var permission = await identity.FindPermissionAsync(code, ct).ConfigureAwait(false)
                        ?? throw new BusinessRuleException("setup.permissions", "The permission catalogue has not been seeded.");
                    identity.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
                }

                identity.Add(new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = unit.Id, IncludeSubunits = true, ValidFrom = command.AccountingStartDate });
                data.Add(new Setting
                {
                    SettingKey = SettingKeys.AccountingStartDate, SettingValue = command.AccountingStartDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    ValueTypeCode = SettingValueTypes.Date, Description = "Start of accounting (set at installation, V-19)", IsSystem = true,
                });
                var period = new AccountingPeriod { UnitId = unit.Id, StartDate = command.AccountingStartDate, EndDate = command.FirstPeriodEndDate };
                data.Add(period);
                securityEvents.Record(SecurityEventTypes.RoleGrantChanged, user.Id, username, new { setup = true, role = AdministratorRoleCode, scopeUnit = unit.UnitCode });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new SetupCompleted(user.Id, unit.Id, period.Id);
            },
            cancellationToken).ConfigureAwait(false);
        secret.Consume();
        return result;
    }

    private async Task<bool> NotSetUpAsync(CancellationToken cancellationToken) =>
        !await data.HasHumanUserAsync(cancellationToken).ConfigureAwait(false);
}
