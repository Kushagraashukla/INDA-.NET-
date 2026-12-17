using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>Persistence port of the Transactions module. <c>Find…</c> methods return tracked entities.</summary>
public interface ITransactionData
{
    Task<TransactionDocument?> FindDocumentAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The acknowledgement of a receipt, issue or return, if given (receipts against a dispatch use the document columns).</summary>
    Task<DocumentAcknowledgement?> FindAcknowledgementAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>The reconciliation / closure record of a posted document, if any (tracked).</summary>
    Task<DocumentClosure?> FindClosureAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>REQ-05-09: whether an unresolved discrepancy was raised from a line of the document, which then cannot be reversed or corrected outside the discrepancy process.</summary>
    Task<bool> IsUnderReviewAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Whether a write-off of the item has a basis: an approved condemnation of the serial, or a closed loss report of the serial (or of the item type in the unit for unserialized items).</summary>
    Task<bool> HasWriteOffBasisAsync(Guid itemTypeId, Guid? serializedItemId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>Lines of a document in line order (tracked).</summary>
    Task<IReadOnlyList<DocumentLine>> GetLinesAsync(Guid documentId, CancellationToken cancellationToken);

    Task<DocumentLine?> FindLineAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<IdentifierCorrection>> GetIdentifierCorrectionsAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>
    /// Quantity already accounted against an earlier line by POSTED, not reversed documents of the
    /// given kind (RETURN→ISSUE, DUTY_IN→DUTY_OUT, MAINTENANCE_IN→MAINTENANCE_OUT); derived, never stored.
    /// </summary>
    Task<int> GetAccountedQuantityAsync(Guid relatedLineId, string kind, CancellationToken cancellationToken);

    Task<bool> IsReversedAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Whether a non-cancelled receipt already references the dispatch.</summary>
    Task<bool> HasLiveDispatchReceiptAsync(Guid dispatchDocumentId, CancellationToken cancellationToken);

    Task<DocumentSeries?> FindSeriesAsync(Guid unitId, string kind, int year, CancellationToken cancellationToken);

    Task<IReadOnlyList<AccountingPeriod>> GetPeriodsAsync(Guid unitId, CancellationToken cancellationToken);

    Task<AccountingPeriod?> FindPeriodAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Holdings matching the query (tracked), IN_STORE first then oldest first.</summary>
    Task<IReadOnlyList<Holding>> FindHoldingsAsync(HoldingQuery query, CancellationToken cancellationToken);

    Task<Holding?> FindHoldingAsync(StockFacets facets, CancellationToken cancellationToken);

    Task<IReadOnlyList<LedgerEntry>> GetLedgerEntriesAsync(Guid documentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<LedgerEntry>> GetSerializedItemLedgerAsync(Guid serializedItemId, CancellationToken cancellationToken);

    /// <summary>Ledger aggregated by facets (§7.3): positions with a non-zero balance and their last entry.</summary>
    Task<IReadOnlyList<LedgerPosition>> GetLedgerPositionsAsync(CancellationToken cancellationToken);

    /// <summary>All holding rows (tracked) for comparison or rebuild.</summary>
    Task<IReadOnlyList<Holding>> GetAllHoldingsAsync(CancellationToken cancellationToken);

    /// <summary>Book quantity of an item from the ledger as of a watermark, optionally for one store.</summary>
    Task<(int Quantity, long Watermark)> GetBookQuantityAsync(Guid itemTypeId, Guid? serializedItemId, Guid? lotId, Guid? storeId, CancellationToken cancellationToken);

    void Add(object entity);

    /// <summary>Deletes a draft line or correction, or a holding row that reached zero.</summary>
    void Remove(object entity);
}

/// <summary>Assignment-facet filter of a holding query.</summary>
public enum AssigneeMatch
{
    Any,
    Unassigned,
    Exact,
}

/// <summary>Which holdings a posting may take stock from. Item, serial and lot match exactly (null = none).</summary>
public sealed record HoldingQuery(
    Guid ItemTypeId,
    Guid? SerializedItemId,
    Guid? LotId,
    Guid? StoreId = null,
    Guid? OwnerUnitId = null,
    Guid? ExcludeOwnerUnitId = null,
    string? PresenceCode = null,
    AssigneeMatch Assignee = AssigneeMatch.Any,
    Guid? AssignedPersonId = null,
    Guid? AssignedTeamId = null);

public sealed record LedgerPosition(StockFacets Facets, int Quantity, long LastEntrySeq);

/// <summary>One line of a document as entered by the maker.</summary>
public sealed record DocumentLineInput(
    Guid ItemTypeId,
    int Quantity,
    Guid? SerializedItemId = null,
    Guid? LotId = null,
    Guid? PersonId = null,
    Guid? TeamId = null,
    Guid? RelatedLineId = null,
    int? QuantityReturned = null,
    int? QuantityExpended = null,
    int? CasesDeposited = null,
    Guid? ReturnConditionValueId = null,
    string? LineRemarks = null);

public sealed record IdentifierCorrectionInput(Guid SerializedItemId, Guid? IdentifierTypeValueId, string NewValue);

/// <summary>New draft document. Kind-specific header fields follow DATABASE_DESIGN §4.6.1.</summary>
public sealed record CreateDocument(
    string DocumentKindCode,
    Guid UnitId,
    DateTime EffectiveAt,
    IReadOnlyList<DocumentLineInput> Lines,
    Guid? FromStoreId = null,
    Guid? ToStoreId = null,
    Guid? OwnerUnitId = null,
    string? PresenceCode = null,
    Guid? ToCustodianAppointmentId = null,
    Guid? ToCustodianPersonId = null,
    Guid? CorrectsDocumentId = null,
    string? SourceReference = null,
    Guid? ResponsiblePersonId = null,
    string? AuthorityReference = null,
    string? Remarks = null,
    IReadOnlyList<IdentifierCorrectionInput>? IdentifierCorrections = null,
    string? Purpose = null);

/// <summary>Receipt of a posted dispatch at its destination store; lines mirror the dispatch.</summary>
public sealed record CreateDispatchReceipt(
    Guid DispatchDocumentId,
    DateTime EffectiveAt,
    Guid? ToCustodianAppointmentId = null,
    Guid? ToCustodianPersonId = null,
    string? SourceReference = null,
    string? Remarks = null);

/// <summary>
/// Checks a module above Transactions adds to every validation and posting (events go up): for
/// example Maintenance refuses onward movement of received items before technical acceptance.
/// Throws <see cref="Common.Errors.BusinessRuleException"/> to refuse.
/// </summary>
public interface IPostingCheck
{
    Task CheckAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken);
}

/// <summary>Reversal of a posted document: exact negation, lines mirror the original (§7.2).</summary>
public sealed record CreateReversal(Guid OriginalDocumentId, DateTime EffectiveAt, string Reason);

public sealed record DocumentCreated(Guid DocumentId, string DocumentNumber);

/// <summary>Outcome of submitting a document: posted at once, or waiting for approval.</summary>
public sealed record SubmissionResult(string StatusCode, Guid? ApprovalRequestId);

/// <summary>Difference between the holdings projection and the ledger for one facet combination.</summary>
public sealed record HoldingDifference(StockFacets Facets, int LedgerQuantity, int HoldingQuantity);

/// <summary>
/// Modules above Transactions react to document events inside the same transaction (events go up):
/// Assignments activates, closes or cancels assignments; Reconciliation raises case shortfalls.
/// </summary>
public interface IDocumentEventHandler
{
    Task OnPostedAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken);

    Task OnCancelledAsync(TransactionDocument document, CancellationToken cancellationToken);

    /// <summary>
    /// The approver rejected the document (status already REJECTED, nothing posted). <paramref name="reason"/> is the approver's remark.
    /// Optional: a handler that does not track state across the approval ignores it, so no existing handler changes. A handler that
    /// does must be safe against being called twice for the same document.
    /// </summary>
    Task OnRejectedAsync(TransactionDocument document, string? reason, CancellationToken cancellationToken) => Task.CompletedTask;
}
