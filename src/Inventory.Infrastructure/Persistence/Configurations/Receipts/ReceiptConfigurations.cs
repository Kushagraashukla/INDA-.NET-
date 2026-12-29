using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Receipts;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Receipts;

/// <summary><c>rcp_expected_receipt</c> (Workflow 5).</summary>
internal sealed class ExpectedReceiptConfiguration : IEntityTypeConfiguration<ExpectedReceipt>
{
    public void Configure(EntityTypeBuilder<ExpectedReceipt> builder)
    {
        builder.ToTable("rcp_expected_receipt");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptNumber).HasTextColumn("receipt_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.ReceiptTypeCode).HasTextColumn("receipt_type_code");
        builder.Property(e => e.ExpectedOn).HasTextColumn("expected_on");
        builder.Property(e => e.ConsignorUnitId).HasTextColumn("consignor_unit_id");
        builder.Property(e => e.ConsignorName).HasTextColumn("consignor_name");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.AuthorityDate).HasTextColumn("authority_date");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(ReceiptStatuses.Expected).ValueGeneratedNever();
        builder.Property(e => e.BoardSettingId).HasTextColumn("board_setting_id");
        builder.Property(e => e.CertifiedByUserId).HasTextColumn("certified_by_user_id");
        builder.Property(e => e.CertifiedAt).HasUtcTimestampColumn("certified_at");
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.CancelReason).HasTextColumn("cancel_reason");
        builder.Property(e => e.AcceptedByUserId).HasTextColumn("accepted_by_user_id");
        builder.Property(e => e.AcceptedAt).HasUtcTimestampColumn("accepted_at");
        builder.Property(e => e.CustodyByUserId).HasTextColumn("custody_by_user_id");
        builder.Property(e => e.CustodyPersonId).HasTextColumn("custody_person_id");
        builder.Property(e => e.CustodyAt).HasUtcTimestampColumn("custody_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.UpdatedAt).HasUtcTimestampColumn("updated_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("receipt_type_code", ReceiptTypes.All);
        builder.HasCodeCheck("status_code", ReceiptStatuses.All);
        builder.HasCheck("authority_reference", "length(trim(authority_reference)) > 0");
        builder.HasCheck("consignor", "consignor_unit_id IS NOT NULL OR (consignor_name IS NOT NULL AND length(trim(consignor_name)) > 0)");
        builder.HasCheck("certified", "status_code IN ('EXPECTED','CANCELLED') OR (certified_at IS NOT NULL AND certified_by_user_id IS NOT NULL)");

        builder.HasRestrictedReference<ExpectedReceipt, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<ExpectedReceipt, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<ExpectedReceipt, Unit>(e => e.ConsignorUnitId, "consignor_unit_id");
        builder.HasRestrictedReference<ExpectedReceipt, BoardSetting>(e => e.BoardSettingId, "board_setting_id");
        builder.HasRestrictedReference<ExpectedReceipt, User>(e => e.CertifiedByUserId, "certified_by_user_id");
        builder.HasRestrictedReference<ExpectedReceipt, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasRestrictedReference<ExpectedReceipt, User>(e => e.CreatedByUserId, "created_by_user_id");

        builder.HasIndex(e => e.ReceiptNumber).IsUnique().HasDatabaseName("ux_rcp_expected_receipt_receipt_number");
        builder.HasIndex(e => e.DocumentId).IsUnique().HasFilter("document_id IS NOT NULL").HasDatabaseName("ux_rcp_expected_receipt_document_id");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_rcp_expected_receipt_unit_id_status_code");
    }
}

/// <summary><c>rcp_expected_receipt_line</c>.</summary>
internal sealed class ExpectedReceiptLineConfiguration : IEntityTypeConfiguration<ExpectedReceiptLine>
{
    public void Configure(EntityTypeBuilder<ExpectedReceiptLine> builder)
    {
        builder.ToTable("rcp_expected_receipt_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptId).HasTextColumn("receipt_id");
        builder.Property(e => e.LineNo).HasIntegerColumn("line_no");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.ExpectedQuantity).HasIntegerColumn("expected_quantity");
        builder.Property(e => e.ExpectedSerials).HasTextColumn("expected_serials");
        builder.Property(e => e.DocumentReference).HasTextColumn("document_reference");

        builder.HasCheck("line_no", "line_no > 0");
        builder.HasCheck("expected_quantity", "expected_quantity > 0");
        builder.HasRestrictedReference<ExpectedReceiptLine, ExpectedReceipt>(e => e.ReceiptId, "receipt_id");
        builder.HasRestrictedReference<ExpectedReceiptLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasIndex(e => new { e.ReceiptId, e.LineNo }).IsUnique().HasDatabaseName("ux_rcp_expected_receipt_line_receipt_id_line_no");
    }
}

