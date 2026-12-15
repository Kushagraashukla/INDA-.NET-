using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Reconciliation;

/// <summary>T52 <c>rec_verification</c>. Frozen once COMPLETED or CANCELLED (trigger).</summary>
internal sealed class VerificationConfiguration : IEntityTypeConfiguration<Verification>
{
    public void Configure(EntityTypeBuilder<Verification> builder)
    {
        builder.ToTable("rec_verification");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.VerificationNumber).HasTextColumn("verification_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.VerificationTypeValueId).HasTextColumn("verification_type_value_id");
        builder.Property(e => e.StartedAt).HasUtcTimestampColumn("started_at");
        builder.Property(e => e.CompletedAt).HasUtcTimestampColumn("completed_at");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(VerificationStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.SourceReference).HasTextColumn("source_reference");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("completed_at", "completed_at IS NULL OR completed_at >= started_at");
        builder.HasCodeCheck("status_code", VerificationStatuses.All);
        builder.HasCheck("completed", "status_code <> 'COMPLETED' OR completed_at IS NOT NULL");

        builder.HasRestrictedReference<Verification, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Verification, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<Verification, LookupValue>(e => e.VerificationTypeValueId, "verification_type_value_id");
        builder.HasRestrictedReference<Verification, User>(e => e.RecordedByUserId, "recorded_by_user_id");

        builder.HasIndex(e => e.VerificationNumber).IsUnique().HasDatabaseName("ux_rec_verification_verification_number");
        builder.HasIndex(e => new { e.UnitId, e.StartedAt }).HasDatabaseName("ix_rec_verification_unit_id_started_at");
    }
}

