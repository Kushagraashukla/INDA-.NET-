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

    public long RowVersion { get; set; } = 1;

    public bool IsEditable => StatusCode == DocumentStatuses.Draft;
}
