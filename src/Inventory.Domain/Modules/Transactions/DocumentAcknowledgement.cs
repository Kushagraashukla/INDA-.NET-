namespace Inventory.Domain.Modules.Transactions;

/// <summary>
/// The receiving party's acknowledgement of a receipt, issue or return (table <c>trx_document_acknowledgement</c>; Kote SOP
/// #52, #58, #64). Receipts against a dispatch keep using the acknowledgement columns of the document. One acknowledgement per
/// document; it is append-only. For an issue or return the acknowledging person (the soldier) is recorded together with the
/// user who recorded it (the second party).
/// </summary>
public sealed class DocumentAcknowledgement
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DocumentId { get; set; }

    /// <summary>The user who recorded the acknowledgement.</summary>
    public Guid AcknowledgedByUserId { get; set; }

    /// <summary>The person who acknowledged (the soldier); null for a receipt acknowledged by the receiving authority's own login.</summary>
    public Guid? PersonId { get; set; }

    public DateTime AcknowledgedAt { get; set; }
}
