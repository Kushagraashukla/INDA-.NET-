using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Inventory;

/// <summary><c>inv_item_image</c>: one optional PNG or JPEG per item type.</summary>
internal sealed class ItemImageConfiguration : IEntityTypeConfiguration<ItemImage>
{
    public void Configure(EntityTypeBuilder<ItemImage> builder)
    {
        builder.ToTable("inv_item_image");
        builder.HasGuidPrimaryKey(e => e.Id);
        builder.Property(e => e.ItemTypeId).HasTextColumn("item_type_id");
        builder.Property(e => e.ContentType).HasTextColumn("content_type");
        builder.Property(e => e.Content).HasColumnName("content").HasColumnType("BLOB");
        builder.Property(e => e.SourceNote).HasTextColumn("source_note");
        builder.Property(e => e.UploadedByUserId).HasTextColumn("uploaded_by_user_id");
        builder.Property(e => e.UploadedAt).HasUtcTimestampColumn("uploaded_at");
        builder.HasRowVersion(e => e.RowVersion);
        builder.HasCheck("content_type", "content_type IN ('image/png','image/jpeg')");
        builder.HasCheck("content_size", "length(content) BETWEEN 1 AND 1048576");
        builder.HasCheck("source_note", "length(trim(source_note)) > 0");

        builder.HasRestrictedReference<ItemImage, ItemType>(e => e.ItemTypeId, "item_type_id");
        builder.HasRestrictedReference<ItemImage, User>(e => e.UploadedByUserId, "uploaded_by_user_id");
        builder.HasIndex(e => e.ItemTypeId).IsUnique().HasDatabaseName("ux_inv_item_image_item_type_id");
    }
}
