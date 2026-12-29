using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Inspections;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inspections;

/// <summary><c>ver_schedule</c>: a recurring inspection.</summary>
internal sealed class VerificationScheduleConfiguration : IEntityTypeConfiguration<VerificationSchedule>
{
    public void Configure(EntityTypeBuilder<VerificationSchedule> builder)
    {
        builder.ToTable("ver_schedule");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Ignore(e => e.NextDueDate);
        builder.Property(e => e.ScheduleNumber).HasTextColumn("schedule_number");
        builder.Property(e => e.InspectionTypeId).HasTextColumn("inspection_type_id");
        builder.Property(e => e.FrequencyCode).HasTextColumn("frequency_code");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ScopeText).HasTextColumn("scope_text");
        builder.Property(e => e.TemplateId).HasTextColumn("template_id");
        builder.Property(e => e.ResponsibleAppointmentId).HasTextColumn("responsible_appointment_id");
        builder.Property(e => e.AssignmentPolicyCode).HasTextColumn("assignment_policy_code").HasDefaultValue(VerificationAssignmentPolicies.Coordinator).ValueGeneratedNever();
        builder.Property(e => e.DefaultInitialAuthorityUserId).HasTextColumn("default_initial_authority_user_id");
        builder.Property(e => e.DefaultInspectorUserId).HasTextColumn("default_inspector_user_id");
        builder.Property(e => e.DefaultReviewerUserId).HasTextColumn("default_reviewer_user_id");
        builder.Property(e => e.AnchorDate).HasTextColumn("anchor_date");
        builder.Property(e => e.NextIndex).HasIntegerColumn("next_index");
        builder.Property(e => e.LeadDays).HasIntegerColumn("lead_days");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(VerificationScheduleStatuses.Active).ValueGeneratedNever();
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("frequency_code", VerificationFrequencies.All);
        builder.HasCodeCheck("assignment_policy_code", VerificationAssignmentPolicies.All);
        builder.HasCodeCheck("status_code", VerificationScheduleStatuses.All);
        builder.HasCheck("scope_text", "length(trim(scope_text)) > 0");
        builder.HasCheck("next_index", "next_index >= 0");
        builder.HasCheck("lead_days", "lead_days BETWEEN 0 AND 60");
        builder.HasCheck("standing_needs_appointment", "assignment_policy_code <> 'STANDING_APPOINTMENT' OR responsible_appointment_id IS NOT NULL");

        builder.HasRestrictedReference<VerificationSchedule, InspectionType>(e => e.InspectionTypeId, "inspection_type_id");
        builder.HasRestrictedReference<VerificationSchedule, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<VerificationSchedule, ChecklistTemplate>(e => e.TemplateId, "template_id");
        builder.HasRestrictedReference<VerificationSchedule, Appointment>(e => e.ResponsibleAppointmentId, "responsible_appointment_id");
        builder.HasRestrictedReference<VerificationSchedule, User>(e => e.CreatedByUserId, "created_by_user_id");
        builder.HasRestrictedReference<VerificationSchedule, User>(e => e.DefaultInitialAuthorityUserId, "default_initial_authority_user_id");
        builder.HasRestrictedReference<VerificationSchedule, User>(e => e.DefaultInspectorUserId, "default_inspector_user_id");
        builder.HasRestrictedReference<VerificationSchedule, User>(e => e.DefaultReviewerUserId, "default_reviewer_user_id");
        builder.HasIndex(e => e.ScheduleNumber).IsUnique().HasDatabaseName("ux_ver_schedule_schedule_number");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_ver_schedule_unit_id_status_code");
    }
}

