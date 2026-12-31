using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Queries;

/// <summary>The undecided current step of a pending approval request, with what is needed to decide who may act.</summary>
public sealed record PendingStep(
    Guid RequestId, string ActionCode, string SubjectType, Guid SubjectId, string SubjectReference, Guid ScopeUnitId, Guid MakerUserId, DateTime SubmittedAt,
    int StepNo, int StepCount, string StepActionCode, Guid? RequiredRoleId, string? RequiredRoleCode, string? RequiredRoleName, string? PortalCode,
    Guid? RequiredAppointmentId, bool AllowPriorStepApprover, IReadOnlyList<Guid> PriorDeciders);

/// <summary>A valid grant of the signed-in user (any profile).</summary>
public sealed record UserGrant(Guid UserRoleId, Guid RoleId, string RoleCode, Guid ScopeUnitId, bool IncludeSubunits, string? PortalCode);

/// <summary>A posted dispatch still in transit (no live receipt).</summary>
public sealed record InTransitDispatch(Guid DocumentId, string DocumentNumber, Guid FromStoreId, Guid ToStoreId, Guid ToStoreUnitId, DateTime EffectiveAt);

/// <summary>Read port for workflow guidance and task lists.</summary>
public interface IWorkflowQueryData
{
    Task<IReadOnlyList<PendingStep>> PendingStepsAsync(Guid? requestId, CancellationToken cancellationToken);

    /// <summary>Of these demand / permanent-issue ids, the ones whose W1 demand is marked urgent and still open.</summary>
    Task<IReadOnlySet<Guid>> UrgentIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The unit and all units below it.</summary>
    Task<IReadOnlyList<Guid>> SubtreeAsync(Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RequestStepRow>> RequestStepsAsync(Guid requestId, CancellationToken cancellationToken);

    Task<(Guid? UnitId, string Name)?> PersonAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Display names and portals of roles, by id.</summary>
    Task<IReadOnlyDictionary<Guid, (string Name, string? PortalCode)>> RoleNamesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<UserGrant>> UserGrantsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> UserAppointmentIdsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken);

