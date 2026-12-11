namespace Inventory.Domain.Modules.Audit;

/// <summary>Append-only change audit row (table <c>aud_entry</c>, T57). Tamper-evident at best (§8.3).</summary>
public sealed class AuditEntry
{
    public long EntryId { get; set; }

    public DateTime OccurredAt { get; set; }

    /// <summary>No FK by design (§5.4).</summary>
    public Guid? ActorUserId { get; set; }

    public required string ActorUsername { get; set; }

    public Guid? ActingAppointmentId { get; set; }

    public required string CorrelationId { get; set; }

    public required string ActionCode { get; set; }

    public required string TableName { get; set; }

    public required string RecordId { get; set; }

    /// <summary><c>{column: [before, after]}</c> for changed columns only.</summary>
    public required string ChangesJson { get; set; }

    public string? Reason { get; set; }

    public string? PreviousHash { get; set; }

    public string? EntryHash { get; set; }
}

/// <summary>Append-only security event (table <c>aud_security_event</c>, T58).</summary>
public sealed class SecurityEvent
{
    public long EventId { get; set; }

    public DateTime OccurredAt { get; set; }

    public required string EventTypeCode { get; set; }

    public Guid? UserId { get; set; }

    public string? Username { get; set; }

    public string? DetailsJson { get; set; }

    public string? CorrelationId { get; set; }
}

public static class AuditActions
{
    public const string Insert = "INSERT";
    public const string Update = "UPDATE";
    public const string Delete = "DELETE";

    public static IReadOnlyList<string> All { get; } = [Insert, Update, Delete];
}

public static class SecurityEventTypes
{
    public const string LoginSuccess = "LOGIN_SUCCESS";
    public const string LoginFailure = "LOGIN_FAILURE";
    public const string Lockout = "LOCKOUT";
    public const string Logout = "LOGOUT";
    public const string PasswordChanged = "PASSWORD_CHANGED";
    public const string RoleGrantChanged = "ROLE_GRANT_CHANGED";
    public const string ApprovalRuleChanged = "APPROVAL_RULE_CHANGED";
    public const string PeriodClosed = "PERIOD_CLOSED";
    public const string PeriodReopened = "PERIOD_REOPENED";
    public const string BackupCreated = "BACKUP_CREATED";
    public const string BackupRestored = "BACKUP_RESTORED";
    public const string MigrationApplied = "MIGRATION_APPLIED";
    public const string ClockRollbackDetected = "CLOCK_ROLLBACK_DETECTED";
    public const string IntegrityCheck = "INTEGRITY_CHECK";
    public const string ProfileSwitched = "PROFILE_SWITCHED";

    public static IReadOnlyList<string> All { get; } =
    [
        LoginSuccess, LoginFailure, Lockout, Logout, PasswordChanged, RoleGrantChanged, ApprovalRuleChanged,
        PeriodClosed, PeriodReopened, BackupCreated, BackupRestored, MigrationApplied, ClockRollbackDetected, IntegrityCheck,
        ProfileSwitched,
    ];
}
