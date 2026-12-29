using Inventory.Domain.Modules.Ammunition;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Ammunition;

/// <summary><c>amm_account</c>: one ammunition type (and optional lot reference) of one unit. The balance is the sum of its entries.</summary>
internal sealed class AmmunitionAccountConfiguration : IEntityTypeConfiguration<AmmunitionAccount>
{
    public void Configure(EntityTypeBuilder<AmmunitionAccount> builder)
    {
        builder.ToTable("amm_account");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.AccountNumber).HasTextColumn("account_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.LotReference).HasTextColumn("lot_reference");
        builder.HasBooleanColumn(e => e.IsActive, "is_active", true);
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<AmmunitionAccount, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<AmmunitionAccount, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<AmmunitionAccount, User>(e => e.CreatedByUserId, "created_by_user_id");
        builder.HasIndex(e => e.AccountNumber).IsUnique().HasDatabaseName("ux_amm_account_account_number");
        builder.HasIndex(e => new { e.UnitId, e.ItemTypeId, e.LotReference }).IsUnique().HasDatabaseName("ux_amm_account_unit_item_lot");
    }
}

/// <summary><c>amm_requirement</c>.</summary>
internal sealed class AmmunitionRequirementConfiguration : IEntityTypeConfiguration<AmmunitionRequirement>
{
    public void Configure(EntityTypeBuilder<AmmunitionRequirement> builder)
    {
        builder.ToTable("amm_requirement");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RequirementNumber).HasTextColumn("requirement_number");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.Quantity).HasIntegerColumn("quantity");
        builder.Property(e => e.Purpose).HasTextColumn("purpose");
        builder.Property(e => e.ActivityDate).HasTextColumn("activity_date");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(AmmunitionRequirementStatuses.Submitted).ValueGeneratedNever();
        builder.Property(e => e.SubmittedByUserId).HasTextColumn("submitted_by_user_id");
        builder.Property(e => e.SubmittedAt).HasUtcTimestampColumn("submitted_at");
        builder.Property(e => e.SubmissionCount).HasIntegerColumn("submission_count");
        builder.Property(e => e.ReceivingAuthorityUserId).HasTextColumn("receiving_authority_user_id");
        builder.Property(e => e.DecisionRemarks).HasTextColumn("decision_remarks");
        builder.Property(e => e.AccountId).HasTextColumn("account_id");
        builder.Property(e => e.ReconciliationId).HasTextColumn("reconciliation_id");
        builder.Property(e => e.CompletedAt).HasUtcTimestampColumn("completed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", AmmunitionRequirementStatuses.All);
        builder.HasCheck("quantity", "quantity > 0");
        builder.HasRestrictedReference<AmmunitionRequirement, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<AmmunitionRequirement, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<AmmunitionRequirement, User>(e => e.SubmittedByUserId, "submitted_by_user_id");
        builder.HasRestrictedReference<AmmunitionRequirement, User>(e => e.ReceivingAuthorityUserId, "receiving_authority_user_id");
        builder.HasRestrictedReference<AmmunitionRequirement, AmmunitionAccount>(e => e.AccountId, "account_id");
        builder.HasRestrictedReference<AmmunitionRequirement, AmmunitionReconciliation>(e => e.ReconciliationId, "reconciliation_id");
        builder.HasIndex(e => e.RequirementNumber).IsUnique().HasDatabaseName("ux_amm_requirement_requirement_number");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_amm_requirement_unit_id_status_code");
        builder.HasIndex(e => e.AccountId).HasDatabaseName("ix_amm_requirement_account_id");
    }
}

