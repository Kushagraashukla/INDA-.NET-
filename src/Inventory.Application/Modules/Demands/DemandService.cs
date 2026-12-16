using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// Demand workflow: a unit raises a demand (draft), its maker submits it into the configured chain
/// (approval rule <c>DMD.DEMAND</c>; each step is a distinct verify/prepare/review/approve/authorise
/// action decided in the Approvals module), a step may return it for correction (the maker corrects
/// and resubmits, the history is kept) or reject it. After the last stage it is approved; a posted
/// dispatch is then linked to it and a receipt against that dispatch completes it. A demand never
/// changes stock: only the receipt transaction does.
/// </summary>
public sealed class DemandService(
    IDemandData data,
    IInventoryData inventory,
    IOrganizationData organization,
    ITransactionData transactions,
    IAccessControl access,
    ApprovalService approvals,
    IRecordNumbers numbers,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<DemandCreated> CreateAsync(CreateDemand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.DemandRaise, command.UnitId, ct).ConfigureAwait(false);
                var maker = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var demand = new Demand
                {
                    DemandNumber = await numbers.NextAsync(RecordSeries.Demand, local.Year, ct).ConfigureAwait(false),
                    UnitId = command.UnitId,
                    Purpose = Guard.Required(command.Purpose, "Purpose"),
                    RequiredBy = command.RequiredBy,
                    Remarks = Guard.Optional(command.Remarks),
                    CreatedAt = now,
                    MakerUserId = maker,
                };
                data.Add(demand);
                await AddLinesAsync(demand, command.Lines, ct).ConfigureAwait(false);
                AddEvent(demand, DemandEvents.Created, maker);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DemandCreated(demand.Id, demand.DemandNumber);
            },
            cancellationToken);
    }

    /// <summary>Changes a draft or a demand returned for correction (its maker only).</summary>
    public Task UpdateAsync(Guid demandId, UpdateDemand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = await FindAsMakerAsync(demandId, ct).ConfigureAwait(false);
                Guard.Rule(demand.IsEditable, "dmd.demand.not_editable", "Only a draft or a demand returned for correction can be changed.");
                demand.Purpose = Guard.Required(command.Purpose, "Purpose");
                demand.RequiredBy = command.RequiredBy;
                demand.Remarks = Guard.Optional(command.Remarks);
                foreach (var line in await data.GetLinesTrackedAsync(demandId, ct).ConfigureAwait(false))
                {
                    data.Remove(line);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                await AddLinesAsync(demand, command.Lines, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    /// <summary>
    /// Sends a draft (or corrected) demand into its chain. A new approval request snapshots the steps;
    /// resubmitting a submitted demand is refused, so a retried click cannot create a second request.
    /// </summary>
    public Task<DemandSubmitted> SubmitAsync(Guid demandId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = await FindAsMakerAsync(demandId, ct).ConfigureAwait(false);
                Guard.Rule(demand.IsEditable, "dmd.demand.not_editable", "The demand has already been submitted.");
                Guard.Rule((await data.GetLinesTrackedAsync(demandId, ct).ConfigureAwait(false)).Count > 0, "dmd.demand.lines", "A demand needs at least one line.");

                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.Demand, ApprovalSubjects.Demand, demand.Id, demand.DemandNumber, demand.UnitId, demand.MakerUserId), ct)
                    .ConfigureAwait(false);
                Guard.Rule(request is not null, "dmd.demand.no_chain", "No approval chain applies to demands; an administrator must configure the DMD.DEMAND rule.");
                demand.StatusCode = DemandStatuses.Submitted;
                demand.SubmittedAt = clock.UtcNow;
                demand.ApprovalRequestId = request!.Id;
                AddEvent(demand, DemandEvents.Submitted, demand.MakerUserId, request.Id);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

                // Maker-checker is never relaxed: when nobody but the maker could decide the first stage (for
                // example a Company Commander raising a demand that starts with Company Commander approval), the
                // submission is refused instead of leaving the demand stuck. Who may raise demands is configured
                // through role permissions (dmd.raise) — pending unit confirmation.
                Guard.Rule(
                    (await approvals.GetEligibleApproversAsync(request.Id, ct).ConfigureAwait(false)).Count > 0,
                    "dmd.demand.no_independent_approver",
                    "Nobody other than the person who raised this demand can decide its first stage. Raise it from a subordinate profile (for example Havildar or Company NCO), or have an administrator grant the first-stage role to another person.");
                return new DemandSubmitted(demand.StatusCode, request.Id);
            },
            cancellationToken);

    /// <summary>Cancels a draft or returned demand (its maker only). The demand and its history stay on record.</summary>
    public Task CancelAsync(Guid demandId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = await FindAsMakerAsync(demandId, ct).ConfigureAwait(false);
                Guard.Rule(demand.IsEditable, "dmd.demand.not_editable", "Only a draft or a demand returned for correction can be cancelled.");
                var text = Guard.Required(reason, "Reason");
                demand.StatusCode = DemandStatuses.Cancelled;
                AddEvent(demand, DemandEvents.Cancelled, demand.MakerUserId, remarks: text);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Links a posted dispatch to an approved demand. Approval of a demand never dispatches anything by
    /// itself: the dispatch is a separate transaction recorded by the sending store. The dispatch must
    /// go to a store of the demanding unit or of a unit above it, and may serve only one demand.
    /// </summary>
    public Task RecordDispatchAsync(Guid demandId, Guid dispatchDocumentId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = Guard.Found(await data.FindAsync(demandId, ct).ConfigureAwait(false), "Demand", demandId);
                Guard.Rule(!await data.IsPermanentIssueAsync(demand.Id, ct).ConfigureAwait(false), "dmd.permanent.controlled", "A permanent-issue demand moves only through the permanent-issue workflow.");
                var dispatch = Guard.Found(await transactions.FindDocumentAsync(dispatchDocumentId, ct).ConfigureAwait(false), "Document", dispatchDocumentId);
                await access.DemandAsync(PermissionCatalog.DocumentCreate, dispatch.UnitId, ct).ConfigureAwait(false);
                var actor = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(
                    demand.StatusCode is DemandStatuses.Approved or DemandStatuses.Dispatched,
                    "dmd.dispatch.not_approved",
                    "Only a demand that has completed its approval chain can be dispatched against.");
                Guard.Rule(dispatch.IsDispatch && dispatch.StatusCode == DocumentStatuses.Posted, "dmd.dispatch.not_posted", "Link a posted dispatch.");
                Guard.Rule((await data.FindByDispatchAsync(dispatch.Id, ct).ConfigureAwait(false)).Count == 0, "dmd.dispatch.linked", "The dispatch already serves a demand.");
                Guard.Rule(
                    !await SimulationOnAsync(ct).ConfigureAwait(false) || await data.HasExternalStageAsync(demand.Id, ct).ConfigureAwait(false),
                    "dmd.dispatch.not_forwarded",
                    "Brigade has not yet recorded forwarding the demand to the higher formation.");
                var store = Guard.Found(await organization.FindStoreAsync(dispatch.ToStoreId!.Value, ct).ConfigureAwait(false), "Store", dispatch.ToStoreId.Value);
                var chain = new List<Guid> { demand.UnitId };
                chain.AddRange(await organization.GetAncestorIdsAsync(demand.UnitId, ct).ConfigureAwait(false));
                Guard.Rule(chain.Contains(store.UnitId), "dmd.dispatch.destination", "The dispatch must go to a store of the demanding unit or a unit above it.");

                demand.StatusCode = DemandStatuses.Dispatched;
                AddEvent(demand, DemandEvents.Dispatched, actor, documentId: dispatch.Id);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Brigade records that it forwarded an approved demand to the higher formation; with Phase 1 simulation on,
    /// that formation's authorisation is recorded at once and marked SIMULATED. Needs approval rights on the
    /// demand's top unit (Brigade). Moves no stock and approves nothing real.
    /// </summary>
    public Task ForwardExternalAsync(Guid demandId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var demand = Guard.Found(await data.FindAsync(demandId, ct).ConfigureAwait(false), "Demand", demandId);
                Guard.Rule(!await data.IsPermanentIssueAsync(demand.Id, ct).ConfigureAwait(false), "dmd.permanent.controlled", "A permanent-issue demand moves only through the permanent-issue workflow.");
                if (demand.ApprovalRequestId is not { } requestId || !await approvals.IsFinalAuthorityAsync(requestId, ct).ConfigureAwait(false))
                {
                    throw new AccessDeniedException(PermissionCatalog.ApprovalDecide);
                }

                var actor = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(await SimulationOnAsync(ct).ConfigureAwait(false), "dmd.external.off", "The higher-formation simulation is switched off.");
                Guard.Rule(demand.StatusCode == DemandStatuses.Approved, "dmd.external.not_approved", "Only a demand that has completed its approval chain can be forwarded.");
                Guard.Rule(!await data.HasExternalStageAsync(demandId, ct).ConfigureAwait(false), "dmd.external.done", "The demand has already been forwarded.");
                var now = clock.UtcNow;
                data.Add(new DemandExternalStage { DemandId = demandId, ForwardedByUserId = actor, ForwardedAt = now, AuthorisedAt = now, Reference = "SIMULATED/" + demand.DemandNumber });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    private Task<bool> SimulationOnAsync(CancellationToken cancellationToken) =>
        administration.GetBooleanAsync(SettingKeys.ExternalFormationSimulation, false, cancellationToken);

    private async Task<Demand> FindAsMakerAsync(Guid demandId, CancellationToken cancellationToken)
    {
        var demand = Guard.Found(await data.FindAsync(demandId, cancellationToken).ConfigureAwait(false), "Demand", demandId);
        Guard.Rule(!await data.IsPermanentIssueAsync(demand.Id, cancellationToken).ConfigureAwait(false), "dmd.permanent.controlled", "A permanent-issue demand moves only through the permanent-issue workflow.");
        await access.DemandAsync(PermissionCatalog.DemandRaise, demand.UnitId, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(demand.MakerUserId == user, "dmd.demand.not_maker", "Only the person who raised the demand can change, submit or cancel it.");
        return demand;
    }

    private async Task AddLinesAsync(Demand demand, IReadOnlyList<DemandLineInput> inputs, CancellationToken cancellationToken)
    {
        Guard.Rule(inputs is { Count: > 0 }, "dmd.demand.lines", "A demand needs at least one line.");
        var seen = new HashSet<Guid>();
        var lineNo = 0;
        foreach (var input in inputs)
        {
            lineNo++;
            Guard.Rule(input.Quantity > 0, "dmd.line.quantity", $"Line {lineNo}: quantity must be a whole positive number.");
            var itemType = Guard.Found(await inventory.FindItemTypeAsync(input.ItemTypeId, cancellationToken).ConfigureAwait(false), "Item type", input.ItemTypeId);
            Guard.Rule(itemType.IsActive, "dmd.line.item_inactive", $"Line {lineNo}: {itemType.ItemCode} is not active.");
            Guard.Rule(seen.Add(itemType.Id), "dmd.line.item_twice", $"Line {lineNo}: {itemType.ItemCode} appears twice.");
            data.Add(new DemandLine { DemandId = demand.Id, LineNo = lineNo, ItemTypeId = itemType.Id, Quantity = input.Quantity, Remarks = Guard.Optional(input.Remarks) });
        }
    }

    private void AddEvent(Demand demand, string code, Guid actor, Guid? approvalRequestId = null, Guid? documentId = null, string? remarks = null) =>
        data.Add(new DemandEvent
        {
            DemandId = demand.Id, EventCode = code, ActorUserId = actor, OccurredAt = clock.UtcNow, ApprovalRequestId = approvalRequestId, DocumentId = documentId, Remarks = remarks,
        });
}

/// <summary>Moves a demand on when its approval request is decided (runs in the decision's transaction).</summary>
public sealed class DemandApprovalHandler(IDemandData data, IApprovalData approvalData, IAccessControl access, IClock clock) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.Demand;

    public Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken) =>
        MoveAsync(request, DemandStatuses.Approved, DemandEvents.Approved, cancellationToken);

    public Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken) =>
        MoveAsync(request, DemandStatuses.Rejected, DemandEvents.Rejected, cancellationToken);

    public Task OnReturnedAsync(ApprovalRequest request, CancellationToken cancellationToken) =>
        MoveAsync(request, DemandStatuses.Returned, DemandEvents.Returned, cancellationToken);

    private async Task MoveAsync(ApprovalRequest request, string status, string eventCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var demand = Guard.Found(await data.FindAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Demand", request.SubjectId);
        Guard.Rule(demand.StatusCode == DemandStatuses.Submitted && demand.ApprovalRequestId == request.Id, "dmd.demand.state", "The demand is not waiting for this request.");
        var steps = await approvalData.GetRequestStepsTrackedAsync(request.Id, cancellationToken).ConfigureAwait(false);
        var last = steps.Where(s => s.DecisionCode is not null).MaxBy(s => s.StepNo);
        demand.StatusCode = status;
        data.Add(new DemandEvent
        {
            DemandId = demand.Id,
            EventCode = eventCode,
            ActorUserId = last?.DecidedByUserId ?? await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false),
            OccurredAt = clock.UtcNow,
            ApprovalRequestId = request.Id,
            Remarks = last?.Remarks,
        });
    }
}

/// <summary>Completes a demand when a receipt against one of its dispatches is posted (events go up from Transactions).</summary>
public sealed class DemandReceiptHandler(IDemandData data, IClock clock) : IDocumentEventHandler
{
    public async Task OnPostedAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.DispatchDocumentId is not { } dispatchId)
        {
            return;
        }

        foreach (var demand in await data.FindByDispatchAsync(dispatchId, cancellationToken).ConfigureAwait(false))
        {
            data.Add(new DemandEvent
            {
                DemandId = demand.Id, EventCode = DemandEvents.Received, ActorUserId = document.AcknowledgedByUserId ?? document.MakerUserId,
                OccurredAt = clock.UtcNow, DocumentId = document.Id,
            });
            var dispatches = await data.GetDispatchIdsAsync(demand.Id, cancellationToken).ConfigureAwait(false);
            var received = (await data.GetReceivedDispatchIdsAsync(demand.Id, cancellationToken).ConfigureAwait(false)).Append(dispatchId).ToHashSet();
            if (dispatches.All(received.Contains))
            {
                demand.StatusCode = DemandStatuses.Received;
            }
        }
    }

    public Task OnCancelledAsync(TransactionDocument document, CancellationToken cancellationToken) => Task.CompletedTask;
}
