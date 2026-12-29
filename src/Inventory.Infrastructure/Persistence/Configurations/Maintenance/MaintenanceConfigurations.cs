using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Maintenance;

/// <summary>T42 <c>mnt_inspection_type</c>.</summary>
internal sealed class InspectionTypeConfiguration : IEntityTypeConfiguration<InspectionType>
{
    public void Configure(EntityTypeBuilder<InspectionType> builder)
    {
        builder.ToTable("mnt_inspection_type");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.TypeCode).HasTextColumn("type_code").UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.Property(e => e.Name).HasTextColumn("name");
        builder.Property(e => e.NameLocal).HasTextColumn("name_local");
        builder.Property(e => e.FrequencyMonths).HasIntegerColumn("frequency_months");
        builder.HasBooleanColumn(e => e.IsEventBased, "is_event_based", false);
        builder.HasBooleanColumn(e => e.IsActive, "is_active", true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("frequency_months", "frequency_months IS NULL OR frequency_months > 0");
        builder.HasCheck("event_based", "(is_event_based = 1) = (frequency_months IS NULL)");
        builder.HasIndex(e => e.TypeCode).IsUnique().HasDatabaseName("ux_mnt_inspection_type_type_code");
    }
}

/// <summary>T43 <c>mnt_checklist_template</c>. Only <c>ACTIVE→RETIRED</c> once out of DRAFT (trigger).</summary>
internal sealed class ChecklistTemplateConfiguration : IEntityTypeConfiguration<ChecklistTemplate>
{
    public void Configure(EntityTypeBuilder<ChecklistTemplate> builder)
    {
        builder.ToTable("mnt_checklist_template");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.TemplateCode).HasTextColumn("template_code").UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.Property(e => e.VersionNo).HasIntegerColumn("version_no").HasDefaultValue(1).ValueGeneratedNever();
        builder.Property(e => e.InspectionTypeId).HasTextColumn("inspection_type_id");
        builder.Property(e => e.ItemCategoryId).HasTextColumn("item_category_id");
        builder.Property(e => e.Name).HasTextColumn("name");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(TemplateStatuses.Draft).ValueGeneratedNever();
        builder.Property(e => e.EffectiveFrom).HasTextColumn("effective_from");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("version_no", "version_no > 0");
        builder.HasCodeCheck("status_code", TemplateStatuses.All);
        builder.HasCheck("effective_from", "status_code = 'DRAFT' OR effective_from IS NOT NULL");

        builder.HasRestrictedReference<ChecklistTemplate, InspectionType>(e => e.InspectionTypeId, "inspection_type_id");
        builder.HasRestrictedReference<ChecklistTemplate, ItemCategory>(e => e.ItemCategoryId, "item_category_id");
        builder.HasIndex(e => new { e.TemplateCode, e.VersionNo }).IsUnique().HasDatabaseName("ux_mnt_checklist_template_template_code_version_no");
        builder.HasIndex(e => new { e.InspectionTypeId, e.StatusCode }).HasDatabaseName("ix_mnt_checklist_template_inspection_type_id_status_code");
    }
}

/// <summary>T44 <c>mnt_checklist_item</c>. Editable only while the template is DRAFT (triggers).</summary>
internal sealed class ChecklistItemConfiguration : IEntityTypeConfiguration<ChecklistItem>
{
    public void Configure(EntityTypeBuilder<ChecklistItem> builder)
    {
        builder.ToTable("mnt_checklist_item");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.TemplateId).HasTextColumn("template_id");
        builder.Property(e => e.ItemNo).HasIntegerColumn("item_no");
        builder.Property(e => e.ParameterText).HasTextColumn("parameter_text");
        builder.Property(e => e.ParameterTextLocal).HasTextColumn("parameter_text_local");
        builder.Property(e => e.ResponseTypeCode).HasTextColumn("response_type_code")
            .HasDefaultValue(ChecklistResponseTypes.PassFail).ValueGeneratedNever();
        builder.HasBooleanColumn(e => e.IsMandatory, "is_mandatory", true);
        builder.Property(e => e.CategoryCode).HasTextColumn("category_code");

        builder.HasCheck("item_no", "item_no > 0");
        builder.HasCodeCheck("response_type_code", ChecklistResponseTypes.All);

