namespace Inventory.Desktop.Api;

// W4 faulty item (defect, repair, back in service): the shapes of /api/repairs (camelCase JSON, as everywhere in this client).

public sealed record FaultReportedItem(
    Guid SerializedItemId, string ItemName, string SerialNumber, IReadOnlyList<string> DefectNumbers, string Description, DateTime ReportedAt, bool IsIssued, Guid UnitId);

public sealed record FaultyOpenFlow(
    Guid FlowId, Guid SerializedItemId, string ItemName, string SerialNumber, string StageCode, string? Classification, string? DemandNumber, DateTime OpenedAt, Guid UnitId,
    int AgeDays, bool Aged, bool Escalated, bool JcoConfirmed, bool QmConfirmed);

public sealed record FaultyHistoryLine(int Seq, string? FromStage, string ToStage, DateTime At, string? ByName, string? Note);

public sealed record FaultyFlowDetail(
    Guid FlowId, Guid SerializedItemId, string ItemName, string SerialNumber, string StageCode, Guid UnitId, string? CaseNumber, DateTime OpenedAt,
    IReadOnlyList<string> DefectNumbers, string? Classification, string? Findings, DateTime? ReviewedAt, DateTime? QmInformedAt,
    Guid? DemandId, string? DemandNumber, string? DemandStatus, string? AuthorityReference, Guid? DemandRaisedByUserId, int Round, string? OutwardDispatchNumber, bool IsClosed, string? CloseOutcome,
    bool JcoConfirmed, bool QmConfirmed, IReadOnlyList<FaultyHistoryLine> History, IReadOnlyList<string> DefectDescriptions, string? AssessedByName, DateTime? AssessedAt);

public sealed record FaultyStepResult(Guid FlowId, string StageCode, string? Reference);

public sealed record FaultyAssessBody(string Classification, string? Findings, bool NegligenceSuspected);

public sealed record FaultyTextBody(string? Text);

public sealed record FaultyDecisionBody(bool Approve, string? Reason);

public sealed record FaultyAcceptBody(bool Accepted, string? Findings);
