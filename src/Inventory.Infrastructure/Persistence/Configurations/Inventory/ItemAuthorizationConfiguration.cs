using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>
/// T29 <c>inv_authorization</c> (DATABASE_DESIGN §4.5). Period overlap is rejected by the trigger
/// <c>trg_inv_authorization_no_overlap</c> (<see cref="SchemaSql"/>).
/// </summary>
internal sealed class ItemAuthorizationConfiguration : IEntityTypeConfiguration<ItemAuthorization>
{
    public void Configure(EntityTypeBuilder<ItemAuthorization> builder)
    {
        builder.ToTable("inv_authorization");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.UnitId).HasTextColumn("unit_id");
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.AuthorizedQuantity).HasIntegerColumn("authorized_quantity");
        builder.HasCheck("authorized_quantity", "authorized_quantity >= 0");
        builder.Property(e => e.EffectiveFrom).HasTextColumn("effective_from");
        builder.Property(e => e.EffectiveTo).HasTextColumn("effective_to");
        builder.HasPeriodCheck("effective_from", "effective_to");
        builder.Property(e => e.AuthorityReference).HasTextColumn("authority_reference");
        builder.Property(e => e.Remarks).HasTextColumn("remarks");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<ItemAuthorization, Unit>(e => e.UnitId, "unit_id");
        builder.HasRestrictedReference<ItemAuthorization, ItemType>(e => e.ItemTypeId, "item_type_id");

        builder.HasIndex(e => new { e.UnitId, e.ItemTypeId, e.EffectiveFrom }).IsUnique()
            .HasDatabaseName("ux_inv_authorization_unit_id_item_type_id_effective_from");
    }
}