        builder.HasRestrictedReference<ChecklistItem, ChecklistTemplate>(e => e.TemplateId, "template_id");
        builder.HasIndex(e => new { e.TemplateId, e.ItemNo }).IsUnique().HasDatabaseName("ux_mnt_checklist_item_template_id_item_no");
    }
}

/// <summary>T45 <c>mnt_schedule</c>. Event-based types are rejected by trigger.</summary>
internal sealed class InspectionScheduleConfiguration : IEntityTypeConfiguration<InspectionSchedule>
{
    public void Configure(EntityTypeBuilder<InspectionSchedule> builder)
    {
        builder.ToTable("mnt_schedule");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.InspectionTypeId).HasTextColumn("inspection_type_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.ItemCategoryId).HasTextColumn("item_category_id");
        builder.Property(e => e.NextDueDate).HasTextColumn("next_due_date");
        builder.HasBooleanColumn(e => e.IsActive, "is_active", true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<InspectionSchedule, InspectionType>(e => e.InspectionTypeId, "inspection_type_id");
        builder.HasRestrictedReference<InspectionSchedule, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<InspectionSchedule, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<InspectionSchedule, ItemCategory>(e => e.ItemCategoryId, "item_category_id");
        builder.HasIndex(e => new { e.IsActive, e.NextDueDate }).HasDatabaseName("ix_mnt_schedule_is_active_next_due_date");
    }
}

/// <summary>T46 <c>mnt_inspection</c>. Frozen once APPROVED or CANCELLED (trigger).</summary>
internal sealed class InspectionConfiguration : IEntityTypeConfiguration<Inspection>
{
    public void Configure(EntityTypeBuilder<Inspection> builder)
    {
        builder.ToTable("mnt_inspection");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.InspectionNumber).HasTextColumn("inspection_number");
        builder.Property(e => e.InspectionTypeId).HasTextColumn("inspection_type_id");
        builder.Property(e => e.TemplateId).HasTextColumn("template_id");
        builder.Property(e => e.ScheduleId).HasTextColumn("schedule_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.StoreId).HasTextColumn("store_id");
        builder.Property(e => e.InspectedAt).HasUtcTimestampColumn("inspected_at");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.InspectorPersonId).HasTextColumn("inspector_person_id");
        builder.Property(e => e.SupervisorPersonId).HasTextColumn("supervisor_person_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(InspectionStatuses.Draft).ValueGeneratedNever();
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.SourceReference).HasTextColumn("source_reference");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", InspectionStatuses.All);
        builder.HasCheck("inspected_at", "inspected_at <= created_at");

        builder.HasRestrictedReference<Inspection, InspectionType>(e => e.InspectionTypeId, "inspection_type_id");
        builder.HasRestrictedReference<Inspection, ChecklistTemplate>(e => e.TemplateId, "template_id");
        builder.HasRestrictedReference<Inspection, InspectionSchedule>(e => e.ScheduleId, "schedule_id");
        builder.HasRestrictedReference<Inspection, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Inspection, Store>(e => e.StoreId, "store_id");
        builder.HasRestrictedReference<Inspection, Person>(e => e.InspectorPersonId, "inspector_person_id");
        builder.HasRestrictedReference<Inspection, Person>(e => e.SupervisorPersonId, "supervisor_person_id");
        builder.HasRestrictedReference<Inspection, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");
        builder.HasRestrictedReference<Inspection, User>(e => e.RecordedByUserId, "recorded_by_user_id");

        builder.HasIndex(e => e.InspectionNumber).IsUnique().HasDatabaseName("ux_mnt_inspection_inspection_number");
        builder.HasIndex(e => new { e.UnitId, e.InspectedAt }).HasDatabaseName("ix_mnt_inspection_unit_id_inspected_at");
        builder.HasIndex(e => e.ScheduleId).HasDatabaseName("ix_mnt_inspection_schedule_id");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_mnt_inspection_status_code");
    }
}

