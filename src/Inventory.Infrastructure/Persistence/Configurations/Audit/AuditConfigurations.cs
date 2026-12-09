using Inventory.Domain.Modules.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Audit;

/// <summary>T57 <c>aud_entry</c>: AUTOINCREMENT key, no foreign keys by design (§5.4), append-only (triggers).</summary>
internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("aud_entry");
        builder.HasKey(e => e.EntryId).HasName("pk_aud_entry");
        builder.Property(e => e.EntryId).HasIntegerColumn("entry_id").ValueGeneratedOnAdd().UseAutoincrement();
        builder.Property(e => e.OccurredAt).HasUtcTimestampColumn("occurred_at");
        builder.Property(e => e.ActorUserId).HasTextColumn("actor_user_id");
        builder.Property(e => e.ActorUsername).HasTextColumn("actor_username");
        builder.Property(e => e.ActingAppointmentId).HasTextColumn("acting_appointment_id");
        builder.Property(e => e.CorrelationId).HasTextColumn("correlation_id");
        builder.Property(e => e.ActionCode).HasTextColumn("action_code");
        builder.Property(e => e.TableName).HasTextColumn("table_name");
        builder.Property(e => e.RecordId).HasTextColumn("record_id");
        builder.Property(e => e.ChangesJson).HasTextColumn("changes_json");
        builder.Property(e => e.Reason).HasTextColumn("reason");
        builder.Property(e => e.PreviousHash).HasTextColumn("previous_hash");
        builder.Property(e => e.EntryHash).HasTextColumn("entry_hash");

        builder.HasCodeCheck("action_code", AuditActions.All);
        builder.HasCheck("changes_json", "json_valid(changes_json)");

        builder.HasIndex(e => new { e.TableName, e.RecordId }).HasDatabaseName("ix_aud_entry_table_name_record_id");
        builder.HasIndex(e => e.OccurredAt).HasDatabaseName("ix_aud_entry_occurred_at");
        builder.HasIndex(e => new { e.ActorUserId, e.OccurredAt }).HasDatabaseName("ix_aud_entry_actor_user_id_occurred_at");
        builder.HasIndex(e => e.CorrelationId).HasDatabaseName("ix_aud_entry_correlation_id");
    }
}

/// <summary>T58 <c>aud_security_event</c>: append-only (triggers).</summary>
internal sealed class SecurityEventConfiguration : IEntityTypeConfiguration<SecurityEvent>
{
    public void Configure(EntityTypeBuilder<SecurityEvent> builder)
    {
        builder.ToTable("aud_security_event");
        builder.HasKey(e => e.EventId).HasName("pk_aud_security_event");
        builder.Property(e => e.EventId).HasIntegerColumn("event_id").ValueGeneratedOnAdd().UseAutoincrement();
        builder.Property(e => e.OccurredAt).HasUtcTimestampColumn("occurred_at");
        builder.Property(e => e.EventTypeCode).HasTextColumn("event_type_code");
        builder.Property(e => e.UserId).HasTextColumn("user_id");
        builder.Property(e => e.Username).HasTextColumn("username");
        builder.Property(e => e.DetailsJson).HasTextColumn("details_json");
        builder.Property(e => e.CorrelationId).HasTextColumn("correlation_id");

        builder.HasCodeCheck("event_type_code", SecurityEventTypes.All);
        builder.HasCheck("details_json", "details_json IS NULL OR json_valid(details_json)");

        builder.HasIndex(e => e.OccurredAt).HasDatabaseName("ix_aud_security_event_occurred_at");
        builder.HasIndex(e => new { e.EventTypeCode, e.OccurredAt }).HasDatabaseName("ix_aud_security_event_event_type_code_occurred_at");
    }
}
