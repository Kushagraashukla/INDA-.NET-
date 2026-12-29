namespace Inventory.Domain.Modules.Demands;

/// <summary>
/// W3 return request header (table <c>dmd_return_request</c>). ENGINEERING DRAFT, NOT APPROVED: the schema is unapproved
/// (T1-P1 pending) and carries no policy decision. One request names a soldier and what is to be taken back; the stock itself
/// moves only through the existing RETURN documents (each line points at its own RETURN document line), never through this table.
/// Columns that depend on pending decisions (Kote acknowledgement D9, CC notification D2d) are deliberately absent.
/// </summary>
public sealed class ReturnRequest
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary><c>RET-yyyy-nnnn</c>.</summary>
    public required string ReturnNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid PersonId { get; set; }

    /// <summary>Lookup value of the reason list. The list and its values are PENDING (D7); nothing is seeded.</summary>
    public Guid ReasonValueId { get; set; }

    public string? ReasonReference { get; set; }

    public string StatusCode { get; set; } = ReturnRequestStatuses.Requested;

    public Guid RequestedByUserId { get; set; }

    public DateTime RequestedAt { get; set; }

    public DateTime? PresentedAt { get; set; }

    public Guid? ReceivedByUserId { get; set; }

    public DateTime? ReceivedAt { get; set; }

    public Guid? VerifiedByUserId { get; set; }

    public DateTime? VerifiedAt { get; set; }

    /// <summary>Summary time only; the acknowledgement itself stays in <c>trx_document_acknowledgement</c>, per RETURN document.</summary>
    public DateTime? SoldierAcknowledgedAt { get; set; }

    public Guid? AccountedByUserId { get; set; }

    public DateTime? AccountedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public string? Remarks { get; set; }

    public string? CancelReason { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>
/// One item of a return request (table <c>dmd_return_line</c>). Item type, serial and lot are read through <see cref="IssueLineId"/>;
/// the RETURN document is read through <see cref="ReturnDocumentLineId"/> (no separate document column, so the two cannot disagree).
/// </summary>
public sealed class ReturnLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequestId { get; set; }

    /// <summary>The original issue line being taken back.</summary>
    public Guid IssueLineId { get; set; }

    public int ExpectedQuantity { get; set; }

    public int ReceivedQuantity { get; set; }

    public string? ReceivedSerialNumber { get; set; }

    public string LineStatusCode { get; set; } = ReturnLineStatuses.Expected;

    /// <summary>Existing lookup list <c>RETURN_CONDITION</c>.</summary>
    public Guid? ConditionValueId { get; set; }

    /// <summary>The line of the RETURN document that moves the stock; its document is the line's <c>document_id</c>.</summary>
    public Guid? ReturnDocumentLineId { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>W3 P1 request statuses. P2/P3 statuses (for example ASSESSED, UNRETURNED) do not exist in P1. ACKNOWLEDGED keeps its position in the workflow order; its meaning is pending D9.</summary>
public static class ReturnRequestStatuses
{
    public const string Requested = "REQUESTED";
    public const string Presented = "PRESENTED";
    public const string Received = "RECEIVED";
    public const string Verified = "VERIFIED";
    public const string Acknowledged = "ACKNOWLEDGED";
    public const string Accounted = "ACCOUNTED";
    public const string Closed = "CLOSED";
    public const string Cancelled = "CANCELLED";

    /// <summary>The soldier is gone and the items were never brought. Kept in cancel_reason; the W7 discrepancies carry the recovery.</summary>
    public const string Unreturned = "UNRETURNED";

    public static IReadOnlyList<string> All { get; } = [Requested, Presented, Received, Verified, Acknowledged, Accounted, Closed, Cancelled, Unreturned];
}

/// <summary>W3 P1 line statuses: exactly EXPECTED, RECEIVED, POSTED, CANCELLED.</summary>
public static class ReturnLineStatuses
{
    public const string Expected = "EXPECTED";
    public const string Received = "RECEIVED";
    public const string Posted = "POSTED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Expected, Received, Posted, Cancelled];

    /// <summary>A line in one of these statuses still claims its issue line (one open W3 line per issue line).</summary>
    public static bool IsOpen(string status) => status is Expected or Received;
}