/// <summary><c>amm_approval</c>: the Company Commander's decisions, append-only.</summary>
internal sealed class AmmunitionApprovalConfiguration : IEntityTypeConfiguration<AmmunitionApproval>
{
    public void Configure(EntityTypeBuilder<AmmunitionApproval> builder)
    {
        builder.ToTable("amm_approval");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RequirementId).HasTextColumn("requirement_id");
        builder.Property(e => e.DecisionCode).HasTextColumn("decision_code");
        builder.Property(e => e.DecidedByUserId).HasTextColumn("decided_by_user_id");
        builder.Property(e => e.DecidedAt).HasUtcTimestampColumn("decided_at");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.SubmissionNo).HasIntegerColumn("submission_no");

        builder.HasCodeCheck("decision_code", ["APPROVED", "RETURNED"]);
        builder.HasRestrictedReference<AmmunitionApproval, AmmunitionRequirement>(e => e.RequirementId, "requirement_id");
        builder.HasRestrictedReference<AmmunitionApproval, User>(e => e.DecidedByUserId, "decided_by_user_id");
        builder.HasIndex(e => new { e.RequirementId, e.DecidedAt }).HasDatabaseName("ix_amm_approval_requirement_id_decided_at");
    }
}

/// <summary><c>amm_entry</c>: the append-only ledger of ammunition accounts.</summary>
internal sealed class AmmunitionEntryConfiguration : IEntityTypeConfiguration<AmmunitionEntry>
{
    public void Configure(EntityTypeBuilder<AmmunitionEntry> builder)
    {
        builder.ToTable("amm_entry");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.EntryNumber).HasTextColumn("entry_number");
        builder.Property(e => e.AccountId).HasTextColumn("account_id");
        builder.Property(e => e.KindCode).HasTextColumn("kind_code");
        builder.Property(e => e.Quantity).HasIntegerColumn("quantity");
        builder.Property(e => e.RequirementId).HasTextColumn("requirement_id");
        builder.Property(e => e.IssueEntryId).HasTextColumn("issue_entry_id");
        builder.Property(e => e.TransferReference).HasTextColumn("transfer_reference");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.RecordedAt).HasUtcTimestampColumn("recorded_at");
        builder.Property(e => e.RecordedByUserId).HasTextColumn("recorded_by_user_id");

        builder.HasCodeCheck("kind_code", AmmunitionEntryKinds.All);
        builder.HasCheck("quantity", "quantity > 0");
        builder.HasCheck("requirement_link", "(kind_code IN ('ISSUE','EXPENDITURE','RETURN')) = (requirement_id IS NOT NULL)");
        builder.HasRestrictedReference<AmmunitionEntry, AmmunitionAccount>(e => e.AccountId, "account_id");
        builder.HasRestrictedReference<AmmunitionEntry, AmmunitionRequirement>(e => e.RequirementId, "requirement_id");
        builder.HasRestrictedReference<AmmunitionEntry, AmmunitionEntry>(e => e.IssueEntryId, "issue_entry_id");
        builder.HasRestrictedReference<AmmunitionEntry, User>(e => e.RecordedByUserId, "recorded_by_user_id");
        builder.HasIndex(e => e.EntryNumber).IsUnique().HasDatabaseName("ux_amm_entry_entry_number");
        builder.HasIndex(e => new { e.AccountId, e.RecordedAt }).HasDatabaseName("ix_amm_entry_account_id_recorded_at");
        // one issue, one expenditure and one return per requirement: a duplicate submission can never double-post
        builder.HasIndex(e => new { e.RequirementId, e.KindCode }).IsUnique().HasFilter("requirement_id IS NOT NULL").HasDatabaseName("ux_amm_entry_requirement_id_kind_code");
    }
}

/// <summary><c>amm_acknowledgement</c>.</summary>
internal sealed class AmmunitionAcknowledgementConfiguration : IEntityTypeConfiguration<AmmunitionAcknowledgement>
{
    public void Configure(EntityTypeBuilder<AmmunitionAcknowledgement> builder)
    {
        builder.ToTable("amm_acknowledgement");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.RequirementId).HasTextColumn("requirement_id");
        builder.Property(e => e.IssueEntryId).HasTextColumn("issue_entry_id");
        builder.Property(e => e.AcknowledgedByUserId).HasTextColumn("acknowledged_by_user_id");
        builder.Property(e => e.AcknowledgedAt).HasUtcTimestampColumn("acknowledged_at");
        builder.Property(e => e.QuantityReceived).HasIntegerColumn("quantity_received");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasCheck("quantity_received", "quantity_received >= 0");
        builder.HasRestrictedReference<AmmunitionAcknowledgement, AmmunitionRequirement>(e => e.RequirementId, "requirement_id");
        builder.HasRestrictedReference<AmmunitionAcknowledgement, AmmunitionEntry>(e => e.IssueEntryId, "issue_entry_id");
        builder.HasRestrictedReference<AmmunitionAcknowledgement, User>(e => e.AcknowledgedByUserId, "acknowledged_by_user_id");
        builder.HasIndex(e => e.IssueEntryId).IsUnique().HasDatabaseName("ux_amm_acknowledgement_issue_entry_id");
    }
}

