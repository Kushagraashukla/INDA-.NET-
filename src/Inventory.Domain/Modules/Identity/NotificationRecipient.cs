namespace Inventory.Domain.Modules.Identity;

/// <summary>Notification ↔ user junction (table <c>idn_notification_recipient</c>, DATABASE_DESIGN T23).</summary>
public sealed class NotificationRecipient
{
    public Guid NotificationId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>UTC; null while unread.</summary>
    public DateTime? ReadAt { get; set; }
}
