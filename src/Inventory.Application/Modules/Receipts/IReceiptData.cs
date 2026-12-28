using Inventory.Domain.Modules.Receipts;

namespace Inventory.Application.Modules.Receipts;

/// <summary>Persistence port of the Receipts module. <c>Find…</c> methods return tracked entities.</summary>
public interface IReceiptData
{
    Task<ExpectedReceipt?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<BoardSetting?> EffectiveSettingAsync(Guid unitId, DateOnly day, CancellationToken cancellationToken);

    Task<BoardSetting?> LatestSettingAsync(Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<BoardSettingMember>> SettingMembersAsync(Guid settingId, CancellationToken cancellationToken);

    /// <summary>People who hold the appointment on the date (substantive and acting), ordered by name.</summary>
    Task<IReadOnlyList<Guid>> AppointmentHolderIdsAsync(Guid appointmentId, DateOnly day, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReceiptBoardMember>> MembersAsync(Guid receiptId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReceiptCheck>> ChecksAsync(Guid receiptId, CancellationToken cancellationToken);

    Task<ReceiptCheck?> FindCheckAsync(Guid receiptId, string checkCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReceiptListItem>> ListAsync(ReceiptListFilter filter, CancellationToken cancellationToken);

    /// <summary>Read model for the workspace (no actions or blockers; the caller adds them).</summary>
    Task<ReceiptDetail?> DetailAsync(Guid id, CancellationToken cancellationToken);

    Task<BoardSettingView?> SettingViewAsync(Guid settingId, CancellationToken cancellationToken);

    Task<Domain.Modules.Inventory.SerializedItem?> FindSerialAsync(Guid itemTypeId, string serialNumber, CancellationToken cancellationToken);

    Task<Guid?> FindLotIdAsync(Guid itemTypeId, string lotNumber, CancellationToken cancellationToken);

    /// <summary>Whether the serialized item is currently held (quantity above zero) anywhere.</summary>
    Task<bool> SerialInStockAsync(Guid serializedItemId, CancellationToken cancellationToken);

    /// <summary>Whether the serialized item is on a line of another document that is still open (draft, submitted or approved).</summary>
    Task<bool> SerialOnOpenDocumentAsync(Guid serializedItemId, Guid? exceptDocumentId, CancellationToken cancellationToken);

    Task<ReceiptVoucherView> VoucherAsync(Guid receiptId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExpectedReceiptLine>> ExpectedLinesAsync(Guid receiptId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReceiptDiscrepancyView>> DiscrepanciesAsync(Guid receiptId, CancellationToken cancellationToken);

    /// <summary>Active users holding the role on the date in the unit (or a unit above it with sub-units included).</summary>
    Task<IReadOnlyList<Guid>> RoleHolderUserIdsAsync(string roleCode, Guid unitId, DateOnly day, CancellationToken cancellationToken);

    Task<bool> NotificationExistsAsync(string dedupeKey, CancellationToken cancellationToken);

    /// <summary>The unit's configured checks (tracked), active ones first in order; <paramref name="activeOnly"/> hides retired checks.</summary>
    Task<IReadOnlyList<CheckDefinition>> DefinitionsAsync(Guid unitId, bool activeOnly, CancellationToken cancellationToken);

    /// <summary>The checks copied onto the receipt (tracked), in order.</summary>
    Task<IReadOnlyList<ReceiptCheckDef>> ReceiptCheckDefsAsync(Guid receiptId, CancellationToken cancellationToken);

    Task<CheckDecision?> FindDecisionAsync(Guid receiptCheckDefId, Guid personId, CancellationToken cancellationToken);

    Task<ReceiptAttachment?> FindAttachmentAsync(Guid receiptId, Guid attachmentId, CancellationToken cancellationToken);

    Task<int> AttachmentCountAsync(Guid receiptId, CancellationToken cancellationToken);

    void Add(object entity);
}
