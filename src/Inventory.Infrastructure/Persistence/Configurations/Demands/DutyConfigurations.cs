using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Demands;

/// <summary><c>dmd_duty_indent</c>: W2 indent header.</summary>
internal sealed class DutyIndentConfiguration : IEntityTypeConfiguration<DutyIndent>
{
    public void Configure(EntityTypeBuilder<DutyIndent> builder)
    {
        builder.ToTable("dmd_duty_indent");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.IndentNumber).HasTextColumn("indent_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ActivityTypeCode).HasTextColumn("activity_type_code").HasDefaultValue(DutyActivityTypes.Duty).ValueGeneratedNever();
        builder.Property(e => e.DutyReference).HasTextColumn("duty_reference");
        builder.Property(e => e.ExpectedIssueAt).HasUtcTimestampColumn("expected_issue_at");
        builder.Property(e => e.ExpectedReturnAt).HasUtcTimestampColumn("expected_return_at");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DutyIndentStatuses.Draft).ValueGeneratedNever();
        builder.Property(e => e.RaisedByUserId).HasTextColumn("raised_by_user_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.SubmittedAt).HasUtcTimestampColumn("submitted_at");
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.DecisionByUserId).HasTextColumn("decision_by_user_id");
        builder.Property(e => e.DecisionAt).HasUtcTimestampColumn("decision_at");
        builder.Property(e => e.DecisionReason).HasTextColumn("decision_reason");
        builder.Property(e => e.CancelReason).HasTextColumn("cancel_reason");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasBooleanColumn(e => e.IsDirect, "is_direct", false);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("activity_type_code", DutyActivityTypes.All);
        builder.HasCodeCheck("status_code", DutyIndentStatuses.All);
        builder.HasCheck("duty_reference", "length(trim(duty_reference)) > 0");
        builder.HasCheck("submitted", "status_code = 'DRAFT' OR submitted_at IS NOT NULL OR status_code = 'CANCELLED'");

        builder.HasRestrictedReference<DutyIndent, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<DutyIndent, User>(e => e.RaisedByUserId, "raised_by_user_id");
        builder.HasRestrictedReference<DutyIndent, User>(e => e.DecisionByUserId, "decision_by_user_id");
        builder.HasRestrictedReference<DutyIndent, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");
        builder.HasIndex(e => e.IndentNumber).IsUnique().HasDatabaseName("ux_dmd_duty_indent_indent_number");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_dmd_duty_indent_unit_id_status_code");
    }
}

/// <summary><c>dmd_duty_indent_line</c>: item, named soldier and quantity.</summary>
internal sealed class DutyIndentLineConfiguration : IEntityTypeConfiguration<DutyIndentLine>
{
    public void Configure(EntityTypeBuilder<DutyIndentLine> builder)
    {
        builder.ToTable("dmd_duty_indent_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.IndentId).HasTextColumn("indent_id");
        builder.Property(e => e.LineNo).HasIntegerColumn("line_no");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.RequestedQuantity).HasIntegerColumn("requested_quantity");
        builder.Property(e => e.ApprovedQuantity).HasIntegerColumn("approved_quantity");
        builder.Property(e => e.ActivityDescription).HasTextColumn("activity_description");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DutyIndentLineStatuses.Open).ValueGeneratedNever();
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", DutyIndentLineStatuses.All);
        builder.HasCheck("requested_quantity", "requested_quantity > 0");
        builder.HasCheck("approved_quantity", "approved_quantity IS NULL OR (approved_quantity >= 0 AND approved_quantity <= requested_quantity)");

        builder.HasRestrictedReference<DutyIndentLine, DutyIndent>(e => e.IndentId, "indent_id");
        builder.HasRestrictedReference<DutyIndentLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<DutyIndentLine, Person>(e => e.PersonId, "person_id");
        builder.HasIndex(e => new { e.IndentId, e.LineNo }).IsUnique().HasDatabaseName("ux_dmd_duty_indent_line_indent_id_line_no");
        builder.HasIndex(e => new { e.PersonId, e.ItemTypeId }).HasDatabaseName("ix_dmd_duty_indent_line_person_id_item_type_id");
    }
}

