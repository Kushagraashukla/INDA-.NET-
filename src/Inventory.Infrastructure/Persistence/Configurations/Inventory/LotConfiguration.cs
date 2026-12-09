using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>
/// T28 <c>inv_lot</c> (DATABASE_DESIGN §4.5). "Type must be lot-tracked" is a trigger (<see cref="SchemaSql"/>).
/// </summary>
internal sealed class LotConfiguration : IEntityTypeConfiguration<Lot>
{
    public void Configure(EntityTypeBuilder<Lot> builder)
    {
        builder.ToTable("inv_lot");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.LotNumber).HasTextColumn("lot_number").UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.Property(e => e.ManufactureDate).HasTextColumn("manufacture_date");
        builder.Property(e => e.ExpiryDate).HasTextColumn("expiry_date");
        builder.HasCheck("expiry_date", "expiry_date IS NULL OR manufacture_date IS NULL OR expiry_date >= manufacture_date");
        builder.Property(e => e.LotStatusCode).HasTextColumn("lot_status_code")
            .HasDefaultValue(LotStatuses.Active).ValueGeneratedNever();
        builder.HasCodeCheck("lot_status_code", LotStatuses.All);
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<Lot, ItemType>(e => e.ItemTypeId, "item_type_id");

        builder.HasIndex(e => new { e.ItemTypeId, e.LotNumber }).IsUnique().HasDatabaseName("ux_inv_lot_item_type_id_lot_number");
        builder.HasIndex(e => e.ExpiryDate).HasDatabaseName("ix_inv_lot_expiry_date");
    }
}
