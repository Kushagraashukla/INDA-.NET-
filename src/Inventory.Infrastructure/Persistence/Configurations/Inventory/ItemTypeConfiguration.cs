using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>T25 <c>inv_item_type</c> (DATABASE_DESIGN §4.5).</summary>
internal sealed class ItemTypeConfiguration : IEntityTypeConfiguration<ItemType>
{
    public void Configure(EntityTypeBuilder<ItemType> builder)
    {
        builder.ToTable("inv_item_type");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Ignore(e => e.IsSerialized);
        builder.Ignore(e => e.IsAmmunition);
        builder.Ignore(e => e.EffectiveSerialPolicy);

        builder.Property(e => e.CategoryId).HasTextColumn("category_id");
        builder.Property(e => e.ItemCode).HasTextColumn("item_code").UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.Property(e => e.Nomenclature).HasTextColumn("nomenclature");
        builder.Property(e => e.NomenclatureLocal).HasTextColumn("nomenclature_local");
        builder.Property(e => e.PartNumber).HasTextColumn("part_number");
        builder.Property(e => e.TrackingModeCode).HasTextColumn("tracking_mode_code");
        builder.HasCodeCheck("tracking_mode_code", TrackingModes.All);
        // No CHECK on serial_policy: SQLite would rebuild the table (and drop its triggers) to add one; the domain rule validates the pair.
        builder.Property(e => e.SerialPolicyCode).HasTextColumn("serial_policy").HasDefaultValue(SerialPolicies.Required);
        builder.HasBooleanColumn(e => e.IsLotTracked, "is_lot_tracked", defaultValue: false);
        builder.HasBooleanColumn(e => e.IsConsumable, "is_consumable", defaultValue: false);
        builder.HasBooleanColumn(e => e.RequiresCaseReturn, "requires_case_return", defaultValue: false);
        builder.Property(e => e.UnitOfMeasureValueId).HasTextColumn("unit_of_measure_value_id");
        builder.HasBooleanColumn(e => e.IsControlled, "is_controlled", defaultValue: false);
        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.Property(e => e.AssetPrefix).HasTextColumn("asset_prefix");
        builder.Property(e => e.Manufacturer).HasTextColumn("manufacturer");
        builder.Property(e => e.Calibre).HasTextColumn("calibre");
        builder.Property(e => e.Description).HasTextColumn("description");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCheck("serialized_flags", "tracking_mode_code = 'QUANTITY' OR (is_lot_tracked = 0 AND is_consumable = 0)");
        builder.HasCheck("case_return", "requires_case_return = 0 OR is_consumable = 1");

        builder.HasRestrictedReference<ItemType, ItemCategory>(e => e.CategoryId, "category_id");
        builder.HasRestrictedReference<ItemType, LookupValue>(e => e.UnitOfMeasureValueId, "unit_of_measure_value_id");

        builder.HasIndex(e => e.ItemCode).IsUnique().HasDatabaseName("ux_inv_item_type_item_code");
        builder.HasIndex(e => e.AssetPrefix).IsUnique().HasFilter("asset_prefix IS NOT NULL").HasDatabaseName("ux_inv_item_type_asset_prefix");
    }
}
