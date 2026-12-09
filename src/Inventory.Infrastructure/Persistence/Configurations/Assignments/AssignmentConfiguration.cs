using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Assignments;

/// <summary>T37 <c>asg_assignment</c>.</summary>
internal sealed class AssignmentConfiguration : IEntityTypeConfiguration<Assignment>
{
    public void Configure(EntityTypeBuilder<Assignment> builder)
    {
        builder.ToTable("asg_assignment");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.AssignmentNumber).HasTextColumn("assignment_number");
        builder.Property(e => e.AssignmentTypeCode).HasTextColumn("assignment_type_code");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.TeamId).HasTextColumn("team_id");
        builder.Property(e => e.ResponsiblePersonId).HasTextColumn("responsible_person_id");
        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.IssueDocumentId).HasTextColumn("issue_document_id");
        builder.Property(e => e.StartDate).HasTextColumn("start_date");
        builder.Property(e => e.ExpectedEndDate).HasTextColumn("expected_end_date");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code").HasDefaultValue(AssignmentStatuses.Pending).ValueGeneratedNever();
        builder.Property(e => e.ClosedAt).HasUtcTimestampColumn("closed_at");
        builder.Property(e => e.AuthorizationReference).HasTextColumn("authorization_reference");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.Property(e => e.CreatedByUserId).HasTextColumn("created_by_user_id");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("assignment_type_code", AssignmentTypes.All);
        builder.HasPeriodCheck("start_date", "expected_end_date");
        builder.HasCodeCheck("status_code", AssignmentStatuses.All);
        builder.HasCheck("closed_at", "status_code <> 'CLOSED' OR closed_at IS NOT NULL");
        builder.HasCheck(
            "assignee",
            "(assignment_type_code = 'INDIVIDUAL' AND person_id IS NOT NULL AND team_id IS NULL) OR "
            + "(assignment_type_code = 'TEAM' AND team_id IS NOT NULL AND person_id IS NULL AND responsible_person_id IS NOT NULL)");

        builder.HasRestrictedReference<Assignment, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<Assignment, Team>(e => e.TeamId, "team_id");
        builder.HasRestrictedReference<Assignment, Person>(e => e.ResponsiblePersonId, "responsible_person_id");
        builder.HasRestrictedReference<Assignment, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Assignment, TransactionDocument>(e => e.IssueDocumentId, "issue_document_id");
        builder.HasRestrictedReference<Assignment, User>(e => e.CreatedByUserId, "created_by_user_id");

        builder.HasIndex(e => e.AssignmentNumber).IsUnique().HasDatabaseName("ux_asg_assignment_assignment_number");
        builder.HasIndex(e => e.IssueDocumentId).IsUnique().HasDatabaseName("ux_asg_assignment_issue_document_id");
        builder.HasIndex(e => new { e.StatusCode, e.ExpectedEndDate }).HasDatabaseName("ix_asg_assignment_status_code_expected_end_date");
        builder.HasIndex(e => e.PersonId).HasDatabaseName("ix_asg_assignment_person_id");
        builder.HasIndex(e => e.TeamId).HasDatabaseName("ix_asg_assignment_team_id");
    }
}
