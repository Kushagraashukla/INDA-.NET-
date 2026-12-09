using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Identity;

/// <summary>T23 <c>idn_notification_recipient</c> (DATABASE_DESIGN §4.4): junction; CASCADE from the notification only.</summary>
internal sealed class NotificationRecipientConfiguration : IEntityTypeConfiguration<NotificationRecipient>
{
    public void Configure(EntityTypeBuilder<NotificationRecipient> builder)
    {
        builder.ToTable("idn_notification_recipient");
        builder.HasKey(e => new { e.NotificationId, e.UserId }).HasName("pk_idn_notification_recipient");

        builder.Property(e => e.NotificationId).HasTextColumn("notification_id").ValueGeneratedNever();
        builder.Property(e => e.UserId).HasTextColumn("user_id").ValueGeneratedNever();
        builder.Property(e => e.ReadAt).HasUtcTimestampColumn("read_at");

        builder.HasOne<Notification>().WithMany().HasForeignKey(e => e.NotificationId)
            .HasConstraintName("fk_idn_notification_recipient_notification_id").OnDelete(DeleteBehavior.Cascade);
        builder.HasRestrictedReference<NotificationRecipient, User>(e => e.UserId, "user_id");

        builder.HasIndex(e => new { e.UserId, e.ReadAt }).HasDatabaseName("ix_idn_notification_recipient_user_id_read_at");
    }
}