/// <summary><c>dmd_duty_issue_line</c>: custody of one issued serial or lot quantity, from issue to return and day-close.</summary>
internal sealed class DutyIssueLineConfiguration : IEntityTypeConfiguration<DutyIssueLine>
{
    public void Configure(EntityTypeBuilder<DutyIssueLine> builder)
    {
        builder.ToTable("dmd_duty_issue_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.IndentId).HasTextColumn("indent_id");
        builder.Property(e => e.IndentLineId).HasTextColumn("indent_line_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.Quantity).HasIntegerColumn("quantity");
        builder.Property(e => e.ReturnedQuantity).HasIntegerColumn("returned_quantity").HasDefaultValue(0).ValueGeneratedNever();
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DutyIssueStatuses.Prepared).ValueGeneratedNever();
        builder.Property(e => e.IssueDocumentId).HasTextColumn("issue_document_id");
        builder.Property(e => e.IssueDocumentLineId).HasTextColumn("issue_document_line_id");
        builder.Property(e => e.PreparedByUserId).HasTextColumn("prepared_by_user_id");
        builder.Property(e => e.PreparedAt).HasUtcTimestampColumn("prepared_at");
        builder.Property(e => e.VerifiedByUserId).HasTextColumn("verified_by_user_id");
        builder.Property(e => e.VerifiedAt).HasUtcTimestampColumn("verified_at");
        builder.Property(e => e.VerifyRemarks).HasTextColumn("verify_remarks");
        builder.Property(e => e.IssuedAt).HasUtcTimestampColumn("issued_at");
        builder.Property(e => e.AcknowledgedPersonId).HasTextColumn("acknowledged_person_id");
        builder.Property(e => e.AcknowledgementRecordedByUserId).HasTextColumn("acknowledgement_recorded_by_user_id");
        builder.Property(e => e.AcknowledgedAt).HasUtcTimestampColumn("acknowledged_at");
        builder.Property(e => e.ReturnDocumentId).HasTextColumn("return_document_id");
        builder.Property(e => e.ReturnDocumentLineId).HasTextColumn("return_document_line_id");
        builder.Property(e => e.ReturnSerializedItemId).HasTextColumn("return_serialized_item_id");
        builder.Property(e => e.ReturnQuantity).HasIntegerColumn("return_quantity");
        builder.Property(e => e.ReturnedByUserId).HasTextColumn("returned_by_user_id");
        builder.Property(e => e.ReturnedAt).HasUtcTimestampColumn("returned_at");
        builder.Property(e => e.ReturnVerifiedByUserId).HasTextColumn("return_verified_by_user_id");
        builder.Property(e => e.ReturnVerifiedAt).HasUtcTimestampColumn("return_verified_at");
        builder.Property(e => e.ReturnConditionCode).HasTextColumn("return_condition_code");
        builder.Property(e => e.ConditionRemarks).HasTextColumn("condition_remarks");
        builder.Property(e => e.DefectId).HasTextColumn("defect_id");
        builder.Property(e => e.MismatchSerialNumber).HasTextColumn("mismatch_serial_number");
        builder.Property(e => e.MismatchAt).HasUtcTimestampColumn("mismatch_at");
        builder.Property(e => e.MismatchByUserId).HasTextColumn("mismatch_by_user_id");
        builder.Property(e => e.MismatchCount).HasIntegerColumn("mismatch_count").HasDefaultValue(0).ValueGeneratedNever();
        builder.Property(e => e.DispositionCode).HasTextColumn("disposition_code");
        builder.Property(e => e.DispositionReason).HasTextColumn("disposition_reason");
        builder.Property(e => e.DiscrepancyId).HasTextColumn("discrepancy_id");
        builder.Property(e => e.DayCloseId).HasTextColumn("day_close_id");
        builder.Property(e => e.RejectReason).HasTextColumn("reject_reason");
        builder.HasBooleanColumn(e => e.IsDirect, "is_direct", false);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", DutyIssueStatuses.All);
        builder.HasCheck("item", "(serialized_item_id IS NOT NULL AND lot_id IS NULL AND quantity = 1) OR serialized_item_id IS NULL");
        builder.HasCheck("quantity", "quantity > 0 AND returned_quantity >= 0 AND returned_quantity <= quantity");
        builder.HasCheck("disposition_code", "disposition_code IS NULL OR disposition_code IN ('RETURNED','INTERIM_HANDOVER','OUTSTANDING_WITH_REASON','DAMAGED','DISCREPANCY','CANCELLED_NO_SHOW')");
        builder.HasCheck("return_condition_code", "return_condition_code IS NULL OR return_condition_code IN ('SERVICEABLE','DEFECT_REPORTED')");
        builder.HasCheck("verified", "status_code IN ('PREPARED','REJECTED','CANCELLED') OR verified_by_user_id IS NOT NULL OR is_direct = 1");
        builder.HasCheck("maker_checker", "verified_by_user_id IS NULL OR verified_by_user_id <> prepared_by_user_id");
        builder.HasCheck("return_maker_checker", "return_verified_by_user_id IS NULL OR return_verified_by_user_id <> returned_by_user_id");

        builder.HasRestrictedReference<DutyIssueLine, DutyIndent>(e => e.IndentId, "indent_id");
        builder.HasRestrictedReference<DutyIssueLine, DutyIndentLine>(e => e.IndentLineId, "indent_line_id");
        builder.HasRestrictedReference<DutyIssueLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<DutyIssueLine, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<DutyIssueLine, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<DutyIssueLine, Lot>(e => e.LotId, "lot_id");
        builder.HasRestrictedReference<DutyIssueLine, TransactionDocument>(e => e.IssueDocumentId, "issue_document_id");
        builder.HasRestrictedReference<DutyIssueLine, DocumentLine>(e => e.IssueDocumentLineId, "issue_document_line_id");
        builder.HasRestrictedReference<DutyIssueLine, User>(e => e.PreparedByUserId, "prepared_by_user_id");
        builder.HasRestrictedReference<DutyIssueLine, User>(e => e.VerifiedByUserId, "verified_by_user_id");
        builder.HasRestrictedReference<DutyIssueLine, Person>(e => e.AcknowledgedPersonId, "acknowledged_person_id");
        builder.HasRestrictedReference<DutyIssueLine, User>(e => e.AcknowledgementRecordedByUserId, "acknowledgement_recorded_by_user_id");
        builder.HasRestrictedReference<DutyIssueLine, TransactionDocument>(e => e.ReturnDocumentId, "return_document_id");
        builder.HasRestrictedReference<DutyIssueLine, DocumentLine>(e => e.ReturnDocumentLineId, "return_document_line_id");
        builder.HasRestrictedReference<DutyIssueLine, SerializedItem>(e => e.ReturnSerializedItemId, "return_serialized_item_id");
        builder.HasRestrictedReference<DutyIssueLine, User>(e => e.ReturnedByUserId, "returned_by_user_id");
        builder.HasRestrictedReference<DutyIssueLine, User>(e => e.ReturnVerifiedByUserId, "return_verified_by_user_id");
        builder.HasRestrictedReference<DutyIssueLine, Defect>(e => e.DefectId, "defect_id");
        builder.HasRestrictedReference<DutyIssueLine, User>(e => e.MismatchByUserId, "mismatch_by_user_id");
        builder.HasRestrictedReference<DutyIssueLine, Discrepancy>(e => e.DiscrepancyId, "discrepancy_id");
        builder.HasRestrictedReference<DutyIssueLine, DutyDayClose>(e => e.DayCloseId, "day_close_id");

        builder.HasIndex(e => e.IndentId).HasDatabaseName("ix_dmd_duty_issue_line_indent_id");
        builder.HasIndex(e => e.IndentLineId).HasDatabaseName("ix_dmd_duty_issue_line_indent_line_id");
        builder.HasIndex(e => e.IssueDocumentId).HasDatabaseName("ix_dmd_duty_issue_line_issue_document_id");
        builder.HasIndex(e => new { e.StatusCode, e.PersonId }).HasDatabaseName("ix_dmd_duty_issue_line_status_code_person_id");
        builder.HasIndex(e => e.SerializedItemId).IsUnique()
            .HasFilter("serialized_item_id IS NOT NULL AND status_code IN ('PREPARED','VERIFIED','ISSUED','HANDED_OVER','RETURN_PREPARED')")
            .HasDatabaseName("ux_dmd_duty_issue_line_live_serial");
    }
}

/// <summary><c>dmd_duty_handover</c>: interim custody trail to the Company Havildar.</summary>
internal sealed class DutyHandoverConfiguration : IEntityTypeConfiguration<DutyHandover>
{
    public void Configure(EntityTypeBuilder<DutyHandover> builder)
    {
        builder.ToTable("dmd_duty_handover");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.IssueLineId).HasTextColumn("issue_line_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.FromPersonId).HasTextColumn("from_person_id");
        builder.Property(e => e.ToPersonId).HasTextColumn("to_person_id");
        builder.Property(e => e.HandoverAt).HasUtcTimestampColumn("handover_at");
        builder.Property(e => e.Reason).HasTextColumn("reason");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.RecordedAt).HasUtcTimestampColumn("recorded_at");
        builder.Property(e => e.VerifiedByUserId).HasTextColumn("verified_by_user_id");
        builder.Property(e => e.VerifiedAt).HasUtcTimestampColumn("verified_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("reason", "length(trim(reason)) > 0");
        builder.HasCheck("different_people", "from_person_id <> to_person_id");
        builder.HasCheck("maker_checker", "verified_by_user_id IS NULL OR verified_by_user_id <> recorded_by_user_id");

        builder.HasRestrictedReference<DutyHandover, DutyIssueLine>(e => e.IssueLineId, "issue_line_id");
        builder.HasRestrictedReference<DutyHandover, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<DutyHandover, Lot>(e => e.LotId, "lot_id");
        builder.HasRestrictedReference<DutyHandover, Person>(e => e.FromPersonId, "from_person_id");
        builder.HasRestrictedReference<DutyHandover, Person>(e => e.ToPersonId, "to_person_id");
        builder.HasRestrictedReference<DutyHandover, User>(e => e.RecordedByUserId, "recorded_by_user_id");
        builder.HasRestrictedReference<DutyHandover, User>(e => e.VerifiedByUserId, "verified_by_user_id");
        builder.HasIndex(e => e.IssueLineId).HasDatabaseName("ix_dmd_duty_handover_issue_line_id");
    }
}

/// <summary><c>dmd_duty_day_close</c>: one closed duty day of a unit.</summary>
internal sealed class DutyDayCloseConfiguration : IEntityTypeConfiguration<DutyDayClose>
{
    public void Configure(EntityTypeBuilder<DutyDayClose> builder)
    {
        builder.ToTable("dmd_duty_day_close");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.DutyDate).HasTextColumn("duty_date");
        builder.Property(e => e.ClosedByUserId).HasTextColumn("closed_by_user_id");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.TotalIssueLines).HasIntegerColumn("total_issue_lines");
        builder.Property(e => e.ReturnedLines).HasIntegerColumn("returned_lines");
        builder.Property(e => e.OutstandingLines).HasIntegerColumn("outstanding_lines");
        builder.Property(e => e.HandoverLines).HasIntegerColumn("handover_lines");
        builder.Property(e => e.DamagedLines).HasIntegerColumn("damaged_lines");
        builder.Property(e => e.ExceptionCount).HasIntegerColumn("exception_count");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DutyDayCloseStatuses.Closed).ValueGeneratedNever();
        builder.Property(e => e.Summary).HasTextColumn("summary");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", DutyDayCloseStatuses.All);
        builder.HasCheck("counts", "total_issue_lines >= 0 AND returned_lines >= 0 AND outstanding_lines >= 0 AND handover_lines >= 0 AND damaged_lines >= 0 AND exception_count >= 0");

        builder.HasRestrictedReference<DutyDayClose, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<DutyDayClose, User>(e => e.ClosedByUserId, "closed_by_user_id");
        builder.HasIndex(e => new { e.UnitId, e.DutyDate }).IsUnique().HasDatabaseName("ux_dmd_duty_day_close_unit_id_duty_date");
    }
}