/// <summary>T47 <c>mnt_inspection_item</c>. Editable only while the inspection is DRAFT (triggers).</summary>
internal sealed class InspectionItemConfiguration : IEntityTypeConfiguration<InspectionItem>
{
    public void Configure(EntityTypeBuilder<InspectionItem> builder)
    {
        builder.ToTable("mnt_inspection_item");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.InspectionId).HasTextColumn("inspection_id");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.LotId).HasTextColumn("lot_id");
        builder.Property(e => e.ResultCode).HasTextColumn("result_code");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCodeCheck("result_code", InspectionResults.All);
        builder.HasCheck("subject", "(serialized_item_id IS NULL) <> (lot_id IS NULL)");

        builder.HasRestrictedReference<InspectionItem, Inspection>(e => e.InspectionId, "inspection_id");
        builder.HasRestrictedReference<InspectionItem, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<InspectionItem, Lot>(e => e.LotId, "lot_id");

        builder.HasIndex(e => new { e.InspectionId, e.SerializedItemId }).IsUnique().HasFilter("serialized_item_id IS NOT NULL")
            .HasDatabaseName("ux_mnt_inspection_item_inspection_id_serialized_item_id");
        builder.HasIndex(e => new { e.InspectionId, e.LotId }).IsUnique().HasFilter("lot_id IS NOT NULL")
            .HasDatabaseName("ux_mnt_inspection_item_inspection_id_lot_id");
        builder.HasIndex(e => e.SerializedItemId).HasDatabaseName("ix_mnt_inspection_item_serialized_item_id");
    }
}

/// <summary>T48 <c>mnt_inspection_response</c>.</summary>
internal sealed class InspectionResponseConfiguration : IEntityTypeConfiguration<InspectionResponse>
{
    public void Configure(EntityTypeBuilder<InspectionResponse> builder)
    {
        builder.ToTable("mnt_inspection_response");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.InspectionItemId).HasTextColumn("inspection_item_id");
        builder.Property(e => e.ChecklistItemId).HasTextColumn("checklist_item_id");
        builder.Property(e => e.ResponseCode).HasTextColumn("response_code");
        builder.Property(e => e.ResponseText).HasTextColumn("response_text");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCheck("response_code", "response_code IS NULL OR response_code IN ('PASS','FAIL','NA')");
        builder.HasCheck("response", "response_code IS NOT NULL OR response_text IS NOT NULL");

        builder.HasRestrictedReference<InspectionResponse, InspectionItem>(e => e.InspectionItemId, "inspection_item_id");
        builder.HasRestrictedReference<InspectionResponse, ChecklistItem>(e => e.ChecklistItemId, "checklist_item_id");
        builder.HasIndex(e => new { e.InspectionItemId, e.ChecklistItemId }).IsUnique()
            .HasDatabaseName("ux_mnt_inspection_response_inspection_item_id_checklist_item_id");
    }
}

/// <summary>T49 <c>mnt_defect</c>.</summary>
internal sealed class DefectConfiguration : IEntityTypeConfiguration<Defect>
{
    public void Configure(EntityTypeBuilder<Defect> builder)
    {
        builder.ToTable("mnt_defect");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.DefectNumber).HasTextColumn("defect_number");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.DefectTypeValueId).HasTextColumn("defect_type_value_id");
        builder.Property(e => e.Description).HasTextColumn("description");
        builder.Property(e => e.DetectedAt).HasUtcTimestampColumn("detected_at");
        builder.Property(e => e.SourceCode).HasTextColumn("source_code");
        builder.Property(e => e.SourceDocumentLineId).HasTextColumn("source_document_line_id");
        builder.Property(e => e.SourceInspectionItemId).HasTextColumn("source_inspection_item_id");
        builder.Property(e => e.ReportedByPersonId).HasTextColumn("reported_by_person_id");
        builder.Property(e => e.CaseId).HasTextColumn("case_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(DefectStatuses.Open).ValueGeneratedNever();
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("source_code", DefectSources.All);
        builder.HasCodeCheck("status_code", DefectStatuses.All);
        builder.HasCheck("source_document_line_id", "(source_code = 'DUTY_RETURN') = (source_document_line_id IS NOT NULL)");
        builder.HasCheck("source_inspection_item_id", "(source_code = 'INSPECTION') = (source_inspection_item_id IS NOT NULL)");

        builder.HasRestrictedReference<Defect, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<Defect, LookupValue>(e => e.DefectTypeValueId, "defect_type_value_id");
        builder.HasRestrictedReference<Defect, DocumentLine>(e => e.SourceDocumentLineId, "source_document_line_id");
        builder.HasRestrictedReference<Defect, InspectionItem>(e => e.SourceInspectionItemId, "source_inspection_item_id");
        builder.HasRestrictedReference<Defect, Person>(e => e.ReportedByPersonId, "reported_by_person_id");
        builder.HasRestrictedReference<Defect, MaintenanceCase>(e => e.CaseId, "case_id");

        builder.HasIndex(e => e.DefectNumber).IsUnique().HasDatabaseName("ux_mnt_defect_defect_number");
        builder.HasIndex(e => e.SerializedItemId).HasDatabaseName("ix_mnt_defect_serialized_item_id");
        builder.HasIndex(e => e.CaseId).HasDatabaseName("ix_mnt_defect_case_id");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_mnt_defect_status_code");
    }
}

