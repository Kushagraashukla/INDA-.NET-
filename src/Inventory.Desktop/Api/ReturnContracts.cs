namespace Inventory.Desktop.Api;

// W3 return / take back an item: the shapes of /api/returns (camelCase JSON, as everywhere in this client).

public sealed record ReturnRequestSummary(Guid Id, string ReturnNumber, Guid UnitId, Guid PersonId, string StatusCode, DateTime RequestedAt, int LineCount, string? PersonName);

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
    string? ItemName,
    string? ReceivedSerial,
    Guid? ConditionValueId,
    string? ConditionCode,
    Guid? ReturnDocumentId,
    string? ReturnDocumentNumber);

public sealed record ReturnRequestDetail(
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
    DateTime? PresentedAt,
    Guid? ReceivedByUserId,
    DateTime? ReceivedAt,
    Guid? VerifiedByUserId,
    DateTime? VerifiedAt,
    DateTime? SoldierAcknowledgedAt,
    Guid? AccountedByUserId,
    DateTime? AccountedAt,
    DateTime? ClosedAt,
    string? CancelReason,
    string? PersonName,
    string? ReasonName);

public sealed record NewReturnLineInput(Guid IssueLineId, int? Quantity);

public sealed record CreateReturnRequestCommand(Guid UnitId, Guid PersonId, Guid ReasonValueId, string? ReasonReference, string? Remarks, IReadOnlyList<NewReturnLineInput> Lines);

public sealed record ReturnCreated(Guid Id, string ReturnNumber);

public sealed record ReturnStepResult(Guid RequestId, string StatusCode);

public sealed record ReturnUnreturnedResult(Guid RequestId, string StatusCode, IReadOnlyList<string> DiscrepancyNumbers);

public sealed record ReturnLineReceivedResult(Guid RequestId, Guid LineId, int ReceivedQuantity, int ShortBy, string RequestStatusCode);

public sealed record ReturnMissingResult(Guid RequestId, Guid LineId, string DiscrepancyNumber, string RequestStatusCode);

public sealed record ReturnAccountedResult(Guid RequestId, string StatusCode, IReadOnlyList<string> DocumentNumbers);

public sealed record OutstandingItemView(string Category, string ItemName, string? SerialNumber, int Quantity, string Detail);

public sealed record ClearanceView(Guid PersonId, string PersonName, bool Cleared, IReadOnlyList<OutstandingItemView> Outstanding, DateTime CheckedAt);

internal sealed record ReturnReasonBody(string Reason);

internal sealed record ReturnPresentBody(IReadOnlyList<Guid>? LineIds);

internal sealed record ReturnReceiveBody(Guid ReceivingUnitId, int Quantity, string? Serial, Guid? LotId, Guid? ConditionValueId);

internal sealed record ReturnConditionBody(Guid ConditionValueId);

internal sealed record ReturnDefectBody(string Description, Guid? DefectTypeValueId);
