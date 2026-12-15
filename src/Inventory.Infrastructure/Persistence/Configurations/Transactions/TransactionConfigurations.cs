using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Transactions;

/// <summary>T31 <c>trx_accounting_period</c>. Overlap is rejected by trigger (<see cref="SchemaSql"/>).</summary>
internal sealed class AccountingPeriodConfiguration : IEntityTypeConfiguration<AccountingPeriod>
{
    public void Configure(EntityTypeBuilder<AccountingPeriod> builder)
    {
        builder.ToTable("trx_accounting_period");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StartDate).HasTextColumn("start_date");
        builder.Property(e => e.EndDate).HasTextColumn("end_date");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(PeriodStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.ClosedByUserId).HasTextColumn("closed_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("end_date", "end_date >= start_date");
        builder.HasCodeCheck("status_code", PeriodStatuses.All);
        builder.HasCheck("closed", "status_code = 'OPEN' OR (closed_at IS NOT NULL AND closed_by_user_id IS NOT NULL)");

        builder.HasRestrictedReference<AccountingPeriod, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<AccountingPeriod, User>(e => e.ClosedByUserId, "closed_by_user_id");
        builder.HasIndex(e => new { e.UnitId, e.StartDate }).IsUnique().HasDatabaseName("ux_trx_accounting_period_unit_id_start_date");
    }
}

/// <summary>T32 <c>trx_document_series</c>.</summary>
internal sealed class DocumentSeriesConfiguration : IEntityTypeConfiguration<DocumentSeries>
{
    public void Configure(EntityTypeBuilder<DocumentSeries> builder)
    {
        builder.ToTable("trx_document_series");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.DocumentKindCode).HasTextColumn("document_kind_code");
        builder.Property(e => e.CalendarYear).HasIntegerColumn("calendar_year");
        builder.Property(e => e.Prefix).HasTextColumn("prefix");
        builder.Property(e => e.LastNumber).HasIntegerColumn("last_number").HasDefaultValue(0L).ValueGeneratedNever();
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("document_kind_code", DocumentKinds.All);
        builder.HasCheck("calendar_year", "calendar_year BETWEEN 2000 AND 2999");
        builder.HasCheck("last_number", "last_number >= 0");

        builder.HasRestrictedReference<DocumentSeries, Unit>(e => e.UnitId, "unit_id");
        builder.HasIndex(e => new { e.UnitId, e.DocumentKindCode, e.CalendarYear }).IsUnique()
            .HasDatabaseName("ux_trx_document_series_unit_id_document_kind_code_calendar_year");
    }
}

