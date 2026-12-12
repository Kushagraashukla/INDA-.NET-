namespace Inventory.Domain.Modules.Inventory;

/// <summary>
/// Optional catalogue picture of an item type (table <c>inv_item_image</c>), uploaded by a catalogue manager
/// who states where it comes from. One per item type; kept in the database so backups include it.
/// </summary>
public sealed class ItemImage
{
    public const int MaxBytes = 1_048_576;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ItemTypeId { get; set; }

    public required string ContentType { get; set; }

    public required byte[] Content { get; set; }

    /// <summary>Source and permission to use the picture, as stated by the uploader.</summary>
    public required string SourceNote { get; set; }

    public Guid UploadedByUserId { get; set; }

    public DateTime UploadedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}
