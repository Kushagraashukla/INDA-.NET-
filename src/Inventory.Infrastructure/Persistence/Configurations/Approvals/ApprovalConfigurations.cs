using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Approvals;

/// <summary>T38 <c>apr_rule</c>. The unique key is an expression index (<see cref="SchemaSql"/>).</summary>
internal sealed class ApprovalRuleConfiguration : IEntityTypeConfiguration<ApprovalRule>
{
    public void Configure(EntityTypeBuilder<ApprovalRule> builder)
    {
        builder.ToTable("apr_rule");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ActionCode).HasTextColumn("action_code");
        builder.Property(e => e.ScopeUnitId).HasTextColumn("scope_unit_id");
        builder.HasBooleanColumn(e => e.IncludeSubunits, "include_subunits", true);
        builder.HasBooleanColumn(e => e.RequiresApproval, "requires_approval", true);
        builder.Property(e => e.EffectiveFrom).HasTextColumn("effective_from");
        builder.Property(e => e.EffectiveTo).HasTextColumn("effective_to");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("action_code", "action_code GLOB '[A-Z][A-Z][A-Z].[A-Z]*'");
        builder.HasPeriodCheck("effective_from", "effective_to");

        builder.HasRestrictedReference<ApprovalRule, Unit>(e => e.ScopeUnitId, "scope_unit_id");
        builder.HasIndex(e => e.ActionCode).HasDatabaseName("ix_apr_rule_action_code");
    }
}

/// <summary>T39 <c>apr_rule_step</c>.</summary>
internal sealed class ApprovalRuleStepConfiguration : IEntityTypeConfiguration<ApprovalRuleStep>
{
    public void Configure(EntityTypeBuilder<ApprovalRuleStep> builder)
    {
        builder.ToTable("apr_rule_step");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RuleId).HasTextColumn("rule_id");
        builder.Property(e => e.StepNo).HasIntegerColumn("step_no");
        builder.Property(e => e.RequiredRoleId).HasTextColumn("required_role_id");
        builder.Property(e => e.RequiredAppointmentId).HasTextColumn("required_appointment_id");
        builder.HasBooleanColumn(e => e.AllowPriorStepApprover, "allow_prior_step_approver", false);
        builder.Property(e => e.StepActionCode).HasTextColumn("step_action_code").HasDefaultValue(StepActions.Approve).ValueGeneratedNever();
        builder.HasCodeCheck("step_action_code", StepActions.All);

        builder.HasCheck("step_no", "step_no > 0");
        builder.HasCheck("requirement", "(required_role_id IS NULL) <> (required_appointment_id IS NULL)");

        builder.HasRestrictedReference<ApprovalRuleStep, ApprovalRule>(e => e.RuleId, "rule_id");
        builder.HasRestrictedReference<ApprovalRuleStep, Role>(e => e.RequiredRoleId, "required_role_id");
        builder.HasRestrictedReference<ApprovalRuleStep, Appointment>(e => e.RequiredAppointmentId, "required_appointment_id");
        builder.HasIndex(e => new { e.RuleId, e.StepNo }).IsUnique().HasDatabaseName("ux_apr_rule_step_rule_id_step_no");
    }
}