/// <summary>T33 <c>trx_document</c>. Frozen after POSTED/CANCELLED and never deleted (triggers).</summary>
internal sealed class TransactionDocumentConfiguration : IEntityTypeConfiguration<TransactionDocument>
{
    public void Configure(EntityTypeBuilder<TransactionDocument> builder)
    {
        builder.ToTable("trx_document");
        builder.Ignore(e => e.IsEditable);
        builder.Ignore(e => e.IsDispatch);
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DocumentKindCode).HasTextColumn("document_kind_code");
        builder.Property(e => e.DocumentNumber).HasTextColumn("document_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DocumentStatuses.Draft).ValueGeneratedNever();
        builder.Property(e => e.EffectiveAt).HasUtcTimestampColumn("effective_at");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.MakerUserId).HasTextColumn("maker_user_id");
        builder.Property(e => e.SubmittedAt).HasUtcTimestampColumn("submitted_at");
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.PostedAt).HasUtcTimestampColumn("posted_at");
        builder.Property(e => e.PostedByUserId).HasTextColumn("posted_by_user_id");
        builder.Property(e => e.AccountingPeriodId).HasTextColumn("accounting_period_id");
        builder.Property(e => e.FromStoreId).HasTextColumn("from_store_id");
        builder.Property(e => e.ToStoreId).HasTextColumn("to_store_id");
        builder.Property(e => e.OwnerUnitId).HasTextColumn("owner_unit_id");
        builder.Property(e => e.PresenceCode).HasTextColumn("presence_code");
        builder.Property(e => e.ToCustodianAppointmentId).HasTextColumn("to_custodian_appointment_id");
        builder.Property(e => e.ToCustodianPersonId).HasTextColumn("to_custodian_person_id");
        builder.Property(e => e.ReversesDocumentId).HasTextColumn("reverses_document_id");
        builder.Property(e => e.CorrectsDocumentId).HasTextColumn("corrects_document_id");
        builder.Property(e => e.SourceReference).HasTextColumn("source_reference");
        builder.Property(e => e.ResponsiblePersonId).HasTextColumn("responsible_person_id");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.Purpose).HasTextColumn("purpose");
        builder.Property(e => e.DispatchDocumentId).HasTextColumn("dispatch_document_id");
        builder.Property(e => e.AcknowledgedByUserId).HasTextColumn("acknowledged_by_user_id");
        builder.Property(e => e.AcknowledgedAt).HasUtcTimestampColumn("acknowledged_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("document_kind_code", DocumentKinds.All);
        builder.HasCodeCheck("status_code", DocumentStatuses.All);
        builder.HasCheck("to_store_id", "from_store_id IS NULL OR to_store_id IS NULL OR from_store_id <> to_store_id");
        builder.HasCheck("presence_code", "presence_code IS NULL OR presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE','IN_TRANSIT')");
        builder.HasCheck("dispatch", "dispatch_document_id IS NULL OR document_kind_code = 'RECEIPT'");
        builder.HasCheck("in_transit", "presence_code IS NOT 'IN_TRANSIT' OR document_kind_code = 'TRANSFER'");
        builder.HasCheck("acknowledged", "(acknowledged_by_user_id IS NULL) = (acknowledged_at IS NULL) AND (acknowledged_at IS NULL OR dispatch_document_id IS NOT NULL)");
        builder.HasCheck("dispatch_acknowledged", "dispatch_document_id IS NULL OR status_code NOT IN ('SUBMITTED','APPROVED','POSTED') OR acknowledged_at IS NOT NULL");
        builder.HasCheck("to_custodian", "to_custodian_appointment_id IS NULL OR to_custodian_person_id IS NULL");
        builder.HasCheck("reversal", "(document_kind_code = 'REVERSAL') = (reverses_document_id IS NOT NULL)");
        builder.HasCheck("correction", "corrects_document_id IS NULL OR document_kind_code NOT IN ('REVERSAL','IDENTIFIER_CORRECTION')");
        builder.HasCheck("submitted", "status_code NOT IN ('SUBMITTED','APPROVED','REJECTED','POSTED') OR submitted_at IS NOT NULL");
        builder.HasCheck("posted", "status_code <> 'POSTED' OR (posted_at IS NOT NULL AND posted_by_user_id IS NOT NULL AND accounting_period_id IS NOT NULL)");
        builder.HasCheck("effective_at", "effective_at <= created_at");

        builder.HasRestrictedReference<TransactionDocument, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<TransactionDocument, User>(e => e.MakerUserId, "maker_user_id");
        builder.HasRestrictedReference<TransactionDocument, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");
        builder.HasRestrictedReference<TransactionDocument, User>(e => e.PostedByUserId, "posted_by_user_id");
        builder.HasRestrictedReference<TransactionDocument, AccountingPeriod>(e => e.AccountingPeriodId, "accounting_period_id");
        builder.HasRestrictedReference<TransactionDocument, Store>(e => e.FromStoreId, "from_store_id");
        builder.HasRestrictedReference<TransactionDocument, Store>(e => e.ToStoreId, "to_store_id");
        builder.HasRestrictedReference<TransactionDocument, Unit>(e => e.OwnerUnitId, "owner_unit_id");
        builder.HasRestrictedReference<TransactionDocument, Appointment>(e => e.ToCustodianAppointmentId, "to_custodian_appointment_id");
        builder.HasRestrictedReference<TransactionDocument, Person>(e => e.ToCustodianPersonId, "to_custodian_person_id");
        builder.HasRestrictedReference<TransactionDocument, TransactionDocument>(e => e.ReversesDocumentId, "reverses_document_id");
        builder.HasRestrictedReference<TransactionDocument, TransactionDocument>(e => e.CorrectsDocumentId, "corrects_document_id");
        builder.HasRestrictedReference<TransactionDocument, Person>(e => e.ResponsiblePersonId, "responsible_person_id");
        builder.HasRestrictedReference<TransactionDocument, TransactionDocument>(e => e.DispatchDocumentId, "dispatch_document_id");
        builder.HasRestrictedReference<TransactionDocument, User>(e => e.AcknowledgedByUserId, "acknowledged_by_user_id");

        builder.HasIndex(e => e.DocumentNumber).IsUnique().HasDatabaseName("ux_trx_document_document_number");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_trx_document_status_code");
        builder.HasIndex(e => new { e.UnitId, e.EffectiveAt }).HasDatabaseName("ix_trx_document_unit_id_effective_at");
        builder.HasIndex(e => new { e.DocumentKindCode, e.EffectiveAt }).HasDatabaseName("ix_trx_document_document_kind_code_effective_at");
        builder.HasIndex(e => e.CorrectsDocumentId).HasDatabaseName("ix_trx_document_corrects_document_id");
        builder.HasIndex(e => e.ReversesDocumentId).IsUnique().HasFilter("reverses_document_id IS NOT NULL")
            .HasDatabaseName("ux_trx_document_reverses_document_id");
        builder.HasIndex(e => e.ApprovalRequestId).HasDatabaseName("ix_trx_document_approval_request_id");

        // One live receipt per dispatch: a dispatch can be taken in only once (a cancelled draft frees it).
        builder.HasIndex(e => e.DispatchDocumentId).IsUnique().HasFilter("dispatch_document_id IS NOT NULL AND status_code <> 'CANCELLED'")
            .HasDatabaseName("ux_trx_document_dispatch_document_id");
    }
}

