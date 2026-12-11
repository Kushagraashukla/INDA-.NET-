namespace Inventory.Domain.Modules.Demands;

/// <summary>
/// A demand (requirement) raised by a unit for item types and quantities (table <c>dmd_demand</c>).
/// It is an administrative request, not a stock movement: it never changes stock. Its stages
/// (verification, preparation, review, approval, authorisation) are the steps of its approval
/// request (<c>apr_request_step</c>, action <c>DMD.DEMAND</c>); dispatch and receipt are the
/// transaction documents linked through <see cref="DemandEvent"/>. One number identifies it end to end.
/// </summary>
public sealed class Demand
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string DemandNumber { get; set; }

    /// <summary>Requesting unit; also the approval scope.</summary>
    public Guid UnitId { get; set; }

    public string StatusCode { get; set; } = DemandStatuses.Draft;

    public required string Purpose { get; set; }

    public DateOnly? RequiredBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid MakerUserId { get; set; }

    public DateTime? SubmittedAt { get; set; }

    /// <summary>Current (or last) approval request.</summary>
    public Guid? ApprovalRequestId { get; set; }

    public string? Remarks { get; set; }

    public long RowVersion { get; set; } = 1;

    /// <summary>Lines and header may be changed only before submission or after a return for correction.</summary>
    public bool IsEditable => StatusCode is DemandStatuses.Draft or DemandStatuses.Returned;
}

/// <summary>Item type and quantity demanded (table <c>dmd_demand_line</c>).</summary>
public sealed class DemandLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DemandId { get; set; }

    public int LineNo { get; set; }

    public Guid ItemTypeId { get; set; }

    public int Quantity { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>Append-only lifecycle history of a demand (table <c>dmd_demand_event</c>).</summary>
public sealed class DemandEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DemandId { get; set; }

    public required string EventCode { get; set; }

    public Guid ActorUserId { get; set; }

    public DateTime OccurredAt { get; set; }

    /// <summary>Approval request concerned (submission, return, rejection, approval).</summary>
    public Guid? ApprovalRequestId { get; set; }

    /// <summary>Transaction document concerned (dispatch or receipt).</summary>
    public Guid? DocumentId { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>Codes allowed in <c>dmd_demand.status_code</c>.</summary>
public static class DemandStatuses
{
    public const string Draft = "DRAFT";
    public const string Submitted = "SUBMITTED";
    public const string Returned = "RETURNED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Cancelled = "CANCELLED";
    public const string Dispatched = "DISPATCHED";
    public const string Received = "RECEIVED";

    public static IReadOnlyList<string> All { get; } = [Draft, Submitted, Returned, Approved, Rejected, Cancelled, Dispatched, Received];
}

/// <summary>Codes allowed in <c>dmd_demand_event.event_code</c>.</summary>
public static class DemandEvents
{
    public const string Created = "CREATED";
    public const string Submitted = "SUBMITTED";
    public const string Returned = "RETURNED";
    public const string Rejected = "REJECTED";
    public const string Approved = "APPROVED";
    public const string Cancelled = "CANCELLED";
    public const string Dispatched = "DISPATCHED";
    public const string Received = "RECEIVED";

    public static IReadOnlyList<string> All { get; } = [Created, Submitted, Returned, Rejected, Approved, Cancelled, Dispatched, Received];
}