/// <summary><c>rcp_board_setting</c>: the Receiving Board as ordered by the CO; history is kept.</summary>
internal sealed class BoardSettingConfiguration : IEntityTypeConfiguration<BoardSetting>
{
    public void Configure(EntityTypeBuilder<BoardSetting> builder)
    {
        builder.ToTable("rcp_board_setting");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.OrderReference).HasTextColumn("order_reference");
        builder.Property(e => e.EffectiveFrom).HasTextColumn("effective_from");
        builder.Property(e => e.EffectiveTo).HasTextColumn("effective_to");
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("order_reference", "length(trim(order_reference)) > 0");
        builder.HasCheck("period", "effective_to IS NULL OR effective_to >= effective_from");
        builder.HasRestrictedReference<BoardSetting, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<BoardSetting, User>(e => e.CreatedByUserId, "created_by_user_id");
        builder.HasIndex(e => new { e.UnitId, e.EffectiveFrom }).HasDatabaseName("ix_rcp_board_setting_unit_id_effective_from");
    }
}

/// <summary><c>rcp_board_setting_member</c>.</summary>
internal sealed class BoardSettingMemberConfiguration : IEntityTypeConfiguration<BoardSettingMember>
{
    public void Configure(EntityTypeBuilder<BoardSettingMember> builder)
    {
        builder.ToTable("rcp_board_setting_member");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.SettingId).HasTextColumn("setting_id");
        builder.Property(e => e.RoleLabel).HasTextColumn("role_label");
        builder.Property(e => e.AppointmentId).HasTextColumn("appointment_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.HasBooleanColumn(e => e.IsMandatory, "is_mandatory", defaultValue: true);

        builder.HasCheck("role_label", "length(trim(role_label)) > 0");
        builder.HasCheck("who", "appointment_id IS NOT NULL OR person_id IS NOT NULL");
        builder.HasRestrictedReference<BoardSettingMember, BoardSetting>(e => e.SettingId, "setting_id");
        builder.HasRestrictedReference<BoardSettingMember, Appointment>(e => e.AppointmentId, "appointment_id");
        builder.HasRestrictedReference<BoardSettingMember, Person>(e => e.PersonId, "person_id");
        builder.HasIndex(e => e.SettingId).HasDatabaseName("ix_rcp_board_setting_member_setting_id");
    }
}

/// <summary><c>rcp_receipt_board_member</c>: the receipt's own copy of the board and each member's participation.</summary>
internal sealed class ReceiptBoardMemberConfiguration : IEntityTypeConfiguration<ReceiptBoardMember>
{
    public void Configure(EntityTypeBuilder<ReceiptBoardMember> builder)
    {
        builder.ToTable("rcp_receipt_board_member");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptId).HasTextColumn("receipt_id");
        builder.Property(e => e.RoleLabel).HasTextColumn("role_label");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.HasBooleanColumn(e => e.IsMandatory, "is_mandatory", defaultValue: true);
        builder.Property(e => e.ParticipatedByUserId).HasTextColumn("participated_by_user_id");
        builder.Property(e => e.ParticipatedAt).HasUtcTimestampColumn("participated_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCheck("participated", "(participated_at IS NULL) = (participated_by_user_id IS NULL)");
        builder.HasRestrictedReference<ReceiptBoardMember, ExpectedReceipt>(e => e.ReceiptId, "receipt_id");
        builder.HasRestrictedReference<ReceiptBoardMember, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<ReceiptBoardMember, User>(e => e.ParticipatedByUserId, "participated_by_user_id");
        builder.HasIndex(e => new { e.ReceiptId, e.PersonId, e.RoleLabel }).IsUnique().HasDatabaseName("ux_rcp_receipt_board_member_receipt_id_person_id_role_label");
    }
}

