using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Transactions;
using Inventory.Domain.Modules.Assignments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Demands;

/// <summary><c>dmd_permanent_issue</c>: W1 data of one demand (one row per demand).</summary>
internal sealed class PermanentIssueConfiguration : IEntityTypeConfiguration<PermanentIssue>
{
    public void Configure(EntityTypeBuilder<PermanentIssue> builder)
    {
        builder.ToTable("dmd_permanent_issue");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.EntitlementBasis).HasTextColumn("entitlement_basis");
        builder.Property(e => e.StageCode).HasTextColumn("stage_code").HasDefaultValue(PermanentIssueStages.Draft).ValueGeneratedNever();
        builder.HasBooleanColumn(e => e.IdenticalItemHeld, "identical_item_held", false);
        builder.HasBooleanColumn(e => e.IsUrgent, "is_urgent", false);
        builder.Property(e => e.UrgentMarkedByUserId).HasTextColumn("urgent_marked_by_user_id");
        builder.Property(e => e.UrgentMarkedAt).HasUtcTimestampColumn("urgent_marked_at");
        builder.Property(e => e.UrgentDueAt).HasUtcTimestampColumn("urgent_due_at");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("stage_code", PermanentIssueStages.All);
        builder.HasCheck("entitlement_basis", "length(trim(entitlement_basis)) > 0");
        builder.HasCheck("urgent_marker", "is_urgent = 0 OR urgent_marked_by_user_id IS NOT NULL");

        builder.HasRestrictedReference<PermanentIssue, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<PermanentIssue, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<PermanentIssue, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<PermanentIssue, User>(e => e.UrgentMarkedByUserId, "urgent_marked_by_user_id");
        builder.HasIndex(e => e.DemandId).IsUnique().HasDatabaseName("ux_dmd_permanent_issue_demand_id");
        builder.HasIndex(e => new { e.PersonId, e.StageCode }).HasDatabaseName("ix_dmd_permanent_issue_person_id_stage_code");
        builder.HasIndex(e => e.StageCode).HasDatabaseName("ix_dmd_permanent_issue_stage_code");
    }
}

/// <summary><c>dmd_issue_reservation</c>: one ACTIVE reservation per serial and per demand (partial unique indexes).</summary>
internal sealed class IssueReservationConfiguration : IEntityTypeConfiguration<IssueReservation>
{
    public void Configure(EntityTypeBuilder<IssueReservation> builder)
    {
        builder.ToTable("dmd_issue_reservation");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.ReservedByUserId).HasTextColumn("reserved_by_user_id");
        builder.Property(e => e.ReservedAt).HasUtcTimestampColumn("reserved_at");
        builder.Property(e => e.StateCode).HasTextColumn("state_code").HasDefaultValue(ReservationStates.Active).ValueGeneratedNever();
        builder.Property(e => e.ReleasedAt).HasUtcTimestampColumn("released_at");
        builder.Property(e => e.ReleasedByUserId).HasTextColumn("released_by_user_id");
        builder.Property(e => e.ReleaseReason).HasTextColumn("release_reason");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("state_code", ReservationStates.All);
        builder.HasCheck("released", "state_code = 'ACTIVE' OR released_at IS NOT NULL");

        builder.HasRestrictedReference<IssueReservation, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<IssueReservation, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<IssueReservation, User>(e => e.ReservedByUserId, "reserved_by_user_id");
        builder.HasRestrictedReference<IssueReservation, User>(e => e.ReleasedByUserId, "released_by_user_id");
        builder.HasIndex(e => e.SerializedItemId).IsUnique().HasFilter("state_code = 'ACTIVE'").HasDatabaseName("ux_dmd_issue_reservation_active_serial");
        builder.HasIndex(e => e.DemandId).IsUnique().HasFilter("state_code = 'ACTIVE'").HasDatabaseName("ux_dmd_issue_reservation_active_demand");
        builder.HasIndex(e => e.DemandId).HasDatabaseName("ix_dmd_issue_reservation_demand_id");
    }
}

