using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Demands;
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
public sealed record WorkTask(
    string Kind, string SubjectType, Guid SubjectId, string Reference, string ActionCode, string? StepActionCode, string? PortalCode,
    string? RequiredRoleCode, Guid ScopeUnitId, bool CanActNow, DateTime Since,
    string? Title = null, string? StageCode = null, DateOnly? DueDate = null, string? Detail = null);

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
    Inventory.Application.Modules.Inspections.VerificationQueries verification,
    Inventory.Application.Modules.Ammunition.AmmunitionQueries ammunition,
    IClock clock)
{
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

        return [.. tasks.OrderByDescending(t => t.CanActNow).ThenBy(t => t.Since)];
    }

    private static WorkTask StepTask(PendingStep step) =>
        new("APPROVAL", step.SubjectType, step.SubjectId, step.SubjectReference, "DECIDE", step.StepActionCode, step.PortalCode, step.RequiredRoleCode,
            step.ScopeUnitId, true, step.SubmittedAt);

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
