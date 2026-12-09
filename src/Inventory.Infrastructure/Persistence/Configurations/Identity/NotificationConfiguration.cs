using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Identity;

/// <summary>T22 <c>idn_notification</c> (DATABASE_DESIGN §4.4): no row version.</summary>
internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("idn_notification");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.NotificationTypeCode).HasTextColumn("notification_type_code");
        builder.HasCodeCheck("notification_type_code", NotificationTypes.All);
        builder.Property(e => e.SeverityCode).HasTextColumn("severity_code")
            .HasDefaultValue(NotificationSeverities.Info).ValueGeneratedNever();
        builder.HasCodeCheck("severity_code", NotificationSeverities.All);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.Title).HasTextColumn("title");
        builder.Property(e => e.Message).HasTextColumn("message");
        builder.Property(e => e.SubjectType).HasTextColumn("subject_type");
        builder.Property(e => e.SubjectId).HasTextColumn("subject_id");
        builder.HasCheck("subject", "(subject_type IS NULL) = (subject_id IS NULL)");
        builder.Property(e => e.DedupeKey).HasTextColumn("dedupe_key");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.ResolvedAt).HasUtcTimestampColumn("resolved_at");

        builder.HasRestrictedReference<Notification, Unit>(e => e.UnitId, "unit_id");

        builder.HasIndex(e => e.CreatedAt).HasDatabaseName("ix_idn_notification_created_at");
        builder.HasIndex(e => e.DedupeKey).IsUnique().HasFilter("dedupe_key IS NOT NULL")
            .HasDatabaseName("ux_idn_notification_dedupe_key");
    }
}
