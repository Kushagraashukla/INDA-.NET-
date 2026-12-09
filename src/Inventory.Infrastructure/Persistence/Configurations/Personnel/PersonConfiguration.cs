using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Personnel;

/// <summary>T11 <c>per_person</c> (DATABASE_DESIGN §4.3).</summary>
internal sealed class PersonConfiguration : IEntityTypeConfiguration<Person>
{
    public void Configure(EntityTypeBuilder<Person> builder)
    {
        builder.ToTable("per_person");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.PersonnelNumber).HasTextColumn("personnel_number")
            .UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.Property(e => e.FullName).HasTextColumn("full_name");
        builder.Property(e => e.FullNameLocal).HasTextColumn("full_name_local");
        builder.Property(e => e.RankValueId).HasTextColumn("rank_value_id");
        builder.Property(e => e.CategoryValueId).HasTextColumn("category_value_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code")
            .HasDefaultValue(PersonStatuses.Active).ValueGeneratedNever();
        builder.HasCodeCheck("status_code", PersonStatuses.All);
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<Person, LookupValue>(e => e.RankValueId, "rank_value_id");
        builder.HasRestrictedReference<Person, LookupValue>(e => e.CategoryValueId, "category_value_id");

        builder.HasIndex(e => e.PersonnelNumber).IsUnique().HasDatabaseName("ux_per_person_personnel_number");
        builder.HasIndex(e => e.FullName).HasDatabaseName("ix_per_person_full_name");
    }
}
