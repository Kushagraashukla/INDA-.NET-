using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Personnel;

/// <summary>T14 <c>per_team_member</c> (DATABASE_DESIGN §4.3).</summary>
internal sealed class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> builder)
    {
        builder.ToTable("per_team_member");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.TeamId).HasTextColumn("team_id");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.FromDate).HasTextColumn("from_date");
        builder.Property(e => e.ToDate).HasTextColumn("to_date");
        builder.HasPeriodCheck("from_date", "to_date");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<TeamMember, Team>(e => e.TeamId, "team_id");
        builder.HasRestrictedReference<TeamMember, Person>(e => e.PersonId, "person_id");

        builder.HasIndex(e => new { e.TeamId, e.PersonId, e.FromDate }).IsUnique()
            .HasDatabaseName("ux_per_team_member_team_id_person_id_from_date");
        builder.HasIndex(e => e.PersonId).HasDatabaseName("ix_per_team_member_person_id");
    }
}
