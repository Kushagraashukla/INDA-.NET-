using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Organization;

/// <summary>T09 <c>org_store</c> (DATABASE_DESIGN §4.2).</summary>
internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("org_store");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.StoreCode)
            .HasColumnName("store_code")
            .HasColumnType("TEXT")
            .UseCollation(SchemaConventions.CaseInsensitiveCollation)
            .IsRequired();

        builder.Property(e => e.Name)
            .HasColumnName("name")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.UnitId)
            .HasColumnName("unit_id")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.LocationId)
            .HasColumnName("location_id")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.StoreTypeValueId)
            .HasColumnName("store_type_value_id")
            .HasColumnType("TEXT");

        builder.Property(e => e.CustodianAppointmentId)
            .HasColumnName("custodian_appointment_id")
            .HasColumnType("TEXT");

        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasOne(e => e.Unit)
            .WithMany()
            .HasForeignKey(e => e.UnitId)
            .HasConstraintName("fk_org_store_unit_id")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Location)
            .WithMany()
            .HasForeignKey(e => e.LocationId)
            .HasConstraintName("fk_org_store_location_id")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Lookup list STORE_TYPE; that the value belongs to this list is checked by the application.
        builder.HasOne(e => e.StoreTypeValue)
            .WithMany()
            .HasForeignKey(e => e.StoreTypeValueId)
            .HasConstraintName("fk_org_store_store_type_value_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.CustodianAppointment)
            .WithMany()
            .HasForeignKey(e => e.CustodianAppointmentId)
            .HasConstraintName("fk_org_store_custodian_appointment_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.StoreCode)
            .IsUnique()
            .HasDatabaseName("ux_org_store_store_code");

        builder.HasIndex(e => e.UnitId)
            .HasDatabaseName("ix_org_store_unit_id");

        builder.HasIndex(e => e.LocationId)
            .HasDatabaseName("ix_org_store_location_id");
    }
}