/// <summary>T53 <c>rec_verification_member</c>.</summary>
internal sealed class VerificationMemberConfiguration : IEntityTypeConfiguration<VerificationMember>
{
    public void Configure(EntityTypeBuilder<VerificationMember> builder)
    {
        builder.ToTable("rec_verification_member");
        builder.HasKey(e => new { e.VerificationId, e.PersonId }).HasName("pk_rec_verification_member");
        builder.Property(e => e.VerificationId).HasTextColumn("verification_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.MemberRole).HasTextColumn("member_role");

        builder.HasRestrictedReference<VerificationMember, Verification>(e => e.VerificationId, "verification_id");
        builder.HasRestrictedReference<VerificationMember, Person>(e => e.PersonId, "person_id");
    }
}

/// <summary>T54 <c>rec_count_line</c>. Its unique key is an expression index (<see cref="SchemaSql"/>).</summary>
internal sealed class CountLineConfiguration : IEntityTypeConfiguration<CountLine>
{
    public void Configure(EntityTypeBuilder<CountLine> builder)
    {
        builder.ToTable("rec_count_line");
        builder.Ignore(e => e.Difference);
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.VerificationId).HasTextColumn("verification_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.BookQuantity).HasIntegerColumn("book_quantity");
        builder.Property(e => e.BookEntrySeq).HasIntegerColumn("book_entry_seq");
        builder.Property(e => e.CountedQuantity).HasIntegerColumn("counted_quantity");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCheck("book_quantity", "book_quantity >= 0");
        builder.HasCheck("counted_quantity", "counted_quantity >= 0");
        builder.HasCheck(
            "serialized_unit",
            "serialized_item_id IS NULL OR (book_quantity IN (0,1) AND counted_quantity IN (0,1) AND lot_id IS NULL)");

        builder.HasRestrictedReference<CountLine, Verification>(e => e.VerificationId, "verification_id");
        builder.HasRestrictedReference<CountLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<CountLine, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<CountLine, Lot>(e => e.LotId, "lot_id");
    }
}

/// <summary>T55 <c>rec_discrepancy</c>. Frozen once RESOLVED or CANCELLED (trigger).</summary>
/// <summary><c>rec_loss_report</c>: loss and damage reports (SOP W-12).</summary>
internal sealed class LossReportConfiguration : IEntityTypeConfiguration<LossReport>
{
    public void Configure(EntityTypeBuilder<LossReport> builder)
    {
        builder.ToTable("rec_loss_report");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReportNumber).HasTextColumn("report_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.Quantity).HasColumnName("quantity");
        builder.Property(e => e.KindCode).HasTextColumn("kind_code");
        builder.Property(e => e.DiscoveredAt).HasUtcTimestampColumn("discovered_at");
        builder.Property(e => e.Circumstances).HasTextColumn("circumstances");
        builder.Property(e => e.ReportedAt).HasUtcTimestampColumn("reported_at");
        builder.Property(e => e.ReportedByUserId).HasTextColumn("reported_by_user_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(LossStatuses.Reported).ValueGeneratedNever();
        builder.Property(e => e.InquiryRequestId).HasTextColumn("inquiry_request_id");
        builder.Property(e => e.InquiryOrderedAt).HasUtcTimestampColumn("inquiry_ordered_at");
        builder.Property(e => e.Findings).HasTextColumn("findings");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("kind_code", LossKinds.All);
        builder.HasCodeCheck("status_code", LossStatuses.All);
        builder.HasCheck("quantity", "quantity > 0");
        builder.HasCheck("closed", "status_code <> 'CLOSED' OR (closed_at IS NOT NULL AND findings IS NOT NULL)");
        builder.HasRestrictedReference<LossReport, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<LossReport, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<LossReport, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<LossReport, User>(e => e.ReportedByUserId, "reported_by_user_id");
        builder.HasRestrictedReference<LossReport, ApprovalRequest>(e => e.InquiryRequestId, "inquiry_request_id");

        builder.HasIndex(e => e.ReportNumber).IsUnique().HasDatabaseName("ux_rec_loss_report_report_number");
        builder.HasIndex(e => e.UnitId).HasDatabaseName("ix_rec_loss_report_unit_id");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_rec_loss_report_status_code");
    }
}

/// <summary><c>rec_handover</c>: appointment handover/takeover (SOP W-19).</summary>
internal sealed class HandoverConfiguration : IEntityTypeConfiguration<Handover>
{
    public void Configure(EntityTypeBuilder<Handover> builder)
    {
        builder.ToTable("rec_handover");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.HandoverNumber).HasTextColumn("handover_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.AppointmentId).HasTextColumn("appointment_id");
        builder.Property(e => e.OutgoingPersonId).HasTextColumn("outgoing_person_id");
        builder.Property(e => e.IncomingPersonId).HasTextColumn("incoming_person_id");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(HandoverStatuses.Initiated).ValueGeneratedNever();
        builder.Property(e => e.InitiatedAt).HasUtcTimestampColumn("initiated_at");
        builder.Property(e => e.InitiatedByUserId).HasTextColumn("initiated_by_user_id");
        builder.Property(e => e.VerificationId).HasTextColumn("verification_id");
        builder.Property(e => e.DecidedAt).HasUtcTimestampColumn("decided_at");
        builder.Property(e => e.DecidedByUserId).HasTextColumn("decided_by_user_id");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", HandoverStatuses.All);
        builder.HasCheck("persons", "outgoing_person_id <> incoming_person_id");
        builder.HasRestrictedReference<Handover, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Handover, Appointment>(e => e.AppointmentId, "appointment_id");
        builder.HasRestrictedReference<Handover, Person>(e => e.OutgoingPersonId, "outgoing_person_id");
        builder.HasRestrictedReference<Handover, Person>(e => e.IncomingPersonId, "incoming_person_id");
        builder.HasRestrictedReference<Handover, User>(e => e.InitiatedByUserId, "initiated_by_user_id");
        builder.HasRestrictedReference<Handover, Verification>(e => e.VerificationId, "verification_id");
        builder.HasRestrictedReference<Handover, User>(e => e.DecidedByUserId, "decided_by_user_id");

        builder.HasIndex(e => e.HandoverNumber).IsUnique().HasDatabaseName("ux_rec_handover_handover_number");
        builder.HasIndex(e => e.AppointmentId).HasDatabaseName("ix_rec_handover_appointment_id");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_rec_handover_status_code");
    }
}

/// <summary><c>rec_private_arm</c>: privately owned arms (SOP register 14).</summary>
internal sealed class PrivateArmConfiguration : IEntityTypeConfiguration<PrivateArm>
{
    public void Configure(EntityTypeBuilder<PrivateArm> builder)
    {
        builder.ToTable("rec_private_arm");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ArmNumber).HasTextColumn("arm_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.OwnerPersonId).HasTextColumn("owner_person_id");
        builder.Property(e => e.Description).HasTextColumn("description");
        builder.Property(e => e.SerialNumber).HasTextColumn("serial_number");
        builder.Property(e => e.LicenceReference).HasTextColumn("licence_reference");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(PrivateArmStatuses.AwaitingApproval).ValueGeneratedNever();
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.RegisteredAt).HasUtcTimestampColumn("registered_at");
        builder.Property(e => e.RegisteredByUserId).HasTextColumn("registered_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", PrivateArmStatuses.All);
        builder.HasRestrictedReference<PrivateArm, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<PrivateArm, Person>(e => e.OwnerPersonId, "owner_person_id");
        builder.HasRestrictedReference<PrivateArm, User>(e => e.RegisteredByUserId, "registered_by_user_id");
        builder.HasRestrictedReference<PrivateArm, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");