/// <summary><c>ver_occurrence</c>: one inspection to carry out. Unique (schedule, due date) makes generation idempotent.</summary>
internal sealed class VerificationOccurrenceConfiguration : IEntityTypeConfiguration<VerificationOccurrence>
{
    public void Configure(EntityTypeBuilder<VerificationOccurrence> builder)
    {
        builder.ToTable("ver_occurrence");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.OccurrenceNumber).HasTextColumn("occurrence_number");
        builder.Property(e => e.SourceCode).HasTextColumn("source_code");
        builder.Property(e => e.ScheduleId).HasTextColumn("schedule_id");
        builder.Property(e => e.InspectionTypeId).HasTextColumn("inspection_type_id");
        builder.Property(e => e.FrequencyCode).HasTextColumn("frequency_code");
        builder.Property(e => e.TemplateId).HasTextColumn("template_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ScopeText).HasTextColumn("scope_text");
        builder.Property(e => e.DueDate).HasTextColumn("due_date");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(OccurrenceStatuses.AwaitingAssignment).ValueGeneratedNever();
        builder.Property(e => e.Reason).HasTextColumn("reason");
        builder.Property(e => e.OrderReference).HasTextColumn("order_reference");
        builder.Property(e => e.PriorityCode).HasTextColumn("priority_code");
        builder.Property(e => e.RequestedByUserId).HasTextColumn("requested_by_user_id");
        builder.Property(e => e.AssignedInspectorUserId).HasTextColumn("assigned_inspector_user_id");
        builder.Property(e => e.AssignedByUserId).HasTextColumn("assigned_by_user_id");
        builder.Property(e => e.AssignedAt).HasUtcTimestampColumn("assigned_at");
        builder.Property(e => e.InitialAuthorityUserId).HasTextColumn("initial_authority_user_id");
        builder.Property(e => e.InitialAuthorityRef).HasTextColumn("initial_authority_ref");
        builder.Property(e => e.PreliminarySubmittedAt).HasUtcTimestampColumn("preliminary_submitted_at");
        builder.Property(e => e.PreliminaryRemarks).HasTextColumn("preliminary_remarks");
        builder.Property(e => e.ReviewingAuthorityUserId).HasTextColumn("reviewing_authority_user_id");
        builder.Property(e => e.ReassignmentCount).HasIntegerColumn("reassignment_count");
        builder.Property(e => e.StartedAt).HasUtcTimestampColumn("started_at");
        builder.Property(e => e.SubmittedAt).HasUtcTimestampColumn("submitted_at");
        builder.Property(e => e.SubmissionCount).HasIntegerColumn("submission_count");
        builder.Property(e => e.SummaryRemarks).HasTextColumn("summary_remarks");
        builder.Property(e => e.ReviewerUserId).HasTextColumn("reviewer_user_id");
        builder.Property(e => e.InspectorAuthorityRef).HasTextColumn("inspector_authority_ref");
        builder.Property(e => e.ReviewerAuthorityRef).HasTextColumn("reviewer_authority_ref");
        builder.Property(e => e.ReviewStartedAt).HasUtcTimestampColumn("review_started_at");
        builder.Property(e => e.DecidedAt).HasUtcTimestampColumn("decided_at");
        builder.Property(e => e.DecisionRemarks).HasTextColumn("decision_remarks");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.ClosedByUserId).HasTextColumn("closed_by_user_id");
        builder.Property(e => e.EscalatedAt).HasUtcTimestampColumn("escalated_at");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("source_code", VerificationSources.All);
        builder.HasCodeCheck("status_code", OccurrenceStatuses.All);
        builder.HasCheck("scope_text", "length(trim(scope_text)) > 0");
        builder.HasCheck("scheduled_has_schedule", "source_code <> 'SCHEDULED' OR (schedule_id IS NOT NULL AND frequency_code IS NOT NULL)");
        builder.HasCheck("special_has_authority", "source_code <> 'SPECIAL' OR (reason IS NOT NULL AND order_reference IS NOT NULL AND requested_by_user_id IS NOT NULL)");
        builder.HasCheck("assigned_has_inspector", "status_code IN ('AWAITING_ASSIGNMENT','CANCELLED') OR assigned_inspector_user_id IS NOT NULL");
        builder.HasCheck("closed_has_time", "status_code <> 'CLOSED' OR closed_at IS NOT NULL");

