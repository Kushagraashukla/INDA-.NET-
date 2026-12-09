using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Personnel;

/// <summary>T16 <c>per_flag</c> (DATABASE_DESIGN §4.3).</summary>
internal sealed class PersonnelFlagConfiguration : IEntityTypeConfiguration<PersonnelFlag>
{
    public void Configure(EntityTypeBuilder<PersonnelFlag> builder)
    {
        builder.ToTable("per_flag");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.FlagTypeValueId).HasTextColumn("flag_type_value_id");
        builder.Property(e => e.Reason).HasTextColumn("reason");
        builder.Property(e => e.RaisedAt).HasUtcTimestampColumn("raised_at");
        builder.Property(e => e.ClearedAt).HasUtcTimestampColumn("cleared_at");
        builder.Property(e => e.ClearanceRemarks).HasTextColumn("clearance_remarks");
        builder.HasPeriodCheck("raised_at", "cleared_at");
        builder.HasCheck("clearance_remarks", "cleared_at IS NULL OR clearance_remarks IS NOT NULL");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<PersonnelFlag, Person>(e => e.PersonId, "person_id");
        builder.HasRestrictedReference<PersonnelFlag, LookupValue>(e => e.FlagTypeValueId, "flag_type_value_id");

        builder.HasIndex(e => e.PersonId).HasFilter("cleared_at IS NULL").HasDatabaseName("ix_per_flag_person_id_open");
    }
}
