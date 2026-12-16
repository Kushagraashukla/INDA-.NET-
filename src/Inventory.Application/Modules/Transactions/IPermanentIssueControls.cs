namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// What Transactions must know about W1 (permanent issue) without depending on the Demands module (events go up, ADR-02):
/// an ISSUE document that is the voucher of a W1 handover can only move through the handover steps, and a reserved serial can
/// be issued only on its own voucher. Implemented by the persistence layer.
/// </summary>
public interface IPermanentIssueControls
{
    /// <summary>The document is the voucher of a handover that is not cancelled.</summary>
    Task<bool> IsHandoverVoucherAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>The serial has an active reservation and the document is not the voucher of that demand's handover.</summary>
    Task<bool> IsReservedForAnotherAsync(Guid serializedItemId, Guid documentId, CancellationToken cancellationToken);
}
