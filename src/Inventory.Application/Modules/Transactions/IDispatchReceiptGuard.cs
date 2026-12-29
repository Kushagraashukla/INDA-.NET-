namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// What Transactions must know about W6 (transfer) without depending on the Demands module (events go up, ADR-02): a dispatch that
/// belongs to a transfer request is received only through that request (the consignee's signed acknowledgement), never through the
/// general "incoming dispatches" route. Implemented by the persistence layer.
/// </summary>
public interface IDispatchReceiptGuard
{
    /// <summary>The dispatch document is the voucher of a transfer request.</summary>
    Task<bool> IsTransferDispatchAsync(Guid dispatchDocumentId, CancellationToken cancellationToken);
}