    /// <summary>The newest approval request of a subject, with its last decided step (action and decision).</summary>
    Task<(Guid RequestId, string StatusCode, int? LastStepNo, string? LastStepAction, string? LastDecision)?> LatestRequestAsync(string subjectType, Guid subjectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DemandListItem>> MakerOpenDemandsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Transfers still moving, plus temporary ones not yet brought back (their end date may pass).</summary>
    Task<IReadOnlyList<OpenTransfer>> OpenTransfersAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<OpenReturn>> OpenReturnsAsync(CancellationToken cancellationToken);

    /// <summary>Returned items recorded as damaged that nobody has reported to maintenance yet.</summary>
    Task<IReadOnlyList<UnreportedDamage>> UnreportedDamageAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<InTransitDispatch>> InTransitDispatchesAsync(Guid? dispatchDocumentId, CancellationToken cancellationToken);

    /// <summary>Recent posted receipts against a dispatch (newest first).</summary>
    Task<IReadOnlyList<(Guid DocumentId, string DocumentNumber, Guid UnitId)>> RecentDispatchReceiptsAsync(int take, CancellationToken cancellationToken);
}

/// <summary>
/// Next-step guidance derived from real workflow state. <see cref="NextActionCode"/>: SUBMIT,
/// CORRECT, DECIDE, DISPATCH, RECEIVE, ACCEPT or NONE. <see cref="CanActNow"/> is true only when
/// the signed-in user may perform that action. The client
/// turns the codes into text; nothing here approves or moves anything.
/// </summary>
public sealed record WorkflowGuidance(
    string SubjectType, Guid SubjectId, string Reference, string StatusCode, string NextActionCode,
    int? StepNo, int? StepCount, string? StepActionCode, string? RequiredRoleCode, string? RequiredRoleName, string? PortalCode,
    bool CanActNow, bool Blocked, string? ReasonCode,
    int? LastStepNo, string? LastStepActionCode, string? LastDecisionCode, IReadOnlyList<Guid> RelatedDocumentIds)
{
    /// <summary>The whole sequence with what is done, current and still pending.</summary>
    public IReadOnlyList<GuidanceStep> Steps { get; init; } = [];
}

/// <summary>
/// One step of a record's sequence. <see cref="State"/>: DONE, CURRENT, PENDING or STOPPED. <see cref="Code"/> is
/// CREATE, SUBMIT, an approval action, FORWARD_EXTERNAL, DISPATCH, RECEIVE, ACCEPT or RECORD.
/// </summary>
public sealed record GuidanceStep(int No, string Code, string State, string? RoleName, string? PortalCode, string? ByName, DateTime? At);

/// <summary>A step of an approval request, for the sequence.</summary>
public sealed record RequestStepRow(int StepNo, string StepActionCode, string? RoleName, string? PortalCode, string? DecisionCode, string? ByName, DateTime? At);

/// <summary>Something waiting for the signed-in user.</summary>
/// <summary>An open W6 transfer, for the task list: who must act depends on the status.</summary>
public sealed record OpenTransfer(
    Guid Id, string TransferNumber, Guid UnitId, Guid ToUnitId, string StatusCode, bool IsTemporary, DateOnly? ExpectedReturnOn, DateTime Since, DateTime? CarrierSignedAt);

/// <summary>An open W3 return request, for the task list: who must act depends on the status.</summary>
/// <summary><see cref="ConditionsPending"/>: some received line has no condition yet (the Kote JCO cannot verify before every condition is recorded).</summary>
public sealed record OpenReturn(Guid Id, string ReturnNumber, Guid UnitId, string StatusCode, DateTime Since, bool ConditionsPending = false);

/// <summary>A received item recorded as "defect reported" for which no defect has been reported to maintenance yet (the W3 to W4 hand-over).</summary>
public sealed record UnreportedDamage(Guid ReturnId, string ReturnNumber, Guid UnitId, string SerialNumber, DateTime Since);

public sealed record WorkTask(
    string Kind, string SubjectType, Guid SubjectId, string Reference, string ActionCode, string? StepActionCode, string? PortalCode,
    string? RequiredRoleCode, Guid ScopeUnitId, bool CanActNow, DateTime Since,
    string? Title = null, string? StageCode = null, DateOnly? DueDate = null, string? Detail = null, bool IsUrgent = false, string? WorkflowCode = null);

/// <summary>
/// Demand reads and the workflow guidance/task engine. Read rules: a demand is visible to holders of
/// <c>dmd.raise</c>, <c>apr.decide</c> or <c>inv.stock.view</c> on its unit (sub-units included), and to its maker.
/// </summary>
public sealed class WorkflowQueries(
    IWorkflowQueryData data,
    IDemandData demands,
    ITransactionData transactions,
    IOrganizationData organization,
    ApprovalService approvals,
    TechnicalAcceptanceGate acceptance,
    IAccessControl access,
    IAdministrationReader administration,
    Modules.Maintenance.FaultyItemService faulty,
    DetailQueries detail,
    IIdentityData identity,
    Inventory.Application.Modules.Inspections.VerificationQueries verification,
    Inventory.Application.Modules.Ammunition.AmmunitionQueries ammunition,
    PermanentIssueQueries permanentIssue,
    DutyQueries duty,
    Modules.Receipts.WeaponRegistrationQueries weaponRegistrations,
    IClock clock)
{
    /// <summary>
    /// W6: each open transfer is a task for the role whose step is next, and the Quartermaster is alerted when a temporary transfer is past its end date
    /// or when the consignee's acknowledgement has not come within TRANSFER_ACK_DAYS (no alert while that setting is empty).
    /// </summary>
    private async Task AddTransferTasksAsync(List<WorkTask> tasks, DateOnly today, CancellationToken ct)
    {
        var raw = await administration.GetSettingValueAsync(Modules.Administration.SettingKeys.TransferAckDays, ct).ConfigureAwait(false);
        int? ackDays = int.TryParse(raw?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0 ? d : null;
        foreach (var t in await data.OpenTransfersAsync(ct).ConfigureAwait(false))
        {
            var (permission, unit, action) = t.StatusCode switch
            {
                TransferRequestStatuses.Raised => (PermissionCatalog.TransferApprove, t.UnitId, "APPROVE"),
                TransferRequestStatuses.Approved => (PermissionCatalog.TransferPrepare, t.UnitId, "PREPARE"),
                TransferRequestStatuses.Prepared => (PermissionCatalog.TransferVerify, t.UnitId, "VERIFY"),
                TransferRequestStatuses.Verified => (PermissionCatalog.TransferPrepare, t.UnitId, "CARRIER"),
                TransferRequestStatuses.InTransit => (PermissionCatalog.TransferReceive, t.ToUnitId, "RECEIVE"),
                TransferRequestStatuses.Transferred => (PermissionCatalog.TransferAccount, t.UnitId, "ACCOUNT"),
                _ => ((string?)null, t.UnitId, string.Empty),
            };
            if (permission is not null && await HasAsync(permission, unit, ct).ConfigureAwait(false))
            {
                var portal = action switch
                {
                    "APPROVE" => PortalCodes.BattalionCommand,
                    "PREPARE" or "VERIFY" or "CARRIER" => PortalCodes.KoteOperations,
                    "RECEIVE" => PortalCodes.Company,
                    _ => PortalCodes.Quartermaster,
                };
                tasks.Add(new WorkTask("TRANSFER", "dmd_transfer_request", t.Id, t.TransferNumber, action, null, portal, null, unit, true, t.Since));
            }

            var overdue = t.IsTemporary && t.ExpectedReturnOn is { } on && on < today && t.StatusCode is TransferRequestStatuses.Transferred or TransferRequestStatuses.Closed;
            var noAck = ackDays is { } days && t.StatusCode == TransferRequestStatuses.InTransit && t.CarrierSignedAt is { } signed
                && DateOnly.FromDateTime(signed).AddDays(days) < today;
            if ((overdue || noAck) && await HasAsync(PermissionCatalog.TransferAccount, t.UnitId, ct).ConfigureAwait(false))
            {
                tasks.Add(new WorkTask("TRANSFER", "dmd_transfer_request", t.Id, t.TransferNumber, overdue ? "OVERDUE" : "NO_ACK", null, PortalCodes.Quartermaster, null, t.UnitId, true, t.Since));
            }
        }
    }

    /// <summary>
    /// W3: an open return request is a task only for the role whose step is next. A step is not shown to anyone until the step before it is done
    /// (the status moves on only when the previous person has acted), so nobody sees work that is not yet theirs.
    /// </summary>
    private async Task AddReturnTasksAsync(List<WorkTask> tasks, CancellationToken ct)
    {
        foreach (var r in await data.OpenReturnsAsync(ct).ConfigureAwait(false))
        {
            var steps = r.StatusCode switch
            {
                ReturnRequestStatuses.Requested => new[] { (PermissionCatalog.ReturnReceive, "PRESENT", PortalCodes.KoteOperations) },
                ReturnRequestStatuses.Presented => [(PermissionCatalog.ReturnReceive, "RECEIVE", PortalCodes.KoteOperations)],
                ReturnRequestStatuses.Received when r.ConditionsPending => [(PermissionCatalog.ReturnReceive, "CONDITION", PortalCodes.KoteOperations)],
                ReturnRequestStatuses.Received => [(PermissionCatalog.ReturnVerify, "VERIFY", PortalCodes.KoteOperations)],
                ReturnRequestStatuses.Verified => [(PermissionCatalog.ReturnAcknowledge, "ACKNOWLEDGE", PortalCodes.KoteOperations)],
                ReturnRequestStatuses.Acknowledged => [(PermissionCatalog.ReturnAccount, "ACCOUNT", PortalCodes.Quartermaster)],
                _ => [],
            };
            foreach (var (permission, action, portal) in steps)
            {
                // The condition of a received item is recorded by the Kote NCO who received it or by the Armourer (maintenance permission).
                var may = await HasAsync(permission, r.UnitId, ct).ConfigureAwait(false);
                var asArmourer = !may && action == "CONDITION" && await HasAsync(PermissionCatalog.MaintenanceRecord, r.UnitId, ct).ConfigureAwait(false);
                if (may || asArmourer)
                {
                    tasks.Add(new WorkTask("RETURN", "dmd_return_request", r.Id, r.ReturnNumber, action, null, asArmourer ? PortalCodes.Armourer : portal, null, r.UnitId, true, r.Since));
                }
            }
        }
    }

    /// <summary>W3 to W4: a received item recorded as damaged waits for "Report damage to maintenance" (Armourer or the Kote NCO) until a defect exists for it.</summary>
    private async Task AddUnreportedDamageTasksAsync(List<WorkTask> tasks, CancellationToken ct)
    {
        foreach (var d in await data.UnreportedDamageAsync(ct).ConfigureAwait(false))
        {
            // Same gate as reporting the damage itself (record maintenance, or receive returns).
            var asArmourer = await HasAsync(PermissionCatalog.MaintenanceRecord, d.UnitId, ct).ConfigureAwait(false);
            if (asArmourer || await HasAsync(PermissionCatalog.ReturnReceive, d.UnitId, ct).ConfigureAwait(false))
            {
                tasks.Add(new WorkTask("RETURN", "dmd_return_request", d.ReturnId, d.ReturnNumber, "REPORT_DAMAGE", null, asArmourer ? PortalCodes.Armourer : PortalCodes.KoteOperations, null, d.UnitId, true, d.Since, d.SerialNumber));
            }
        }
    }

    /// <summary>
    /// W11 (inspection, verification and corrective action): the owner of an open observation has "take corrective action" as a task (overdue once the due date passes);
    /// the reviewing authority has "accept closure or reopen" for each observation reported done; and the 2IC and the Quartermaster each have the monthly review of open
    /// observations until they have recorded their own review decision for the month (assumption: each of the two records one, Annex E).
    /// </summary>
    private async Task AddObservationTasksAsync(List<WorkTask> tasks, IReadOnlyList<UserGrant> grants, CancellationToken ct)
    {
        if (grants.Count == 0)
        {
            return;
        }

        var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
        var me = await identity.FindUserAsync(user, ct).ConfigureAwait(false);
        var month = clock.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var seen = new HashSet<Guid>();
        var monthlyUnits = new HashSet<(Guid Unit, string Role)>();
        foreach (var unit in grants.Select(g => g.ScopeUnitId).Distinct())
        {
            IReadOnlyList<ReviewActionListItem> rows;
            try
            {
                rows = await detail.ReviewActionsAsync(unit, null, null, null, ct).ConfigureAwait(false);
            }
            catch (AccessDeniedException)
            {
                continue;
            }

            foreach (var r in rows.Where(r => r.KindCode == "OBSERVATION" && seen.Add(r.Id)))
            {
                if (r.ObservationState == "OPEN" && me?.PersonId is { } person && person == r.OwnerPersonId)
                {
                    tasks.Add(new WorkTask("OBSERVATION", "rec_review_action", r.Id, r.ActionNumber, r.TargetDate < today ? "ACTION_OVERDUE" : "ACTION", null, null, null, r.UnitId, true, r.RecordedAt));
                }

                if (r.ObservationState == "AWAITING_REVIEW" && r.RecordedByUserId != user && me?.PersonId != r.OwnerPersonId
                    && await HasAsync(PermissionCatalog.ReconciliationRecord, r.UnitId, ct).ConfigureAwait(false))
                {
                    tasks.Add(new WorkTask("OBSERVATION", "rec_review_action", r.Id, r.ActionNumber, "REVIEW", null, PortalCodes.InspectionAudit, null, r.UnitId, true, r.RecordedAt));
                }
            }

            var open = rows.Count(r => r.KindCode == "OBSERVATION" && r.ObservationState != "CLOSED");
            var done = rows.Any(r => r.KindCode != "OBSERVATION" && r.ReviewMonth == month && r.RecordedByUserId == user);
            foreach (var g in grants.Where(g => g.ScopeUnitId == unit && g.RoleCode is "BN_2IC" or "QUARTERMASTER"))
            {
                if (open > 0 && !done && monthlyUnits.Add((unit, g.RoleCode)) && await HasAsync(PermissionCatalog.ReconciliationRecord, unit, ct).ConfigureAwait(false))
                {
                    tasks.Add(new WorkTask("OBSERVATION", "rec_review_action", unit, month, "MONTHLY_REVIEW", null, g.RoleCode == "QUARTERMASTER" ? PortalCodes.Quartermaster : PortalCodes.BattalionCommand, null, unit, true, clock.UtcNow));
                }
            }
        }
    }

    /// <summary>
    /// W4: a faulty item is a task only for the role whose step is next (take in, assess, review, demand, decide, dispatch, accept, confirm), and the
    /// Quartermaster is alerted to a repair case that has been open past REPAIR_AGEING_DAYS (no alert while that setting is empty).
    /// </summary>
    private async Task AddFaultyTasksAsync(List<WorkTask> tasks, IReadOnlyCollection<Guid> roots, CancellationToken ct)
    {
        if (roots.Count == 0)
        {
            return;
        }

        foreach (var r in await faulty.ReportedAsync(roots, ct).ConfigureAwait(false))
        {
            if (!r.IsIssued && await HasAsync(PermissionCatalog.RepairTakeIn, r.UnitId, ct).ConfigureAwait(false))
            {
                tasks.Add(new WorkTask("FAULTY", "mnt_defect", r.SerializedItemId, r.SerialNumber, "TAKE_IN", null, PortalCodes.KoteOperations, null, r.UnitId, true, r.ReportedAt));
            }
        }

        foreach (var f in await faulty.OpenAsync(roots, ct).ConfigureAwait(false))
        {
            var steps = f.StageCode switch
            {
                Modules.Maintenance.FaultyStages.UnderAssessment => new[] { (PermissionCatalog.MaintenanceCertify, "ASSESS", PortalCodes.Armourer) },
                Modules.Maintenance.FaultyStages.Assessed => [(PermissionCatalog.RepairReview, "REVIEW", PortalCodes.KoteOperations)],
                Modules.Maintenance.FaultyStages.Reviewed => [(PermissionCatalog.RepairDemand, "DEMAND", PortalCodes.Quartermaster)],
                Modules.Maintenance.FaultyStages.DemandRaised => [(PermissionCatalog.RepairApprove, "DECIDE", PortalCodes.BattalionCommand)],
                Modules.Maintenance.FaultyStages.DemandApproved => [(PermissionCatalog.RepairTakeIn, "DISPATCH", PortalCodes.KoteOperations)],
                Modules.Maintenance.FaultyStages.AtWorkshop => [(PermissionCatalog.RepairTakeIn, "RECORD_RETURN", PortalCodes.KoteOperations)],
                Modules.Maintenance.FaultyStages.Returned or Modules.Maintenance.FaultyStages.InUnitRepair => [(PermissionCatalog.MaintenanceCertify, "ACCEPT", PortalCodes.Armourer)],
                Modules.Maintenance.FaultyStages.Accepted => new[]
                {
                    f.JcoConfirmed ? default : (PermissionCatalog.RepairReview, "CONFIRM", PortalCodes.KoteOperations),
                    f.QmConfirmed ? default : (PermissionCatalog.RepairDemand, "CONFIRM", PortalCodes.Quartermaster),
                }.Where(x => x.Item1 is not null).ToArray(),
                _ => [],
            };
            foreach (var (permission, action, portal) in steps)
            {
                if (await HasAsync(permission, f.UnitId, ct).ConfigureAwait(false))
                {
                    tasks.Add(new WorkTask("FAULTY", "mnt_repair_flow", f.FlowId, f.SerialNumber, action, null, portal, null, f.UnitId, true, f.OpenedAt));
                }
            }

            // The ageing alert: the Quartermaster tracks every open repair case that has outlived the limit.
            if (f.Aged && await HasAsync(PermissionCatalog.RepairDemand, f.UnitId, ct).ConfigureAwait(false))
            {
                tasks.Add(new WorkTask("FAULTY", "mnt_repair_flow", f.FlowId, f.SerialNumber, f.Escalated ? "AGED_ESCALATED" : "AGED", null, PortalCodes.Quartermaster, null, f.UnitId, true, f.OpenedAt));
            }

            // Past the second limit the Second-in-Command is told as well (assumption: whoever holds the approval-decision right in the battalion command portal).
            if (f.Escalated && await HasAsync(PermissionCatalog.ApprovalDecide, f.UnitId, ct).ConfigureAwait(false))
            {
                tasks.Add(new WorkTask("FAULTY", "mnt_repair_flow", f.FlowId, f.SerialNumber, "ESCALATED_2IC", null, PortalCodes.BattalionCommand, null, f.UnitId, true, f.OpenedAt));
            }
        }
    }

    private static readonly string[] DemandReaders = [PermissionCatalog.DemandRaise, PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView];

    public async Task<Page<DemandListItem>> DemandsAsync(Guid unitId, string? status, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await DemandAnyAsync(unitId, cancellationToken, DemandReaders).ConfigureAwait(false);
        var units = await SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        var take = Math.Clamp(page.Take, 1, PageRequest.MaxTake);
        var skip = Math.Max(0, page.Skip);
        var items = await demands.ListAsync(units, status, skip, take, cancellationToken).ConfigureAwait(false);
        var total = await demands.CountAsync(units, status, cancellationToken).ConfigureAwait(false);
        return new Page<DemandListItem>(items, total, skip, take);
    }

    public async Task<DemandDetail> DemandAsync(Guid demandId, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await demands.DetailAsync(demandId, cancellationToken).ConfigureAwait(false), "Demand", demandId);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        if (detail.Demand.MakerUserId != user)
        {
            await DemandAnyAsync(detail.Demand.UnitId, cancellationToken, DemandReaders).ConfigureAwait(false);
        }

        return detail;
    }

    /// <summary>Guidance for a demand, a transaction document or any other approval subject.</summary>
    public async Task<WorkflowGuidance> GuidanceAsync(string subjectType, Guid subjectId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var guidance = subjectType switch
        {
            ApprovalSubjects.Demand => await DemandGuidanceAsync(subjectId, user, cancellationToken).ConfigureAwait(false),
            ApprovalSubjects.Document => await DocumentGuidanceAsync(subjectId, user, cancellationToken).ConfigureAwait(false),
            ApprovalSubjects.Person => await PersonGuidanceAsync(subjectId, cancellationToken).ConfigureAwait(false),
            _ => throw new BusinessRuleException("wf.subject.unsupported", "Guidance is available for demands, transaction documents and soldier records."),
        };
        return guidance with { Steps = await SequenceAsync(guidance, cancellationToken).ConfigureAwait(false) };
    }

    private async Task<WorkflowGuidance> PersonGuidanceAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await data.PersonAsync(personId, cancellationToken).ConfigureAwait(false) ?? throw new NotFoundException("Person", personId);
        if (person.UnitId is not { } unitId)
        {
            throw new AccessDeniedException(PermissionCatalog.PersonnelManage);
        }

        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.PersonnelManage, PermissionCatalog.AssignmentManage, PermissionCatalog.ApprovalDecide).ConfigureAwait(false);
        var last = await data.LatestRequestAsync(ApprovalSubjects.Person, personId, cancellationToken).ConfigureAwait(false);
        var status = last?.StatusCode ?? ApprovalRequestStatuses.Approved;
        return await RequestGuidanceAsync(ApprovalSubjects.Person, personId, person.Name, status, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The record's sequence built from its actual state: finished steps, the current one and what follows.</summary>
    private async Task<IReadOnlyList<GuidanceStep>> SequenceAsync(WorkflowGuidance guidance, CancellationToken cancellationToken)
    {
        var steps = new List<GuidanceStep>();
        var currentFound = false;
        var stopped = guidance.StatusCode is "REJECTED" or "CANCELLED";
        void Add(string code, bool done, string? role = null, string? portal = null, string? by = null, DateTime? at = null)
        {
            var state = done ? "DONE" : currentFound ? "PENDING" : stopped ? "STOPPED" : "CURRENT";
            currentFound |= !done;
            steps.Add(new GuidanceStep(steps.Count + 1, code, state, role, portal, by, at));
        }

        var latest = await data.LatestRequestAsync(guidance.SubjectType, guidance.SubjectId, cancellationToken).ConfigureAwait(false);
        var submitted = guidance.StatusCode is not ("DRAFT" or "RETURNED");

        async Task ChainAsync(string actionCode, Guid unitId)
        {
            if (latest is { } request && submitted)
            {
                foreach (var s in await data.RequestStepsAsync(request.RequestId, cancellationToken).ConfigureAwait(false))
                {
                    Add(s.StepActionCode, s.DecisionCode == ApprovalDecisions.Approved, s.RoleName, s.PortalCode, s.ByName, s.At);
                }

                return;
            }

            var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
            var rule = await approvals.ResolveAsync(actionCode, unitId, today, cancellationToken).ConfigureAwait(false);
            if (!rule.RequiresApproval)
            {
                return;
            }

            var roles = await data.RoleNamesAsync(cancellationToken).ConfigureAwait(false);
            foreach (var step in rule.Steps)
            {
                var role = step.RequiredRoleId is { } id && roles.TryGetValue(id, out var r) ? r : default;
                Add(step.StepActionCode, false, role.Name, role.PortalCode);
            }
        }

        if (guidance.SubjectType == ApprovalSubjects.Demand)
        {
            var detail = Guard.Found(await demands.DetailAsync(guidance.SubjectId, cancellationToken).ConfigureAwait(false), "Demand", guidance.SubjectId);
            Add("CREATE", true, by: detail.Demand.MakerName, at: detail.Demand.CreatedAt);
            Add("SUBMIT", submitted && detail.Demand.SubmittedAt is not null, at: submitted ? detail.Demand.SubmittedAt : null);
            await ChainAsync(ApprovalActions.Demand, detail.Demand.UnitId).ConfigureAwait(false);
            var after = guidance.StatusCode is "DISPATCHED" or "RECEIVED";
            if (detail.External is not null || await administration.GetBooleanAsync(SettingKeys.ExternalFormationSimulation, false, cancellationToken).ConfigureAwait(false))
            {
                Add("FORWARD_EXTERNAL", detail.External is not null || after, null, PortalCodes.Brigade, detail.External?.ForwardedByName, detail.External?.ForwardedAt);
            }

            Add("DISPATCH", after, null, PortalCodes.Brigade, at: detail.Events.FirstOrDefault(e => e.EventCode == DemandEvents.Dispatched)?.OccurredAt);
            Add("RECEIVE", guidance.StatusCode == "RECEIVED", null, PortalCodes.Quartermaster, at: detail.Events.LastOrDefault(e => e.EventCode == DemandEvents.Received)?.OccurredAt);
            Add("ACCEPT", guidance.StatusCode == "RECEIVED" && guidance.NextActionCode != "ACCEPT", null, PortalCodes.Armourer);
        }
        else if (guidance.SubjectType == ApprovalSubjects.Document)
        {
            var document = Guard.Found(await transactions.FindDocumentAsync(guidance.SubjectId, cancellationToken).ConfigureAwait(false), "Document", guidance.SubjectId);
            var posted = document.StatusCode == DocumentStatuses.Posted;
            Add("CREATE", true, at: document.CreatedAt);
            Add("SUBMIT", submitted && document.SubmittedAt is not null, at: submitted ? document.SubmittedAt : null);
            if (latest is not null || !posted)
            {
                await ChainAsync(DocumentKinds.ActionCode(document.DocumentKindCode), document.UnitId).ConfigureAwait(false);
            }

            Add("RECORD", posted, at: document.PostedAt);
            if (document.IsDispatch)
            {
                Add("RECEIVE", posted && guidance.NextActionCode != "RECEIVE", null, PortalCodes.Quartermaster);
            }

            if (document.DispatchDocumentId is not null)
            {
                Add("ACCEPT", posted && guidance.NextActionCode != "ACCEPT", null, PortalCodes.Armourer);
            }
        }
        else
        {
            Add("CREATE", true);
            if (latest is { } request)
            {
                foreach (var s in await data.RequestStepsAsync(request.RequestId, cancellationToken).ConfigureAwait(false))
                {
                    Add(s.StepActionCode, s.DecisionCode == ApprovalDecisions.Approved, s.RoleName, s.PortalCode, s.ByName, s.At);
                }
            }

            Add("ON_STRENGTH", latest is null || latest.Value.StatusCode == ApprovalRequestStatuses.Approved);
        }

        return steps;
    }

    /// <summary>
    /// Work waiting for the signed-in user: approval steps they can decide, their own demands to submit or correct, dispatches to receive at stores they
    /// record for, and received items awaiting technical acceptance where they record maintenance.
    /// </summary>
    public async Task<IReadOnlyList<WorkTask>> TasksAsync(CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var grants = await data.UserGrantsAsync(user, today, cancellationToken).ConfigureAwait(false);
        var appointments = (await data.UserAppointmentIdsAsync(user, today, cancellationToken).ConfigureAwait(false)).ToHashSet();
        var ancestors = new Dictionary<Guid, IReadOnlyList<Guid>>();
        var tasks = new List<WorkTask>();

        foreach (var step in await data.PendingStepsAsync(null, cancellationToken).ConfigureAwait(false))
        {
            if (step.MakerUserId == user || (!step.AllowPriorStepApprover && step.PriorDeciders.Contains(user)))
            {
                continue;
            }

            if (step.RequiredAppointmentId is { } appointmentId)
            {
                if (appointments.Contains(appointmentId))
                {
                    tasks.Add(StepTask(step));
                }

                continue;
            }

            var up = await AncestorsAsync(step.ScopeUnitId, ancestors, cancellationToken).ConfigureAwait(false);
            if (grants.Any(g => g.RoleId == step.RequiredRoleId && (g.ScopeUnitId == step.ScopeUnitId || (g.IncludeSubunits && up.Contains(g.ScopeUnitId)))))
            {
                tasks.Add(StepTask(step));
            }
        }

        foreach (var demand in await data.MakerOpenDemandsAsync(user, cancellationToken).ConfigureAwait(false))
        {
            var can = await HasAsync(PermissionCatalog.DemandRaise, demand.UnitId, cancellationToken).ConfigureAwait(false);
            tasks.Add(new WorkTask(
                "DEMAND", ApprovalSubjects.Demand, demand.Id, demand.DemandNumber, demand.StatusCode == DemandStatuses.Returned ? "CORRECT" : "SUBMIT",
                null, PortalCodes.Company, null, demand.UnitId, can, demand.SubmittedAt ?? demand.CreatedAt));
        }

        foreach (var dispatch in await data.InTransitDispatchesAsync(null, cancellationToken).ConfigureAwait(false))
        {
            if (await HasAsync(PermissionCatalog.DocumentCreate, dispatch.ToStoreUnitId, cancellationToken).ConfigureAwait(false))
            {
                tasks.Add(new WorkTask("DISPATCH", ApprovalSubjects.Document, dispatch.DocumentId, dispatch.DocumentNumber, "RECEIVE", null,
                    PortalCodes.Quartermaster, null, dispatch.ToStoreUnitId, true, dispatch.EffectiveAt));
            }
        }

        await AddTransferTasksAsync(tasks, today, cancellationToken).ConfigureAwait(false);
        await AddReturnTasksAsync(tasks, cancellationToken).ConfigureAwait(false);
        await AddUnreportedDamageTasksAsync(tasks, cancellationToken).ConfigureAwait(false);
        await AddFaultyTasksAsync(tasks, [.. grants.Select(g => g.ScopeUnitId).Distinct()], cancellationToken).ConfigureAwait(false);
        await AddObservationTasksAsync(tasks, grants, cancellationToken).ConfigureAwait(false);

        foreach (var (documentId, number, unitId) in await data.RecentDispatchReceiptsAsync(100, cancellationToken).ConfigureAwait(false))
        {
            if (await HasAsync(PermissionCatalog.MaintenanceRecord, unitId, cancellationToken).ConfigureAwait(false)
                && (await acceptance.PendingForReceiptAsync(documentId, cancellationToken).ConfigureAwait(false)).Count > 0)
            {
                tasks.Add(new WorkTask("ACCEPTANCE", ApprovalSubjects.Document, documentId, number, "ACCEPT", null, PortalCodes.Armourer, null, unitId, true, clock.UtcNow));
            }
        }

        // REQ-00-04: when the SOP's review date is reached, the holders of settings management (the document owner and the CO's staff) are reminded.
        var reviewDate = await administration.GetTextAsync(Modules.Administration.SettingKeys.SopReviewDate, string.Empty, cancellationToken).ConfigureAwait(false);
        if (DateOnly.TryParseExact(reviewDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var due) && due <= today)
        {
            var version = await administration.GetTextAsync(Modules.Administration.SettingKeys.SopVersion, "1.0", cancellationToken).ConfigureAwait(false);
            foreach (var unitId in grants.Select(g => g.ScopeUnitId).Distinct())
            {
                if (await HasAsync(PermissionCatalog.SettingsManage, unitId, cancellationToken).ConfigureAwait(false))
                {
                    tasks.Add(new WorkTask("SOP_REVIEW", "sop", Guid.Empty, $"SOP {version}", "REVIEW", null, PortalCodes.BattalionCommand, null, unitId, true,
                        DateTime.SpecifyKind(due.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc)));
                    break;
                }
            }
        }

        foreach (var t in await verification.TasksAsync(cancellationToken).ConfigureAwait(false))
        {
            tasks.Add(new WorkTask(t.Kind, t.SubjectType, t.SubjectId, t.Reference, t.ActionCode, null, PortalCodes.InspectionAudit, null, t.UnitId, t.CanActNow, t.Since,
                t.Title, t.StageCode, t.DueDate, t.Detail));
        }

        foreach (var t in await ammunition.TasksAsync(cancellationToken).ConfigureAwait(false))
        {
            tasks.Add(new WorkTask("AMMUNITION", t.SubjectType, t.SubjectId, t.Reference, t.ActionCode, null, PortalCodes.Ammunition, null, t.UnitId, t.CanActNow, t.Since, t.Title, t.StageCode, null, t.Detail));
        }

        // W1: the handover steps after the approval chain (reserve, voucher, serviceability, verify, acknowledge, witness, account) are not approval steps,
        // so they are read from the permanent-issue desk of every unit the user holds a grant on.
        var reserving = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in await permanentIssue.PendingForUserAsync([.. grants.Select(g => g.ScopeUnitId).Distinct()], cancellationToken).ConfigureAwait(false))
        {
            var item = step.Item;
            if (step.ActionCode == IssueActions.Reserve)
            {
                reserving.Add(item.DemandNumber);
            }

            tasks.Add(new WorkTask("ISSUE", ApprovalSubjects.Demand, item.DemandId, item.DemandNumber, step.ActionCode, null, IssuePortal(step.ActionCode), null, item.UnitId, true,
                item.SubmittedAt ?? item.CreatedAt, $"{item.PersonName} - {item.ItemName}", item.StageCode));
        }

        // W2: preparing, counter-checking and verifying the returns of a duty issue are desk steps, not approval steps.
        foreach (var d in await duty.PendingForUserAsync(cancellationToken).ConfigureAwait(false))
        {
            tasks.Add(new WorkTask("DUTY", d.SubjectType, d.SubjectId, d.Reference, d.ActionCode, null,
                PortalCodes.KoteOperations, null, d.UnitId, true, d.Since, d.Title));
        }

        // A reserving Kote JCO has the same demand as an approval step, but cannot decide it before a serial is reserved: show the step that can be done.
        tasks.RemoveAll(t => t.Kind == "APPROVAL" && reserving.Contains(t.Reference));

        tasks.AddRange(await weaponRegistrations.WorkTasksAsync(cancellationToken).ConfigureAwait(false));

        // The W1 urgent flag travels with the record: every task about an urgent demand carries it.
        var urgent = await data.UrgentIdsAsync([.. tasks.Where(t => t.SubjectType is ApprovalSubjects.Demand or ApprovalSubjects.PermanentIssue).Select(t => t.SubjectId).Distinct()], cancellationToken).ConfigureAwait(false);
        if (urgent.Count > 0)
        {
            for (var i = 0; i < tasks.Count; i++)
            {
                if (tasks[i].SubjectType is ApprovalSubjects.Demand or ApprovalSubjects.PermanentIssue && urgent.Contains(tasks[i].SubjectId))
                {
                    tasks[i] = tasks[i] with { IsUrgent = true };
                }
            }
        }

        return [.. tasks.OrderByDescending(t => t.CanActNow).ThenByDescending(t => t.Since)];
    }

