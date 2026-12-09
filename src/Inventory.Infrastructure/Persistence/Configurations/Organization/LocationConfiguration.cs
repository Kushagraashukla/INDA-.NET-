using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Organization;

/// <summary>T08 <c>org_location</c> (DATABASE_DESIGN §4.2).</summary>
internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("org_location");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.LocationCode)
            .HasColumnName("location_code")
            .HasColumnType("TEXT")
            .UseCollation(SchemaConventions.CaseInsensitiveCollation)
            .IsRequired();

        builder.Property(e => e.Name)
            .HasColumnName("name")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.Description)
            .HasColumnName("description")
            .HasColumnType("TEXT");

        builder.Property(e => e.ResponsibleUnitId)
            .HasColumnName("responsible_unit_id")
            .HasColumnType("TEXT");

        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasOne(e => e.ResponsibleUnit)
            .WithMany()
            .HasForeignKey(e => e.ResponsibleUnitId)
            .HasConstraintName("fk_org_location_responsible_unit_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.LocationCode)
            .IsUnique()
            .HasDatabaseName("ux_org_location_location_code");
    }
}
