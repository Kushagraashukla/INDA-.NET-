using System.Globalization;
using Inventory.Application.Common.Abstractions;

namespace Inventory.Application.Modules.Administration;

/// <summary>
/// Setting keys used so far, with the seed values of DATABASE_DESIGN §12.1. The seeds are
/// provisional starting values (not client requirements) and apply only when a setting is absent.
/// </summary>
public static class SettingKeys
{
    public const string LockoutThreshold = "LOCKOUT_THRESHOLD";
    public const string LockoutMinutes = "LOCKOUT_MINUTES";
    public const string TimezoneOffset = "TIMEZONE_OFFSET";
    public const string BackdateMaxDays = "BACKDATE_MAX_DAYS";
    public const string BlockIssueToFlagged = "BLOCK_ISSUE_TO_FLAGGED";
    public const string ApprovalDefaultWhenNoRule = "APPROVAL_DEFAULT_WHEN_NO_RULE";
    public const string ApprovalDefaultRoleCode = "APPROVAL_DEFAULT_ROLE_CODE";
    public const string SessionIdleTimeoutMinutes = "SESSION_IDLE_TIMEOUT_MINUTES";
    public const string PeriodLength = "PERIOD_LENGTH";
    public const string AccountingStartDate = "ACCOUNTING_START_DATE";
    public const string ParadeStateAsOnTime = "PARADE_STATE_AS_ON_TIME";
    public const string BackupIntervalHours = "BACKUP_INTERVAL_HOURS";
    public const string BackupRetentionCount = "BACKUP_RETENTION_COUNT";
    public const string BackupTargetPath = "BACKUP_TARGET_PATH";
    public const string DefaultLanguage = "DEFAULT_LANGUAGE";

    /// <summary>Whether items received against a dispatch need an approved technical acceptance inspection before onward movement (fail-safe seed: true).</summary>
    public const string TechnicalAcceptanceRequired = "TECHNICAL_ACCEPTANCE_REQUIRED";

    /// <summary>Code of the inspection type that records technical acceptance; empty = not configured (onward movement of such items is then refused).</summary>
    /// <summary>Phase 1 stand-in for formations above Brigade: a clearly marked SIMULATED authorisation before a demand can be dispatched against.</summary>
    public const string ExternalFormationSimulation = "EXTERNAL_FORMATION_SIMULATION";

    /// <summary>Whether movements of controlled items need an authorisation reference and always a checker (on unless set to false).</summary>
    public const string ControlledItemSafeguards = "CONTROLLED_ITEM_SAFEGUARDS";
    public const string RequireReferences = "REQUIRE_REFERENCES";
    public const string RequireAcknowledgement = "REQUIRE_ACKNOWLEDGEMENT";

    /// <summary>Whether a write-off must rest on an approved condemnation (serialized item) or a closed loss report (Kote SOP).</summary>
    public const string SeparateAmmunitionAccount = "SEPARATE_AMMUNITION_ACCOUNT";

    public const string RequireWriteOffBasis = "REQUIRE_WRITEOFF_BASIS";

    public const string TechnicalAcceptanceInspectionType = "TECHNICAL_ACCEPTANCE_INSPECTION_TYPE";

    /// <summary>Acceptance policy for quantity-only items received against a dispatch (see QuantityAcceptancePolicies); unset = unresolved, blocks.</summary>
    public const string TechnicalAcceptanceQuantityPolicy = "TECHNICAL_ACCEPTANCE_QUANTITY_POLICY";

    /// <summary>Random identifier of this installation (not in §12.1): backups record it so a restore cannot replace another installation's database.</summary>
    public const string InstallationId = "INSTALLATION_ID";

    public const int LockoutThresholdSeed = 5;
    public const int LockoutMinutesSeed = 15;
    public const string TimezoneOffsetSeed = "+05:30";
    public const int BackdateMaxDaysSeed = 7;
    public const string ApprovalDefaultWhenNoRuleSeed = "REQUIRED";
    public const string ApprovalDefaultRoleCodeSeed = "APPROVER";
    public const int SessionIdleTimeoutMinutesSeed = 30;
    public const string PeriodLengthSeed = "MONTHLY";
    public const int BackupIntervalHoursSeed = 24;
    public const int BackupRetentionCountSeed = 30;
    public const string DefaultLanguageSeed = "en";
    public const bool TechnicalAcceptanceRequiredSeed = true;

    /// <summary>Days after which a reported loss with no inquiry request is flagged by the audit checks and the calendar.</summary>
    // Document control of the unit SOP (REQ-00-01): shown on every report header. Empty = not set.
    public const string SopOwner = "SOP_OWNER";
    public const string SopApprovedBy = "SOP_APPROVED_BY";
    public const string SopEffectiveDate = "SOP_EFFECTIVE_DATE";
    public const string SopReviewDate = "SOP_REVIEW_DATE";
    public const string SopVersion = "SOP_VERSION";

    /// <summary>Days an item may wait before it is escalated to the quartermaster, and then to the commanding officer (REQ-05-11).</summary>
    public const string EscalateAfterDays = "ESCALATE_AFTER_DAYS";
    public const string EscalateToCoAfterDays = "ESCALATE_TO_CO_AFTER_DAYS";

