namespace Inventory.Domain.Modules.Demands;

/// <summary>
/// W6 transfer request header (table <c>dmd_transfer_request</c>): a movement of items out of the Kote's normal accounting to a workshop, another
/// unit or a temporary custody. The request carries the authority, the destination, the carrier and the stage of the six-step workflow; the stock itself
/// moves only through the ordinary TRANSFER (dispatch) and RECEIPT documents and the posting engine, never through this table.
/// </summary>
public sealed class TransferRequest
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary><c>TRF-yyyy-nnnn</c>.</summary>
    public required string TransferNumber { get; set; }

    /// <summary>The unit that owns the sending store.</summary>
    public Guid UnitId { get; set; }

    public Guid FromStoreId { get; set; }

    public Guid ToStoreId { get; set; }

    /// <summary>The order or sanction from the CO or higher HQ.</summary>
    public required string AuthorityReference { get; set; }

    public required string CarrierName { get; set; }

    public bool IsTemporary { get; set; }

    /// <summary>The date a temporary transfer must be back; required when <see cref="IsTemporary"/>.</summary>
    public DateOnly? ExpectedReturnOn { get; set; }

    public string StatusCode { get; set; } = TransferRequestStatuses.Raised;

    public Guid RequestedByUserId { get; set; }

    public DateTime RequestedAt { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public Guid? PreparedByUserId { get; set; }

    public DateTime? PreparedAt { get; set; }

    /// <summary>The TRANSFER (dispatch) document drafted at step 3, by serial.</summary>
    public Guid? DispatchDocumentId { get; set; }

    public Guid? VerifiedByUserId { get; set; }

    public DateTime? VerifiedAt { get; set; }

    /// <summary>The carrier took custody and signed; the dispatch is posted and the items are in transit.</summary>
    public DateTime? CarrierSignedAt { get; set; }

    public Guid? CarrierRecordedByUserId { get; set; }

    public string? CarrierSignReference { get; set; }

    public Guid? ReceivedByUserId { get; set; }

    public DateTime? ReceivedAt { get; set; }

    /// <summary>Name of the person at the destination who signed the acknowledgement.</summary>
    public string? ConsigneeName { get; set; }

    public Guid? ReceiptDocumentId { get; set; }

    /// <summary>Set on a request that brings back a temporary transfer: the earlier request it returns.</summary>
    public Guid? ReturnsRequestId { get; set; }

    /// <summary>Set on a temporary transfer when the request that brings it back is closed.</summary>
    public DateTime? BroughtBackAt { get; set; }

    public Guid? AccountedByUserId { get; set; }

    public DateTime? AccountedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public string? Remarks { get; set; }

    /// <summary>Why the request was rejected, cancelled, returned to the Kote or reported lost.</summary>
    public string? StatusReason { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>One item of a transfer request (table <c>dmd_transfer_line</c>). A serialized item is one line of quantity 1; its serial is chosen at step 3.</summary>
public sealed class TransferLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequestId { get; set; }

    public int LineNo { get; set; }

    public Guid ItemTypeId { get; set; }

    public int Quantity { get; set; } = 1;

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class TransferRequestStatuses
{
    public const string Raised = "RAISED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Prepared = "PREPARED";
    public const string Verified = "VERIFIED";
    public const string InTransit = "IN_TRANSIT";
    public const string Transferred = "TRANSFERRED";
    public const string ReturnedToKote = "RETURNED_TO_KOTE";
    public const string LostInTransit = "LOST_IN_TRANSIT";
    public const string Closed = "CLOSED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } =
        [Raised, Approved, Rejected, Prepared, Verified, InTransit, Transferred, ReturnedToKote, LostInTransit, Closed, Cancelled];
}