/// <summary><c>rcp_receipt_check</c>.</summary>
internal sealed class ReceiptCheckConfiguration : IEntityTypeConfiguration<ReceiptCheck>
{
    public void Configure(EntityTypeBuilder<ReceiptCheck> builder)
    {
        builder.ToTable("rcp_receipt_check");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptId).HasTextColumn("receipt_id");
        builder.Property(e => e.CheckCode).HasTextColumn("check_code");
        builder.Property(e => e.ResultCode).HasTextColumn("result_code");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.CheckedByUserId).HasTextColumn("checked_by_user_id");
        builder.Property(e => e.CheckedAt).HasUtcTimestampColumn("checked_at");

        builder.HasCodeCheck("check_code", ReceiptCheckCodes.All);
        builder.HasCodeCheck("result_code", ReceiptCheckResults.All);
        builder.HasRestrictedReference<ReceiptCheck, ExpectedReceipt>(e => e.ReceiptId, "receipt_id");
        builder.HasRestrictedReference<ReceiptCheck, User>(e => e.CheckedByUserId, "checked_by_user_id");
        builder.HasIndex(e => new { e.ReceiptId, e.CheckCode }).IsUnique().HasDatabaseName("ux_rcp_receipt_check_receipt_id_check_code");
    }
}

/// <summary><c>rcp_receipt_discrepancy</c>: discrepancies raised when a receipt was accepted (one discrepancy belongs to one receipt).</summary>
internal sealed class ReceiptDiscrepancyConfiguration : IEntityTypeConfiguration<ReceiptDiscrepancy>
{
    public void Configure(EntityTypeBuilder<ReceiptDiscrepancy> builder)
    {
        builder.ToTable("rcp_receipt_discrepancy");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptId).HasTextColumn("receipt_id");
        builder.Property(e => e.DiscrepancyId).HasTextColumn("discrepancy_id");

        builder.HasRestrictedReference<ReceiptDiscrepancy, ExpectedReceipt>(e => e.ReceiptId, "receipt_id");
        builder.HasRestrictedReference<ReceiptDiscrepancy, Discrepancy>(e => e.DiscrepancyId, "discrepancy_id");
        builder.HasIndex(e => e.DiscrepancyId).IsUnique().HasDatabaseName("ux_rcp_receipt_discrepancy_discrepancy_id");
        builder.HasIndex(e => e.ReceiptId).HasDatabaseName("ix_rcp_receipt_discrepancy_receipt_id");
    }
}

/// <summary><c>rcp_check_definition</c>: a unit's configured board checks.</summary>
internal sealed class CheckDefinitionConfiguration : IEntityTypeConfiguration<CheckDefinition>
{
    public void Configure(EntityTypeBuilder<CheckDefinition> builder)
    {
        builder.ToTable("rcp_check_definition");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.CheckCode).HasTextColumn("check_code");
        builder.Property(e => e.Title).HasTextColumn("title");
        builder.Property(e => e.Description).HasTextColumn("description");
        builder.HasBooleanColumn(e => e.IsMandatory, "is_mandatory", defaultValue: true);
        builder.Property(e => e.SortOrder).HasIntegerColumn("sort_order");
        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("title", "length(trim(title)) > 0");
        builder.HasRestrictedReference<CheckDefinition, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<CheckDefinition, User>(e => e.CreatedByUserId, "created_by_user_id");
        builder.HasIndex(e => new { e.UnitId, e.CheckCode }).IsUnique().HasDatabaseName("ux_rcp_check_definition_unit_id_check_code");
    }
}

/// <summary><c>rcp_receipt_check_def</c>: the checks one receipt's board must record (copied from the unit's definitions when the receipt is registered).</summary>
internal sealed class ReceiptCheckDefConfiguration : IEntityTypeConfiguration<ReceiptCheckDef>
{
    public void Configure(EntityTypeBuilder<ReceiptCheckDef> builder)
    {
        builder.ToTable("rcp_receipt_check_def");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptId).HasTextColumn("receipt_id");
        builder.Property(e => e.DefinitionId).HasTextColumn("definition_id");
        builder.Property(e => e.CheckCode).HasTextColumn("check_code");
        builder.Property(e => e.Title).HasTextColumn("title");
        builder.Property(e => e.Description).HasTextColumn("description");
        builder.HasBooleanColumn(e => e.IsMandatory, "is_mandatory", defaultValue: true);
        builder.Property(e => e.SortOrder).HasIntegerColumn("sort_order");

