using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>Persistence port of the Demands module. <c>Find…</c>/<c>…Tracked</c> methods return tracked entities.</summary>
public interface IDemandData
{
    Task<Demand?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> HasExternalStageAsync(Guid demandId, CancellationToken cancellationToken);

    /// <summary>The demand is a W1 permanent-issue demand; it moves only through the permanent-issue workflow.</summary>
    Task<bool> IsPermanentIssueAsync(Guid demandId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DemandLine>> GetLinesTrackedAsync(Guid demandId, CancellationToken cancellationToken);

    /// <summary>Demands linked to a dispatch document (through a DISPATCHED event), tracked.</summary>
    Task<IReadOnlyList<Demand>> FindByDispatchAsync(Guid dispatchDocumentId, CancellationToken cancellationToken);

    /// <summary>Dispatch documents linked to the demand.</summary>
    Task<IReadOnlyList<Guid>> GetDispatchIdsAsync(Guid demandId, CancellationToken cancellationToken);

    /// <summary>Dispatches of the demand that already have a RECEIVED event.</summary>
    Task<IReadOnlyList<Guid>> GetReceivedDispatchIdsAsync(Guid demandId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DemandListItem>> ListAsync(IReadOnlyCollection<Guid> unitIds, string? statusCode, int skip, int take, CancellationToken cancellationToken);

    Task<int> CountAsync(IReadOnlyCollection<Guid> unitIds, string? statusCode, CancellationToken cancellationToken);

    Task<DemandDetail?> DetailAsync(Guid id, CancellationToken cancellationToken);

    void Add(object entity);

    void Remove(object entity);
}

public sealed record DemandLineInput(Guid ItemTypeId, int Quantity, string? Remarks = null);

public sealed record CreateDemand(Guid UnitId, string Purpose, IReadOnlyList<DemandLineInput> Lines, DateOnly? RequiredBy = null, string? Remarks = null);

/// <summary>Changes a draft or returned demand (header and all lines).</summary>
public sealed record UpdateDemand(string Purpose, IReadOnlyList<DemandLineInput> Lines, DateOnly? RequiredBy = null, string? Remarks = null);

public sealed record DemandCreated(Guid DemandId, string DemandNumber);

public sealed record DemandSubmitted(string StatusCode, Guid ApprovalRequestId);

public sealed record DemandListItem(
    Guid Id, string DemandNumber, Guid UnitId, string StatusCode, string Purpose, DateOnly? RequiredBy, DateTime CreatedAt, Guid MakerUserId,
    string? MakerName, DateTime? SubmittedAt, Guid? ApprovalRequestId, int LineCount, bool IsUrgent = false);

public sealed record DemandLineView(Guid Id, int LineNo, Guid ItemTypeId, string ItemCode, string ItemName, int Quantity, string? Remarks);

public sealed record DemandEventView(string EventCode, Guid ActorUserId, string? ActorName, DateTime OccurredAt, Guid? ApprovalRequestId, Guid? DocumentId, string? DocumentNumber, string? Remarks);

/// <summary>One stage of a demand: a step of one of its approval requests (newest request last).</summary>
public sealed record DemandStageView(
    Guid ApprovalRequestId, int StepNo, string StepActionCode, string? RequiredRoleCode, string? RequiredRoleName, string? PortalCode,
    string? DecisionCode, string? DecidedByName, DateTime? DecidedAt, string? Remarks);

/// <summary>The SIMULATED higher-formation record of a demand.</summary>
public sealed record DemandExternalView(string Reference, DateTime ForwardedAt, string? ForwardedByName, DateTime AuthorisedAt, bool IsSimulated);

public sealed record DemandDetail(
    DemandListItem Demand, string? Remarks, IReadOnlyList<DemandLineView> Lines, IReadOnlyList<DemandStageView> Stages, IReadOnlyList<DemandEventView> Events,
    DemandExternalView? External = null);