        builder.HasIndex(e => e.ArmNumber).IsUnique().HasDatabaseName("ux_rec_private_arm_arm_number");
        builder.HasIndex(e => e.SerialNumber).IsUnique().HasDatabaseName("ux_rec_private_arm_serial_number");
        builder.HasIndex(e => e.OwnerPersonId).HasDatabaseName("ix_rec_private_arm_owner_person_id");
    }
}

/// <summary><c>rec_private_arm_movement</c>: append-only deposits and withdrawals (SOP register 15).</summary>
internal sealed class PrivateArmMovementConfiguration : IEntityTypeConfiguration<PrivateArmMovement>
{
    public void Configure(EntityTypeBuilder<PrivateArmMovement> builder)
    {
        builder.ToTable("rec_private_arm_movement");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.PrivateArmId).HasTextColumn("private_arm_id");
        builder.Property(e => e.KindCode).HasTextColumn("kind_code");
        builder.Property(e => e.MovedAt).HasUtcTimestampColumn("moved_at");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCodeCheck("kind_code", PrivateArmMovements.All);
        builder.HasRestrictedReference<PrivateArmMovement, PrivateArm>(e => e.PrivateArmId, "private_arm_id");
        builder.HasRestrictedReference<PrivateArmMovement, User>(e => e.RecordedByUserId, "recorded_by_user_id");
        builder.HasIndex(e => e.PrivateArmId).HasDatabaseName("ix_rec_private_arm_movement_private_arm_id");
    }
}

