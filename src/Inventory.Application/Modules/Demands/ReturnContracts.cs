using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>One item to take back: an issue line and, optionally, a quantity (default: everything still outstanding on it).</summary>
public sealed record NewReturnLine(Guid IssueLineId, int? Quantity = null);

public sealed record CreateReturnRequest(
    Guid UnitId,
    Guid PersonId,
    Guid ReasonValueId,
    string? ReasonReference,
    string? Remarks,
    IReadOnlyList<NewReturnLine> Lines);

public sealed record ReturnRequestCreated(Guid Id, string ReturnNumber);

public sealed record ReturnRequestFilter(Guid UnitId, Guid? PersonId = null, string? StatusCode = null);

public sealed record ReturnRequestSummary(Guid Id, string ReturnNumber, Guid UnitId, Guid PersonId, string StatusCode, DateTime RequestedAt, int LineCount);

public sealed record ReturnLineView(
    Guid Id,
    Guid IssueLineId,
    Guid ItemTypeId,
    Guid? SerializedItemId,
    string? SerialNumber,
    Guid? LotId,
    int ExpectedQuantity,
    int ReceivedQuantity,
    string LineStatusCode);

public sealed record ReturnRequestView(
    Guid Id,
    string ReturnNumber,
    Guid UnitId,
    Guid PersonId,
    Guid ReasonValueId,
    string? ReasonReference,
    string StatusCode,
    Guid RequestedByUserId,
    DateTime RequestedAt,
    string? Remarks,
    IReadOnlyList<ReturnLineView> Lines,
    DateTime? PresentedAt = null,
    Guid? ReceivedByUserId = null,
    DateTime? ReceivedAt = null);

/// <summary>Presents the request. <paramref name="LineIds"/> null means every line still expected; a subset is refused (no partial presentation).</summary>
public sealed record PresentReturn(Guid RequestId, IReadOnlyCollection<Guid>? LineIds = null);

/// <summary>Receives one presented line. <paramref name="ReceivingUnitId"/> is the unit whose Kote receives; the receiver is the signed-in user.</summary>
public sealed record ReceiveReturnLine(Guid RequestId, Guid LineId, Guid ReceivingUnitId, int Quantity, string? Serial, Guid? LotId);

public sealed record ReturnPresented(Guid RequestId, string StatusCode, DateTime PresentedAt);

public sealed record ReturnLineReceived(Guid RequestId, Guid LineId, int ReceivedQuantity, int ShortBy, string RequestStatusCode);

/// <summary>Persistence of the W3 return request (tables <c>dmd_return_request</c>, <c>dmd_return_line</c>). Reads are no-tracking; <c>Find…</c> return tracked entities.</summary>
public interface IReturnData
{
    void Add(object entity);

    Task<ReturnRequest?> FindRequestAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReturnLine>> GetLinesAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>The lines as tracked entities, for a use case that changes them.</summary>
    Task<IReadOnlyList<ReturnLine>> FindLinesForUpdateAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>Those of the issue lines that already have an open (EXPECTED or RECEIVED) W3 line.</summary>
    Task<IReadOnlySet<Guid>> GetIssueLinesWithOpenReturnAsync(IReadOnlyCollection<Guid> issueLineIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReturnRequestSummary>> ListAsync(ReturnRequestFilter filter, CancellationToken cancellationToken);
}

/// <summary>
/// Who may use the W3 return request service. The permission model is NOT decided (T2-P1, D1 pending): no <c>ret.*</c> permission
/// exists in the catalogue and no role holds one. The only registered implementation therefore REFUSES EVERYONE, so the service
/// cannot be used (and no endpoint or screen may call it) until the authority approves the permissions and a real gate replaces it.
/// This is deliberate fail-closed behaviour, not a bypass.
/// </summary>
public interface IReturnAccessGate
{
    /// <summary>The user may raise return requests for the unit.</summary>
    Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may view return requests of the unit.</summary>
    Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may record that the soldier presented the items of a request of the unit.</summary>
    Task DemandPresentAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may receive returned items for the unit. Which unit's Kote and which profile is authorised is PENDING.</summary>
    Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken);
}

/// <summary>The default gate until T2-P1 is approved: every call is refused.</summary>
internal sealed class PendingApprovalReturnAccessGate : IReturnAccessGate
{
    private const string Pending = "ret.access (not approved: T2-P1 pending)";

    public Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken) => throw new AccessDeniedException(Pending);

    public Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken) => throw new AccessDeniedException(Pending);

    public Task DemandPresentAsync(Guid unitId, CancellationToken cancellationToken) => throw new AccessDeniedException(Pending);

    public Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken) => throw new AccessDeniedException(Pending);
}
