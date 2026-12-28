using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInspectionVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "category_code",
                table: "mnt_checklist_item",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ver_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    entity_kind = table.Column<string>(type: "TEXT", nullable: false),
                    entity_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    occurrence_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    action_code = table.Column<string>(type: "TEXT", nullable: false),
                    from_status = table.Column<string>(type: "TEXT", nullable: true),
                    to_status = table.Column<string>(type: "TEXT", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    detail = table.Column<string>(type: "TEXT", nullable: true),
                    at = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ver_event", x => x.id);
                    table.CheckConstraint("ck_ver_event_entity_kind", "entity_kind IN ('SCHEDULE','OCCURRENCE','OBSERVATION')");
                    table.CheckConstraint("ck_ver_event_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_ver_event_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ver_schedule",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    schedule_number = table.Column<string>(type: "TEXT", nullable: false),
                    inspection_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    frequency_code = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    scope_text = table.Column<string>(type: "TEXT", nullable: false),
                    template_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    responsible_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assignment_policy_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "COORDINATOR"),
                    anchor_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    next_index = table.Column<int>(type: "INTEGER", nullable: false),
                    lead_days = table.Column<int>(type: "INTEGER", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ACTIVE"),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ver_schedule", x => x.id);
                    table.CheckConstraint("ck_ver_schedule_assignment_policy_code", "assignment_policy_code IN ('COORDINATOR','STANDING_APPOINTMENT')");
                    table.CheckConstraint("ck_ver_schedule_frequency_code", "frequency_code IN ('DAILY','WEEKLY','MONTHLY','QUARTERLY','HALF_YEARLY','YEARLY')");
                    table.CheckConstraint("ck_ver_schedule_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_ver_schedule_lead_days", "lead_days BETWEEN 0 AND 60");
                    table.CheckConstraint("ck_ver_schedule_next_index", "next_index >= 0");
                    table.CheckConstraint("ck_ver_schedule_scope_text", "length(trim(scope_text)) > 0");
                    table.CheckConstraint("ck_ver_schedule_standing_needs_appointment", "assignment_policy_code <> 'STANDING_APPOINTMENT' OR responsible_appointment_id IS NOT NULL");
                    table.CheckConstraint("ck_ver_schedule_status_code", "status_code IN ('ACTIVE','SUSPENDED')");
                    table.ForeignKey(
                        name: "fk_ver_schedule_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_schedule_inspection_type_id",
                        column: x => x.inspection_type_id,
                        principalTable: "mnt_inspection_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_schedule_responsible_appointment_id",
                        column: x => x.responsible_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_schedule_template_id",
                        column: x => x.template_id,
                        principalTable: "mnt_checklist_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_schedule_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ver_authority",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    responsibility_code = table.Column<string>(type: "TEXT", nullable: false),
                    inspection_type_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    category_code = table.Column<string>(type: "TEXT", nullable: true),
                    role_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    order_reference = table.Column<string>(type: "TEXT", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ACTIVE"),
                    withdrawn_reason = table.Column<string>(type: "TEXT", nullable: true),
                    withdrawn_at = table.Column<string>(type: "TEXT", nullable: true),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    recorded_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ver_authority", x => x.id);
                    table.CheckConstraint("ck_ver_authority_holder", "(role_id IS NULL) <> (appointment_id IS NULL)");
                    table.CheckConstraint("ck_ver_authority_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_ver_authority_order_reference", "length(trim(order_reference)) > 0");
                    table.CheckConstraint("ck_ver_authority_responsibility_code", "responsibility_code IN ('INSPECTOR','REVIEWER','ACTION_OWNER','VERIFIER')");
                    table.CheckConstraint("ck_ver_authority_status_code", "status_code IN ('ACTIVE','WITHDRAWN')");
                    table.CheckConstraint("ck_ver_authority_validity", "effective_to IS NULL OR effective_to >= effective_from");
                    table.ForeignKey(
                        name: "fk_ver_authority_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_authority_inspection_type_id",
                        column: x => x.inspection_type_id,
                        principalTable: "mnt_inspection_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_authority_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_authority_role_id",
                        column: x => x.role_id,
                        principalTable: "idn_role",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_authority_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ver_occurrence",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    occurrence_number = table.Column<string>(type: "TEXT", nullable: false),
                    source_code = table.Column<string>(type: "TEXT", nullable: false),
                    schedule_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    inspection_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    frequency_code = table.Column<string>(type: "TEXT", nullable: true),
                    template_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    scope_text = table.Column<string>(type: "TEXT", nullable: false),
                    due_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "AWAITING_ASSIGNMENT"),
                    reason = table.Column<string>(type: "TEXT", nullable: true),
                    order_reference = table.Column<string>(type: "TEXT", nullable: true),
                    priority_code = table.Column<string>(type: "TEXT", nullable: true),
                    requested_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assigned_inspector_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assigned_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assigned_at = table.Column<string>(type: "TEXT", nullable: true),
                    reassignment_count = table.Column<int>(type: "INTEGER", nullable: false),
                    started_at = table.Column<string>(type: "TEXT", nullable: true),
                    submitted_at = table.Column<string>(type: "TEXT", nullable: true),
                    submission_count = table.Column<int>(type: "INTEGER", nullable: false),
                    summary_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    reviewer_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    review_started_at = table.Column<string>(type: "TEXT", nullable: true),
                    decided_at = table.Column<string>(type: "TEXT", nullable: true),
                    decision_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    closed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    escalated_at = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L),
                    inspector_authority_ref = table.Column<string>(type: "TEXT", nullable: true),
                    reviewer_authority_ref = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ver_occurrence", x => x.id);
                    table.CheckConstraint("ck_ver_occurrence_assigned_has_inspector", "status_code IN ('AWAITING_ASSIGNMENT','CANCELLED') OR assigned_inspector_user_id IS NOT NULL");
                    table.CheckConstraint("ck_ver_occurrence_closed_has_time", "status_code <> 'CLOSED' OR closed_at IS NOT NULL");
                    table.CheckConstraint("ck_ver_occurrence_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_ver_occurrence_scheduled_has_schedule", "source_code <> 'SCHEDULED' OR (schedule_id IS NOT NULL AND frequency_code IS NOT NULL)");
                    table.CheckConstraint("ck_ver_occurrence_scope_text", "length(trim(scope_text)) > 0");
                    table.CheckConstraint("ck_ver_occurrence_source_code", "source_code IN ('SCHEDULED','SPECIAL')");
                    table.CheckConstraint("ck_ver_occurrence_special_has_authority", "source_code <> 'SPECIAL' OR (reason IS NOT NULL AND order_reference IS NOT NULL AND requested_by_user_id IS NOT NULL)");
                    table.CheckConstraint("ck_ver_occurrence_status_code", "status_code IN ('AWAITING_ASSIGNMENT','ASSIGNED','IN_PROGRESS','SUBMITTED','RETURNED','UNDER_REVIEW','ACCEPTED','CLOSED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_ver_occurrence_assigned_by_user_id",
                        column: x => x.assigned_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_assigned_inspector_user_id",
                        column: x => x.assigned_inspector_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_closed_by_user_id",
                        column: x => x.closed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_inspection_type_id",
                        column: x => x.inspection_type_id,
                        principalTable: "mnt_inspection_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_reviewer_user_id",
                        column: x => x.reviewer_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_schedule_id",
                        column: x => x.schedule_id,
                        principalTable: "ver_schedule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_template_id",
                        column: x => x.template_id,
                        principalTable: "mnt_checklist_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_occurrence_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ver_exception",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    schedule_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    occurrence_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    due_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    reason = table.Column<string>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    raised_at = table.Column<string>(type: "TEXT", nullable: false),
                    resolved_at = table.Column<string>(type: "TEXT", nullable: true),
                    resolved_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ver_exception", x => x.id);
                    table.CheckConstraint("ck_ver_exception_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_ver_exception_reason", "length(trim(reason)) > 0");
                    table.CheckConstraint("ck_ver_exception_status_code", "status_code IN ('OPEN','RESOLVED')");
                    table.ForeignKey(
                        name: "fk_ver_exception_occurrence_id",
                        column: x => x.occurrence_id,
                        principalTable: "ver_occurrence",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_exception_resolved_by_user_id",
                        column: x => x.resolved_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_exception_schedule_id",
                        column: x => x.schedule_id,
                        principalTable: "ver_schedule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_exception_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ver_response",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    occurrence_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    checklist_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_no = table.Column<int>(type: "INTEGER", nullable: false),
                    category_code = table.Column<string>(type: "TEXT", nullable: false),
                    item_text = table.Column<string>(type: "TEXT", nullable: false),
                    is_mandatory = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    response_code = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    answered_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ver_response", x => x.id);
                    table.CheckConstraint("ck_ver_response_category_code", "category_code IN ('DOCUMENTATION','INVENTORY_ACCOUNTING','MAINTENANCE','AMMUNITION_ACCOUNTING','ADMINISTRATION')");
                    table.CheckConstraint("ck_ver_response_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_ver_response_is_mandatory", "is_mandatory IN (0,1)");
                    table.CheckConstraint("ck_ver_response_reason_required", "response_code IS NULL OR response_code = 'COMPLIANT' OR (remarks IS NOT NULL AND length(trim(remarks)) > 0)");
                    table.CheckConstraint("ck_ver_response_response_code", "response_code IS NULL OR response_code IN ('COMPLIANT','NON_COMPLIANT','NOT_APPLICABLE')");
                    table.ForeignKey(
                        name: "fk_ver_response_checklist_item_id",
                        column: x => x.checklist_item_id,
                        principalTable: "mnt_checklist_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_response_occurrence_id",
                        column: x => x.occurrence_id,
                        principalTable: "ver_occurrence",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ver_observation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    observation_number = table.Column<string>(type: "TEXT", nullable: false),
                    occurrence_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    response_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    category_code = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: false),
                    severity_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "MEDIUM"),
                    action_owner_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    target_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    evidence_reference = table.Column<string>(type: "TEXT", nullable: true),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    recorded_at = table.Column<string>(type: "TEXT", nullable: false),
                    closure_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    closure_evidence_reference = table.Column<string>(type: "TEXT", nullable: true),
                    submitted_for_closure_at = table.Column<string>(type: "TEXT", nullable: true),
                    verified_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    reopen_count = table.Column<int>(type: "INTEGER", nullable: false),
                    escalated_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L),
                    owner_authority_ref = table.Column<string>(type: "TEXT", nullable: true),
                    verifier_authority_ref = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ver_observation", x => x.id);
                    table.CheckConstraint("ck_ver_observation_assigned_has_owner", "status_code IN ('OPEN','CANCELLED') OR (action_owner_user_id IS NOT NULL AND target_date IS NOT NULL)");
                    table.CheckConstraint("ck_ver_observation_category_code", "category_code IN ('DOCUMENTATION','INVENTORY_ACCOUNTING','MAINTENANCE','AMMUNITION_ACCOUNTING','ADMINISTRATION')");
                    table.CheckConstraint("ck_ver_observation_closed_has_verifier", "status_code <> 'CLOSED' OR (verified_by_user_id IS NOT NULL AND closed_at IS NOT NULL)");
                    table.CheckConstraint("ck_ver_observation_closure_needs_evidence", "status_code NOT IN ('SUBMITTED_FOR_CLOSURE','CLOSURE_VERIFICATION','CLOSED') OR (closure_evidence_reference IS NOT NULL AND length(trim(closure_evidence_reference)) > 0)");
                    table.CheckConstraint("ck_ver_observation_description", "length(trim(description)) > 0");
                    table.CheckConstraint("ck_ver_observation_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_ver_observation_independent_verifier", "verified_by_user_id IS NULL OR (verified_by_user_id <> action_owner_user_id AND verified_by_user_id <> recorded_by_user_id)");
                    table.CheckConstraint("ck_ver_observation_severity_code", "severity_code IN ('LOW','MEDIUM','HIGH')");
                    table.CheckConstraint("ck_ver_observation_status_code", "status_code IN ('OPEN','ASSIGNED','IN_PROGRESS','SUBMITTED_FOR_CLOSURE','CLOSURE_VERIFICATION','CLOSED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_ver_observation_action_owner_user_id",
                        column: x => x.action_owner_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_observation_occurrence_id",
                        column: x => x.occurrence_id,
                        principalTable: "ver_occurrence",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_observation_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_observation_response_id",
                        column: x => x.response_id,
                        principalTable: "ver_response",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_observation_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ver_observation_verified_by_user_id",
                        column: x => x.verified_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ver_event_entity_kind_entity_id_at",
                table: "ver_event",
                columns: new[] { "entity_kind", "entity_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_ver_event_occurrence_id_at",
                table: "ver_event",
                columns: new[] { "occurrence_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_ver_exception_unit_id_status_code",
                table: "ver_exception",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_ver_exception_schedule_id_due_date_open",
                table: "ver_exception",
                columns: new[] { "schedule_id", "due_date" },
                unique: true,
                filter: "status_code = 'OPEN'");

            migrationBuilder.CreateIndex(
                name: "ix_ver_observation_action_owner_user_id_status_code",
                table: "ver_observation",
                columns: new[] { "action_owner_user_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ix_ver_observation_occurrence_id_status_code",
                table: "ver_observation",
                columns: new[] { "occurrence_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ix_ver_observation_unit_id_status_code_target_date",
                table: "ver_observation",
                columns: new[] { "unit_id", "status_code", "target_date" });

            migrationBuilder.CreateIndex(
                name: "ux_ver_observation_observation_number",
                table: "ver_observation",
                column: "observation_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_ver_observation_response_id_live",
                table: "ver_observation",
                column: "response_id",
                unique: true,
                filter: "response_id IS NOT NULL AND status_code <> 'CANCELLED'");

            migrationBuilder.CreateIndex(
                name: "ix_ver_occurrence_assigned_inspector_user_id_status_code",
                table: "ver_occurrence",
                columns: new[] { "assigned_inspector_user_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ix_ver_occurrence_unit_id_status_code_due_date",
                table: "ver_occurrence",
                columns: new[] { "unit_id", "status_code", "due_date" });

            migrationBuilder.CreateIndex(
                name: "ux_ver_occurrence_occurrence_number",
                table: "ver_occurrence",
                column: "occurrence_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_ver_occurrence_schedule_id_due_date",
                table: "ver_occurrence",
                columns: new[] { "schedule_id", "due_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_ver_response_occurrence_id_item_no",
                table: "ver_response",
                columns: new[] { "occurrence_id", "item_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ver_schedule_unit_id_status_code",
                table: "ver_schedule",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_ver_schedule_schedule_number",
                table: "ver_schedule",
                column: "schedule_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ver_authority_responsibility_code_inspection_type_id_status_code",
                table: "ver_authority",
                columns: new[] { "responsibility_code", "inspection_type_id", "status_code" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ver_event");

            migrationBuilder.DropTable(
                name: "ver_exception");

            migrationBuilder.DropTable(
                name: "ver_observation");

            migrationBuilder.DropTable(
                name: "ver_authority");

            migrationBuilder.DropTable(
                name: "ver_response");

            migrationBuilder.DropTable(
                name: "ver_occurrence");

            migrationBuilder.DropTable(
                name: "ver_schedule");

            // A plain DROP COLUMN: EF's generated rebuild would drop mnt_checklist_item and break the triggers that reference it.
            migrationBuilder.Sql("ALTER TABLE \"mnt_checklist_item\" DROP COLUMN \"category_code\";");
        }
    }
}
