using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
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
