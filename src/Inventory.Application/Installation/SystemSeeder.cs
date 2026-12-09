using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Reporting;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Installation;

/// <summary>
/// Idempotent seeding run by the installer/upgrade step (never by users). Only missing records are
/// added; values an administrator has changed are never overwritten. Seeds are the provisional
/// starting values of DATABASE_DESIGN §12 — no users, passwords or permission grants to people.
/// </summary>
public sealed class SystemSeeder(
    IAdministrationData data,
    IIdentityData identity,
    PermissionCatalogSeeder permissions,
    IUnitOfWork unitOfWork)
{
    public const string ApproverRoleCode = SettingKeys.ApprovalDefaultRoleCodeSeed;

    /// <summary>Rules are installation-wide and effective from this date, so back-dated entries are covered too.</summary>
    public static readonly DateOnly RulesEffectiveFrom = new(2000, 1, 1);

    /// <summary>§12.1 seeds. ACCOUNTING_START_DATE and BACKUP_TARGET_PATH are set at installation, not seeded.</summary>
    private static readonly (string Key, string Value, string Type, string Description)[] Settings =
    [
        (SettingKeys.BackdateMaxDays, "7", SettingValueTypes.Integer, "Maximum days an entry may be back-dated (PD-11)"),
        (SettingKeys.PeriodLength, SettingKeys.PeriodLengthSeed, SettingValueTypes.Enum, "Length of accounting periods (PD-14)"),
        (SettingKeys.TimezoneOffset, SettingKeys.TimezoneOffsetSeed, SettingValueTypes.String, "Fixed offset for local dates (no daylight saving)"),
        (SettingKeys.ParadeStateAsOnTime, string.Empty, SettingValueTypes.Time, "Parade state as-of time HH:mm; empty = time of generation (PD-05)"),
        (SettingKeys.BlockIssueToFlagged, "false", SettingValueTypes.Boolean, "Block issues to persons with an open flag (PD-07)"),
        (SettingKeys.ApprovalDefaultWhenNoRule, SettingKeys.ApprovalDefaultWhenNoRuleSeed, SettingValueTypes.Enum, "Approval when no rule applies (PD-02)"),
        (SettingKeys.ApprovalDefaultRoleCode, SettingKeys.ApprovalDefaultRoleCodeSeed, SettingValueTypes.String, "Approver role when no rule applies (V-18)"),
        (SettingKeys.BackupIntervalHours, "24", SettingValueTypes.Integer, "Hours between automatic backups (PD-24)"),
        (SettingKeys.BackupRetentionCount, "30", SettingValueTypes.Integer, "Automatic backups kept (PD-24)"),
        (SettingKeys.LockoutThreshold, "5", SettingValueTypes.Integer, "Failed sign-ins before lockout (ADR-19)"),
        (SettingKeys.LockoutMinutes, "15", SettingValueTypes.Integer, "Lockout duration in minutes (ADR-19)"),
        (SettingKeys.SessionIdleTimeoutMinutes, "30", SettingValueTypes.Integer, "Session idle timeout in minutes (ADR-19)"),
        (SettingKeys.DefaultLanguage, SettingKeys.DefaultLanguageSeed, SettingValueTypes.Enum, "Default language (PD-09)"),
    ];

    /// <summary>
    /// System lookup lists referenced by code (§4.1). Values are seeded only where a confirmed rule
    /// needs them (return condition for defective returns) or a neutral default exists (Each).
    /// Ranks, categories, flag, store, identifier, defect and verification types are client data.
    /// </summary>
    private static readonly (string Code, string Name, (string Code, string Name)[] Values)[] Lookups =
    [
        (LookupLists.StoreType, "Store type", []),
        (LookupLists.Rank, "Rank", []),
        (LookupLists.PersonnelCategory, "Personnel category", []),
        (LookupLists.FlagType, "Flag type", []),
        (LookupLists.UnitOfMeasure, "Unit of measure", [("EA", "Each")]),
        (LookupLists.IdentifierType, "Identifier type", []),
        (LookupLists.ReturnCondition, "Return condition", [("SERVICEABLE", "Serviceable"), ("DEFECT_REPORTED", "Defect reported")]),
        (LookupLists.DefectType, "Defect type", []),
        (LookupLists.VerificationType, "Verification type", []),
    ];

    private static readonly Dictionary<string, string> ReportTitles = new(StringComparer.Ordinal)
    {
        [ReportCodes.ParadeState] = "Daily Parade State",
        [ReportCodes.InOutRegister] = "Daily In/Out Register",
        [ReportCodes.Holdings] = "Inventory and Stock Position",
        [ReportCodes.UnitHoldings] = "Unit-wise Inventory",
        [ReportCodes.SerialRegister] = "Serialized Item Register",
        [ReportCodes.AssignmentRegister] = "Assignment Register",
        [ReportCodes.Maintenance] = "Maintenance Report",
        [ReportCodes.Inspection] = "Inspection Report",
        [ReportCodes.Defects] = "Defect Report",
        [ReportCodes.Discrepancy] = "Discrepancy and Reconciliation Report",
        [ReportCodes.ApprovalHistory] = "Approval History",
        [ReportCodes.AuditTrail] = "Audit Trail Extract",
        [ReportCodes.SecurityEvents] = "Security Events",
        [ReportCodes.WeeklyReturn] = "Weekly Return",
    };

    /// <summary>Seeds everything missing; returns the number of records added.</summary>
    public async Task<int> SeedAsync(CancellationToken cancellationToken)
    {
        var added = await permissions.SeedAsync(cancellationToken).ConfigureAwait(false);
        return added + await unitOfWork.ExecuteInTransactionAsync(SeedDataAsync, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> SeedDataAsync(CancellationToken ct)
    {
        var added = 0;
        foreach (var (key, value, type, description) in Settings)
        {
            if (await data.FindSettingAsync(key, ct).ConfigureAwait(false) is null)
            {
                data.Add(new Setting { SettingKey = key, SettingValue = value, ValueTypeCode = type, Description = description, IsSystem = true });
                added++;
            }
        }

        if (await data.FindSettingAsync(SettingKeys.InstallationId, ct).ConfigureAwait(false) is null)
        {
            data.Add(new Setting
            {
                SettingKey = SettingKeys.InstallationId, SettingValue = Guid.NewGuid().ToString("D"), ValueTypeCode = SettingValueTypes.String,
                Description = "Identifier of this installation; backups record it (do not change)", IsSystem = true,
            });
            added++;
        }

        foreach (var (code, name, values) in Lookups)
        {
            var list = await data.FindLookupListAsync(code, ct).ConfigureAwait(false);
            var existing = new HashSet<string>(StringComparer.Ordinal);
            if (list is null)
            {
                list = new LookupList { ListCode = code, Name = name, IsSystem = true };
                data.Add(list);
                added++;
            }
            else
            {
                existing.UnionWith((await data.GetLookupValuesAsync(list.Id, ct).ConfigureAwait(false)).Select(v => v.ValueCode));
            }

            var order = 0;
            foreach (var (valueCode, valueName) in values)
            {
                order += 10;
                if (existing.Add(valueCode))
                {
                    data.Add(new LookupValue { LookupListId = list.Id, ValueCode = valueCode, Name = valueName, SortOrder = order });
                    added++;
                }
            }
        }

        foreach (var (code, title) in ReportTitles)
        {
            if (await data.FindTermAsync($"report.{code}.title", TermLanguages.English, ct).ConfigureAwait(false) is null)
            {
                data.Add(new Term { TermKey = $"report.{code}.title", LanguageCode = TermLanguages.English, TermText = title });
                added++;
            }
        }

        added += await SeedApproverRoleAndRulesAsync(ct).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        return added;
    }

    /// <summary>
    /// PD-02: an <c>APPROVER</c> role holding only <c>apr.decide</c> (granted to nobody), and one
    /// installation-wide rule per approvable action: duty out/in need no approval; every other action
    /// one step by <c>APPROVER</c>. No thresholds or rank-based chains. Actions that already have any
    /// rule are left as configured.
    /// </summary>
    private async Task<int> SeedApproverRoleAndRulesAsync(CancellationToken ct)
    {
        var added = 0;
        var roleId = await FindRoleIdAsync(ct).ConfigureAwait(false);
        if (roleId is null)
        {
            var role = new Role { RoleCode = ApproverRoleCode, Name = "Approver", Description = "Decides approval steps (seeded, PD-02)", IsSystem = true };
            identity.Add(role);
            var decide = await identity.FindPermissionAsync(PermissionCatalog.ApprovalDecide, ct).ConfigureAwait(false);
            identity.Add(new RolePermission { RoleId = role.Id, PermissionId = decide!.Id });
            roleId = role.Id;
            added += 2;
        }

        var actions = DocumentKinds.All.Select(DocumentKinds.ActionCode).Concat([ApprovalActions.PeriodReopen, ApprovalActions.Inspection, ApprovalActions.ReturnToService, ApprovalActions.Resolution]);
        foreach (var action in actions)
        {
            if (await data.ApprovalRuleExistsAsync(action, ct).ConfigureAwait(false))
            {
                continue;
            }

            var noApproval = action == DocumentKinds.ActionCode(DocumentKinds.DutyOut) || action == DocumentKinds.ActionCode(DocumentKinds.DutyIn);
            var rule = new ApprovalRule
            {
                ActionCode = action, RequiresApproval = !noApproval, EffectiveFrom = RulesEffectiveFrom, Remarks = "Seeded default (PD-02); change as required",
            };
            data.Add(rule);
            added++;
            if (!noApproval)
            {
                data.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = 1, RequiredRoleId = roleId });
                added++;
            }
        }

        return added;
    }

    private async Task<Guid?> FindRoleIdAsync(CancellationToken ct) =>
        (await data.FindRoleByCodeAsync(ApproverRoleCode, ct).ConfigureAwait(false))?.Id;
}
