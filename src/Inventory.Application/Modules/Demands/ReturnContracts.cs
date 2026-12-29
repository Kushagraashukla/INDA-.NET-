using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;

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

public sealed record ReturnRequestSummary(Guid Id, string ReturnNumber, Guid UnitId, Guid PersonId, string StatusCode, DateTime RequestedAt, int LineCount, string? PersonName = null);

public sealed record ReturnLineView(
    Guid Id,
    Guid IssueLineId,
    Guid ItemTypeId,
    Guid? SerializedItemId,
    string? SerialNumber,
    Guid? LotId,
    int ExpectedQuantity,
    int ReceivedQuantity,
    string LineStatusCode,
    string? ItemName = null,
    string? ReceivedSerial = null,
    Guid? ConditionValueId = null,
    string? ConditionCode = null,
    Guid? ReturnDocumentId = null,
    string? ReturnDocumentNumber = null);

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
    DateTime? ReceivedAt = null,
    Guid? VerifiedByUserId = null,
    DateTime? VerifiedAt = null,
    DateTime? SoldierAcknowledgedAt = null,
    Guid? AccountedByUserId = null,
    DateTime? AccountedAt = null,
    DateTime? ClosedAt = null,
    string? CancelReason = null,
    string? PersonName = null,
    string? ReasonName = null);

/// <summary>Presents the request. <paramref name="LineIds"/> null means every line still expected; a subset is refused (no partial presentation).</summary>
public sealed record PresentReturn(Guid RequestId, IReadOnlyCollection<Guid>? LineIds = null);

/// <summary>Receives one presented line. <paramref name="ReceivingUnitId"/> is the unit whose Kote receives; the receiver is the signed-in user.</summary>
public sealed record ReceiveReturnLine(Guid RequestId, Guid LineId, Guid ReceivingUnitId, int Quantity, string? Serial, Guid? LotId, Guid? ConditionValueId = null);

/// <summary>Sets (or corrects) the condition of a received line while the request is RECEIVED, before the Kote JCO verifies. The Kote NCO at the counter or the Armourer (condition check, step 4) records it.</summary>
public sealed record RecordReturnCondition(Guid RequestId, Guid LineId, Guid ConditionValueId);

/// <summary>The soldier did not bring an expected item: the line is cancelled and a MISSING_ITEM discrepancy (W7) is opened at once; nothing is accepted for it.</summary>
public sealed record ReportMissingReturn(Guid RequestId, Guid LineId, string Reason);

public sealed record ReturnMissingReported(Guid RequestId, Guid LineId, string DiscrepancyNumber, string RequestStatusCode);

/// <summary>A received serial item is damaged: reports the defect (W4) and opens a maintenance case, under the caller's own maintenance permission.</summary>
public sealed record ReportReturnDefect(Guid RequestId, Guid LineId, string Description, Guid? DefectTypeValueId = null);

public sealed record VerifyReturn(Guid RequestId);

public sealed record AcknowledgeReturn(Guid RequestId);

public sealed record AccountReturn(Guid RequestId);

public sealed record CancelReturnRequest(Guid RequestId, string Reason);

/// <summary>A step outcome: the request and the status it now has.</summary>
/// <summary>An active assignment of a soldier posted in the unit (or below) that still has items to take back. Same field names as the assignment list so the desk can show it.</summary>
public sealed record ReturnableAssignment(Guid Id, string AssignmentNumber, string AssignmentTypeCode, Guid? PersonId, Guid? TeamId, Guid UnitId, Guid IssueDocumentId, DateOnly StartDate, DateOnly? ExpectedEndDate, string StatusCode, string? HolderName = null);

/// <summary>One issued line of such an assignment with the quantity already returned.</summary>
public sealed record ReturnableLine(Guid LineId, int LineNo, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int Issued, int Returned, string? SerialNumber = null)
{
    public int Outstanding => Math.Max(0, Issued - Returned);
}

public sealed record ReturnStepResult(Guid RequestId, string StatusCode);

/// <summary>The soldier is gone: the request is closed as UNRETURNED and one W7 discrepancy was opened per item never brought.</summary>
public sealed record MarkReturnUnreturned(Guid RequestId, string Reason);

public sealed record ReturnUnreturned(Guid RequestId, string StatusCode, IReadOnlyList<string> DiscrepancyNumbers);

/// <summary>The account entry: the RETURN documents posted (one per issue document), after which the system closed the request.</summary>
public sealed record ReturnAccounted(Guid RequestId, string StatusCode, IReadOnlyList<string> DocumentNumbers);

/// <summary>What a soldier still holds or has pending, and whether the clearance certificate can be issued (W3 step 8).</summary>
public sealed record OutstandingItem(string Category, string ItemName, string? SerialNumber, int Quantity, string Detail);