/// <summary>T50 <c>mnt_case</c>. One open case per item (partial unique index).</summary>
internal sealed class MaintenanceCaseConfiguration : IEntityTypeConfiguration<MaintenanceCase>
{
    public void Configure(EntityTypeBuilder<MaintenanceCase> builder)
    {
        builder.ToTable("mnt_case");
        builder.Ignore(e => e.IsOpen);
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.CaseNumber).HasTextColumn("case_number");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.OpenedAt).HasUtcTimestampColumn("opened_at");
        builder.Property(e => e.OpenedByUserId).HasTextColumn("opened_by_user_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(CaseStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.ReturnToServiceRequestId).HasTextColumn("return_to_service_request_id");
        builder.Property(e => e.OutcomeRemarks).HasTextColumn("outcome_remarks");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", CaseStatuses.All);
        builder.HasCheck("closed_at", "status_code NOT LIKE 'CLOSED%' OR closed_at IS NOT NULL");

        builder.HasRestrictedReference<MaintenanceCase, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<MaintenanceCase, User>(e => e.OpenedByUserId, "opened_by_user_id");
        builder.HasRestrictedReference<MaintenanceCase, ApprovalRequest>(e => e.ReturnToServiceRequestId, "return_to_service_request_id");

        builder.HasIndex(e => e.CaseNumber).IsUnique().HasDatabaseName("ux_mnt_case_case_number");
        builder.HasIndex(e => e.SerializedItemId).IsUnique()
            .HasFilter("status_code IN ('OPEN','IN_PROGRESS','AWAITING_APPROVAL')")
            .HasDatabaseName("ux_mnt_case_serialized_item_id_open");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_mnt_case_status_code");
    }
}

/// <summary><c>mnt_condemnation</c>: one live (awaiting or approved) proposal per item.</summary>
internal sealed class CondemnationConfiguration : IEntityTypeConfiguration<Condemnation>
{
    public void Configure(EntityTypeBuilder<Condemnation> builder)
    {
        builder.ToTable("mnt_condemnation");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.CondemnationNumber).HasTextColumn("condemnation_number");
        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.CaseId).HasTextColumn("case_id");
        builder.Property(e => e.Reason).HasTextColumn("reason");
        builder.Property(e => e.ProposedAt).HasUtcTimestampColumn("proposed_at");
        builder.Property(e => e.ProposedByUserId).HasTextColumn("proposed_by_user_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(CondemnationStatuses.AwaitingApproval).ValueGeneratedNever();
        builder.Property(e => e.ApprovalRequestId).HasTextColumn("approval_request_id");
        builder.Property(e => e.DecidedAt).HasUtcTimestampColumn("decided_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", CondemnationStatuses.All);
        builder.HasRestrictedReference<Condemnation, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<Condemnation, MaintenanceCase>(e => e.CaseId, "case_id");
        builder.HasRestrictedReference<Condemnation, User>(e => e.ProposedByUserId, "proposed_by_user_id");
        builder.HasRestrictedReference<Condemnation, ApprovalRequest>(e => e.ApprovalRequestId, "approval_request_id");

        builder.HasIndex(e => e.CondemnationNumber).IsUnique().HasDatabaseName("ux_mnt_condemnation_condemnation_number");
        builder.HasIndex(e => e.SerializedItemId).IsUnique().HasFilter("status_code IN ('AWAITING_APPROVAL','APPROVED')")
            .HasDatabaseName("ux_mnt_condemnation_serialized_item_id_live");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_mnt_condemnation_status_code");
    }
}