    private static string? IssuePortal(string action) => action switch
    {
        IssueActions.ConfirmServiceability => PortalCodes.Armourer,
        IssueActions.Witness => PortalCodes.Company,
        IssueActions.Account => PortalCodes.Quartermaster,
        _ => PortalCodes.KoteOperations,
    };

    private static WorkTask StepTask(PendingStep step) =>
        new("APPROVAL", step.SubjectType, step.SubjectId, step.SubjectReference, "DECIDE", step.StepActionCode, step.PortalCode, step.RequiredRoleCode,
            step.ScopeUnitId, true, step.SubmittedAt, WorkflowCode: step.ActionCode);

    private async Task<WorkflowGuidance> DemandGuidanceAsync(Guid demandId, Guid user, CancellationToken cancellationToken)
    {
        var detail = await DemandAsync(demandId, cancellationToken).ConfigureAwait(false);
        var demand = detail.Demand;
        var last = await data.LatestRequestAsync(ApprovalSubjects.Demand, demandId, cancellationToken).ConfigureAwait(false);
        var dispatches = detail.Events.Where(e => e.EventCode == DemandEvents.Dispatched && e.DocumentId is not null).Select(e => e.DocumentId!.Value).ToList();
        var receipts = detail.Events.Where(e => e.EventCode == DemandEvents.Received && e.DocumentId is not null).Select(e => e.DocumentId!.Value).ToList();

        WorkflowGuidance Simple(string next, string? portal, bool can, bool blocked = false, string? reason = null, IReadOnlyList<Guid>? related = null) =>
            new(ApprovalSubjects.Demand, demandId, demand.DemandNumber, demand.StatusCode, next, null, null, null, null, null, portal, can, blocked, reason,
                last?.LastStepNo, last?.LastStepAction, last?.LastDecision, related ?? []);

        switch (demand.StatusCode)
        {
            case DemandStatuses.Draft or DemandStatuses.Returned:
            {
                var can = demand.MakerUserId == user && await HasAsync(PermissionCatalog.DemandRaise, demand.UnitId, cancellationToken).ConfigureAwait(false);
                return Simple(demand.StatusCode == DemandStatuses.Returned ? "CORRECT" : "SUBMIT", PortalCodes.Company, can,
                    reason: demand.MakerUserId == user ? null : "dmd.demand.not_maker");
            }

            case DemandStatuses.Submitted:
                return await RequestGuidanceAsync(ApprovalSubjects.Demand, demandId, demand.DemandNumber, demand.StatusCode, cancellationToken).ConfigureAwait(false);

            case DemandStatuses.Approved when detail.External is null
                && await administration.GetBooleanAsync(SettingKeys.ExternalFormationSimulation, false, cancellationToken).ConfigureAwait(false):
            {
                var can = demand.ApprovalRequestId is { } id && await approvals.IsFinalAuthorityAsync(id, cancellationToken).ConfigureAwait(false);
                return Simple("FORWARD", PortalCodes.Brigade, can);
            }

            case DemandStatuses.Approved:
                // Approval is not dispatch: stock moves only when the sending store records a dispatch.
                return Simple("DISPATCH", PortalCodes.Brigade, false, reason: "dmd.dispatch.by_sending_store");

            case DemandStatuses.Dispatched:
            {
                var waiting = new List<InTransitDispatch>();
                foreach (var id in dispatches)
                {
                    waiting.AddRange(await data.InTransitDispatchesAsync(id, cancellationToken).ConfigureAwait(false));
                }

                var can = false;
                foreach (var d in waiting)
                {
                    can |= await HasAsync(PermissionCatalog.DocumentCreate, d.ToStoreUnitId, cancellationToken).ConfigureAwait(false);
                }

                return Simple("RECEIVE", PortalCodes.Quartermaster, can, waiting.Count == 0, waiting.Count == 0 ? "trx.dispatch.receipt_pending_approval" : null,
                    [.. waiting.Select(w => w.DocumentId)]);
            }

            case DemandStatuses.Received:
            {
                foreach (var receipt in receipts)
                {
                    if ((await acceptance.PendingForReceiptAsync(receipt, cancellationToken).ConfigureAwait(false)).Count > 0)
                    {
                        var document = await transactions.FindDocumentAsync(receipt, cancellationToken).ConfigureAwait(false);
                        var can = document is not null && await HasAsync(PermissionCatalog.MaintenanceRecord, document.UnitId, cancellationToken).ConfigureAwait(false);
                        return Simple("ACCEPT", PortalCodes.Armourer, can, true, "mnt.acceptance.pending", [receipt]);
                    }
                }

                return Simple("NONE", null, false, related: receipts);
            }

            default:
                return Simple("NONE", null, false);
        }
    }

