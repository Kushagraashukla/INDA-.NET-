using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>
/// T26 <c>inv_serialized_item</c> (DATABASE_DESIGN §4.5). "Type must be SERIALIZED" is a trigger
/// (<see cref="SchemaSql"/>).
/// </summary>
internal sealed class SerializedItemConfiguration : IEntityTypeConfiguration<SerializedItem>
{
    public void Configure(EntityTypeBuilder<SerializedItem> builder)
    {
        builder.ToTable("inv_serialized_item");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.SerialNumber).HasTextColumn("serial_number").UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.Property(e => e.ChargeStatusCode).HasTextColumn("charge_status_code")
            .HasDefaultValue(ChargeStatuses.Pending).ValueGeneratedNever();
        builder.HasCodeCheck("charge_status_code", ChargeStatuses.All);
        builder.Property(e => e.ServiceabilityCode).HasTextColumn("serviceability_code")
            .HasDefaultValue(Serviceabilities.Serviceable).ValueGeneratedNever();
        builder.HasCodeCheck("serviceability_code", Serviceabilities.All);
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<SerializedItem, ItemType>(e => e.ItemTypeId, "item_type_id");

        builder.HasIndex(e => new { e.ItemTypeId, e.SerialNumber }).IsUnique()
            .HasDatabaseName("ux_inv_serialized_item_item_type_id_serial_number");
        builder.HasIndex(e => e.ChargeStatusCode).HasDatabaseName("ix_inv_serialized_item_charge_status_code");
        builder.HasIndex(e => e.ServiceabilityCode).HasDatabaseName("ix_inv_serialized_item_serviceability_code");
    }
}
