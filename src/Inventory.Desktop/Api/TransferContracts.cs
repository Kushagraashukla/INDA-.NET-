namespace Inventory.Desktop.Api;

// W6 transfer (inter-unit, to company, temporary custody): the shapes of /api/transfers (camelCase JSON, as everywhere in this client).

public sealed record TransferSummary(
    Guid Id, string TransferNumber, string StatusCode, string? FromStoreName, string? ToStoreName, string AuthorityReference, string CarrierName,
    bool IsTemporary, DateOnly? ExpectedReturnOn, DateTime RequestedAt, int LineCount, bool IsOverdue, bool AckOverdue);

public sealed record TransferLineDetail(Guid Id, int LineNo, Guid ItemTypeId, string? ItemName, int Quantity, Guid? SerializedItemId, string? SerialNumber, Guid? LotId, string? LotNumber);

public sealed record TransferDetail(
    Guid Id, string TransferNumber, Guid UnitId, Guid FromStoreId, string? FromStoreName, Guid ToStoreId, string? ToStoreName, Guid ToUnitId,
    string AuthorityReference, string CarrierName, bool IsTemporary, DateOnly? ExpectedReturnOn, string StatusCode,
    Guid RequestedByUserId, DateTime RequestedAt, DateTime? ApprovedAt, DateTime? PreparedAt, Guid? DispatchDocumentId, string? DispatchNumber, DateTime? VerifiedAt,
    DateTime? CarrierSignedAt, string? CarrierSignReference, DateTime? ReceivedAt, string? ConsigneeName, Guid? ReceiptDocumentId, string? ReceiptNumber,
    DateTime? AccountedAt, DateTime? ClosedAt, string? Remarks, string? StatusReason, bool IsOverdue, bool AckOverdue,
    Guid? ApprovedByUserId, Guid? PreparedByUserId, Guid? VerifiedByUserId, Guid? CarrierRecordedByUserId, Guid? ReceivedByUserId, Guid? AccountedByUserId,
    IReadOnlyList<TransferLineDetail> Lines);

public sealed record NewTransferLineInput(Guid ItemTypeId, int Quantity);

public sealed record CreateTransferCommand(
    Guid FromStoreId, Guid ToStoreId, string AuthorityReference, string CarrierName, bool IsTemporary, DateOnly? ExpectedReturnOn, string? Remarks,
    IReadOnlyList<NewTransferLineInput> Lines, Guid? ReturnsRequestId = null);

public sealed record TransferCreated(Guid Id, string TransferNumber);

public sealed record TransferStep(Guid Id, string StatusCode, string? DocumentNumber, IReadOnlyList<string>? DiscrepancyNumbers);

public sealed record TransferChoiceInput(Guid LineId, Guid? SerializedItemId, Guid? LotId);

public sealed record TransferAvailable(Guid? SerializedItemId, string? SerialNumber, Guid? LotId, string? LotNumber, int Quantity);

public sealed record TransferDecisionBody(bool Approve, string? Reason);

public sealed record TransferPrepareBody(IReadOnlyList<TransferChoiceInput> Choices);

public sealed record TransferCarrierBody(string? Reference);

public sealed record TransferReceiveBody(string ConsigneeName);

public sealed record TransferReasonBody(string Reason);