public sealed record ClearanceStatus(Guid PersonId, string PersonName, bool Cleared, IReadOnlyList<OutstandingItem> Outstanding, DateTime CheckedAt);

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

    /// <summary>The W3 lines (tracked) whose RETURN document line is one of <paramref name="returnDocumentLineIds"/>.</summary>
    Task<IReadOnlyList<ReturnLine>> FindLinesByReturnDocumentLinesAsync(IReadOnlyCollection<Guid> returnDocumentLineIds, CancellationToken cancellationToken);

    /// <summary>Open (not CLOSED or CANCELLED) requests of a soldier.</summary>
    Task<IReadOnlyList<ReturnRequest>> GetOpenRequestsOfPersonAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Code and name of a lookup value.</summary>
    /// <summary>Active individual assignments of soldiers currently posted in the unit or any unit below it.</summary>
    Task<IReadOnlyList<ReturnableAssignment>> GetReturnableAssignmentsAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The assignment (read-only) with its issue document lines; null when unknown.</summary>
    Task<(Guid? PersonId, IReadOnlyList<DocumentLine> Lines)?> GetAssignmentIssueLinesAsync(Guid assignmentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<global::Inventory.Domain.Modules.Reconciliation.Discrepancy>> GetOpenDiscrepanciesOfPersonAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>W2 duty issue lines still out with the soldier (issued, handed over or return not yet verified); read-only, for the clearance check.</summary>
    Task<IReadOnlyList<DutyIssueLine>> GetDutyLinesHeldByPersonAsync(Guid personId, CancellationToken cancellationToken);

    Task<(string Code, string Name)?> FindLookupValueAsync(Guid valueId, CancellationToken cancellationToken);

    /// <summary>The lines of posted ISSUE documents made out to the soldier (the reversed ones are filtered by the caller).</summary>
    Task<IReadOnlyList<DocumentLine>> GetIssueLinesOfPersonAsync(Guid personId, CancellationToken cancellationToken);
}

/// <summary>Who may use the W3 return request service. The registered implementation checks the five <c>ret.*</c> permissions (T2-P1).</summary>
public interface IReturnAccessGate
{
    /// <summary>The user may raise return requests for the unit.</summary>
    Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may view return requests of the unit.</summary>
    Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may record that the soldier presented the items of a request of the unit.</summary>
    Task DemandPresentAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may receive returned items for the unit.</summary>
    Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may record the condition of a received item: the Kote NCO who received it or the Armourer (maintenance permission).</summary>
    Task DemandConditionAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may verify and countersign the received items.</summary>
    Task DemandVerifyAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may record the acknowledgement of the return.</summary>
    Task DemandAcknowledgeAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>The user may record the primary account entry (post the return).</summary>
    Task DemandAccountAsync(Guid unitId, CancellationToken cancellationToken);
}

/// <summary>
/// The registered gate: every operation needs its own <c>ret.*</c> permission for the unit (or a unit above it), checked by the ordinary
/// access control. Viewing needs any of the five (or stock view). Presentation is recorded by the Kote NCO (<c>ret.receive</c>), the
/// condition by the receiver or the Armourer (<c>mnt.record</c>).
/// </summary>
internal sealed class PermissionReturnAccessGate(IAccessControl access) : IReturnAccessGate
{
    public Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.ReturnRaise, unitId, cancellationToken);

    public Task DemandPresentAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.ReturnReceive, unitId, cancellationToken);

    public Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.ReturnReceive, unitId, cancellationToken);

    public Task DemandVerifyAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.ReturnVerify, unitId, cancellationToken);

    public Task DemandAcknowledgeAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.ReturnAcknowledge, unitId, cancellationToken);

    public Task DemandAccountAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.ReturnAccount, unitId, cancellationToken);

    public Task DemandConditionAsync(Guid unitId, CancellationToken cancellationToken) =>
        AnyAsync(unitId, [PermissionCatalog.ReturnReceive, PermissionCatalog.MaintenanceRecord], cancellationToken);

    public Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken) =>
        AnyAsync(unitId, [PermissionCatalog.ReturnRaise, PermissionCatalog.ReturnReceive, PermissionCatalog.ReturnVerify, PermissionCatalog.ReturnAcknowledge, PermissionCatalog.ReturnAccount, PermissionCatalog.StockView, PermissionCatalog.MaintenanceRecord], cancellationToken);

    private async Task AnyAsync(Guid unitId, string[] permissions, CancellationToken cancellationToken)
    {
        foreach (var permission in permissions)
        {
            try
            {
                await access.DemandAsync(permission, unitId, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException)
            {
                // try the next permission
            }
        }

        throw new AccessDeniedException(permissions[0]);
    }
}