/// <summary>T34 <c>trx_document_line</c>. Editable only while the document is DRAFT (triggers).</summary>
internal sealed class DocumentLineConfiguration : IEntityTypeConfiguration<DocumentLine>
{
    public void Configure(EntityTypeBuilder<DocumentLine> builder)
    {
        builder.ToTable("trx_document_line");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.LineNo).HasIntegerColumn("line_no");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.Quantity).HasIntegerColumn("quantity");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.TeamId).HasTextColumn("team_id");
        builder.Property(e => e.RelatedLineId).HasTextColumn("related_line_id");
        builder.Property(e => e.QuantityReturned).HasIntegerColumn("quantity_returned");
        builder.Property(e => e.QuantityExpended).HasIntegerColumn("quantity_expended");
        builder.Property(e => e.CasesDeposited).HasIntegerColumn("cases_deposited");
        builder.Property(e => e.ReturnConditionValueId).HasTextColumn("return_condition_value_id");
        builder.Property(e => e.LineRemarks).HasTextColumn("line_remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("line_no", "line_no > 0");
        builder.HasCheck("quantity", "quantity > 0");
        builder.HasCheck("team_id", "person_id IS NULL OR team_id IS NULL");
        builder.HasCheck("quantity_returned", "quantity_returned IS NULL OR quantity_returned >= 0");
        builder.HasCheck("quantity_expended", "quantity_expended IS NULL OR quantity_expended >= 0");
        builder.HasCheck("cases_deposited", "cases_deposited IS NULL OR cases_deposited >= 0");
        builder.HasCheck("serialized_unit", "serialized_item_id IS NULL OR (quantity = 1 AND lot_id IS NULL)");
        builder.HasCheck("returned_total", "quantity_returned IS NULL OR quantity_returned + ifnull(quantity_expended,0) = quantity");

        builder.HasRestrictedReference<DocumentLine, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasRestrictedReference<DocumentLine, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<DocumentLine, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<DocumentLine, Lot>(e => e.LotId, "lot_id");
        builder.HasRestrictedReference<DocumentLine, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<DocumentLine, Team>(e => e.TeamId, "team_id");
        builder.HasRestrictedReference<DocumentLine, DocumentLine>(e => e.RelatedLineId, "related_line_id");
        builder.HasRestrictedReference<DocumentLine, LookupValue>(e => e.ReturnConditionValueId, "return_condition_value_id");

        builder.HasIndex(e => new { e.DocumentId, e.LineNo }).IsUnique().HasDatabaseName("ux_trx_document_line_document_id_line_no");
        builder.HasIndex(e => e.SerializedItemId).HasDatabaseName("ix_trx_document_line_serialized_item_id");
        builder.HasIndex(e => e.RelatedLineId).HasDatabaseName("ix_trx_document_line_related_line_id");
        builder.HasIndex(e => e.PersonId).HasDatabaseName("ix_trx_document_line_person_id");
        builder.HasIndex(e => e.LotId).HasDatabaseName("ix_trx_document_line_lot_id");
    }
}

