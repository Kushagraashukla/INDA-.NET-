using System.Text.RegularExpressions;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Audit;

namespace Inventory.Application.Modules.Approvals;

/// <summary>
/// Approval matrix and maker-checker workflow (DATABASE_DESIGN §4.8, §8.2, ADR-08): rule
/// resolution (most specific scope wins, fail-safe default), request creation with a step
/// snapshot, eligible checkers, and approve/reject decisions. The maker can never decide their own
/// request (checked here and by trigger). Subject modules react through <see cref="IApprovalOutcomeHandler"/>.
/// </summary>
public sealed partial class ApprovalService(
    IApprovalData data,
    IOrganizationData organization,
    IAdministrationReader administration,
    IAccessControl access,
    ISecurityEventLog securityEvents,
    IUnitOfWork unitOfWork,
    IClock clock,
    IEnumerable<IApprovalOutcomeHandler> handlers)
{
    /// <summary>Setting value that switches the no-rule default off; anything else keeps it fail-safe.</summary>
    public const string DefaultNotRequired = "NOT_REQUIRED";

    public async Task<Guid> CreateRuleAsync(CreateApprovalRule command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.ApprovalRuleManage, cancellationToken).ConfigureAwait(false);

        var actionCode = Guard.Required(command.ActionCode, "Action code").ToUpperInvariant();
        Guard.Rule(ActionCodePattern().IsMatch(actionCode), "apr.rule.action_code", "The action code must look like 'TRX.RECEIPT'.");
        Guard.Rule(!command.RequiresApproval || command.Steps.Count > 0, "apr.rule.steps", "A rule that requires approval needs at least one step.");
        Guard.Rule(
            command.Steps.All(s => (s.RequiredRoleId is null) != (s.RequiredAppointmentId is null)),
            "apr.rule.step_requirement",
            "Each step requires either a role or an appointment.");

        // Rules are not edited once used: the open rule of the same action and scope ends the day before.
        foreach (var open in (await data.GetRulesAsync(actionCode, cancellationToken).ConfigureAwait(false))
                     .Where(r => r.ScopeUnitId == command.ScopeUnitId && r.EffectiveTo is null && r.EffectiveFrom < command.EffectiveFrom))
        {
            open.EffectiveTo = command.EffectiveFrom.AddDays(-1);
        }

        var rule = new ApprovalRule
        {
            ActionCode = actionCode,
            ScopeUnitId = command.ScopeUnitId,
            IncludeSubunits = command.IncludeSubunits,
            RequiresApproval = command.RequiresApproval,
            EffectiveFrom = command.EffectiveFrom,
            Remarks = Guard.Optional(command.Remarks),
        };
        data.Add(rule);
        var stepNo = 0;
        foreach (var step in command.RequiresApproval ? command.Steps : [])
        {
            data.Add(new ApprovalRuleStep
            {
                RuleId = rule.Id,
                StepNo = ++stepNo,
                RequiredRoleId = step.RequiredRoleId,
                RequiredAppointmentId = step.RequiredAppointmentId,
                AllowPriorStepApprover = step.AllowPriorStepApprover,
            });
        }

        securityEvents.Record(SecurityEventTypes.ApprovalRuleChanged, null, null, new { actionCode, command.ScopeUnitId, command.EffectiveFrom, command.RequiresApproval });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rule.Id;
    }

    /// <summary>Rule that applies to an action for a unit on a date (§8.2 step 1).</summary>
    public async Task<ApprovalResolution> ResolveAsync(string actionCode, Guid unitId, DateOnly date, CancellationToken cancellationToken)
    {
        var rules = (await data.GetRulesAsync(actionCode, cancellationToken).ConfigureAwait(false)).Where(r => r.IsEffectiveOn(date)).ToList();
        var ancestors = await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false);

        ApprovalRule? best = null;
        var bestDistance = int.MaxValue;
        foreach (var rule in rules)
        {
            var distance = rule.ScopeUnitId switch
            {
                null => int.MaxValue - 1,
                { } scope when scope == unitId => 0,
                { } scope when rule.IncludeSubunits && IndexOf(ancestors, scope) is var i && i >= 0 => i + 1,
                _ => -1,
            };
            if (distance >= 0 && distance < bestDistance)
            {
                best = rule;
                bestDistance = distance;
            }
        }

        if (best is not null)
        {
            var steps = await data.GetRuleStepsAsync(best.Id, cancellationToken).ConfigureAwait(false);
            Guard.Rule(!best.RequiresApproval || steps.Count > 0, "apr.rule.steps", $"The approval rule for {actionCode} has no steps.");
            return new ApprovalResolution(
                best.Id,
                best.RequiresApproval,
                [.. steps.OrderBy(s => s.StepNo).Select(s => new ApprovalStepInput(s.RequiredRoleId, s.RequiredAppointmentId, s.AllowPriorStepApprover))]);
        }

        var whenNoRule = await administration.GetTextAsync(SettingKeys.ApprovalDefaultWhenNoRule, SettingKeys.ApprovalDefaultWhenNoRuleSeed, cancellationToken)
            .ConfigureAwait(false);
        if (string.Equals(whenNoRule, DefaultNotRequired, StringComparison.OrdinalIgnoreCase))
        {
            return new ApprovalResolution(null, false, []);
        }

        var roleCode = await administration.GetTextAsync(SettingKeys.ApprovalDefaultRoleCode, SettingKeys.ApprovalDefaultRoleCodeSeed, cancellationToken)
            .ConfigureAwait(false);
        var roleId = await data.FindRoleIdAsync(roleCode, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException("apr.default_role_missing", $"No approval rule applies and the default approver role '{roleCode}' does not exist.");
        return new ApprovalResolution(null, true, [new ApprovalStepInput(roleId, null)]);
    }

    /// <summary>
    /// Creates the request and its step snapshot when approval applies (§8.2 step 3); returns null
    /// when the action may be posted without a checker. The caller saves with its own changes.
    /// </summary>
    public async Task<ApprovalRequest?> SubmitAsync(ApprovalSubmission submission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submission);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var resolution = await ResolveAsync(submission.ActionCode, submission.ScopeUnitId, today, cancellationToken).ConfigureAwait(false);
        if (!resolution.RequiresApproval)
        {
            return null;
        }

        var request = new ApprovalRequest
        {
            ActionCode = submission.ActionCode,
            SubjectType = submission.SubjectType,
            SubjectId = submission.SubjectId,
            SubjectReference = submission.SubjectReference,
            ScopeUnitId = submission.ScopeUnitId,
            RuleId = resolution.RuleId,
            MakerUserId = submission.MakerUserId,
            SubmittedAt = clock.UtcNow,
        };
        data.Add(request);
        var stepNo = 0;
        foreach (var step in resolution.Steps)
        {
            data.Add(new ApprovalRequestStep
            {
                RequestId = request.Id,
                StepNo = ++stepNo,
                RequiredRoleId = step.RequiredRoleId,
                RequiredAppointmentId = step.RequiredAppointmentId,
                AllowPriorStepApprover = step.AllowPriorStepApprover,
            });
        }

        return request;
    }

    /// <summary>Approves or rejects the current step as the signed-in user (§8.2 steps 4–5).</summary>
    public Task<string> DecideAsync(Guid requestId, bool approve, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var checker = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var request = Guard.Found(await data.FindRequestAsync(requestId, ct).ConfigureAwait(false), "Approval request", requestId);
                Guard.Rule(request.StatusCode == ApprovalRequestStatuses.Pending, "apr.request.decided", "The request has already been decided.");
                Guard.Rule(request.MakerUserId != checker, "apr.maker_checker", "The maker of a request cannot approve or reject it.");

                var steps = await data.GetRequestStepsTrackedAsync(requestId, ct).ConfigureAwait(false);
                var step = steps.First(s => s.DecisionCode is null);
                Guard.Rule(
                    step.AllowPriorStepApprover || !steps.Any(s => s.StepNo < step.StepNo && s.DecidedByUserId == checker),
                    "apr.distinct_approvers",
                    "The same person cannot decide two steps of this request.");
                var (eligible, actingAppointmentId) = await IsEligibleAsync(step, request.ScopeUnitId, checker, ct).ConfigureAwait(false);
                if (!eligible)
                {
                    throw new AccessDeniedException(PermissionCatalog.ApprovalDecide);
                }

                var reason = Guard.Optional(remarks);
                Guard.Rule(approve || reason is not null, "apr.reject.reason", "A rejection needs a reason.");

                var now = clock.UtcNow;
                step.DecisionCode = approve ? ApprovalDecisions.Approved : ApprovalDecisions.Rejected;
                step.DecidedByUserId = checker;
                step.DecidedAt = now;
                step.ActingAppointmentId = actingAppointmentId;
                step.Remarks = reason;

                var isFinal = !approve || steps.All(s => s.DecisionCode is not null);
                if (isFinal)
                {
                    request.StatusCode = approve ? ApprovalRequestStatuses.Approved : ApprovalRequestStatuses.Rejected;
                    request.CompletedAt = now;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                if (isFinal)
                {
                    foreach (var handler in handlers.Where(h => h.SubjectType == request.SubjectType))
                    {
                        await (approve ? handler.OnApprovedAsync(request, ct) : handler.OnRejectedAsync(request, ct)).ConfigureAwait(false);
                    }

                    await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                }

                return request.StatusCode;
            },
            cancellationToken);

    /// <summary>Users who may decide the current step: eligible by role scope or appointment, never the maker or (unless allowed) an earlier approver.</summary>
    public async Task<IReadOnlyList<Guid>> GetEligibleApproversAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var request = Guard.Found(await data.FindRequestAsync(requestId, cancellationToken).ConfigureAwait(false), "Approval request", requestId);
        if (request.StatusCode != ApprovalRequestStatuses.Pending)
        {
            return [];
        }

        var steps = await data.GetRequestStepsTrackedAsync(requestId, cancellationToken).ConfigureAwait(false);
        var step = steps.First(s => s.DecisionCode is null);
        var excluded = new HashSet<Guid> { request.MakerUserId };
        if (!step.AllowPriorStepApprover)
        {
            excluded.UnionWith(steps.Where(s => s.DecidedByUserId is not null).Select(s => s.DecidedByUserId!.Value));
        }

        var candidates = await CandidatesAsync(step, request.ScopeUnitId, cancellationToken).ConfigureAwait(false);
        return [.. candidates.Where(u => !excluded.Contains(u)).Distinct()];
    }

    private async Task<(bool Eligible, Guid? ActingAppointmentId)> IsEligibleAsync(ApprovalRequestStep step, Guid scopeUnitId, Guid userId, CancellationToken cancellationToken)
    {
        var candidates = await CandidatesAsync(step, scopeUnitId, cancellationToken).ConfigureAwait(false);
        return candidates.Contains(userId) ? (true, step.RequiredAppointmentId) : (false, null);
    }

    private async Task<IReadOnlyList<Guid>> CandidatesAsync(ApprovalRequestStep step, Guid scopeUnitId, CancellationToken cancellationToken)
    {
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        if (step.RequiredAppointmentId is { } appointmentId)
        {
            return await data.GetAppointmentHolderUserIdsAsync(appointmentId, today, cancellationToken).ConfigureAwait(false);
        }

        var grants = await data.GetRoleGrantsAsync(step.RequiredRoleId!.Value, today, cancellationToken).ConfigureAwait(false);
        var ancestors = await organization.GetAncestorIdsAsync(scopeUnitId, cancellationToken).ConfigureAwait(false);
        return [.. grants.Where(g => g.ScopeUnitId == scopeUnitId || (g.IncludeSubunits && IndexOf(ancestors, g.ScopeUnitId) >= 0)).Select(g => g.UserId)];
    }

    private static int IndexOf(IReadOnlyList<Guid> list, Guid value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return i;
            }
        }

        return -1;
    }

    [GeneratedRegex("^[A-Z]{3}\\.[A-Z][A-Z_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ActionCodePattern();
}
