using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Transactions;
using Inventory.Application.Common.Abstractions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// Follows every step of a permanent-issue request. Before a step is decided it enforces the control of that stage: the Company
/// Commander must remark on an identical item already held, the Kote JCO needs a reserved serial, the Quartermaster needs the
/// entitlement to be within the authorised holding (or a remark). After it, the stage is recorded and the Subedar Major's step
/// prepares the order draft. Stages are recognised by the role of the step, so the controls follow the configured chain.
/// </summary>
public sealed class PermanentIssueStepObserver(IPermanentIssueData data, IDemandData demands, IApprovalData approvalData, IAdministrationReader administration, IClock clock) : IApprovalStepObserver
{
    private static readonly (string Role, string Stage)[] StageByRole =
    [
        ("COY_JCO", PermanentIssueStages.VerifiedCompany),
        ("COY_COMMANDER", PermanentIssueStages.CompanyApproved),
        ("KOTE_JCO", PermanentIssueStages.Reserved),
        ("QUARTERMASTER", PermanentIssueStages.QmCleared),
        ("BN_SUB_MAJOR", PermanentIssueStages.SmVerified),
        ("BN_2IC", PermanentIssueStages.SecondInCommandReviewed),
        ("BN_CO", PermanentIssueStages.CoApproved),
    ];

    public string SubjectType => ApprovalSubjects.PermanentIssue;