        builder.HasRestrictedReference<ReceiptCheckDef, ExpectedReceipt>(e => e.ReceiptId, "receipt_id");
        builder.HasRestrictedReference<ReceiptCheckDef, CheckDefinition>(e => e.DefinitionId, "definition_id");
        builder.HasIndex(e => new { e.ReceiptId, e.CheckCode }).IsUnique().HasDatabaseName("ux_rcp_receipt_check_def_receipt_id_check_code");
    }
}

/// <summary><c>rcp_check_decision</c>: one board member's own decision on one check.</summary>
internal sealed class CheckDecisionConfiguration : IEntityTypeConfiguration<CheckDecision>
{
    public void Configure(EntityTypeBuilder<CheckDecision> builder)
    {
        builder.ToTable("rcp_check_decision");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptId).HasTextColumn("receipt_id");
        builder.Property(e => e.ReceiptCheckDefId).HasTextColumn("receipt_check_def_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.ResultCode).HasTextColumn("result_code");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.DecidedByUserId).HasTextColumn("decided_by_user_id");
        builder.Property(e => e.DecidedAt).HasUtcTimestampColumn("decided_at");
        builder.Property(e => e.VersionNo).HasIntegerColumn("version_no");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("result_code", ReceiptCheckResults.All);
        builder.HasCheck("version_no", "version_no > 0");
        builder.HasRestrictedReference<CheckDecision, ExpectedReceipt>(e => e.ReceiptId, "receipt_id");
        builder.HasRestrictedReference<CheckDecision, ReceiptCheckDef>(e => e.ReceiptCheckDefId, "receipt_check_def_id");
        builder.HasRestrictedReference<CheckDecision, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<CheckDecision, User>(e => e.DecidedByUserId, "decided_by_user_id");
        builder.HasIndex(e => new { e.ReceiptCheckDefId, e.PersonId }).IsUnique().HasDatabaseName("ux_rcp_check_decision_receipt_check_def_id_person_id");
        builder.HasIndex(e => e.ReceiptId).HasDatabaseName("ix_rcp_check_decision_receipt_id");
    }
}

/// <summary><c>rcp_check_decision_history</c>: every version of every decision (insert-only).</summary>
internal sealed class CheckDecisionHistoryConfiguration : IEntityTypeConfiguration<CheckDecisionHistory>
{
    public void Configure(EntityTypeBuilder<CheckDecisionHistory> builder)
    {
        builder.ToTable("rcp_check_decision_history");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DecisionId).HasTextColumn("decision_id");
        builder.Property(e => e.VersionNo).HasIntegerColumn("version_no");
        builder.Property(e => e.ResultCode).HasTextColumn("result_code");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.DecidedByUserId).HasTextColumn("decided_by_user_id");
        builder.Property(e => e.DecidedAt).HasUtcTimestampColumn("decided_at");
        builder.Property(e => e.ChangeKind).HasTextColumn("change_kind");

        builder.HasCodeCheck("result_code", ReceiptCheckResults.All);
        builder.HasCodeCheck("change_kind", [DecisionChangeKinds.Recorded, DecisionChangeKinds.Edited]);
        builder.HasRestrictedReference<CheckDecisionHistory, CheckDecision>(e => e.DecisionId, "decision_id");
        builder.HasRestrictedReference<CheckDecisionHistory, User>(e => e.DecidedByUserId, "decided_by_user_id");
        builder.HasIndex(e => new { e.DecisionId, e.VersionNo }).IsUnique().HasDatabaseName("ux_rcp_check_decision_history_decision_id_version_no");
    }
}

/// <summary><c>rcp_expected_line_serial</c>: one expected serial number per row.</summary>
internal sealed class ExpectedLineSerialConfiguration : IEntityTypeConfiguration<ExpectedLineSerial>
{
    public void Configure(EntityTypeBuilder<ExpectedLineSerial> builder)
    {
        builder.ToTable("rcp_expected_line_serial");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.LineId).HasTextColumn("line_id");
        builder.Property(e => e.Position).HasIntegerColumn("position");
        builder.Property(e => e.SerialNumber).HasTextColumn("serial_number").UseCollation(SchemaConventions.CaseInsensitiveCollation);

        builder.HasCheck("position", "position > 0");
        builder.HasCheck("serial_number", "length(trim(serial_number)) > 0");
        builder.HasRestrictedReference<ExpectedLineSerial, ExpectedReceiptLine>(e => e.LineId, "line_id");
        builder.HasIndex(e => new { e.LineId, e.Position }).IsUnique().HasDatabaseName("ux_rcp_expected_line_serial_line_id_position");
        builder.HasIndex(e => new { e.LineId, e.SerialNumber }).IsUnique().HasDatabaseName("ux_rcp_expected_line_serial_line_id_serial_number");
    }
}