/// <summary>T35 <c>trx_identifier_correction</c>. Its unique key is an expression index (<see cref="SchemaSql"/>).</summary>
internal sealed class IdentifierCorrectionConfiguration : IEntityTypeConfiguration<IdentifierCorrection>
{
    public void Configure(EntityTypeBuilder<IdentifierCorrection> builder)
    {
        builder.ToTable("trx_identifier_correction");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.IdentifierTypeValueId).HasTextColumn("identifier_type_value_id");
        builder.Property(e => e.OldValue).HasTextColumn("old_value");
        builder.Property(e => e.NewValue).HasTextColumn("new_value");

        builder.HasCheck("new_value", "old_value <> new_value");

        builder.HasRestrictedReference<IdentifierCorrection, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasRestrictedReference<IdentifierCorrection, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<IdentifierCorrection, LookupValue>(e => e.IdentifierTypeValueId, "identifier_type_value_id");
    }
}

/// <summary>T36 <c>trx_ledger_entry</c>: AUTOINCREMENT key; no UPDATE/DELETE (triggers).</summary>
internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("trx_ledger_entry");
        builder.Ignore(e => e.Facets);
        builder.HasKey(e => e.EntrySeq).HasName("pk_trx_ledger_entry");
        builder.Property(e => e.EntrySeq).HasIntegerColumn("entry_seq").ValueGeneratedOnAdd().UseAutoincrement();
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.DocumentLineId).HasTextColumn("document_line_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.OwnerUnitId).HasTextColumn("owner_unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.PresenceCode).HasTextColumn("presence_code");
        builder.Property(e => e.CustodianAppointmentId).HasTextColumn("custodian_appointment_id");
        builder.Property(e => e.CustodianPersonId).HasTextColumn("custodian_person_id");
        builder.Property(e => e.AssignedPersonId).HasTextColumn("assigned_person_id");
        builder.Property(e => e.AssignedTeamId).HasTextColumn("assigned_team_id");
        builder.Property(e => e.QuantityDelta).HasIntegerColumn("quantity_delta");
        builder.Property(e => e.EffectiveAt).HasUtcTimestampColumn("effective_at");
        builder.Property(e => e.PostedAt).HasUtcTimestampColumn("posted_at");

        builder.HasCodeCheck("presence_code", HoldingPresences.All);
        builder.HasCheck("quantity_delta", "quantity_delta <> 0");
        builder.HasCheck("single_custodian", "(custodian_appointment_id IS NULL) <> (custodian_person_id IS NULL)");
        builder.HasCheck("single_assignee", "assigned_person_id IS NULL OR assigned_team_id IS NULL");
        builder.HasCheck("serialized_unit", "serialized_item_id IS NULL OR (abs(quantity_delta) = 1 AND lot_id IS NULL)");

        builder.HasRestrictedReference<LedgerEntry, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasRestrictedReference<LedgerEntry, DocumentLine>(e => e.DocumentLineId, "document_line_id");
        builder.HasRestrictedReference<LedgerEntry, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<LedgerEntry, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<LedgerEntry, Lot>(e => e.LotId, "lot_id");
        builder.HasRestrictedReference<LedgerEntry, Unit>(e => e.OwnerUnitId, "owner_unit_id");
        builder.HasRestrictedReference<LedgerEntry, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<LedgerEntry, Appointment>(e => e.CustodianAppointmentId, "custodian_appointment_id");
        builder.HasRestrictedReference<LedgerEntry, Person>(e => e.CustodianPersonId, "custodian_person_id");
        builder.HasRestrictedReference<LedgerEntry, Person>(e => e.AssignedPersonId, "assigned_person_id");
        builder.HasRestrictedReference<LedgerEntry, Team>(e => e.AssignedTeamId, "assigned_team_id");

        builder.HasIndex(e => new { e.ItemTypeId, e.EffectiveAt }).HasDatabaseName("ix_trx_ledger_entry_item_type_id_effective_at");
        builder.HasIndex(e => new { e.SerializedItemId, e.EffectiveAt }).HasDatabaseName("ix_trx_ledger_entry_serialized_item_id_effective_at");
        builder.HasIndex(e => new { e.StoreId, e.EffectiveAt }).HasDatabaseName("ix_trx_ledger_entry_store_id_effective_at");
        builder.HasIndex(e => e.DocumentId).HasDatabaseName("ix_trx_ledger_entry_document_id");
        builder.HasIndex(e => e.LotId).HasDatabaseName("ix_trx_ledger_entry_lot_id");
    }
}