    public async Task BeforeDecisionAsync(ApprovalRequest request, ApprovalRequestStep step, string decisionCode, string? remarks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(step);
        if (decisionCode != ApprovalDecisions.Approved)
        {
            return;
        }

        var issue = Guard.Found(await data.FindAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Permanent issue", request.SubjectId);
        switch (await RoleOfAsync(step, cancellationToken).ConfigureAwait(false))
        {
            case "COY_COMMANDER":
                Guard.Rule(!issue.IdenticalItemHeld || !string.IsNullOrWhiteSpace(remarks), "dmd.permanent.cc_remark",
                    "The soldier already holds an item of this type on charge: the Company Commander must record a remark.");
                break;
            case "KOTE_JCO":
                Guard.Rule(await data.FindActiveReservationAsync(issue.DemandId, cancellationToken).ConfigureAwait(false) is not null, "dmd.permanent.reservation_required",
                    "A serviceable free serial must be reserved against the demand before this stage is decided.");
                break;
            case "QUARTERMASTER":
                var demand = Guard.Found(await demands.FindAsync(issue.DemandId, cancellationToken).ConfigureAwait(false), "Demand", issue.DemandId);
                var date = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
                var position = await data.GetEntitlementAsync(demand.UnitId, issue.ItemTypeId, date, cancellationToken).ConfigureAwait(false);
                Guard.Rule(position.StatusCode == EntitlementStatuses.Within || !string.IsNullOrWhiteSpace(remarks), "dmd.permanent.entitlement_remark",
                    $"The entitlement check is {position.StatusCode} (authorised {position.Authorised?.ToString() ?? "none"}, held {position.Held}): record why the demand may proceed.");
                break;
            default:
                break;
        }
    }

    public async Task AfterDecisionAsync(ApprovalRequest request, ApprovalRequestStep step, string decisionCode, string? remarks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(step);
        var issue = Guard.Found(await data.FindAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Permanent issue", request.SubjectId);
        var actor = step.DecidedByUserId ?? request.MakerUserId;
        var role = await RoleOfAsync(step, cancellationToken).ConfigureAwait(false);
        if (decisionCode != ApprovalDecisions.Approved)
        {
            data.Add(new IssueEvent { DemandId = issue.DemandId, EventCode = decisionCode, StageCode = issue.StageCode, ActorUserId = actor, OccurredAt = clock.UtcNow, Remarks = $"Step {step.StepNo}{(role is null ? string.Empty : $" ({role})")}: {remarks}" });
            return;
        }

        var stage = StageByRole.FirstOrDefault(r => r.Role == role).Stage;
        if (stage is not null)
        {
            issue.StageCode = stage;
        }

        data.Add(new IssueEvent { DemandId = issue.DemandId, EventCode = $"STEP_{step.StepActionCode}", StageCode = issue.StageCode, ActorUserId = actor, OccurredAt = clock.UtcNow, Remarks = remarks });
        if (role == "BN_SUB_MAJOR" && await data.FindOpenOrderAsync(issue.DemandId, cancellationToken).ConfigureAwait(false) is null)
        {
            // Step 6: "prepare order draft". The draft has no number; the Commanding Officer's approval numbers it.
            data.Add(new IssueOrder { DemandId = issue.DemandId, PreparedByUserId = actor, PreparedAt = clock.UtcNow });
            data.Add(new IssueEvent { DemandId = issue.DemandId, EventCode = "ORDER_DRAFTED", StageCode = issue.StageCode, ActorUserId = actor, OccurredAt = clock.UtcNow });
        }
    }

    private async Task<string?> RoleOfAsync(ApprovalRequestStep step, CancellationToken cancellationToken)
    {
        if (step.RequiredRoleId is not { } roleId)
        {
            return null;
        }

        foreach (var (role, _) in StageByRole)
        {
            if (await approvalData.FindRoleIdAsync(role, cancellationToken).ConfigureAwait(false) == roleId)
            {
                return role;
            }
        }

        return null;
    }
}

/// <summary>
/// The end of a permanent-issue request. Approval by the Commanding Officer numbers the Issue Order (IO-yyyy-nnnn) and starts its
/// validity when the unit has set one; it issues nothing. A rejection or a return sends the demand back to the Havildar with the
/// reason, releases any reserved serial and cancels the order.
/// </summary>
public sealed class PermanentIssueApprovalHandler(IPermanentIssueData data, IDemandData demands, IApprovalData approvalData, IRecordNumbers numbers, IAdministrationReader administration, IClock clock) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.PermanentIssue;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (demand, issue, last) = await LoadAsync(request, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var local = await administration.ToLocalDateAsync(now, cancellationToken).ConfigureAwait(false);
        var order = await data.FindOpenOrderAsync(demand.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            order = new IssueOrder { DemandId = demand.Id, PreparedByUserId = request.MakerUserId, PreparedAt = now };
            data.Add(order);
        }

        order.OrderNumber = await numbers.NextAsync(RecordSeries.IssueOrder, local.Year, cancellationToken).ConfigureAwait(false);
        order.StatusCode = IssueOrderStatuses.Active;
        order.ApprovedByUserId = last?.DecidedByUserId;
        order.ApprovedAt = now;
        var raw = await administration.GetSettingValueAsync(SettingKeys.IssueOrderValidityDays, cancellationToken).ConfigureAwait(false);
        order.ValidUntil = int.TryParse(raw?.Trim(), out var days) && days > 0 ? now.AddDays(days) : null;
        demand.StatusCode = DemandStatuses.Approved;
        issue.StageCode = PermanentIssueStages.CoApproved;
        demands.Add(new DemandEvent { DemandId = demand.Id, EventCode = DemandEvents.Approved, ActorUserId = last?.DecidedByUserId ?? request.MakerUserId, OccurredAt = now, ApprovalRequestId = request.Id, Remarks = last?.Remarks });
        var validity = order.ValidUntil is null ? "Validity period not configured (ISSUE_ORDER_VALIDITY_DAYS): the order does not expire." : $"Valid until {order.ValidUntil:yyyy-MM-dd HH:mm} UTC.";
        data.Add(new IssueEvent { DemandId = demand.Id, EventCode = "ORDER_ISSUED", StageCode = issue.StageCode, ActorUserId = last?.DecidedByUserId ?? request.MakerUserId, OccurredAt = now, Remarks = $"{order.OrderNumber}. {validity}" });
    }

    public Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken) => ReturnToMakerAsync(request, "REJECTED", cancellationToken);

    public Task OnReturnedAsync(ApprovalRequest request, CancellationToken cancellationToken) => ReturnToMakerAsync(request, "RETURNED", cancellationToken);