/// <summary><c>rec_controlled_document</c>: the document library with versions (SOP §22).</summary>
internal sealed class ControlledDocumentConfiguration : IEntityTypeConfiguration<ControlledDocument>
{
    public void Configure(EntityTypeBuilder<ControlledDocument> builder)
    {
        builder.ToTable("rec_controlled_document");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DocumentCode).HasTextColumn("document_code");
        builder.Property(e => e.VersionNo).HasColumnName("version_no");
        builder.Property(e => e.Title).HasTextColumn("title");
        builder.Property(e => e.CategoryCode).HasTextColumn("category_code");
        builder.Property(e => e.Summary).HasTextColumn("summary");
        builder.Property(e => e.IssuedOn).HasUtcTimestampColumn("issued_on");
        builder.Property(e => e.ReviewDueOn).HasUtcTimestampColumn("review_due_on");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(ControlledDocumentStatuses.AwaitingApproval).ValueGeneratedNever();
        builder.Property(e => e.SupersedesId).HasTextColumn("supersedes_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.ProposedByUserId).HasTextColumn("proposed_by_user_id");
        builder.Property(e => e.ProposedAt).HasUtcTimestampColumn("proposed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", ControlledDocumentStatuses.All);
        builder.HasCodeCheck("category_code", ControlledDocumentCategories.All);
        builder.HasCheck("version_no", "version_no >= 1");
        builder.HasRestrictedReference<ControlledDocument, ControlledDocument>(e => e.SupersedesId, "supersedes_id");
        builder.HasRestrictedReference<ControlledDocument, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<ControlledDocument, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");
        builder.HasRestrictedReference<ControlledDocument, User>(e => e.ProposedByUserId, "proposed_by_user_id");

        builder.HasIndex(e => new { e.DocumentCode, e.VersionNo }).IsUnique().HasDatabaseName("ux_rec_controlled_document_code_version");
        builder.HasIndex(e => e.DocumentCode).IsUnique().HasFilter("status_code = 'CURRENT'").HasDatabaseName("ux_rec_controlled_document_code_current");
        builder.HasIndex(e => e.DocumentCode).HasFilter("status_code = 'AWAITING_APPROVAL'").IsUnique().HasDatabaseName("ux_rec_controlled_document_code_awaiting");
    }
}

internal sealed class DiscrepancyConfiguration : IEntityTypeConfiguration<Discrepancy>
{
    public void Configure(EntityTypeBuilder<Discrepancy> builder)
    {
        builder.ToTable("rec_discrepancy");
        builder.Ignore(e => e.IsFinal);
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DiscrepancyNumber).HasTextColumn("discrepancy_number");
        builder.Property(e => e.DiscrepancyTypeCode).HasTextColumn("discrepancy_type_code");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.QuantityDifference).HasIntegerColumn("quantity_difference");
        builder.Property(e => e.SourceCode).HasTextColumn("source_code");
        builder.Property(e => e.SourceCountLineId).HasTextColumn("source_count_line_id");
        builder.Property(e => e.SourceDocumentLineId).HasTextColumn("source_document_line_id");
        builder.Property(e => e.ResponsiblePersonId).HasTextColumn("responsible_person_id");
        builder.Property(e => e.PersonnelFlagId).HasTextColumn("personnel_flag_id");
        builder.Property(e => e.DetectedAt).HasUtcTimestampColumn("detected_at");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DiscrepancyStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.ResolutionCode).HasTextColumn("resolution_code");
        builder.Property(e => e.ResolutionRemarks).HasTextColumn("resolution_remarks");
        builder.Property(e => e.ResolutionDocumentId).HasTextColumn("resolution_document_id");
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.ResolvedAt).HasUtcTimestampColumn("resolved_at");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("discrepancy_type_code", DiscrepancyTypes.All);
        builder.HasCheck("quantity_difference", "quantity_difference <> 0 OR discrepancy_type_code IN ('IDENTIFIER_MISMATCH','OTHER')");
        builder.HasCodeCheck("source_code", DiscrepancySources.All);
        builder.HasCheck("source_count_line_id", "(source_code = 'VERIFICATION') = (source_count_line_id IS NOT NULL)");
        builder.HasCheck("source_document_line_id", "(source_code = 'DUTY_RETURN') = (source_document_line_id IS NOT NULL)");
        builder.HasCodeCheck("status_code", DiscrepancyStatuses.All);
        builder.HasCheck("resolution_code", "resolution_code IS NULL OR resolution_code IN ('RECOVERED','ADJUSTED','WRITTEN_OFF','EXPLAINED')");
        builder.HasCheck("resolved", "status_code <> 'RESOLVED' OR (resolution_code IS NOT NULL AND resolution_remarks IS NOT NULL AND resolved_at IS NOT NULL)");
        builder.HasCheck("resolution_document_id", "resolution_code NOT IN ('ADJUSTED','WRITTEN_OFF') OR resolution_document_id IS NOT NULL");

        builder.HasRestrictedReference<Discrepancy, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Discrepancy, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<Discrepancy, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<Discrepancy, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<Discrepancy, Lot>(e => e.LotId, "lot_id");
        builder.HasRestrictedReference<Discrepancy, CountLine>(e => e.SourceCountLineId, "source_count_line_id");
        builder.HasRestrictedReference<Discrepancy, DocumentLine>(e => e.SourceDocumentLineId, "source_document_line_id");
        builder.HasRestrictedReference<Discrepancy, Person>(e => e.ResponsiblePersonId, "responsible_person_id");
        builder.HasRestrictedReference<Discrepancy, PersonnelFlag>(e => e.PersonnelFlagId, "personnel_flag_id");
        builder.HasRestrictedReference<Discrepancy, TransactionDocument>(e => e.ResolutionDocumentId, "resolution_document_id");
        builder.HasRestrictedReference<Discrepancy, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");
        builder.HasRestrictedReference<Discrepancy, User>(e => e.RecordedByUserId, "recorded_by_user_id");

        builder.HasIndex(e => e.DiscrepancyNumber).IsUnique().HasDatabaseName("ux_rec_discrepancy_discrepancy_number");
        builder.HasIndex(e => new { e.StatusCode, e.UnitId }).HasDatabaseName("ix_rec_discrepancy_status_code_unit_id");
        builder.HasIndex(e => e.ResponsiblePersonId).HasDatabaseName("ix_rec_discrepancy_responsible_person_id");
        builder.HasIndex(e => e.SerializedItemId).HasDatabaseName("ix_rec_discrepancy_serialized_item_id");
    }
}