        builder.HasRestrictedReference<VerificationOccurrence, VerificationSchedule>(e => e.ScheduleId, "schedule_id");
        builder.HasRestrictedReference<VerificationOccurrence, InspectionType>(e => e.InspectionTypeId, "inspection_type_id");
        builder.HasRestrictedReference<VerificationOccurrence, ChecklistTemplate>(e => e.TemplateId, "template_id");
        builder.HasRestrictedReference<VerificationOccurrence, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<VerificationOccurrence, User>(e => e.RequestedByUserId, "requested_by_user_id");
        builder.HasRestrictedReference<VerificationOccurrence, User>(e => e.AssignedInspectorUserId, "assigned_inspector_user_id");
        builder.HasRestrictedReference<VerificationOccurrence, User>(e => e.AssignedByUserId, "assigned_by_user_id");
        builder.HasRestrictedReference<VerificationOccurrence, User>(e => e.ReviewerUserId, "reviewer_user_id");
        builder.HasRestrictedReference<VerificationOccurrence, User>(e => e.InitialAuthorityUserId, "initial_authority_user_id");
        builder.HasRestrictedReference<VerificationOccurrence, User>(e => e.ReviewingAuthorityUserId, "reviewing_authority_user_id");
        builder.HasRestrictedReference<VerificationOccurrence, User>(e => e.ClosedByUserId, "closed_by_user_id");
        builder.HasIndex(e => e.OccurrenceNumber).IsUnique().HasDatabaseName("ux_ver_occurrence_occurrence_number");
        builder.HasIndex(e => new { e.ScheduleId, e.DueDate }).IsUnique().HasDatabaseName("ux_ver_occurrence_schedule_id_due_date");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode, e.DueDate }).HasDatabaseName("ix_ver_occurrence_unit_id_status_code_due_date");
        builder.HasIndex(e => new { e.AssignedInspectorUserId, e.StatusCode }).HasDatabaseName("ix_ver_occurrence_assigned_inspector_user_id_status_code");
    }
}

/// <summary><c>ver_response</c>: a checklist answer with the item text frozen at the start of the inspection.</summary>
internal sealed class VerificationResponseConfiguration : IEntityTypeConfiguration<VerificationResponse>
{
    public void Configure(EntityTypeBuilder<VerificationResponse> builder)
    {
        builder.ToTable("ver_response");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.OccurrenceId).HasTextColumn("occurrence_id");
        builder.Property(e => e.ChecklistItemId).HasTextColumn("checklist_item_id");
        builder.Property(e => e.ItemNo).HasIntegerColumn("item_no");
        builder.Property(e => e.CategoryCode).HasTextColumn("category_code");
        builder.Property(e => e.ItemText).HasTextColumn("item_text");
        builder.HasBooleanColumn(e => e.IsMandatory, "is_mandatory", true);
        builder.Property(e => e.ResponseCode).HasTextColumn("response_code");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.AnsweredAt).HasUtcTimestampColumn("answered_at");
        builder.Property(e => e.AnsweredByUserId).HasTextColumn("answered_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("response_code", "response_code IS NULL OR response_code IN ('COMPLIANT','NON_COMPLIANT','NOT_APPLICABLE')");
        builder.HasCodeCheck("category_code", VerificationCategories.All);
        builder.HasCheck("reason_required", "response_code IS NULL OR response_code = 'COMPLIANT' OR (remarks IS NOT NULL AND length(trim(remarks)) > 0)");

        builder.HasRestrictedReference<VerificationResponse, VerificationOccurrence>(e => e.OccurrenceId, "occurrence_id");
        builder.HasRestrictedReference<VerificationResponse, ChecklistItem>(e => e.ChecklistItemId, "checklist_item_id");
        builder.HasRestrictedReference<VerificationResponse, User>(e => e.AnsweredByUserId, "answered_by_user_id");
        builder.HasIndex(e => new { e.OccurrenceId, e.ItemNo }).IsUnique().HasDatabaseName("ux_ver_response_occurrence_id_item_no");
    }
}

