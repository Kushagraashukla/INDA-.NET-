namespace Inventory.Domain.Modules.Transactions;

/// <summary>
/// Reconciliation and closure of a posted document (table <c>trx_document_closure</c>, Kote SOP register 24 "date of reconciliation/closure").
/// A posted document is frozen, so the two later steps are recorded here: reconciled (physical against documentary) then closed.
/// </summary>
public sealed class DocumentClosure
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DocumentId { get; set; }

    public DateTime ReconciledAt { get; set; }

    public Guid ReconciledByUserId { get; set; }

    public DateTime? ClosedAt { get; set; }

    public Guid? ClosedByUserId { get; set; }

    public string? Remarks { get; set; }

    public long RowVersion { get; set; } = 1;
}