/// <summary>T56 <c>rec_discrepancy_note</c>: append-only (triggers).</summary>
internal sealed class DiscrepancyNoteConfiguration : IEntityTypeConfiguration<DiscrepancyNote>
{
    public void Configure(EntityTypeBuilder<DiscrepancyNote> builder)
    {
        builder.ToTable("rec_discrepancy_note");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DiscrepancyId).HasTextColumn("discrepancy_id");
        builder.Property(e => e.NotedAt).HasUtcTimestampColumn("noted_at");
        builder.Property(e => e.NoteText).HasTextColumn("note_text");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");

        builder.HasRestrictedReference<DiscrepancyNote, Discrepancy>(e => e.DiscrepancyId, "discrepancy_id");
        builder.HasRestrictedReference<DiscrepancyNote, User>(e => e.RecordedByUserId, "recorded_by_user_id");
        builder.HasIndex(e => new { e.DiscrepancyId, e.NotedAt }).HasDatabaseName("ix_rec_discrepancy_note_discrepancy_id_noted_at");
    }
}

internal sealed class ReviewActionConfiguration : IEntityTypeConfiguration<ReviewAction>
{
    public void Configure(EntityTypeBuilder<ReviewAction> builder)
    {
        builder.ToTable("rec_review_action");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ActionNumber).HasTextColumn("action_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ReviewMonth).HasTextColumn("review_month");
        builder.Property(e => e.Decision).HasTextColumn("decision");
        builder.Property(e => e.OwnerPersonId).HasTextColumn("owner_person_id");
        builder.Property(e => e.TargetDate).HasColumnName("target_date");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(ReviewActionStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.RecordedAt).HasUtcTimestampColumn("recorded_at");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.CompletedAt).HasUtcTimestampColumn("completed_at");
        builder.Property(e => e.CompletionRemarks).HasTextColumn("completion_remarks");
        builder.Property(e => e.KindCode).HasTextColumn("kind_code").HasDefaultValue(ReviewActionKinds.Review).ValueGeneratedNever();
        builder.Property(e => e.Observation).HasTextColumn("observation");
        builder.Property(e => e.Risk).HasTextColumn("risk");
        builder.Property(e => e.InspectionId).HasTextColumn("inspection_id");
        builder.Property(e => e.ReviewedByUserId).HasTextColumn("reviewed_by_user_id");
        builder.Property(e => e.ReviewedAt).HasUtcTimestampColumn("reviewed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", ReviewActionStatuses.All);
        builder.HasCodeCheck("kind_code", ReviewActionKinds.All);
        builder.HasCheck("observation", "kind_code <> 'OBSERVATION' OR (observation IS NOT NULL AND risk IS NOT NULL)");
        builder.HasCheck("reviewed", "(reviewed_at IS NULL) = (reviewed_by_user_id IS NULL)");
        builder.HasRestrictedReference<ReviewAction, User>(e => e.ReviewedByUserId, "reviewed_by_user_id");
        builder.HasRestrictedReference<ReviewAction, Inspection>(e => e.InspectionId, "inspection_id");
        builder.HasCheck("done", "status_code <> 'DONE' OR (completed_at IS NOT NULL AND completion_remarks IS NOT NULL)");
        builder.HasRestrictedReference<ReviewAction, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<ReviewAction, Person>(e => e.OwnerPersonId, "owner_person_id");
        builder.HasRestrictedReference<ReviewAction, User>(e => e.RecordedByUserId, "recorded_by_user_id");

