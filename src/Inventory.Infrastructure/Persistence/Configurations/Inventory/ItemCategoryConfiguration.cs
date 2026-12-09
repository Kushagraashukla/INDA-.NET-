using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>T24 <c>inv_item_category</c> (DATABASE_DESIGN §4.5).</summary>
internal sealed class ItemCategoryConfiguration : IEntityTypeConfiguration<ItemCategory>
{
    public void Configure(EntityTypeBuilder<ItemCategory> builder)
    {
        builder.ToTable("inv_item_category");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.ParentCategoryId).HasTextColumn("parent_category_id");
        builder.HasCheck("parent_not_self", "parent_category_id IS NULL OR parent_category_id <> id");
        builder.Property(e => e.CategoryCode).HasTextColumn("category_code");
        builder.Property(e => e.Name).HasTextColumn("name");
        builder.Property(e => e.NameLocal).HasTextColumn("name_local");
        builder.Property(e => e.SortOrder).HasIntegerColumn("sort_order").HasDefaultValue(0).ValueGeneratedNever();
        builder.HasBooleanColumn(e => e.IsActive, "is_active", defaultValue: true);
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<ItemCategory, ItemCategory>(e => e.ParentCategoryId, "parent_category_id");

        builder.HasIndex(e => e.CategoryCode).IsUnique().HasDatabaseName("ux_inv_item_category_category_code");
        builder.HasIndex(e => e.ParentCategoryId).HasDatabaseName("ix_inv_item_category_parent_category_id");
    }
}