    private async Task ReturnToMakerAsync(ApprovalRequest request, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (demand, issue, last) = await LoadAsync(request, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var actor = last?.DecidedByUserId ?? request.MakerUserId;
        demand.StatusCode = DemandStatuses.Returned;
        issue.StageCode = PermanentIssueStages.Returned;
        issue.IsUrgent = false;
        demands.Add(new DemandEvent
        {
            DemandId = demand.Id, EventCode = code == "REJECTED" ? DemandEvents.Rejected : DemandEvents.Returned, ActorUserId = actor, OccurredAt = now, ApprovalRequestId = request.Id, Remarks = last?.Remarks,
        });
        if (await data.FindOpenOrderAsync(demand.Id, cancellationToken).ConfigureAwait(false) is { } order)
        {
            order.StatusCode = IssueOrderStatuses.Cancelled;
        }

        // The handler cannot depend on IssueHandoverService (it reaches ApprovalService through DocumentService), so the release is written here.
        if (await data.FindActiveReservationAsync(demand.Id, cancellationToken).ConfigureAwait(false) is { } reservation)
        {
            reservation.StateCode = ReservationStates.Released;
            reservation.ReleasedAt = now;
            reservation.ReleasedByUserId = actor;
            reservation.ReleaseReason = $"Demand {code.ToLowerInvariant()}: {last?.Remarks}";
            data.Add(new IssueEvent { DemandId = demand.Id, EventCode = "RESERVATION_RELEASED", ActorUserId = actor, OccurredAt = now, Remarks = reservation.ReleaseReason });
        }

        data.Add(new IssueEvent { DemandId = demand.Id, EventCode = $"{code}_TO_HAV", StageCode = issue.StageCode, ActorUserId = actor, OccurredAt = now, Remarks = last?.Remarks });
    }

    private async Task<(Demand Demand, PermanentIssue Issue, ApprovalRequestStep? Last)> LoadAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        var issue = Guard.Found(await data.FindAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Permanent issue", request.SubjectId);
        var demand = Guard.Found(await demands.FindAsync(issue.DemandId, cancellationToken).ConfigureAwait(false), "Demand", issue.DemandId);
        Guard.Rule(demand.StatusCode == DemandStatuses.Submitted && demand.ApprovalRequestId == request.Id, "dmd.demand.state", "The demand is not waiting for this request.");
        var steps = await approvalData.GetRequestStepsTrackedAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return (demand, issue, steps.Where(s => s.DecisionCode is not null).MaxBy(s => s.StepNo));
    }
}

/// <summary>
/// W3 meets W1 (step 14): when a RETURN of the issued item is posted the permanent issue is CLOSED; until then it stays on the
/// outstanding list as PENDING-RETURN (its assignment is ACTIVE).
/// </summary>
public sealed class PermanentIssueReturnHandler(IPermanentIssueData data, ITransactionData transactions, IClock clock) : IDocumentEventHandler
{
    public async Task OnPostedAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        if (document.DocumentKindCode != DocumentKinds.Return)
        {
            return;
        }

        foreach (var line in lines.Where(l => l.RelatedLineId is not null))
        {
            var issueLine = await transactions.FindLineAsync(line.RelatedLineId!.Value, cancellationToken).ConfigureAwait(false);
            var handover = issueLine is null ? null : await data.FindHandoverByDocumentAsync(issueLine.DocumentId, cancellationToken).ConfigureAwait(false);
            if (handover is null || handover.StatusCode is not (HandoverStatuses.Issued or HandoverStatuses.Accounted))
            {
                continue;
            }

            if (await data.FindByDemandAsync(handover.DemandId, cancellationToken).ConfigureAwait(false) is { } issue)
            {
                issue.StageCode = PermanentIssueStages.Closed;
                data.Add(new IssueEvent { DemandId = issue.DemandId, EventCode = "RETURNED_W3", StageCode = issue.StageCode, ActorUserId = document.PostedByUserId ?? document.MakerUserId, OccurredAt = clock.UtcNow, Remarks = $"Returned on {document.DocumentNumber}" });
            }
        }
    }

    public Task OnCancelledAsync(TransactionDocument document, CancellationToken cancellationToken) => Task.CompletedTask;
}