/// <summary>T40 <c>apr_request</c>. Frozen once not PENDING (trigger).</summary>
internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> builder)
    {
        builder.ToTable("apr_request");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ActionCode).HasTextColumn("action_code");
        builder.Property(e => e.SubjectType).HasTextColumn("subject_type");
        builder.Property(e => e.SubjectId).HasTextColumn("subject_id");
        builder.Property(e => e.SubjectReference).HasTextColumn("subject_reference");
        builder.Property(e => e.ScopeUnitId).HasTextColumn("scope_unit_id");
        builder.Property(e => e.RuleId).HasTextColumn("rule_id");
        builder.Property(e => e.MakerUserId).HasTextColumn("maker_user_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(ApprovalRequestStatuses.Pending).ValueGeneratedNever();
        builder.Property(e => e.SubmittedAt).HasUtcTimestampColumn("submitted_at");
        builder.Property(e => e.CompletedAt).HasUtcTimestampColumn("completed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", ApprovalRequestStatuses.All);
        builder.HasCheck("completed_at", "status_code = 'PENDING' OR completed_at IS NOT NULL");

        builder.HasRestrictedReference<ApprovalRequest, Unit>(e => e.ScopeUnitId, "scope_unit_id");
        builder.HasRestrictedReference<ApprovalRequest, ApprovalRule>(e => e.RuleId, "rule_id");
        builder.HasRestrictedReference<ApprovalRequest, User>(e => e.MakerUserId, "maker_user_id");

        builder.HasIndex(e => new { e.StatusCode, e.ScopeUnitId }).HasDatabaseName("ix_apr_request_status_code_scope_unit_id");
        builder.HasIndex(e => new { e.SubjectType, e.SubjectId }).HasDatabaseName("ix_apr_request_subject_type_subject_id");
        builder.HasIndex(e => new { e.SubjectType, e.SubjectId }, "ux_apr_request_subject_pending").IsUnique()
            .HasFilter("status_code = 'PENDING'").HasDatabaseName("ux_apr_request_subject_type_subject_id_pending");
    }
}

/// <summary>T41 <c>apr_request_step</c>. Maker-checker and freeze triggers live in <see cref="SchemaSql"/>.</summary>
internal sealed class ApprovalRequestStepConfiguration : IEntityTypeConfiguration<ApprovalRequestStep>
{
    public void Configure(EntityTypeBuilder<ApprovalRequestStep> builder)
    {
        builder.ToTable("apr_request_step");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RequestId).HasTextColumn("request_id");
        builder.Property(e => e.StepNo).HasIntegerColumn("step_no");
        builder.Property(e => e.RequiredRoleId).HasTextColumn("required_role_id");
        builder.Property(e => e.RequiredAppointmentId).HasTextColumn("required_appointment_id");
        builder.HasBooleanColumn(e => e.AllowPriorStepApprover, "allow_prior_step_approver", false);
        builder.Property(e => e.StepActionCode).HasTextColumn("step_action_code").HasDefaultValue(StepActions.Approve).ValueGeneratedNever();
        builder.HasCodeCheck("step_action_code", StepActions.All);
        builder.Property(e => e.DecisionCode).HasTextColumn("decision_code");
        builder.Property(e => e.DecidedByUserId).HasTextColumn("decided_by_user_id");
        builder.Property(e => e.ActingAppointmentId).HasTextColumn("acting_appointment_id");
        builder.Property(e => e.DecidedAt).HasUtcTimestampColumn("decided_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCheck("step_no", "step_no > 0");
        builder.HasCheck("requirement", "(required_role_id IS NULL) <> (required_appointment_id IS NULL)");
        builder.HasCheck("decision_code", "decision_code IS NULL OR decision_code IN ('APPROVED','REJECTED','RETURNED')");
        builder.HasCheck("decision", "(decision_code IS NULL) = (decided_by_user_id IS NULL) AND (decision_code IS NULL) = (decided_at IS NULL)");
        builder.HasCheck("rejection_reason", "decision_code NOT IN ('REJECTED','RETURNED') OR remarks IS NOT NULL");

        builder.HasRestrictedReference<ApprovalRequestStep, ApprovalRequest>(e => e.RequestId, "request_id");
        builder.HasRestrictedReference<ApprovalRequestStep, Role>(e => e.RequiredRoleId, "required_role_id");
        builder.HasRestrictedReference<ApprovalRequestStep, Appointment>(e => e.RequiredAppointmentId, "required_appointment_id");
        builder.HasRestrictedReference<ApprovalRequestStep, User>(e => e.DecidedByUserId, "decided_by_user_id");
        builder.HasRestrictedReference<ApprovalRequestStep, Appointment>(e => e.ActingAppointmentId, "acting_appointment_id");

        builder.HasIndex(e => new { e.RequestId, e.StepNo }).IsUnique().HasDatabaseName("ux_apr_request_step_request_id_step_no");
        builder.HasIndex(e => e.DecidedByUserId).HasDatabaseName("ix_apr_request_step_decided_by_user_id");
    }
}