/// <summary><c>rcp_receipt_attachment</c>: supporting documents stored as BLOBs in the database (so backups carry them).</summary>
internal sealed class ReceiptAttachmentConfiguration : IEntityTypeConfiguration<ReceiptAttachment>
{
    public void Configure(EntityTypeBuilder<ReceiptAttachment> builder)
    {
        builder.ToTable("rcp_receipt_attachment");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReceiptId).HasTextColumn("receipt_id");
        builder.Property(e => e.FileName).HasTextColumn("file_name");
        builder.Property(e => e.ContentType).HasTextColumn("content_type");
        builder.Property(e => e.SizeBytes).HasColumnName("size_bytes").HasColumnType("INTEGER");
        builder.Property(e => e.Sha256).HasTextColumn("sha256");
        builder.Property(e => e.Content).HasColumnName("content").HasColumnType("BLOB");
        builder.Property(e => e.UploadedByUserId).HasTextColumn("uploaded_by_user_id");
        builder.Property(e => e.UploadedAt).HasUtcTimestampColumn("uploaded_at");
        builder.Property(e => e.RemovedByUserId).HasTextColumn("removed_by_user_id");
        builder.Property(e => e.RemovedAt).HasUtcTimestampColumn("removed_at");
        builder.Property(e => e.RemoveReason).HasTextColumn("remove_reason");

        builder.HasCheck("size", "size_bytes > 0 AND size_bytes <= 10485760");
        builder.HasCheck("removed", "(removed_at IS NULL) = (removed_by_user_id IS NULL)");
        builder.HasRestrictedReference<ReceiptAttachment, ExpectedReceipt>(e => e.ReceiptId, "receipt_id");
        builder.HasRestrictedReference<ReceiptAttachment, User>(e => e.UploadedByUserId, "uploaded_by_user_id");
        builder.HasRestrictedReference<ReceiptAttachment, User>(e => e.RemovedByUserId, "removed_by_user_id");
        builder.HasIndex(e => e.ReceiptId).HasDatabaseName("ix_rcp_receipt_attachment_receipt_id");
    }
}