/// <summary><c>amm_document_ref</c>.</summary>
internal sealed class AmmunitionDocumentRefConfiguration : IEntityTypeConfiguration<AmmunitionDocumentRef>
{
    public void Configure(EntityTypeBuilder<AmmunitionDocumentRef> builder)
    {
        builder.ToTable("amm_document_ref");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.OwnerKind).HasTextColumn("owner_kind");
        builder.Property(e => e.OwnerId).HasTextColumn("owner_id");
        builder.Property(e => e.Title).HasTextColumn("title");
        builder.Property(e => e.Reference).HasTextColumn("reference");
        builder.Property(e => e.AddedAt).HasUtcTimestampColumn("added_at");
        builder.Property(e => e.AddedByUserId).HasTextColumn("added_by_user_id");

        builder.HasCodeCheck("owner_kind", AmmunitionDocumentOwners.All);
        builder.HasRestrictedReference<AmmunitionDocumentRef, User>(e => e.AddedByUserId, "added_by_user_id");
        builder.HasIndex(e => new { e.OwnerKind, e.OwnerId }).HasDatabaseName("ix_amm_document_ref_owner");
    }
}

/// <summary><c>amm_reconciliation</c>.</summary>
internal sealed class AmmunitionReconciliationConfiguration : IEntityTypeConfiguration<AmmunitionReconciliation>
{
    public void Configure(EntityTypeBuilder<AmmunitionReconciliation> builder)
    {
        builder.ToTable("amm_reconciliation");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReconciliationNumber).HasTextColumn("reconciliation_number");
        builder.Property(e => e.AccountId).HasTextColumn("account_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.PeriodFrom).HasTextColumn("period_from");
        builder.Property(e => e.PeriodTo).HasTextColumn("period_to");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(AmmunitionReconciliationStatuses.Declared).ValueGeneratedNever();
        builder.Property(e => e.CustodianUserId).HasTextColumn("custodian_user_id");
        builder.Property(e => e.DeclaredBalance).HasIntegerColumn("declared_balance");
        builder.Property(e => e.DeclaredRemarks).HasTextColumn("declared_remarks");
        builder.Property(e => e.DeclaredAt).HasUtcTimestampColumn("declared_at");
        builder.Property(e => e.QuartermasterUserId).HasTextColumn("quartermaster_user_id");
        builder.Property(e => e.BookBalance).HasColumnName("book_balance");
        builder.Property(e => e.UnaccountedRounds).HasColumnName("unaccounted_rounds");
        builder.Property(e => e.BalanceDifference).HasColumnName("balance_difference");
        builder.Property(e => e.ComparisonRemarks).HasTextColumn("comparison_remarks");
        builder.Property(e => e.ComparedAt).HasUtcTimestampColumn("compared_at");
        builder.Property(e => e.DiscrepancyId).HasTextColumn("discrepancy_id");
        builder.Property(e => e.CompletedAt).HasUtcTimestampColumn("completed_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("status_code", AmmunitionReconciliationStatuses.All);
        builder.HasCheck("declared_balance", "declared_balance >= 0");
        builder.HasCheck("period", "period_to >= period_from");
        builder.HasCheck("escalated_has_discrepancy", "(status_code = 'ESCALATED') = (discrepancy_id IS NOT NULL)");
        builder.HasCheck("completed_is_matched", "status_code <> 'COMPLETED' OR (discrepancy_id IS NULL AND balance_difference = 0 AND unaccounted_rounds = 0)");
        builder.HasRestrictedReference<AmmunitionReconciliation, AmmunitionAccount>(e => e.AccountId, "account_id");
        builder.HasRestrictedReference<AmmunitionReconciliation, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<AmmunitionReconciliation, User>(e => e.CustodianUserId, "custodian_user_id");
        builder.HasRestrictedReference<AmmunitionReconciliation, User>(e => e.QuartermasterUserId, "quartermaster_user_id");
        builder.HasRestrictedReference<AmmunitionReconciliation, Discrepancy>(e => e.DiscrepancyId, "discrepancy_id");
        builder.HasIndex(e => e.ReconciliationNumber).IsUnique().HasDatabaseName("ux_amm_reconciliation_reconciliation_number");
        builder.HasIndex(e => e.DiscrepancyId).IsUnique().HasFilter("discrepancy_id IS NOT NULL").HasDatabaseName("ux_amm_reconciliation_discrepancy_id");
        // one reconciliation of an account may be open (not completed or escalated) at a time
        builder.HasIndex(e => e.AccountId).IsUnique().HasFilter("status_code IN ('DECLARED','MATCHED')").HasDatabaseName("ux_amm_reconciliation_account_id_open");
        builder.HasIndex(e => new { e.UnitId, e.StatusCode }).HasDatabaseName("ix_amm_reconciliation_unit_id_status_code");
    }
}

/// <summary><c>amm_independent_check</c>.</summary>
internal sealed class AmmunitionIndependentCheckConfiguration : IEntityTypeConfiguration<AmmunitionIndependentCheck>
{
    public void Configure(EntityTypeBuilder<AmmunitionIndependentCheck> builder)
    {
        builder.ToTable("amm_independent_check");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ReconciliationId).HasTextColumn("reconciliation_id");
        builder.Property(e => e.CheckedByUserId).HasTextColumn("checked_by_user_id");
        builder.Property(e => e.CheckedAt).HasUtcTimestampColumn("checked_at");
        builder.Property(e => e.CheckedBalance).HasIntegerColumn("checked_balance");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");

