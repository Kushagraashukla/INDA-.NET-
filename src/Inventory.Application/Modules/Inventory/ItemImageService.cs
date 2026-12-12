using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Inventory;

namespace Inventory.Application.Modules.Inventory;

public sealed record ItemImageFile(string ContentType, byte[] Content, string SourceNote, DateTime UploadedAt);

/// <summary>
/// Optional catalogue pictures. Any signed-in user may view them (they are catalogue reference data);
/// only a catalogue manager uploads or replaces one, stating its source. The bytes must really be a PNG or
/// JPEG of at most 1 MB: the declared type is not trusted.
/// </summary>
public sealed class ItemImageService(IInventoryData data, IAccessControl access, IUnitOfWork unitOfWork, IClock clock)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF];

    public async Task<ItemImageFile> GetAsync(Guid itemTypeId, CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var image = Guard.Found(await data.FindImageAsync(itemTypeId, cancellationToken).ConfigureAwait(false), "Item image", itemTypeId);
        return new ItemImageFile(image.ContentType, image.Content, image.SourceNote, image.UploadedAt);
    }

    public async Task SetAsync(Guid itemTypeId, byte[] content, string sourceNote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Found(await data.FindItemTypeAsync(itemTypeId, cancellationToken).ConfigureAwait(false), "Item type", itemTypeId);
        Guard.Rule(content.Length is > 0 and <= ItemImage.MaxBytes, "inv.image.size", "The picture must be at most 1 MB.");
        var type = content.AsSpan().StartsWith(Png) ? "image/png" : content.AsSpan().StartsWith(Jpeg) ? "image/jpeg" : null;
        Guard.Rule(type is not null, "inv.image.type", "Only PNG or JPEG pictures are accepted.");
        var note = Guard.Required(sourceNote, "Source of the picture");

        var image = await data.FindImageAsync(itemTypeId, cancellationToken).ConfigureAwait(false);
        if (image is null)
        {
            data.Add(new ItemImage { ItemTypeId = itemTypeId, ContentType = type!, Content = content, SourceNote = note, UploadedByUserId = user, UploadedAt = clock.UtcNow });
        }
        else
        {
            (image.ContentType, image.Content, image.SourceNote, image.UploadedByUserId, image.UploadedAt) = (type!, content, note, user, clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
