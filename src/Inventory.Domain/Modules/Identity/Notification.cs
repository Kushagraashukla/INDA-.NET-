namespace Inventory.Domain.Modules.Identity;

/// <summary>In-app notification (table <c>idn_notification</c>, DATABASE_DESIGN T22).</summary>
public sealed class Notification
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string NotificationTypeCode { get; set; }

    public string SeverityCode { get; set; } = NotificationSeverities.Info;

    public Guid? UnitId { get; set; }

    public required string Title { get; set; }

    public required string Message { get; set; }

    /// <summary>Untyped navigation reference; set together with <see cref="SubjectId"/>.</summary>
    public string? SubjectType { get; set; }

    public string? SubjectId { get; set; }

    /// <summary>Prevents repeat alerts, e.g. <c>ASG-OVERDUE:&lt;assignment id&gt;</c>.</summary>
    public string? DedupeKey { get; set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>UTC.</summary>
    public DateTime? ResolvedAt { get; set; }
}
