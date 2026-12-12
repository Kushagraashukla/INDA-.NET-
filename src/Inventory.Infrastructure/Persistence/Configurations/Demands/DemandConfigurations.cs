using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Demands;

/// <summary><c>dmd_demand</c>: a unit's requirement; never deleted (trigger), lines editable only while DRAFT or RETURNED.</summary>
internal sealed class DemandConfiguration : IEntityTypeConfiguration<Demand>
{
    public void Configure(EntityTypeBuilder<Demand> builder)
    {
        builder.ToTable("dmd_demand");
        builder.Ignore(e => e.IsEditable);
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandNumber).HasTextColumn("demand_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DemandStatuses.Draft).ValueGeneratedNever();
        builder.Property(e => e.Purpose).HasTextColumn("purpose");
        builder.Property(e => e.RequiredBy).HasTextColumn("required_by");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.MakerUserId).HasTextColumn("maker_user_id");
        builder.Property(e => e.SubmittedAt).HasUtcTimestampColumn("submitted_at");
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", DemandStatuses.All);
        builder.HasCheck("purpose", "length(trim(purpose)) > 0");
        builder.HasCheck("submitted", "status_code IN ('DRAFT','CANCELLED') OR submitted_at IS NOT NULL");

        builder.HasRestrictedReference<Demand, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Demand, User>(e => e.MakerUserId, "maker_user_id");
        builder.HasRestrictedReference<Demand, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");

        builder.HasIndex(e => e.DemandNumber).IsUnique().HasDatabaseName("ux_dmd_demand_demand_number");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_dmd_demand_unit_id_status_code");
        builder.HasIndex(e => e.ApprovalRequestId).HasDatabaseName("ix_dmd_demand_approval_request_id");
    }
}

/// <summary><c>dmd_demand_line</c>: item type and whole positive quantity.</summary>
internal sealed class DemandLineConfiguration : IEntityTypeConfiguration<DemandLine>
{
    public void Configure(EntityTypeBuilder<DemandLine> builder)
    {
        builder.ToTable("dmd_demand_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.LineNo).HasIntegerColumn("line_no");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.Quantity).HasIntegerColumn("quantity");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCheck("line_no", "line_no > 0");
        builder.HasCheck("quantity", "quantity > 0");

        builder.HasRestrictedReference<DemandLine, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<DemandLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasIndex(e => new { e.DemandId, e.LineNo }).IsUnique().HasDatabaseName("ux_dmd_demand_line_demand_id_line_no");
        builder.HasIndex(e => e.ItemTypeId).HasDatabaseName("ix_dmd_demand_line_item_type_id");
    }
}

/// <summary><c>dmd_demand_event</c>: append-only history (triggers).</summary>
internal sealed class DemandEventConfiguration : IEntityTypeConfiguration<DemandEvent>
{
    public void Configure(EntityTypeBuilder<DemandEvent> builder)
    {
        builder.ToTable("dmd_demand_event");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.EventCode).HasTextColumn("event_code");
        builder.Property(e => e.ActorUserId).HasTextColumn("actor_user_id");
        builder.Property(e => e.OccurredAt).HasUtcTimestampColumn("occurred_at");
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCodeCheck("event_code", DemandEvents.All);
        builder.HasCheck("document", "event_code NOT IN ('DISPATCHED','RECEIVED') OR document_id IS NOT NULL");

        builder.HasRestrictedReference<DemandEvent, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<DemandEvent, User>(e => e.ActorUserId, "actor_user_id");
        builder.HasRestrictedReference<DemandEvent, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");
        builder.HasRestrictedReference<DemandEvent, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasIndex(e => new { e.DemandId, e.OccurredAt }).HasDatabaseName("ix_dmd_demand_event_demand_id_occurred_at");
        builder.HasIndex(e => e.DocumentId).HasDatabaseName("ix_dmd_demand_event_document_id");
    }
}

/// <summary><c>dmd_external_stage</c>: one SIMULATED higher-formation record per demand; append-only (triggers).</summary>
internal sealed class DemandExternalStageConfiguration : IEntityTypeConfiguration<DemandExternalStage>
{
    public void Configure(EntityTypeBuilder<DemandExternalStage> builder)
    {
        builder.ToTable("dmd_external_stage");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.ForwardedByUserId).HasTextColumn("forwarded_by_user_id");
        builder.Property(e => e.ForwardedAt).HasUtcTimestampColumn("forwarded_at");
        builder.Property(e => e.AuthorisedAt).HasUtcTimestampColumn("authorised_at");
        builder.HasBooleanColumn(e => e.IsSimulated, "is_simulated", true);
        builder.Property(e => e.Reference).HasTextColumn("reference");
        builder.HasCheck("simulated_only", "is_simulated = 1");

        builder.HasRestrictedReference<DemandExternalStage, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<DemandExternalStage, User>(e => e.ForwardedByUserId, "forwarded_by_user_id");
        builder.HasIndex(e => e.DemandId).IsUnique().HasDatabaseName("ux_dmd_external_stage_demand_id");
    }
}