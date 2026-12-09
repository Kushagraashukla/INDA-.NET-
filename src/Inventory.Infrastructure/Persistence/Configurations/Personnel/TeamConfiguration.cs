using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Personnel;

/// <summary>T13 <c>per_team</c> (DATABASE_DESIGN §4.3).</summary>
internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("per_team");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.TeamCode).HasTextColumn("team_code");
        builder.Property(e => e.Name).HasTextColumn("name");
        builder.Property(e => e.LeaderPersonId).HasTextColumn("leader_person_id");
        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<Team, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<Team, Person>(e => e.LeaderPersonId, "leader_person_id");

        builder.HasIndex(e => new { e.UnitId, e.TeamCode }).IsUnique().HasDatabaseName("ux_per_team_unit_id_team_code");
    }
}