/// <summary><c>ver_observation</c>: durable observation and corrective action.</summary>
internal sealed class VerificationObservationConfiguration : IEntityTypeConfiguration<VerificationObservation>
{
    public void Configure(EntityTypeBuilder<VerificationObservation> builder)
    {
        builder.ToTable("ver_observation");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ObservationNumber).HasTextColumn("observation_number");
        builder.Property(e => e.OccurrenceId).HasTextColumn("occurrence_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ResponseId).HasTextColumn("response_id");
        builder.Property(e => e.CategoryCode).HasTextColumn("category_code");
        builder.Property(e => e.Description).HasTextColumn("description");
        builder.Property(e => e.SeverityCode).HasTextColumn("severity_code").HasDefaultValue(VerificationSeverities.Medium).ValueGeneratedNever();
        builder.Property(e => e.ActionOwnerUserId).HasTextColumn("action_owner_user_id");
        builder.Property(e => e.TargetDate).HasTextColumn("target_date");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(VerificationObservationStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.EvidenceReference).HasTextColumn("evidence_reference");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.RecordedAt).HasUtcTimestampColumn("recorded_at");
        builder.Property(e => e.ClosureRemarks).HasTextColumn("closure_remarks");
        builder.Property(e => e.ClosureEvidenceReference).HasTextColumn("closure_evidence_reference");
        builder.Property(e => e.SubmittedForClosureAt).HasUtcTimestampColumn("submitted_for_closure_at");
        builder.Property(e => e.VerifiedByUserId).HasTextColumn("verified_by_user_id");
        builder.Property(e => e.OwnerAuthorityRef).HasTextColumn("owner_authority_ref");
        builder.Property(e => e.VerifierAuthorityRef).HasTextColumn("verifier_authority_ref");
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.ReopenCount).HasIntegerColumn("reopen_count");
        builder.Property(e => e.EscalatedAt).HasUtcTimestampColumn("escalated_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("category_code", VerificationCategories.All);
        builder.HasCodeCheck("severity_code", VerificationSeverities.All);
        builder.HasCodeCheck("status_code", VerificationObservationStatuses.All);
        builder.HasCheck("description", "length(trim(description)) > 0");
        builder.HasCheck("assigned_has_owner", "status_code IN ('OPEN','CANCELLED') OR (action_owner_user_id IS NOT NULL AND target_date IS NOT NULL)");
        builder.HasCheck("closure_needs_evidence", "status_code NOT IN ('SUBMITTED_FOR_CLOSURE','CLOSURE_VERIFICATION','CLOSED') OR (closure_evidence_reference IS NOT NULL AND length(trim(closure_evidence_reference)) > 0)");
        builder.HasCheck("closed_has_verifier", "status_code <> 'CLOSED' OR (verified_by_user_id IS NOT NULL AND closed_at IS NOT NULL)");
        builder.HasCheck("independent_verifier", "verified_by_user_id IS NULL OR (verified_by_user_id <> action_owner_user_id AND verified_by_user_id <> recorded_by_user_id)");

        builder.HasRestrictedReference<VerificationObservation, VerificationOccurrence>(e => e.OccurrenceId, "occurrence_id");
        builder.HasRestrictedReference<VerificationObservation, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<VerificationObservation, VerificationResponse>(e => e.ResponseId, "response_id");
        builder.HasRestrictedReference<VerificationObservation, User>(e => e.ActionOwnerUserId, "action_owner_user_id");
        builder.HasRestrictedReference<VerificationObservation, User>(e => e.RecordedByUserId, "recorded_by_user_id");
        builder.HasRestrictedReference<VerificationObservation, User>(e => e.VerifiedByUserId, "verified_by_user_id");
        builder.HasIndex(e => e.ObservationNumber).IsUnique().HasDatabaseName("ux_ver_observation_observation_number");

        // One live observation per checklist item: saving or resubmitting never creates a duplicate.
        builder.HasIndex(e => e.ResponseId).IsUnique().HasFilter("response_id IS NOT NULL AND status_code <> 'CANCELLED'").HasDatabaseName("ux_ver_observation_response_id_live");
        builder.HasIndex(e => new { e.OccurrenceId, e.StatusCode }).HasDatabaseName("ix_ver_observation_occurrence_id_status_code");
        builder.HasIndex(e => new { e.ActionOwnerUserId, e.StatusCode }).HasDatabaseName("ix_ver_observation_action_owner_user_id_status_code");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode, e.TargetDate }).HasDatabaseName("ix_ver_observation_unit_id_status_code_target_date");
    }
}

/// <summary><c>ver_event</c>: append-only history.</summary>
internal sealed class VerificationEventConfiguration : IEntityTypeConfiguration<VerificationEvent>
{
    public void Configure(EntityTypeBuilder<VerificationEvent> builder)
    {
        builder.ToTable("ver_event");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.EntityKind).HasTextColumn("entity_kind");
        builder.Property(e => e.EntityId).HasTextColumn("entity_id");
        builder.Property(e => e.OccurrenceId).HasTextColumn("occurrence_id");
        builder.Property(e => e.ActionCode).HasTextColumn("action_code");
        builder.Property(e => e.FromStatus).HasTextColumn("from_status");
        builder.Property(e => e.ToStatus).HasTextColumn("to_status");
        builder.Property(e => e.ActorUserId).HasTextColumn("actor_user_id");
        builder.Property(e => e.Detail).HasTextColumn("detail");
        builder.Property(e => e.At).HasUtcTimestampColumn("at");

        builder.HasCodeCheck("entity_kind", VerificationEntityKinds.All);
        builder.HasRestrictedReference<VerificationEvent, User>(e => e.ActorUserId, "actor_user_id");
        builder.HasIndex(e => new { e.EntityKind, e.EntityId, e.At }).HasDatabaseName("ix_ver_event_entity_kind_entity_id_at");
        builder.HasIndex(e => new { e.OccurrenceId, e.At }).HasDatabaseName("ix_ver_event_occurrence_id_at");
    }
}

