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

    /// <summary>Leave-roster entries in force on the date (not cancelled).</summary>
    Task<IReadOnlyList<DelegationView>> GetActiveDelegationsAsync(DateOnly date, CancellationToken cancellationToken);

    void Add(object entity);
}

/// <summary>An approver absent on the roster, who may decide in their place (null = on leave with no delegate) within the scope unit.</summary>
public sealed record DelegationView(Guid AbsentUserId, Guid? DelegateUserId, Guid ScopeUnitId);

/// <summary>A valid grant of a role: who, where, which grant row and the role's portal (null = general role).</summary>
public sealed record RoleGrantView(Guid UserId, Guid ScopeUnitId, bool IncludeSubunits, Guid UserRoleId = default, string? PortalCode = null);

/// <param name="StepActionCode">What the step's decider does (<see cref="StepActions"/>); defaults to approval.</param>
public sealed record ApprovalStepInput(Guid? RequiredRoleId, Guid? RequiredAppointmentId, bool AllowPriorStepApprover = false, string StepActionCode = StepActions.Approve);

/// <summary>Whether the signed-in user can decide the current step of a request now; <see cref="Reason"/> explains a refusal.</summary>
public sealed record StepEligibility(bool CanDecideNow, string? Reason);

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
    Guid MakerUserId,
    bool Mandatory = false);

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

    /// <summary>The request was returned for correction. Subjects without a correction path treat it as a rejection.</summary>
    Task OnReturnedAsync(ApprovalRequest request, CancellationToken cancellationToken) => OnRejectedAsync(request, cancellationToken);
}

/// <summary>
/// A subject module may check and follow every step of its requests, not only the last one (the outcome handler is called
/// only when the request ends). <see cref="BeforeDecisionAsync"/> may refuse the decision; both run in the decision's transaction.
/// </summary>
public interface IApprovalStepObserver
{
    string SubjectType { get; }

    Task BeforeDecisionAsync(ApprovalRequest request, ApprovalRequestStep step, string decisionCode, string? remarks, CancellationToken cancellationToken);

    Task AfterDecisionAsync(ApprovalRequest request, ApprovalRequestStep step, string decisionCode, string? remarks, CancellationToken cancellationToken);
}