    /// <summary>Days an Issue Order stays valid (W1 step 8). Not set = not confirmed by the unit: orders then do not expire and are flagged.</summary>
    public const string IssueOrderValidityDays = "ISSUE_ORDER_VALIDITY_DAYS";

    /// <summary>Hours within which an URGENT permanent-issue demand should be decided. Not set = not confirmed: no timer is applied.</summary>
    public const string UrgentTimerHours = "URGENT_TIMER_HOURS";

    /// <summary>W2: local time (HH:mm) by which duty items are due back. Not set = no cut-off is applied.</summary>
    /// <summary>W6: days a dispatched transfer may wait for the consignee's acknowledgement before it is flagged; empty = not flagged.</summary>
    public const string TransferAckDays = "TRANSFER_ACK_DAYS";
    public const string RepairAgeingDays = "REPAIR_AGEING_DAYS";
    public const string RepairAgeingEscalationDays = "REPAIR_AGEING_ESCALATION_DAYS";

    /// <summary>W6: "true" lets the hourly sweep open a missing-item discrepancy when a dispatched transfer has had no acknowledgement within TRANSFER_ACK_DAYS. Off by default.</summary>
    public const string TransferAckAutoDiscrepancy = "TRANSFER_ACK_AUTO_DISCREPANCY";

    public const string DutyReturnCutoffTime = "DUTY_RETURN_CUTOFF_TIME";

    /// <summary>W2: minutes after the cut-off before an unreturned item goes to the Company Commander. Not set = not escalated.</summary>
    public const string DutyEscalateToCommanderMinutes = "DUTY_ESCALATE_TO_COMMANDER_MINUTES";

    /// <summary>W2: minutes after the cut-off before an unreturned item goes to the Quartermaster. Not set = not escalated.</summary>
    public const string DutyEscalateToQuartermasterMinutes = "DUTY_ESCALATE_TO_QUARTERMASTER_MINUTES";

    /// <summary>W2: days training items may stay out. Not set = no training deadline is applied.</summary>
    public const string TrainingMaxCustodyDays = "TRAINING_MAX_CUSTODY_DAYS";

    /// <summary>W8: codes of the Item Catalogue categories (comma-separated; each includes its sub-categories) that hold ammunition types. Not set = not confirmed: no ammunition type is offered.</summary>
    public const string AmmunitionCategoryCodes = "AMMUNITION_CATEGORY_CODES";

    public const string LossInquiryDays = "LOSS_INQUIRY_DAYS";
    public const int LossInquiryDaysSeed = 3;

    public static async Task<string> GetTextAsync(this IAdministrationReader reader, string key, string seed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var raw = await reader.GetSettingValueAsync(key, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(raw) ? seed : raw.Trim();
    }

    /// <summary>Boolean setting stored as <c>true</c>/<c>false</c>; the seed applies when absent or unreadable.</summary>
    public static async Task<bool> GetBooleanAsync(this IAdministrationReader reader, string key, bool seed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var raw = await reader.GetSettingValueAsync(key, cancellationToken).ConfigureAwait(false);
        return bool.TryParse(raw, out var value) ? value : seed;
    }

    /// <summary>Local calendar date of a UTC instant in the organization's fixed offset.</summary>
    public static async Task<DateOnly> ToLocalDateAsync(this IAdministrationReader reader, DateTime utc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var raw = await reader.GetSettingValueAsync(TimezoneOffset, cancellationToken).ConfigureAwait(false);
        var offset = ParseOffset(raw) ?? ParseOffset(TimezoneOffsetSeed)!.Value;
        return DateOnly.FromDateTime(utc.Add(offset));
    }

    /// <summary>The organization's fixed UTC offset (<c>TIMEZONE_OFFSET</c>, §10.2).</summary>
    public static async Task<TimeSpan> GetUtcOffsetAsync(this IAdministrationReader reader, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var raw = await reader.GetSettingValueAsync(TimezoneOffset, cancellationToken).ConfigureAwait(false);
        return ParseOffset(raw) ?? ParseOffset(TimezoneOffsetSeed)!.Value;
    }

    /// <summary>Whether <paramref name="raw"/> is a valid <c>TIMEZONE_OFFSET</c> value (<c>+hh:mm</c> or <c>-hh:mm</c>).</summary>
    public static bool IsValidOffset(string raw) => (raw.StartsWith('+') || raw.StartsWith('-')) && ParseOffset(raw) is not null;

    public static async Task<int> GetIntegerAsync(this IAdministrationReader reader, string key, int seed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var raw = await reader.GetSettingValueAsync(key, cancellationToken).ConfigureAwait(false);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : seed;
    }

    /// <summary>
    /// Today's date in the organization's fixed offset (<c>TIMEZONE_OFFSET</c>, §10.2; no daylight saving).
    /// </summary>
    public static async Task<DateOnly> GetLocalTodayAsync(this IAdministrationReader reader, IClock clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(clock);
        return await reader.ToLocalDateAsync(clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }

    private static TimeSpan? ParseOffset(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var negative = raw.StartsWith('-');
        var text = raw.TrimStart('+', '-');
        return TimeSpan.TryParseExact(text, @"hh\:mm", CultureInfo.InvariantCulture, out var span)
            ? (negative ? span.Negate() : span)
            : null;
    }
}
