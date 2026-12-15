namespace Inventory.Domain.Modules.Transactions;

/// <summary>
/// Administrative transaction document header (table <c>trx_document</c>, T33). Frozen once
/// POSTED or CANCELLED; corrections are new documents (reversal / corrected document).
/// </summary>
public sealed class TransactionDocument
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string DocumentKindCode { get; set; }

    public required string DocumentNumber { get; set; }

    /// <summary>Accounting/approval scope.</summary>
    public Guid UnitId { get; set; }

    public string StatusCode { get; set; } = DocumentStatuses.Draft;

    /// <summary>When the event happened (UTC).</summary>
    public DateTime EffectiveAt { get; set; }

    /// <summary>When it was entered (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    public Guid MakerUserId { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public Guid? ApprovalRequestId { get; set; }

    public DateTime? PostedAt { get; set; }

    public Guid? PostedByUserId { get; set; }

    public Guid? AccountingPeriodId { get; set; }

    public Guid? FromStoreId { get; set; }

    public Guid? ToStoreId { get; set; }

    public Guid? OwnerUnitId { get; set; }

    public string? PresenceCode { get; set; }

    public Guid? ToCustodianAppointmentId { get; set; }

    public Guid? ToCustodianPersonId { get; set; }

    public Guid? ReversesDocumentId { get; set; }

    public Guid? CorrectsDocumentId { get; set; }

    /// <summary>Paper register reference (PD-16).</summary>
    public string? SourceReference { get; set; }

    public Guid? ResponsiblePersonId { get; set; }

    public string? AuthorityReference { get; set; }

    public string? Remarks { get; set; }

    /// <summary>Purpose or category of the transaction (Kote SOP register 24, item 4).</summary>
    public string? Purpose { get; set; }

    /// <summary>
    /// RECEIPT only: the dispatch (a TRANSFER posted with presence <c>IN_TRANSIT</c>) this receipt
    /// takes in. Such a receipt creates no new stock; it moves the dispatched stock into the destination store.
    /// </summary>
    public Guid? DispatchDocumentId { get; set; }

    /// <summary>Receiving user who acknowledged the dispatched stock (set when a receipt against a dispatch is submitted).</summary>
    public Guid? AcknowledgedByUserId { get; set; }

    public DateTime? AcknowledgedAt { get; set; }

    /// <summary>A TRANSFER that sends stock in transit to another store, to be taken in by a receipt there.</summary>
    public bool IsDispatch => DocumentKindCode == DocumentKinds.Transfer && PresenceCode == Inventory.HoldingPresences.InTransit;

    public long RowVersion { get; set; } = 1;

    public bool IsEditable => StatusCode == DocumentStatuses.Draft;
}