/// <summary><c>dmd_issue_order</c>: the Issue Order of a demand; the number is given when the CO approves.</summary>
internal sealed class IssueOrderConfiguration : IEntityTypeConfiguration<IssueOrder>
{
    public void Configure(EntityTypeBuilder<IssueOrder> builder)
    {
        builder.ToTable("dmd_issue_order");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.OrderNumber).HasTextColumn("order_number");
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(IssueOrderStatuses.Draft).ValueGeneratedNever();
        builder.Property(e => e.PreparedByUserId).HasTextColumn("prepared_by_user_id");
        builder.Property(e => e.PreparedAt).HasUtcTimestampColumn("prepared_at");
        builder.Property(e => e.ApprovedByUserId).HasTextColumn("approved_by_user_id");
        builder.Property(e => e.ApprovedAt).HasUtcTimestampColumn("approved_at");
        builder.Property(e => e.ValidUntil).HasUtcTimestampColumn("valid_until");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", IssueOrderStatuses.All);
        builder.HasCheck("numbered", "status_code IN ('DRAFT','CANCELLED') OR order_number IS NOT NULL");

        builder.HasRestrictedReference<IssueOrder, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<IssueOrder, User>(e => e.PreparedByUserId, "prepared_by_user_id");
        builder.HasRestrictedReference<IssueOrder, User>(e => e.ApprovedByUserId, "approved_by_user_id");
        builder.HasIndex(e => e.OrderNumber).IsUnique().HasDatabaseName("ux_dmd_issue_order_order_number");
        builder.HasIndex(e => new { e.DemandId, e.StatusCode }).HasDatabaseName("ix_dmd_issue_order_demand_id_status_code");
    }
}

/// <summary><c>dmd_issue_handover</c>: voucher, serviceability, verification, acknowledgement, witness and accounting of one order.</summary>
internal sealed class IssueHandoverConfiguration : IEntityTypeConfiguration<IssueHandover>
{
    public void Configure(EntityTypeBuilder<IssueHandover> builder)
    {
        builder.ToTable("dmd_issue_handover");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.OrderId).HasTextColumn("order_id");
        builder.Property(e => e.VoucherNumber).HasTextColumn("voucher_number");
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.AssignmentId).HasTextColumn("assignment_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(HandoverStatuses.VoucherDraft).ValueGeneratedNever();
        builder.Property(e => e.PreparedByUserId).HasTextColumn("prepared_by_user_id");
        builder.Property(e => e.PreparedAt).HasUtcTimestampColumn("prepared_at");
        builder.Property(e => e.ArmourerUserId).HasTextColumn("armourer_user_id");
        builder.Property(e => e.ArmourerAt).HasUtcTimestampColumn("armourer_at");
        builder.Property(e => e.ArmourerRemarks).HasTextColumn("armourer_remarks");
        builder.Property(e => e.VerifiedByUserId).HasTextColumn("verified_by_user_id");
        builder.Property(e => e.VerifiedAt).HasUtcTimestampColumn("verified_at");
        builder.Property(e => e.VerifiedRemarks).HasTextColumn("verified_remarks");
        builder.Property(e => e.AcknowledgedPersonId).HasTextColumn("acknowledged_person_id");
        builder.Property(e => e.AcknowledgementRecordedByUserId).HasTextColumn("acknowledgement_recorded_by_user_id");
        builder.Property(e => e.AcknowledgedAt).HasUtcTimestampColumn("acknowledged_at");
        builder.Property(e => e.WitnessUserId).HasTextColumn("witness_user_id");
        builder.Property(e => e.WitnessedAt).HasUtcTimestampColumn("witnessed_at");
        builder.Property(e => e.WitnessRemarks).HasTextColumn("witness_remarks");
        builder.Property(e => e.IssuedAt).HasUtcTimestampColumn("issued_at");
        builder.Property(e => e.AccountedByUserId).HasTextColumn("accounted_by_user_id");
        builder.Property(e => e.AccountedAt).HasUtcTimestampColumn("accounted_at");
        builder.Property(e => e.AccountReference).HasTextColumn("account_reference");
        builder.Property(e => e.CancelReason).HasTextColumn("cancel_reason");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", HandoverStatuses.All);
        builder.HasCheck("cancelled", "status_code <> 'CANCELLED' OR cancel_reason IS NOT NULL");

        builder.HasRestrictedReference<IssueHandover, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<IssueHandover, IssueOrder>(e => e.OrderId, "order_id");
        builder.HasRestrictedReference<IssueHandover, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasRestrictedReference<IssueHandover, Assignment>(e => e.AssignmentId, "assignment_id");
        builder.HasRestrictedReference<IssueHandover, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<IssueHandover, User>(e => e.PreparedByUserId, "prepared_by_user_id");
        builder.HasRestrictedReference<IssueHandover, User>(e => e.ArmourerUserId, "armourer_user_id");
        builder.HasRestrictedReference<IssueHandover, User>(e => e.VerifiedByUserId, "verified_by_user_id");
        builder.HasRestrictedReference<IssueHandover, Person>(e => e.AcknowledgedPersonId, "acknowledged_person_id");
        builder.HasRestrictedReference<IssueHandover, User>(e => e.AcknowledgementRecordedByUserId, "acknowledgement_recorded_by_user_id");
        builder.HasRestrictedReference<IssueHandover, User>(e => e.WitnessUserId, "witness_user_id");
        builder.HasRestrictedReference<IssueHandover, User>(e => e.AccountedByUserId, "accounted_by_user_id");
        builder.HasIndex(e => e.VoucherNumber).IsUnique().HasDatabaseName("ux_dmd_issue_handover_voucher_number");
        builder.HasIndex(e => e.OrderId).IsUnique().HasFilter("status_code <> 'CANCELLED'").HasDatabaseName("ux_dmd_issue_handover_live_order");
        builder.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("ux_dmd_issue_handover_document_id");
        builder.HasIndex(e => new { e.DemandId, e.StatusCode }).HasDatabaseName("ix_dmd_issue_handover_demand_id_status_code");
    }
}

