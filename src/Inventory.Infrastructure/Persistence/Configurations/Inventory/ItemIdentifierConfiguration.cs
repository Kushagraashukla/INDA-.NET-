using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>T27 <c>inv_item_identifier</c> (DATABASE_DESIGN §4.5).</summary>
internal sealed class ItemIdentifierConfiguration : IEntityTypeConfiguration<ItemIdentifier>
{
    public void Configure(EntityTypeBuilder<ItemIdentifier> builder)
    {
        builder.ToTable("inv_item_identifier");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.SerializedItemId).HasTextColumn("serialized_item_id");
        builder.Property(e => e.IdentifierTypeValueId).HasTextColumn("identifier_type_value_id");
        builder.Property(e => e.IdentifierValue).HasTextColumn("identifier_value").UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<ItemIdentifier, SerializedItem>(e => e.SerializedItemId, "serialized_item_id");
        builder.HasRestrictedReference<ItemIdentifier, LookupValue>(e => e.IdentifierTypeValueId, "identifier_type_value_id");

        builder.HasIndex(e => new { e.SerializedItemId, e.IdentifierTypeValueId }).IsUnique()
            .HasDatabaseName("ux_inv_item_identifier_serialized_item_id_identifier_type_value_id");
        builder.HasIndex(e => new { e.IdentifierTypeValueId, e.IdentifierValue }).IsUnique()
            .HasDatabaseName("ux_inv_item_identifier_identifier_type_value_id_identifier_value");
    }
}