internal sealed class DocumentAcknowledgementConfiguration : IEntityTypeConfiguration<DocumentAcknowledgement>
{
    public void Configure(EntityTypeBuilder<DocumentAcknowledgement> builder)
    {
        builder.ToTable("trx_document_acknowledgement");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.AcknowledgedByUserId).HasTextColumn("acknowledged_by_user_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.AcknowledgedAt).HasUtcTimestampColumn("acknowledged_at");

        builder.HasRestrictedReference<DocumentAcknowledgement, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasRestrictedReference<DocumentAcknowledgement, User>(e => e.AcknowledgedByUserId, "acknowledged_by_user_id");
        builder.HasRestrictedReference<DocumentAcknowledgement, Person>(e => e.PersonId, "person_id");
        builder.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("ux_trx_document_acknowledgement_document_id");
    }
}

internal sealed class DocumentClosureConfiguration : IEntityTypeConfiguration<DocumentClosure>
{
    public void Configure(EntityTypeBuilder<DocumentClosure> builder)
    {
        builder.ToTable("trx_document_closure");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DocumentId).HasTextColumn("document_id");
        builder.Property(e => e.ReconciledAt).HasUtcTimestampColumn("reconciled_at");
        builder.Property(e => e.ReconciledByUserId).HasTextColumn("reconciled_by_user_id");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.ClosedByUserId).HasTextColumn("closed_by_user_id");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("closed", "(closed_at IS NULL) = (closed_by_user_id IS NULL)");
        builder.HasRestrictedReference<DocumentClosure, TransactionDocument>(e => e.DocumentId, "document_id");
        builder.HasRestrictedReference<DocumentClosure, User>(e => e.ReconciledByUserId, "reconciled_by_user_id");
        builder.HasRestrictedReference<DocumentClosure, User>(e => e.ClosedByUserId, "closed_by_user_id");
        builder.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("ux_trx_document_closure_document_id");
    }
}