/// <summary><c>rcp_weapon_registration</c>: existing weapons registered by the Kote NCO and verified by the Kote JCO.</summary>
internal sealed class WeaponRegistrationConfiguration : IEntityTypeConfiguration<WeaponRegistration>
{
    public void Configure(EntityTypeBuilder<WeaponRegistration> builder)
    {
        builder.ToTable("rcp_weapon_registration");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RegistrationNumber).HasTextColumn("registration_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.OwnerUnitId).HasTextColumn("owner_unit_id");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.VoucherReference).HasTextColumn("voucher_reference");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(WeaponRegistrationStatuses.PendingVerification).ValueGeneratedNever();
        builder.Property(e => e.Revision).HasColumnName("revision");
        builder.Property(e => e.SubmissionKey).HasTextColumn("submission_key");
        builder.Property(e => e.SubmittedByUserId).HasTextColumn("submitted_by_user_id");
        builder.Property(e => e.SubmittedByName).HasTextColumn("submitted_by_name");
        builder.Property(e => e.SubmittedByRole).HasTextColumn("submitted_by_role");
        builder.Property(e => e.SubmittedAt).HasUtcTimestampColumn("submitted_at");
        builder.Property(e => e.DecisionByUserId).HasTextColumn("decision_by_user_id");
        builder.Property(e => e.DecisionAt).HasUtcTimestampColumn("decision_at");
        builder.Property(e => e.DecisionRemarks).HasTextColumn("decision_remarks");
        builder.Property(e => e.DocumentGeneratedByUserId).HasTextColumn("document_generated_by_user_id");
        builder.Property(e => e.DocumentGeneratedAt).HasUtcTimestampColumn("document_generated_at");
        builder.Property(e => e.SignedConfirmedByUserId).HasTextColumn("signed_confirmed_by_user_id");
        builder.Property(e => e.SignedConfirmedAt).HasUtcTimestampColumn("signed_confirmed_at");
        builder.Property(e => e.SignedNote).HasTextColumn("signed_note");
        builder.Property(e => e.PostedAt).HasUtcTimestampColumn("posted_at");
        builder.Property(e => e.PostedDocumentId).HasTextColumn("posted_document_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.UpdatedAt).HasUtcTimestampColumn("updated_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", WeaponRegistrationStatuses.All);
        builder.HasCheck("authority_reference", "length(trim(authority_reference)) > 0");
        builder.HasCheck("posted", "status_code <> 'POSTED' OR (posted_at IS NOT NULL AND posted_document_id IS NOT NULL AND signed_confirmed_at IS NOT NULL)");

        builder.HasRestrictedReference<WeaponRegistration, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<WeaponRegistration, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<WeaponRegistration, Unit>(e => e.OwnerUnitId, "owner_unit_id");
        builder.HasRestrictedReference<WeaponRegistration, User>(e => e.SubmittedByUserId, "submitted_by_user_id");
        builder.HasRestrictedReference<WeaponRegistration, User>(e => e.DecisionByUserId, "decision_by_user_id");
        builder.HasRestrictedReference<WeaponRegistration, User>(e => e.DocumentGeneratedByUserId, "document_generated_by_user_id");
        builder.HasRestrictedReference<WeaponRegistration, User>(e => e.SignedConfirmedByUserId, "signed_confirmed_by_user_id");
        builder.HasRestrictedReference<WeaponRegistration, TransactionDocument>(e => e.PostedDocumentId, "posted_document_id");

        builder.HasIndex(e => e.RegistrationNumber).IsUnique().HasDatabaseName("ux_rcp_weapon_registration_number");
        builder.HasIndex(e => new { e.SubmittedByUserId, e.SubmissionKey }).IsUnique().HasFilter("submission_key IS NOT NULL").HasDatabaseName("ux_rcp_weapon_registration_submission_key");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_rcp_weapon_registration_unit_status");
    }
}

/// <summary><c>rcp_weapon_registration_line</c>.</summary>
internal sealed class WeaponRegistrationLineConfiguration : IEntityTypeConfiguration<WeaponRegistrationLine>
{
    public void Configure(EntityTypeBuilder<WeaponRegistrationLine> builder)
    {
        builder.ToTable("rcp_weapon_registration_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RegistrationId).HasTextColumn("registration_id");
        builder.Property(e => e.LineNo).HasColumnName("line_no");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerialNumber).HasTextColumn("serial_number");
        builder.Property(e => e.ConditionCode).HasTextColumn("condition_code");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");

        builder.HasCodeCheck("condition_code", ["SERVICEABLE", "UNSERVICEABLE"]);
        builder.HasCheck("serial_number", "length(trim(serial_number)) > 0");

        builder.HasRestrictedReference<WeaponRegistrationLine, WeaponRegistration>(e => e.RegistrationId, "registration_id");
        builder.HasRestrictedReference<WeaponRegistrationLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<WeaponRegistrationLine, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");

        builder.HasIndex(e => new { e.RegistrationId, e.LineNo }).IsUnique().HasDatabaseName("ux_rcp_weapon_registration_line_no");
        builder.HasIndex(e => new { e.ItemTypeId, e.SerialNumber }).HasDatabaseName("ix_rcp_weapon_registration_line_serial");
    }
}

/// <summary><c>rcp_weapon_registration_event</c>.</summary>
internal sealed class WeaponRegistrationEventConfiguration : IEntityTypeConfiguration<WeaponRegistrationEvent>
{
    public void Configure(EntityTypeBuilder<WeaponRegistrationEvent> builder)
    {
        builder.ToTable("rcp_weapon_registration_event");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RegistrationId).HasTextColumn("registration_id");
        builder.Property(e => e.EventCode).HasTextColumn("event_code");
        builder.Property(e => e.ActorUserId).HasTextColumn("actor_user_id");
        builder.Property(e => e.ActorName).HasTextColumn("actor_name");
        builder.Property(e => e.OccurredAt).HasUtcTimestampColumn("occurred_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCodeCheck("event_code", WeaponRegistrationEvents.All);

        builder.HasRestrictedReference<WeaponRegistrationEvent, WeaponRegistration>(e => e.RegistrationId, "registration_id");
        builder.HasRestrictedReference<WeaponRegistrationEvent, User>(e => e.ActorUserId, "actor_user_id");

        builder.HasIndex(e => new { e.RegistrationId, e.OccurredAt }).HasDatabaseName("ix_rcp_weapon_registration_event_registration");
    }
}