/// <summary><c>ver_exception</c>: a visible problem that stopped automatic work.</summary>
internal sealed class VerificationExceptionConfiguration : IEntityTypeConfiguration<VerificationException>
{
    public void Configure(EntityTypeBuilder<VerificationException> builder)
    {
        builder.ToTable("ver_exception");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ScheduleId).HasTextColumn("schedule_id");
        builder.Property(e => e.OccurrenceId).HasTextColumn("occurrence_id");
        builder.Property(e => e.DueDate).HasTextColumn("due_date");
        builder.Property(e => e.Reason).HasTextColumn("reason");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(VerificationExceptionStatuses.Open).ValueGeneratedNever();
        builder.Property(e => e.RaisedAt).HasUtcTimestampColumn("raised_at");
        builder.Property(e => e.ResolvedAt).HasUtcTimestampColumn("resolved_at");
        builder.Property(e => e.ResolvedByUserId).HasTextColumn("resolved_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", VerificationExceptionStatuses.All);
        builder.HasCheck("reason", "length(trim(reason)) > 0");
        builder.HasRestrictedReference<VerificationException, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<VerificationException, VerificationSchedule>(e => e.ScheduleId, "schedule_id");
        builder.HasRestrictedReference<VerificationException, VerificationOccurrence>(e => e.OccurrenceId, "occurrence_id");
        builder.HasRestrictedReference<VerificationException, User>(e => e.ResolvedByUserId, "resolved_by_user_id");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_ver_exception_unit_id_status_code");
        builder.HasIndex(e => new { e.ScheduleId, e.DueDate }).IsUnique().HasFilter("status_code = 'OPEN'").HasDatabaseName("ux_ver_exception_schedule_id_due_date_open");
    }
}

/// <summary><c>ver_authority</c>: the authority / appointment configuration (who may inspect, review, own actions, verify).</summary>
internal sealed class VerificationAuthorityConfiguration : IEntityTypeConfiguration<VerificationAuthority>
{
    public void Configure(EntityTypeBuilder<VerificationAuthority> builder)
    {
        builder.ToTable("ver_authority");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ResponsibilityCode).HasTextColumn("responsibility_code");
        builder.Property(e => e.InspectionTypeId).HasTextColumn("inspection_type_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.CategoryCode).HasTextColumn("category_code");
        builder.Property(e => e.RoleId).HasTextColumn("role_id");
        builder.Property(e => e.AppointmentId).HasTextColumn("appointment_id");
        builder.Property(e => e.OrderReference).HasTextColumn("order_reference");
        builder.Property(e => e.EffectiveFrom).HasTextColumn("effective_from");
        builder.Property(e => e.EffectiveTo).HasTextColumn("effective_to");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(VerificationAuthorityStatuses.Active).ValueGeneratedNever();
        builder.Property(e => e.WithdrawnReason).HasTextColumn("withdrawn_reason");
        builder.Property(e => e.WithdrawnAt).HasUtcTimestampColumn("withdrawn_at");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");
        builder.Property(e => e.RecordedAt).HasUtcTimestampColumn("recorded_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("responsibility_code", VerificationResponsibilities.All);
        builder.HasCodeCheck("status_code", VerificationAuthorityStatuses.All);
        builder.HasCheck("order_reference", "length(trim(order_reference)) > 0");
        builder.HasCheck("holder", "(role_id IS NULL) <> (appointment_id IS NULL)");
        builder.HasCheck("validity", "effective_to IS NULL OR effective_to >= effective_from");
        builder.HasRestrictedReference<VerificationAuthority, InspectionType>(e => e.InspectionTypeId, "inspection_type_id");
        builder.HasRestrictedReference<VerificationAuthority, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<VerificationAuthority, Role>(e => e.RoleId, "role_id");
        builder.HasRestrictedReference<VerificationAuthority, Appointment>(e => e.AppointmentId, "appointment_id");
        builder.HasRestrictedReference<VerificationAuthority, User>(e => e.RecordedByUserId, "recorded_by_user_id");
        builder.HasIndex(e => new { e.ResponsibilityCode, e.InspectionTypeId, e.StatusCode }).HasDatabaseName("ix_ver_authority_responsibility_code_inspection_type_id_status_code");
    }
}
