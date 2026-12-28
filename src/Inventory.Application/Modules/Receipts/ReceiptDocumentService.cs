using System.Security.Cryptography;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Receipts;

namespace Inventory.Application.Modules.Receipts;

/// <summary>
/// Supporting documents of an expected receipt, stored in the database. The Quartermaster who registers receipts attaches and removes them until the
/// receipt is accepted; anyone who may read the receipt can view or download them. The file's real content decides its type (PDF, JPEG or PNG), never its name.
/// </summary>
public sealed class ReceiptDocumentService(IReceiptData data, IAccessControl access, IUnitOfWork unitOfWork, IClock clock)
{
    private static readonly byte[] Pdf = [0x25, 0x50, 0x44, 0x46, 0x2D];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF];

    /// <summary>The type of the file from its first bytes, or null when it is not a PDF, JPEG or PNG.</summary>
    public static string? DetectType(ReadOnlySpan<byte> content) =>
        content.StartsWith(Pdf) ? "application/pdf" : content.StartsWith(Png) ? "image/png" : content.StartsWith(Jpeg) ? "image/jpeg" : null;

    public Task<Guid> UploadAsync(Guid receiptId, string fileName, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var receipt = Guard.Found(await data.FindAsync(receiptId, ct).ConfigureAwait(false), "Receipt", receiptId);
            await access.DemandAsync(PermissionCatalog.ReceiptRegister, receipt.UnitId, ct).ConfigureAwait(false);
            var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
            Guard.Rule(IsOpenForAttachments(receipt), "rcp.attachment.state", "Documents can be added or removed only before the Quartermaster accepts the receipt.");
            Guard.Rule(content.Length > 0, "rcp.attachment.empty", "The file is empty.");
            Guard.Rule(content.Length <= ReceiptAttachmentRules.MaxBytes, "rcp.attachment.size", "A document can be at most 10 MB.");
            var type = DetectType(content);
            Guard.Rule(type is not null, "rcp.attachment.type", "Only PDF, JPG or PNG documents are accepted.");
            var name = CleanName(fileName);
            Guard.Rule(await data.AttachmentCountAsync(receipt.Id, ct).ConfigureAwait(false) < ReceiptAttachmentRules.MaxPerReceipt, "rcp.attachment.count",
                $"A receipt can have at most {ReceiptAttachmentRules.MaxPerReceipt} documents.");
            var hash = Convert.ToHexStringLower(SHA256.HashData(content));

            var attachment = new ReceiptAttachment
            {
                ReceiptId = receipt.Id, FileName = name, ContentType = type!, SizeBytes = content.Length, Sha256 = hash, Content = content, UploadedByUserId = user, UploadedAt = clock.UtcNow,
            };
            data.Add(attachment);
            receipt.UpdatedAt = clock.UtcNow;
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return attachment.Id;
        }, cancellationToken);
    }

    /// <summary>Marks the document removed (the file and who removed it, when and why stay on record).</summary>
    public Task RemoveAsync(Guid receiptId, Guid attachmentId, string? reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var receipt = Guard.Found(await data.FindAsync(receiptId, ct).ConfigureAwait(false), "Receipt", receiptId);
            await access.DemandAsync(PermissionCatalog.ReceiptRegister, receipt.UnitId, ct).ConfigureAwait(false);
            var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
            Guard.Rule(IsOpenForAttachments(receipt), "rcp.attachment.state", "Documents can be added or removed only before the Quartermaster accepts the receipt.");
            var attachment = Guard.Found(await data.FindAttachmentAsync(receipt.Id, attachmentId, ct).ConfigureAwait(false), "Document", attachmentId);
            Guard.Rule(attachment.RemovedAt is null, "rcp.attachment.removed", "This document has already been removed.");
            attachment.RemovedAt = clock.UtcNow;
            attachment.RemovedByUserId = user;
            attachment.RemoveReason = Guard.Optional(reason);
            receipt.UpdatedAt = clock.UtcNow;
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    internal static bool IsOpenForAttachments(ExpectedReceipt receipt) => IsOpenForAttachments(receipt.StatusCode, receipt.AcceptedAt);

    internal static bool IsOpenForAttachments(string statusCode, DateTime? acceptedAt) => statusCode != ReceiptStatuses.Cancelled && acceptedAt is null;

    private static string CleanName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/')).Trim();
        foreach (var bad in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(bad, '_');
        }

        Guard.Rule(name.Length > 0, "rcp.attachment.name", "The file needs a name.");
        return name.Length > 150 ? name[..150] : name;
    }
}
