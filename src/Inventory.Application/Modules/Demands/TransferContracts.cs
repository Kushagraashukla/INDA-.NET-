using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

// ---- commands ----------------------------------------------------------------------------------------------------------------

/// <summary>One item asked for: a serialized item type with quantity N becomes N lines (the serials are chosen at step 3).</summary>
public sealed record NewTransferLine(Guid ItemTypeId, int Quantity);

public sealed record CreateTransferRequest(
    Guid FromStoreId, Guid ToStoreId, string AuthorityReference, string CarrierName, bool IsTemporary, DateOnly? ExpectedReturnOn, string? Remarks,
    IReadOnlyList<NewTransferLine> Lines, Guid? ReturnsRequestId = null);

public sealed record DecideTransfer(Guid RequestId, bool Approve, string? Reason);

/// <summary>The serial (or lot) chosen for one line.</summary>
public sealed record TransferLineChoice(Guid LineId, Guid? SerializedItemId, Guid? LotId);

public sealed record PrepareTransfer(Guid RequestId, IReadOnlyList<TransferLineChoice> Choices);

public sealed record CarrierSignTransfer(Guid RequestId, string? Reference);

public sealed record ReceiveTransfer(Guid RequestId, string ConsigneeName);

public sealed record TransferReasonCommand(Guid RequestId, string Reason);

// ---- results and views -------------------------------------------------------------------------------------------------------

public sealed record TransferRequestCreated(Guid Id, string TransferNumber);

public sealed record TransferStepResult(Guid Id, string StatusCode, string? DocumentNumber = null, IReadOnlyList<string>? DiscrepancyNumbers = null);

public sealed record TransferLineView(Guid Id, int LineNo, Guid ItemTypeId, string? ItemName, int Quantity, Guid? SerializedItemId, string? SerialNumber, Guid? LotId, string? LotNumber);

public sealed record TransferRequestView(
    Guid Id, string TransferNumber, Guid UnitId, Guid FromStoreId, string? FromStoreName, Guid ToStoreId, string? ToStoreName, Guid ToUnitId,
    string AuthorityReference, string CarrierName, bool IsTemporary, DateOnly? ExpectedReturnOn, string StatusCode,
    Guid RequestedByUserId, DateTime RequestedAt, DateTime? ApprovedAt, DateTime? PreparedAt, Guid? DispatchDocumentId, string? DispatchNumber, DateTime? VerifiedAt,
    DateTime? CarrierSignedAt, string? CarrierSignReference, DateTime? ReceivedAt, string? ConsigneeName, Guid? ReceiptDocumentId, string? ReceiptNumber,
    DateTime? AccountedAt, DateTime? ClosedAt, string? Remarks, string? StatusReason, bool IsOverdue, bool AckOverdue,
    Guid? ApprovedByUserId, Guid? PreparedByUserId, Guid? VerifiedByUserId, Guid? CarrierRecordedByUserId, Guid? ReceivedByUserId, Guid? AccountedByUserId,
    IReadOnlyList<TransferLineView> Lines);

public sealed record TransferRequestSummary(
    Guid Id, string TransferNumber, string StatusCode, string? FromStoreName, string? ToStoreName, string AuthorityReference, string CarrierName,
    bool IsTemporary, DateOnly? ExpectedReturnOn, DateTime RequestedAt, int LineCount, bool IsOverdue, bool AckOverdue);

public sealed record TransferFilter(Guid UnitId, string? StatusCode = null, bool PendingOnly = false);

/// <summary>An item or lot that can go on a line: in the sending store, not issued, reserved, on duty or already on another open transfer.</summary>
public sealed record TransferAvailableItem(Guid? SerializedItemId, string? SerialNumber, Guid? LotId, string? LotNumber, int Quantity);

public sealed record TransferTemporaryRecordView(TransferRequestView Request);

// ---- persistence -------------------------------------------------------------------------------------------------------------

public interface ITransferData
{
    void Add(object entity);

    Task<TransferRequest?> FindRequestAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<TransferLine>> FindLinesForUpdateAsync(Guid requestId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TransferLine>> GetLinesAsync(Guid requestId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TransferRequest>> ListAsync(TransferFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<TransferAvailableItem>> ListAvailableSerialsAsync(Guid storeId, Guid itemTypeId, Guid exceptRequestId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TransferAvailableItem>> ListAvailableLotsAsync(Guid storeId, Guid itemTypeId, CancellationToken cancellationToken);

    /// <summary>The serial is on a live (not closed, cancelled, rejected or lost) transfer request other than the given one.</summary>
    Task<bool> IsSerialOnOpenTransferAsync(Guid serializedItemId, Guid exceptRequestId, CancellationToken cancellationToken);

    /// <summary>A live request that this request brings back (temporary transfers), for the "brought back" mark.</summary>
    Task<TransferRequest?> FindReturnedRequestAsync(Guid returningRequestId, CancellationToken cancellationToken);

    /// <summary>Dispatched requests still waiting for the consignee (IN_TRANSIT), for the acknowledgement sweep.</summary>
    Task<IReadOnlyList<TransferRequest>> ListAwaitingAcknowledgementAsync(CancellationToken cancellationToken);

    /// <summary>The sweep has already opened its discrepancy for this transfer number.</summary>
    Task<bool> HasAckDiscrepancyAsync(string transferNumber, CancellationToken cancellationToken);
}

public interface ITransferAccessGate
{
    Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken);

    Task DemandApproveAsync(Guid unitId, CancellationToken cancellationToken);

    Task DemandPrepareAsync(Guid unitId, CancellationToken cancellationToken);

    Task DemandVerifyAsync(Guid unitId, CancellationToken cancellationToken);

    Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken);

    Task DemandAccountAsync(Guid unitId, CancellationToken cancellationToken);

    Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken);
}

/// <summary>Every operation needs its own <c>trf.*</c> permission for the unit (or above it); viewing needs any of them or stock view.</summary>
internal sealed class PermissionTransferAccessGate(IAccessControl access) : ITransferAccessGate
{
    public Task DemandRaiseAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.TransferRaise, unitId, cancellationToken);

    public Task DemandApproveAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.TransferApprove, unitId, cancellationToken);

    public Task DemandPrepareAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.TransferPrepare, unitId, cancellationToken);

    public Task DemandVerifyAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.TransferVerify, unitId, cancellationToken);

    public Task DemandReceiveAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.TransferReceive, unitId, cancellationToken);

    public Task DemandAccountAsync(Guid unitId, CancellationToken cancellationToken) => access.DemandAsync(PermissionCatalog.TransferAccount, unitId, cancellationToken);

    public async Task DemandViewAsync(Guid unitId, CancellationToken cancellationToken)
    {
        string[] permissions =
        [
            PermissionCatalog.TransferRaise, PermissionCatalog.TransferApprove, PermissionCatalog.TransferPrepare, PermissionCatalog.TransferVerify,
            PermissionCatalog.TransferReceive, PermissionCatalog.TransferAccount, PermissionCatalog.StockView,
        ];
        foreach (var permission in permissions)
        {
            try
            {
                await access.DemandAsync(permission, unitId, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Common.Errors.AccessDeniedException)
            {
                // try the next permission
            }
        }

        throw new Common.Errors.AccessDeniedException(permissions[0]);
    }
}