    private async Task<WorkflowGuidance> DocumentGuidanceAsync(Guid documentId, Guid user, CancellationToken cancellationToken)
    {
        var document = Guard.Found(await transactions.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        await DemandAnyAsync(document.UnitId, cancellationToken, PermissionCatalog.StockView, PermissionCatalog.ApprovalDecide, PermissionCatalog.DocumentCreate).ConfigureAwait(false);
        var last = await data.LatestRequestAsync(ApprovalSubjects.Document, documentId, cancellationToken).ConfigureAwait(false);

        WorkflowGuidance Simple(string next, string? portal, bool can, bool blocked = false, string? reason = null, IReadOnlyList<Guid>? related = null) =>
            new(ApprovalSubjects.Document, documentId, document.DocumentNumber, document.StatusCode, next, null, null, null, null, null, portal, can, blocked, reason,
                last?.LastStepNo, last?.LastStepAction, last?.LastDecision, related ?? []);

        if (document.StatusCode == DocumentStatuses.Submitted)
        {
            return await RequestGuidanceAsync(ApprovalSubjects.Document, documentId, document.DocumentNumber, document.StatusCode, cancellationToken).ConfigureAwait(false);
        }

        if (document.StatusCode is DocumentStatuses.Draft or DocumentStatuses.Rejected)
        {
            var can = document.MakerUserId == user && await HasAsync(PermissionCatalog.DocumentCreate, document.UnitId, cancellationToken).ConfigureAwait(false);
            if (document.DispatchDocumentId is not null && document.AcknowledgedAt is null)
            {
                return Simple("ACKNOWLEDGE", PortalCodes.Quartermaster, can);
            }

            return Simple(document.StatusCode == DocumentStatuses.Rejected ? "CORRECT" : "SUBMIT", null, can);
        }

        if (document.StatusCode == DocumentStatuses.Posted && document.IsDispatch)
        {
            var waiting = await data.InTransitDispatchesAsync(documentId, cancellationToken).ConfigureAwait(false);
            if (waiting.Count > 0)
            {
                var can = await HasAsync(PermissionCatalog.DocumentCreate, waiting[0].ToStoreUnitId, cancellationToken).ConfigureAwait(false);
                return Simple("RECEIVE", PortalCodes.Quartermaster, can, related: [documentId]);
            }
        }

        if (document.StatusCode == DocumentStatuses.Posted && document.DispatchDocumentId is not null
            && (await acceptance.PendingForReceiptAsync(documentId, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            var can = await HasAsync(PermissionCatalog.MaintenanceRecord, document.UnitId, cancellationToken).ConfigureAwait(false);
            return Simple("ACCEPT", PortalCodes.Armourer, can, true, "mnt.acceptance.pending");
        }

        return Simple("NONE", null, false);
    }

    /// <summary>Guidance from the current step of the subject's pending request.</summary>
    private async Task<WorkflowGuidance> RequestGuidanceAsync(string subjectType, Guid subjectId, string reference, string status, CancellationToken cancellationToken)
    {
        var last = await data.LatestRequestAsync(subjectType, subjectId, cancellationToken).ConfigureAwait(false);
        var step = last is { StatusCode: ApprovalRequestStatuses.Pending }
            ? (await data.PendingStepsAsync(last.Value.RequestId, cancellationToken).ConfigureAwait(false)).FirstOrDefault()
            : null;
        if (step is null)
        {
            return new WorkflowGuidance(subjectType, subjectId, reference, status, "NONE", null, null, null, null, null, null, false, false, null,
                last?.LastStepNo, last?.LastStepAction, last?.LastDecision, []);
        }

        StepEligibility eligibility;
        try
        {
            eligibility = await approvals.CheckEligibilityAsync(step.RequestId, cancellationToken).ConfigureAwait(false);
        }
        catch (AccessDeniedException)
        {
            // A reader of the subject who is not an approver here still sees who must act, never more.
            eligibility = new StepEligibility(false, "apr.not_eligible");
        }

        return new WorkflowGuidance(
            subjectType, subjectId, reference, status, "DECIDE", step.StepNo, step.StepCount, step.StepActionCode, step.RequiredRoleCode, step.RequiredRoleName, step.PortalCode,
            eligibility.CanDecideNow, false, eligibility.Reason, last?.LastStepNo, last?.LastStepAction, last?.LastDecision, []);
    }

    private async Task<IReadOnlyList<Guid>> AncestorsAsync(Guid unitId, Dictionary<Guid, IReadOnlyList<Guid>> cache, CancellationToken cancellationToken)
    {
        if (!cache.TryGetValue(unitId, out var list))
        {
            list = await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
            cache[unitId] = list;
        }

        return list;
    }

    private async Task<List<Guid>> SubtreeAsync(Guid unitId, CancellationToken cancellationToken)
    {
        return [.. await data.SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false)];
    }

    private async Task<bool> HasAsync(string permission, Guid unitId, CancellationToken cancellationToken)
    {
        try
        {
            await access.DemandAsync(permission, unitId, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (AccessDeniedException)
        {
            return false;
        }
    }

    private async Task DemandAnyAsync(Guid unitId, CancellationToken cancellationToken, params string[] permissions)
    {
        foreach (var permission in permissions)
        {
            if (await HasAsync(permission, unitId, cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }

        throw new AccessDeniedException(permissions[0]);
    }
}
