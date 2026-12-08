using Inventory.Domain.Modules.Administration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Administration;

/// <summary>T03 <c>adm_lookup_list</c> (DATABASE_DESIGN §4.1).</summary>
internal sealed class LookupListConfiguration : IEntityTypeConfiguration<LookupList>
{
    public void Configure(EntityTypeBuilder<LookupList> builder)
    {
        builder.ToTable("adm_lookup_list");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.ListCode)
            .HasColumnName("list_code")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.Name)
            .HasColumnName("name")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.Description)
            .HasColumnName("description")
            .HasColumnType("TEXT");

        builder.HasBooleanColumn(e => e.IsSystem, "is_system", defaultValue: false);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasIndex(e => e.ListCode)
            .IsUnique()
            .HasDatabaseName("ux_adm_lookup_list_list_code");

        // The one-to-many relationship to adm_lookup_value is configured in LookupValueConfiguration.
    }
}
