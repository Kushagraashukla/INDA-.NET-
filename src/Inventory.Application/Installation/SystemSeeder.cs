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
    Modules.Inspections.VerificationSeeder verification,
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
        (SettingKeys.ParadeStateAsOnTime, string.Empty, SettingValueTypes.Time, "Parade state as-of time, 24-hour HHmm (for example 0600) or HH:mm; empty = time of generation (PD-05)"),
        (SettingKeys.BlockIssueToFlagged, "false", SettingValueTypes.Boolean, "Block issues to persons with an open flag (PD-07)"),
        (SettingKeys.RequireReferences, "true", SettingValueTypes.Boolean, "Receipts, issues, returns, transfers and adjustments need an authority and a voucher reference (Kote SOP §4.2)"),
        (SettingKeys.RequireAcknowledgement, "true", SettingValueTypes.Boolean, "Receipts, issues and returns need the receiving party's acknowledgement before they are sent (Kote SOP #52, #58, #64)"),
        (SettingKeys.SeparateAmmunitionAccount, "true", SettingValueTypes.Boolean, "Ammunition is kept in its own account: never on the same document as arms, and posted only by the ammunition custodian (Kote SOP #68)"),
        (SettingKeys.SopOwner, "", SettingValueTypes.String, "Owner of the unit SOP (document control, Kote SOP front matter)"),
        (SettingKeys.SopApprovedBy, "", SettingValueTypes.String, "Who approved the unit SOP"),
        (SettingKeys.SopEffectiveDate, "", SettingValueTypes.String, "Date the SOP takes effect, yyyy-MM-dd (empty = not set)"),
        (SettingKeys.SopReviewDate, "", SettingValueTypes.String, "Date the SOP is next reviewed, yyyy-MM-dd; the owner is reminded when it is reached (empty = not set)"),
        (SettingKeys.SopVersion, "1.0", SettingValueTypes.String, "Version of the unit SOP"),
        (SettingKeys.IssueOrderValidityDays, "", SettingValueTypes.String, "Days an Issue Order stays valid (W1 step 8): NOT CONFIRMED by the unit; empty = orders do not expire and are flagged"),
        (SettingKeys.UrgentTimerHours, "", SettingValueTypes.String, "Hours within which an URGENT permanent-issue demand should be decided: NOT CONFIRMED by the unit; empty = no timer"),
        (SettingKeys.RepairAgeingDays, "", SettingValueTypes.String, "W4: days a repair case may stay open before the Quartermaster is alerted; NOT CONFIRMED by the unit; empty = not flagged"),
        (SettingKeys.RepairAgeingEscalationDays, "", SettingValueTypes.String, "W4: further days after the first ageing alert before the Second-in-Command is alerted; NOT CONFIRMED by the unit; empty = not escalated"),
        (SettingKeys.TransferAckDays, "", SettingValueTypes.String, "W6: days a dispatched transfer may wait for the consignee's acknowledgement before it is flagged; NOT CONFIRMED by the unit; empty = not flagged"),
        (SettingKeys.TransferAckAutoDiscrepancy, "false", SettingValueTypes.String, "W6: when true, a transfer with no acknowledgement within TRANSFER_ACK_DAYS gets a missing-item discrepancy opened automatically (the request stays in transit so a late acknowledgement can still be recorded); NOT CONFIRMED by the unit; default false"),
        (SettingKeys.DutyReturnCutoffTime, "", SettingValueTypes.String, "W2: local time (HH:mm) by which duty items must be back; NOT CONFIRMED by the unit; empty = no cut-off, nothing is flagged overdue"),
        (SettingKeys.DutyEscalateToCommanderMinutes, "", SettingValueTypes.String, "W2: minutes after the cut-off before an unreturned item is escalated from the Kote JCO to the Company Commander; NOT CONFIRMED; empty = no escalation"),
        (SettingKeys.DutyEscalateToQuartermasterMinutes, "", SettingValueTypes.String, "W2: minutes after the cut-off before an unreturned item is escalated to the Quartermaster; NOT CONFIRMED; empty = no escalation"),
        (SettingKeys.TrainingMaxCustodyDays, "", SettingValueTypes.String, "W2: how many days training items may stay out; NOT CONFIRMED by the unit; empty = training is not forced to return the same day and no deadline is applied"),
        (SettingKeys.AmmunitionCategoryCodes, "", SettingValueTypes.String, "W8: Item Catalogue category codes (comma-separated, sub-categories included) whose lot-tracked consumable item types may be used for Ammunition Accounts; NOT CONFIRMED by the unit; empty = no ammunition type is offered"),
        (SettingKeys.EscalateAfterDays, "3", SettingValueTypes.Integer, "Days a pending item waits before it is escalated to the quartermaster"),
        (SettingKeys.EscalateToCoAfterDays, "7", SettingValueTypes.Integer, "Days a pending item waits before it is escalated to the commanding officer"),
        (SettingKeys.LossInquiryDays, "3", SettingValueTypes.Integer, "Days a reported loss may wait before an inquiry is requested (flagged by the audit checks)"),
        (SettingKeys.RequireWriteOffBasis, "true", SettingValueTypes.Boolean, "A write-off needs an approved condemnation or a closed loss report for each item (Kote SOP)"),
        (SettingKeys.ApprovalDefaultWhenNoRule, SettingKeys.ApprovalDefaultWhenNoRuleSeed, SettingValueTypes.Enum, "Approval when no rule applies (PD-02)"),
        (SettingKeys.ApprovalDefaultRoleCode, SettingKeys.ApprovalDefaultRoleCodeSeed, SettingValueTypes.String, "Approver role when no rule applies (V-18)"),
        (SettingKeys.BackupIntervalHours, "24", SettingValueTypes.Integer, "Hours between automatic backups (PD-24)"),
        (SettingKeys.BackupRetentionCount, "30", SettingValueTypes.Integer, "Automatic backups kept (PD-24)"),
        (SettingKeys.LockoutThreshold, "5", SettingValueTypes.Integer, "Failed sign-ins before lockout (ADR-19)"),
        (SettingKeys.LockoutMinutes, "15", SettingValueTypes.Integer, "Lockout duration in minutes (ADR-19)"),
        (SettingKeys.SessionIdleTimeoutMinutes, "30", SettingValueTypes.Integer, "Session idle timeout in minutes (ADR-19)"),
        (SettingKeys.DefaultLanguage, SettingKeys.DefaultLanguageSeed, SettingValueTypes.Enum, "Default language (PD-09)"),
        (SettingKeys.TechnicalAcceptanceRequired, "true", SettingValueTypes.Boolean, "Items received against a dispatch need technical acceptance before onward movement (pending unit confirmation)"),
        (SettingKeys.ControlledItemSafeguards, "true", SettingValueTypes.Boolean, "Controlled items: authorisation reference required and always a checker (pending unit confirmation)"),
        (SettingKeys.ExternalFormationSimulation, "true", SettingValueTypes.Boolean, "SIMULATED higher-formation stage after Brigade authorisation; not a real external approval"),
        (SettingKeys.TechnicalAcceptanceInspectionType, string.Empty, SettingValueTypes.String, "Inspection type code that records technical acceptance; empty = not configured"),
        (SettingKeys.TechnicalAcceptanceQuantityPolicy, "UNRESOLVED", SettingValueTypes.String, "Quantity-only items received against a dispatch: UNRESOLVED (blocks onward movement) or NOT_APPLICABLE (pending unit confirmation)"),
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
        // W3: the occasions on which custody ends (the SOP's "When" line: posting out, leave beyond limit, discharge, replacement, role change, order recalled).
        (LookupLists.ReturnReason, "Return reason",
            [("POSTING_OUT", "Posting out"), ("LEAVE_BEYOND_LIMIT", "Leave beyond limit"), ("DISCHARGE", "Discharge"),
             ("REPLACEMENT", "Replacement"), ("ROLE_CHANGE", "Role change"), ("ORDER_RECALLED", "Order recalled")]),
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
        [ReportCodes.InspectionChecklist] = "Inspection Checklist (SOP Section 7.1)",
        [ReportCodes.StockVerificationCertificate] = "Stock Verification Certificate",
    };

    /// <summary>Seeds everything missing; returns the number of records added.</summary>
    public async Task<int> SeedAsync(CancellationToken cancellationToken)
    {
        // mnt.certify is new: an installation that predates it gets it on its Armourer profile once (never re-added if an administrator removes it).
        _newPermissions.Clear();
        foreach (var code in new[] { PermissionCatalog.MaintenanceCertify, PermissionCatalog.TrainingRecord, PermissionCatalog.PrivateArmsRecord, PermissionCatalog.AmmunitionAccount, PermissionCatalog.AmmunitionRequire, PermissionCatalog.AmmunitionApprove, PermissionCatalog.AmmunitionReceive, PermissionCatalog.AmmunitionReconcile, PermissionCatalog.AmmunitionVerify, PermissionCatalog.AmmunitionView, PermissionCatalog.BoardOrder,
            PermissionCatalog.DemandReserve, PermissionCatalog.DemandUrgent, PermissionCatalog.RosterManage, PermissionCatalog.HandoverPrepare,
            PermissionCatalog.HandoverVerify, PermissionCatalog.HandoverAcknowledge, PermissionCatalog.HandoverWitness, PermissionCatalog.HandoverAccount,
            PermissionCatalog.DutyRaise, PermissionCatalog.DutyIssue, PermissionCatalog.DutyVerify, PermissionCatalog.DutyAcknowledge, PermissionCatalog.DutyDirect, PermissionCatalog.DutySheetApprove,
            PermissionCatalog.ReturnRaise, PermissionCatalog.ReturnReceive, PermissionCatalog.ReturnVerify, PermissionCatalog.ReturnAcknowledge, PermissionCatalog.ReturnAccount,
            PermissionCatalog.TransferRaise, PermissionCatalog.TransferApprove, PermissionCatalog.TransferPrepare, PermissionCatalog.TransferVerify, PermissionCatalog.TransferReceive, PermissionCatalog.TransferAccount,
            PermissionCatalog.RepairTakeIn, PermissionCatalog.RepairReview, PermissionCatalog.RepairDemand, PermissionCatalog.RepairApprove,
            PermissionCatalog.ReceiptRegister, PermissionCatalog.ReceiptEnter, PermissionCatalog.ReceiptAccept, PermissionCatalog.ReceiptCustody, PermissionCatalog.ReceiptCatalogueCreate,
            PermissionCatalog.VerificationCoordinate, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationReview, PermissionCatalog.VerificationPrecheck, PermissionCatalog.VerificationSchedule,
            PermissionCatalog.VerificationSpecial, PermissionCatalog.VerificationView,
            PermissionCatalog.VerificationVerify, PermissionCatalog.VerificationOwnActions, PermissionCatalog.VerificationAuthority })
        {
            if (await identity.FindPermissionAsync(code, cancellationToken).ConfigureAwait(false) is null)
            {
                _newPermissions.Add(code);
            }
        }

        var added = await permissions.SeedAsync(cancellationToken).ConfigureAwait(false);
        return added + await unitOfWork.ExecuteInTransactionAsync(SeedDataAsync, cancellationToken).ConfigureAwait(false);
    }

    private readonly HashSet<string> _newPermissions = new(StringComparer.Ordinal);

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
        added += await SeedPortalProfilesAndDemandChainAsync(ct).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        added += await RetireHavildarAsync(ct).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        added += await verification.SeedAsync(ct).ConfigureAwait(false);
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

        var actions = DocumentKinds.All.Select(DocumentKinds.ActionCode).Concat([ApprovalActions.PeriodReopen, ApprovalActions.Inspection, ApprovalActions.ReturnToService, ApprovalActions.Resolution, ApprovalActions.Condemnation, ApprovalActions.LossInquiry, ApprovalActions.PrivateArm, ApprovalActions.SopRevision]);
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

    /// <summary>
    /// Provisional portal profiles (roles with a portal, granted to nobody) and their permission sets,
    /// taken from the responsibilities described in the client brief. They are <b>pending unit
    /// confirmation</b>: administrators change permissions on the Roles screen and grant profiles to
    /// accounts with an organizational scope. Existing roles are never changed.
    /// </summary>
    internal static readonly (string Code, string Name, string Portal, string[] Permissions)[] PortalProfiles =
    [
        ("BDE_AUTHORITY", "Brigade authorising officer", PortalCodes.Brigade,
            [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.DocumentPost, PermissionCatalog.ReportGenerate, PermissionCatalog.VerificationSpecial, PermissionCatalog.VerificationView]),
        ("BN_CO", "Commanding Officer", PortalCodes.BattalionCommand, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord, PermissionCatalog.ReconciliationRecord, PermissionCatalog.ReportGenerate, PermissionCatalog.BoardOrder, PermissionCatalog.TransferApprove, PermissionCatalog.RepairApprove, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationReview, PermissionCatalog.VerificationSchedule, PermissionCatalog.VerificationSpecial, PermissionCatalog.VerificationView, PermissionCatalog.VerificationVerify, PermissionCatalog.VerificationOwnActions]),
        ("BN_2IC", "Second-in-Command", PortalCodes.BattalionCommand, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord, PermissionCatalog.ReconciliationRecord, PermissionCatalog.ReportGenerate, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationReview, PermissionCatalog.VerificationSchedule, PermissionCatalog.VerificationSpecial, PermissionCatalog.VerificationView, PermissionCatalog.VerificationVerify, PermissionCatalog.VerificationOwnActions]),
        ("BN_ADJUTANT", "Adjutant", PortalCodes.Adjutant, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.RosterManage, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationView, PermissionCatalog.VerificationOwnActions]),
        ("BN_SUB_MAJOR", "Subedar Major", PortalCodes.BattalionCommand, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DemandUrgent]),
        ("QUARTERMASTER", "Quartermaster", PortalCodes.Quartermaster,
            [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.DocumentPost, PermissionCatalog.AssignmentManage,
             PermissionCatalog.ReconciliationRecord, PermissionCatalog.ReportGenerate, PermissionCatalog.PeriodManage, PermissionCatalog.HandoverAccount, PermissionCatalog.ReturnAccount, PermissionCatalog.TransferRaise, PermissionCatalog.TransferAccount, PermissionCatalog.RepairDemand, PermissionCatalog.ReceiptRegister, PermissionCatalog.ReceiptAccept, PermissionCatalog.ReceiptCatalogueCreate, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationView, PermissionCatalog.VerificationOwnActions]),
        ("KOTE_CO", "Battalion CO (Kote)", PortalCodes.KoteOperations, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.ReportGenerate, PermissionCatalog.TransferApprove, PermissionCatalog.RepairApprove]),
        ("KOTE_JCO", "Battalion JCO (Kote)", PortalCodes.KoteOperations, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.ReconciliationRecord, PermissionCatalog.DemandReserve, PermissionCatalog.HandoverVerify, PermissionCatalog.DutyVerify, PermissionCatalog.ReturnVerify, PermissionCatalog.TransferVerify, PermissionCatalog.RepairReview, PermissionCatalog.ReceiptCustody, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationView, PermissionCatalog.VerificationOwnActions]),
        ("KOTE_NCO", "Battalion NCO (Kote)", PortalCodes.KoteOperations,
            [PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.AssignmentManage, PermissionCatalog.PersonnelManage, PermissionCatalog.HandoverPrepare, PermissionCatalog.HandoverAcknowledge, PermissionCatalog.DutyIssue, PermissionCatalog.ReturnReceive, PermissionCatalog.ReturnAcknowledge, PermissionCatalog.TransferPrepare, PermissionCatalog.TransferReceive, PermissionCatalog.RepairTakeIn, PermissionCatalog.DefectReport, PermissionCatalog.ReceiptEnter, PermissionCatalog.VerificationOwnActions]),
        ("ARMOURER", "Armourer", PortalCodes.Armourer, [PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceCertify, PermissionCatalog.TrainingRecord, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationOwnActions]),
        ("COY_COMMANDER", "Company Commander", PortalCodes.Company, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.AmmunitionApprove, PermissionCatalog.AmmunitionView, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationView, PermissionCatalog.VerificationOwnActions]),
        ("COY_JCO", "Company JCO", PortalCodes.Company, [PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DutySheetApprove, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationOwnActions]),
        ("COY_NCO", "Company NCO", PortalCodes.Company,
            [PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.AssignmentManage, PermissionCatalog.DemandRaise, PermissionCatalog.PersonnelManage, PermissionCatalog.VerificationOwnActions, PermissionCatalog.DutyDirect]),

        // Kote SOP appointments added by the SOP gap-fill (§2). Each is its own role; the supervisory duty roles can view and report but
        // never hold a posting or accounting permission (REQ-03-07). Permissions grow with the portals built for them.
        ("TECH_AUTHORITY", "Technical authority / repair agency", PortalCodes.Armourer, [PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceCertify, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationOwnActions]),
        ("BOARD_OFFICER", "Board / inspecting officer", PortalCodes.InspectionAudit,
            [PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord, PermissionCatalog.ReconciliationRecord, PermissionCatalog.AuditView, PermissionCatalog.ReportGenerate, PermissionCatalog.VerificationInspect, PermissionCatalog.VerificationReview, PermissionCatalog.VerificationSpecial, PermissionCatalog.VerificationView, PermissionCatalog.VerificationVerify, PermissionCatalog.VerificationOwnActions]),
        ("COY_2IC", "Company Second-in-Command", PortalCodes.Company, [PermissionCatalog.StockView, PermissionCatalog.ReconciliationRecord]),
        ("ORDERLY_OFFICER", "Orderly Officer", PortalCodes.InspectionAudit, [PermissionCatalog.StockView, PermissionCatalog.AuditView]),
        ("TRAINING_OFFICER", "Training officer", PortalCodes.Ammunition, [PermissionCatalog.AmmunitionRequire, PermissionCatalog.AmmunitionView, PermissionCatalog.StockView, PermissionCatalog.DemandRaise, PermissionCatalog.ReportGenerate, PermissionCatalog.TrainingRecord]),
        ("DUTY_JCO", "Duty JCO", PortalCodes.InspectionAudit, [PermissionCatalog.StockView, PermissionCatalog.AuditView]),
        ("DUTY_NCO", "Duty NCO", PortalCodes.InspectionAudit, [PermissionCatalog.StockView]),
        ("AMMO_CUSTODIAN", "Ammunition custodian", PortalCodes.Ammunition,
            [PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.ReconciliationRecord, PermissionCatalog.TrainingRecord, PermissionCatalog.AmmunitionAccount, PermissionCatalog.DutyIssue, PermissionCatalog.AmmunitionView, PermissionCatalog.VerificationOwnActions]),
        // Ammunition Accounts appointments. The unit has not confirmed who these are: they are provisional profiles to be granted to the named appointment holders.
        ("AMM_RECEIVING_AUTHORITY", "Ammunition receiving authority", PortalCodes.Ammunition, [PermissionCatalog.AmmunitionReceive, PermissionCatalog.AmmunitionView, PermissionCatalog.StockView]),
        ("AMM_INDEPENDENT_CHECKER", "Ammunition independent checking authority", PortalCodes.Ammunition, [PermissionCatalog.AmmunitionVerify, PermissionCatalog.AmmunitionView, PermissionCatalog.StockView]),
        ("PRIVATE_ARMS_CUSTODIAN", "Private arms custodian", PortalCodes.PrivateArms, [PermissionCatalog.StockView, PermissionCatalog.PrivateArmsRecord]),
        ("STOREMAN", "Storeman / QM staff", PortalCodes.Quartermaster, [PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.VerificationOwnActions]),
        ("SUBUNIT_HAVILDAR", "Sub-unit Havildar", PortalCodes.Company, [PermissionCatalog.StockView, PermissionCatalog.DemandRaise, PermissionCatalog.HandoverWitness, PermissionCatalog.DutyRaise, PermissionCatalog.DutyAcknowledge, PermissionCatalog.ReturnRaise, PermissionCatalog.TransferReceive, PermissionCatalog.DefectReport, PermissionCatalog.VerificationOwnActions]),
        ("SOLDIER", "Individual soldier", PortalCodes.Soldier, []),

        // Inspection & Verification: a coordinator appointed by role grant (a dedicated account holding this role; no other profile carries ver.coordinate).
        ("INSPECTION_COORDINATOR", "Inspection coordinator", PortalCodes.InspectionAudit,
            [PermissionCatalog.VerificationCoordinate, PermissionCatalog.VerificationSchedule, PermissionCatalog.VerificationView]),
    ];

    /// <summary>Provisional demand chain from the client brief (pending unit confirmation: Brigade position, Adjutant document).</summary>
    internal static readonly (string RoleCode, string Action)[] DemandChain =
    [
        ("COY_COMMANDER", StepActions.Approve),
        ("QUARTERMASTER", StepActions.Verify),
        ("BN_SUB_MAJOR", StepActions.Verify),
        ("BN_ADJUTANT", StepActions.Prepare),
        ("BN_2IC", StepActions.Review),
        ("BN_CO", StepActions.Approve),
        ("BDE_AUTHORITY", StepActions.Authorise),
    ];

    /// <summary>W1 permanent-issue chain (steps 2-8 of the approved workflow), keyed by role code; the Kote JCO step is decided by the reservation itself.</summary>
    internal static readonly (string RoleCode, string Action)[] PermanentIssueChain =
    [
        ("COY_JCO", StepActions.Verify),
        ("COY_COMMANDER", StepActions.Approve),
        ("KOTE_JCO", StepActions.Verify),
        ("QUARTERMASTER", StepActions.Verify),
        ("BN_SUB_MAJOR", StepActions.Prepare),
        ("BN_2IC", StepActions.Review),
        ("BN_CO", StepActions.Approve),
    ];

    /// <summary>W2 indent approval: the Company Commander (standing order for a nominated JCO is not confirmed, so none is assumed).</summary>
    internal static readonly (string RoleCode, string Action)[] DutyIndentChain =
    [
        ("COY_COMMANDER", StepActions.Approve),
    ];

    /// <summary>W11: the CO and the 2IC record and review observations; the board officer records maintenance (inspections).</summary>
    private static readonly (string Role, string Permission)[] W11RoleTopUps =
    [
        ("BN_CO", PermissionCatalog.MaintenanceRecord), ("BN_CO", PermissionCatalog.ReconciliationRecord),
        ("BN_2IC", PermissionCatalog.MaintenanceRecord), ("BN_2IC", PermissionCatalog.ReconciliationRecord),
        ("BOARD_OFFICER", PermissionCatalog.MaintenanceRecord),
        // W4 step 1: the Company Havildar and the Kote NCO may report a defect.
        ("SUBUNIT_HAVILDAR", PermissionCatalog.DefectReport), ("KOTE_NCO", PermissionCatalog.DefectReport),
    ];

    private async Task<int> SeedPortalProfilesAndDemandChainAsync(CancellationToken ct)
    {
        var added = 0;
        var roleIds = new Dictionary<string, Guid>(StringComparer.Ordinal);

        // ver.authority.manage is new: an installation set up before it gives its administrator the permission once (never re-added if removed).
        if (_newPermissions.Contains(PermissionCatalog.VerificationAuthority)
            && await data.FindRoleByCodeAsync(InstallationService.AdministratorRoleCode, ct).ConfigureAwait(false) is { } administrator
            && await identity.FindPermissionAsync(PermissionCatalog.VerificationAuthority, ct).ConfigureAwait(false) is { } authorityPermission)
        {
            identity.Add(new RolePermission { RoleId = administrator.Id, PermissionId = authorityPermission.Id });
            added++;
        }

        foreach (var (code, name, portal, codes) in PortalProfiles)
        {
            if (await data.FindRoleByCodeAsync(code, ct).ConfigureAwait(false) is { } existing)
            {
                roleIds[code] = existing.Id;
                foreach (var fresh in codes.Where(_newPermissions.Contains))
                {
                    var granted = await identity.FindPermissionAsync(fresh, ct).ConfigureAwait(false);
                    identity.Add(new RolePermission { RoleId = existing.Id, PermissionId = granted!.Id });
                    added++;
                }

                // W11: roles that already exist in an installed database also get the observation permissions this workflow needs (once, when missing).
                foreach (var (topUpRole, topUpPermission) in W11RoleTopUps.Where(t => t.Role == code))
                {
                    var permission = await identity.FindPermissionAsync(topUpPermission, ct).ConfigureAwait(false);
                    if (permission is not null && await identity.FindRolePermissionAsync(existing.Id, permission.Id, ct).ConfigureAwait(false) is null)
                    {
                        identity.Add(new RolePermission { RoleId = existing.Id, PermissionId = permission.Id });
                        added++;
                    }
                }

                continue;
            }

            var role = new Role { RoleCode = code, Name = name, PortalCode = portal, Description = "Provisional profile (pending unit confirmation)" };
            identity.Add(role);
            roleIds[code] = role.Id;
            added++;
            foreach (var permissionCode in codes)
            {
                var permission = await identity.FindPermissionAsync(permissionCode, ct).ConfigureAwait(false);
                identity.Add(new RolePermission { RoleId = role.Id, PermissionId = permission!.Id });
                added++;
            }
        }

        if (!await data.ApprovalRuleExistsAsync(ApprovalActions.Registration, ct).ConfigureAwait(false))
        {
            var registration = new ApprovalRule
            {
                ActionCode = ApprovalActions.Registration, RequiresApproval = true, EffectiveFrom = RulesEffectiveFrom,
                Remarks = "Provisional soldier-record verification; pending unit confirmation",
            };
            data.Add(registration);
            data.Add(new ApprovalRuleStep { RuleId = registration.Id, StepNo = 1, RequiredRoleId = roleIds["COY_JCO"], StepActionCode = StepActions.Verify });
            data.Add(new ApprovalRuleStep { RuleId = registration.Id, StepNo = 2, RequiredRoleId = roleIds["COY_COMMANDER"], StepActionCode = StepActions.Authorise });
            added += 3;
        }

        if (!await data.ApprovalRuleExistsAsync(ApprovalActions.Demand, ct).ConfigureAwait(false))
        {
            var rule = new ApprovalRule
            {
                ActionCode = ApprovalActions.Demand, RequiresApproval = true, EffectiveFrom = RulesEffectiveFrom,
                Remarks = "Provisional demand chain from the client brief; pending unit confirmation (Brigade position, Adjutant document)",
            };
            data.Add(rule);
            added++;
            var stepNo = 0;
            foreach (var (roleCode, action) in DemandChain)
            {
                data.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = ++stepNo, RequiredRoleId = roleIds[roleCode], StepActionCode = action });
                added++;
            }
        }

        if (!await data.ApprovalRuleExistsAsync(ApprovalActions.PermanentIssue, ct).ConfigureAwait(false))
        {
            var rule = new ApprovalRule
            {
                ActionCode = ApprovalActions.PermanentIssue, RequiresApproval = true, EffectiveFrom = RulesEffectiveFrom,
                Remarks = "W1 permanent issue (Tier B) approved chain: Company JCO, Company Commander, Kote JCO, QM, Subedar Major, 2IC, CO",
            };
            data.Add(rule);
            added++;
            var stepNo = 0;
            foreach (var (roleCode, action) in PermanentIssueChain)
            {
                data.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = ++stepNo, RequiredRoleId = roleIds[roleCode], StepActionCode = action });
                added++;
            }
        }

        if (!await data.ApprovalRuleExistsAsync(ApprovalActions.DutyIndent, ct).ConfigureAwait(false))
        {
            var rule = new ApprovalRule
            {
                ActionCode = ApprovalActions.DutyIndent, RequiresApproval = true, EffectiveFrom = RulesEffectiveFrom,
                Remarks = "W2 daily duty indent: Company Commander (Tier A standing authority and any nominated JCO are NOT CONFIRMED; none is assumed)",
            };
            data.Add(rule);
            added++;
            var stepNo = 0;
            foreach (var (roleCode, action) in DutyIndentChain)
            {
                data.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = ++stepNo, RequiredRoleId = roleIds[roleCode], StepActionCode = action });
                added++;
            }
        }

        return added;
    }

    /// <summary>
    /// The Havildar appointment is not used: its work belongs to the Company NCO. On an installation that
    /// seeded it earlier, each current Havildar grant is ended and replaced by a Company NCO grant of the same
    /// scope, and the role is deactivated. Nothing is deleted, so earlier records keep their history.
    /// </summary>
    private async Task<int> RetireHavildarAsync(CancellationToken ct)
    {
        if (await data.FindRoleByCodeAsync("COY_HAVILDAR", ct).ConfigureAwait(false) is not { IsActive: true } havildar
            || await data.FindRoleByCodeAsync("COY_NCO", ct).ConfigureAwait(false) is not { } nco)
        {
            return 0;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var existing = (await data.GetRoleGrantsAsync(nco.Id, ct).ConfigureAwait(false)).Select(g => (g.UserId, g.ScopeUnitId)).ToHashSet();
        var changed = 0;
        foreach (var grant in await data.GetRoleGrantsAsync(havildar.Id, ct).ConfigureAwait(false))
        {
            if (grant.ValidTo is { } end && end < today)
            {
                continue;
            }

            if (existing.Add((grant.UserId, grant.ScopeUnitId)))
            {
                identity.Add(new UserRole
                {
                    UserId = grant.UserId, RoleId = nco.Id, ScopeUnitId = grant.ScopeUnitId, IncludeSubunits = grant.IncludeSubunits,
                    ValidFrom = grant.ValidFrom > today ? grant.ValidFrom : today, ValidTo = grant.ValidTo,
                });
                changed++;
            }

            grant.ValidTo = grant.ValidFrom > today ? grant.ValidFrom : today;
        }

        // The NCO takes over the Havildar's work and records soldiers: add the rights it needs if it lacks them.
        foreach (var code in new[] { PermissionCatalog.DemandRaise, PermissionCatalog.PersonnelManage })
        {
            var permission = await identity.FindPermissionAsync(code, ct).ConfigureAwait(false);
            if (await identity.FindRolePermissionAsync(nco.Id, permission!.Id, ct).ConfigureAwait(false) is null)
            {
                identity.Add(new RolePermission { RoleId = nco.Id, PermissionId = permission.Id });
                changed++;
            }
        }

        havildar.IsActive = false;
        havildar.Description = "Retired: responsibilities moved to the Company NCO";
        return changed + 1;
    }

    private async Task<Guid?> FindRoleIdAsync(CancellationToken ct) =>
        (await data.FindRoleByCodeAsync(ApproverRoleCode, ct).ConfigureAwait(false))?.Id;
}