/// <summary><c>mnt_training_firing</c>: a training firing with its inspections, documents and round reconciliation.</summary>
internal sealed class TrainingFiringConfiguration : IEntityTypeConfiguration<TrainingFiring>
{
    public void Configure(EntityTypeBuilder<TrainingFiring> builder)
    {
        builder.ToTable("mnt_training_firing");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.FiringNumber).HasTextColumn("firing_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.TrainingDate).HasUtcTimestampColumn("training_date");
        builder.Property(e => e.Purpose).HasTextColumn("purpose");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(FiringStatuses.Planned).ValueGeneratedNever();
        builder.Property(e => e.PreInspectionId).HasTextColumn("pre_inspection_id");
        builder.Property(e => e.IssueDocumentId).HasTextColumn("issue_document_id");
        builder.Property(e => e.ReturnDocumentId).HasTextColumn("return_document_id");
        builder.Property(e => e.PostInspectionId).HasTextColumn("post_inspection_id");
        builder.Property(e => e.PreCleaningId).HasTextColumn("pre_cleaning_id");
        builder.Property(e => e.PostCleaningId).HasTextColumn("post_cleaning_id");
        builder.Property(e => e.IssuedQuantity).HasColumnName("issued_quantity");
        builder.Property(e => e.ExpendedQuantity).HasColumnName("expended_quantity");
        builder.Property(e => e.ReturnedQuantity).HasColumnName("returned_quantity");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", FiringStatuses.All);
        builder.HasCheck("quantities", "(issued_quantity IS NULL OR issued_quantity >= 0) AND (expended_quantity IS NULL OR expended_quantity >= 0) AND (returned_quantity IS NULL OR returned_quantity >= 0)");
        builder.HasRestrictedReference<TrainingFiring, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<TrainingFiring, Inspection>(e => e.PreInspectionId, "pre_inspection_id");
        builder.HasRestrictedReference<TrainingFiring, Inspection>(e => e.PostInspectionId, "post_inspection_id");
        builder.HasRestrictedReference<TrainingFiring, Inspection>(e => e.PreCleaningId, "pre_cleaning_id");
        builder.HasRestrictedReference<TrainingFiring, Inspection>(e => e.PostCleaningId, "post_cleaning_id");
        builder.HasRestrictedReference<TrainingFiring, TransactionDocument>(e => e.IssueDocumentId, "issue_document_id");
        builder.HasRestrictedReference<TrainingFiring, TransactionDocument>(e => e.ReturnDocumentId, "return_document_id");
        builder.HasRestrictedReference<TrainingFiring, User>(e => e.CreatedByUserId, "created_by_user_id");

        builder.HasIndex(e => e.FiringNumber).IsUnique().HasDatabaseName("ux_mnt_training_firing_firing_number");
        builder.HasIndex(e => e.UnitId).HasDatabaseName("ix_mnt_training_firing_unit_id");
        builder.HasIndex(e => e.StatusCode).HasDatabaseName("ix_mnt_training_firing_status_code");
    }
}

/// <summary>T51 <c>mnt_case_entry</c>: append-only (triggers).</summary>
internal sealed class CaseEntryConfiguration : IEntityTypeConfiguration<CaseEntry>
{
    public void Configure(EntityTypeBuilder<CaseEntry> builder)
    {
        builder.ToTable("mnt_case_entry");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.CaseId).HasTextColumn("case_id");
        builder.Property(e => e.EntryAt).HasUtcTimestampColumn("entry_at");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.EntryText).HasTextColumn("entry_text");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");

        builder.HasRestrictedReference<CaseEntry, MaintenanceCase>(e => e.CaseId, "case_id");
        builder.HasRestrictedReference<CaseEntry, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<CaseEntry, User>(e => e.RecordedByUserId, "recorded_by_user_id");
        builder.HasIndex(e => new { e.CaseId, e.EntryAt }).HasDatabaseName("ix_mnt_case_entry_case_id_entry_at");
    }
}