        builder.HasIndex(e => e.ActionNumber).IsUnique().HasDatabaseName("ux_rec_review_action_action_number");
        builder.HasIndex(e => e.UnitId).HasDatabaseName("ix_rec_review_action_unit_id");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_rec_review_action_status_code");
    }
}

internal sealed class AppointmentRoleConfiguration : IEntityTypeConfiguration<AppointmentRole>
{
    public void Configure(EntityTypeBuilder<AppointmentRole> builder)
    {
        builder.ToTable("rec_appointment_role");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.AppointmentId).HasTextColumn("appointment_id");
        builder.Property(e => e.RoleId).HasTextColumn("role_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<AppointmentRole, Appointment>(e => e.AppointmentId, "appointment_id");
        builder.HasRestrictedReference<AppointmentRole, Role>(e => e.RoleId, "role_id");
        builder.HasIndex(e => new { e.AppointmentId, e.RoleId }).IsUnique().HasDatabaseName("ux_rec_appointment_role_appointment_id_role_id");
    }
}

internal sealed class BoardConfiguration : IEntityTypeConfiguration<Board>
{
    public void Configure(EntityTypeBuilder<Board> builder)
    {
        builder.ToTable("rec_board");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.BoardNumber).HasTextColumn("board_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.KindCode).HasTextColumn("kind_code");
        builder.Property(e => e.Purpose).HasTextColumn("purpose");
        builder.Property(e => e.OrderReference).HasTextColumn("order_reference");
        builder.Property(e => e.OrderedByUserId).HasTextColumn("ordered_by_user_id");
        builder.Property(e => e.OrderedAt).HasUtcTimestampColumn("ordered_at");
        builder.Property(e => e.SubjectType).HasTextColumn("subject_type");
        builder.Property(e => e.SubjectId).HasTextColumn("subject_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(BoardStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.Findings).HasTextColumn("findings");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("kind_code", BoardKinds.All);
        builder.HasCodeCheck("status_code", BoardStatuses.All);
        builder.HasCheck("order_reference", "length(trim(order_reference)) > 0");
        builder.HasCheck("closed", "status_code <> 'CLOSED' OR (closed_at IS NOT NULL AND findings IS NOT NULL)");
        builder.HasRestrictedReference<Board, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Board, User>(e => e.OrderedByUserId, "ordered_by_user_id");

        builder.HasIndex(e => e.BoardNumber).IsUnique().HasDatabaseName("ux_rec_board_board_number");
        builder.HasIndex(e => e.UnitId).HasDatabaseName("ix_rec_board_unit_id");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_rec_board_status_code");
    }
}
