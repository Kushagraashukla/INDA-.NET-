using Inventory.Domain.Modules.Approvals;

namespace Inventory.Application.Modules.Approvals;

/// <summary>Persistence port of the Approvals module. <c>Find…</c>/<c>Get…Tracked</c> methods return tracked entities.</summary>
public interface IApprovalData
{
    /// <summary>All rules of an action (any scope, any period).</summary>
    Task<IReadOnlyList<ApprovalRule>> GetRulesAsync(string actionCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalRuleStep>> GetRuleStepsAsync(Guid ruleId, CancellationToken cancellationToken);

    Task<ApprovalRequest?> FindRequestAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Steps of a request in step order (tracked).</summary>
    Task<IReadOnlyList<ApprovalRequestStep>> GetRequestStepsTrackedAsync(Guid requestId, CancellationToken cancellationToken);

    Task<Guid?> FindRoleIdAsync(string roleCode, CancellationToken cancellationToken);

    /// <summary>Active, non-System users holding a grant of the role valid on the date.</summary>
    Task<IReadOnlyList<RoleGrantView>> GetRoleGrantsAsync(Guid roleId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Active, non-System users whose person holds the appointment (substantive or acting) on the date.</summary>
    Task<IReadOnlyList<Guid>> GetAppointmentHolderUserIdsAsync(Guid appointmentId, DateOnly date, CancellationToken cancellationToken);

    void Add(object entity);
}

public sealed record RoleGrantView(Guid UserId, Guid ScopeUnitId, bool IncludeSubunits);

public sealed record ApprovalStepInput(Guid? RequiredRoleId, Guid? RequiredAppointmentId, bool AllowPriorStepApprover = false);

/// <summary>New matrix rule; an open rule of the same action and scope is ended the day before.</summary>
public sealed record CreateApprovalRule(
    string ActionCode,
    Guid? ScopeUnitId,
    bool IncludeSubunits,
    bool RequiresApproval,
    DateOnly EffectiveFrom,
    IReadOnlyList<ApprovalStepInput> Steps,
    string? Remarks = null);

/// <summary>What a module asks Approvals for when a maker submits a subject.</summary>
public sealed record ApprovalSubmission(
    string ActionCode,
    string SubjectType,
    Guid SubjectId,
    string SubjectReference,
    Guid ScopeUnitId,
    Guid MakerUserId);

/// <summary>Resolved rule for an action and unit. <see cref="RuleId"/> is null when the installation default applied.</summary>
public sealed record ApprovalResolution(Guid? RuleId, bool RequiresApproval, IReadOnlyList<ApprovalStepInput> Steps);

/// <summary>
/// Subject modules react to the outcome of their requests (events go up, ADR-02): Approvals sits
/// below Transactions, Maintenance and Reconciliation, so it calls back through this contract.
/// Handlers run in the decision's transaction; a failure rolls the decision back.
/// </summary>
public interface IApprovalOutcomeHandler
{
    string SubjectType { get; }

    Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken);

    Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken);
}