        builder.HasRestrictedReference<AmmunitionIndependentCheck, AmmunitionReconciliation>(e => e.ReconciliationId, "reconciliation_id");
        builder.HasRestrictedReference<AmmunitionIndependentCheck, User>(e => e.CheckedByUserId, "checked_by_user_id");
        builder.HasIndex(e => e.ReconciliationId).IsUnique().HasDatabaseName("ux_amm_independent_check_reconciliation_id");
    }
}

/// <summary><c>amm_event</c>: append-only history.</summary>
internal sealed class AmmunitionEventConfiguration : IEntityTypeConfiguration<AmmunitionEvent>
{
    public void Configure(EntityTypeBuilder<AmmunitionEvent> builder)
    {
        builder.ToTable("amm_event");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.RequirementId).HasTextColumn("requirement_id");
        builder.Property(e => e.AccountId).HasTextColumn("account_id");
        builder.Property(e => e.ReconciliationId).HasTextColumn("reconciliation_id");
        builder.Property(e => e.ActionCode).HasTextColumn("action_code");
        builder.Property(e => e.FromStatus).HasTextColumn("from_status");
        builder.Property(e => e.ToStatus).HasTextColumn("to_status");
        builder.Property(e => e.ActorUserId).HasTextColumn("actor_user_id");
        builder.Property(e => e.Detail).HasTextColumn("detail");
        builder.Property(e => e.At).HasUtcTimestampColumn("at");

        builder.HasRestrictedReference<AmmunitionEvent, User>(e => e.ActorUserId, "actor_user_id");
        builder.HasIndex(e => new { e.RequirementId, e.At }).HasDatabaseName("ix_amm_event_requirement_id_at");
        builder.HasIndex(e => new { e.ReconciliationId, e.At }).HasDatabaseName("ix_amm_event_reconciliation_id_at");
        builder.HasIndex(e => new { e.AccountId, e.At }).HasDatabaseName("ix_amm_event_account_id_at");
    }
}