/// <summary><c>dmd_issue_event</c>: append-only history of a permanent issue (triggers).</summary>
internal sealed class IssueEventConfiguration : IEntityTypeConfiguration<IssueEvent>
{
    public void Configure(EntityTypeBuilder<IssueEvent> builder)
    {
        builder.ToTable("dmd_issue_event");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DemandId).HasTextColumn("demand_id");
        builder.Property(e => e.EventCode).HasTextColumn("event_code");
        builder.Property(e => e.StageCode).HasTextColumn("stage_code");
        builder.Property(e => e.ActorUserId).HasTextColumn("actor_user_id");
        builder.Property(e => e.OccurredAt).HasUtcTimestampColumn("occurred_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasRestrictedReference<IssueEvent, Demand>(e => e.DemandId, "demand_id");
        builder.HasRestrictedReference<IssueEvent, User>(e => e.ActorUserId, "actor_user_id");
        builder.HasIndex(e => new { e.DemandId, e.OccurredAt }).HasDatabaseName("ix_dmd_issue_event_demand_id_occurred_at");
    }
}

/// <summary><c>dmd_delegation</c>: the Adjutant's leave roster.</summary>
internal sealed class ApproverDelegationConfiguration : IEntityTypeConfiguration<ApproverDelegation>
{
    public void Configure(EntityTypeBuilder<ApproverDelegation> builder)
    {
        builder.ToTable("dmd_delegation");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.AbsentUserId).HasTextColumn("absent_user_id");
        builder.Property(e => e.DelegateUserId).HasTextColumn("delegate_user_id");
        builder.Property(e => e.ScopeUnitId).HasTextColumn("scope_unit_id");
        builder.Property(e => e.FromDate).HasTextColumn("from_date");
        builder.Property(e => e.ToDate).HasTextColumn("to_date");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.CancelledAt).HasUtcTimestampColumn("cancelled_at");
        builder.Property(e => e.CancelledByUserId).HasTextColumn("cancelled_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("period", "to_date >= from_date");
        builder.HasCheck("not_self", "delegate_user_id IS NULL OR delegate_user_id <> absent_user_id");

        builder.HasRestrictedReference<ApproverDelegation, User>(e => e.AbsentUserId, "absent_user_id");
        builder.HasRestrictedReference<ApproverDelegation, User>(e => e.DelegateUserId, "delegate_user_id");
        builder.HasRestrictedReference<ApproverDelegation, Unit>(e => e.ScopeUnitId, "scope_unit_id");
        builder.HasRestrictedReference<ApproverDelegation, User>(e => e.CreatedByUserId, "created_by_user_id");
        builder.HasRestrictedReference<ApproverDelegation, User>(e => e.CancelledByUserId, "cancelled_by_user_id");
        builder.HasIndex(e => new { e.AbsentUserId, e.FromDate }).HasDatabaseName("ix_dmd_delegation_absent_user_id_from_date");
        builder.HasIndex(e => e.DelegateUserId).HasDatabaseName("ix_dmd_delegation_delegate_user_id");
    }
}
