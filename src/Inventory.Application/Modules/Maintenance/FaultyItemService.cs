using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Maintenance;

/// <summary>
/// W4 stages of a faulty item (stored in <c>mnt_repair_flow.stage_code</c> and the stage history, no schema change). The vocabulary follows the
/// workflow table the unit supplied (steps 1 to 10); it is a working vocabulary, not an approved Army code list.
/// </summary>
public static class FaultyStages
{
    public const string UnderAssessment = "UNDER_ASSESSMENT";
    public const string Assessed = "ASSESSED";
    public const string InUnitRepair = "IN_UNIT_REPAIR";
    public const string Reviewed = "REVIEWED";
    public const string DemandRaised = "DEMAND_RAISED";
    public const string DemandApproved = "DEMAND_APPROVED";
    public const string AtWorkshop = "AT_WORKSHOP";
    public const string Returned = "RETURNED";
    public const string Accepted = "ACCEPTED";
    public const string Closed = "CLOSED";
}

public static class FaultyClassifications
{
    public const string Serviceable = "SERVICEABLE";
    public const string RepairableInUnit = "REPAIRABLE_IN_UNIT";
    public const string NeedsHigherWorkshop = "NEEDS_HIGHER_WORKSHOP";
    public const string Unserviceable = "UNSERVICEABLE";

    public static IReadOnlyList<string> All { get; } = [Serviceable, RepairableInUnit, NeedsHigherWorkshop, Unserviceable];
}

public static class FaultyOutcomes
{
    public const string NoFault = "NO_FAULT";
    public const string ReturnedToService = "RETURNED_TO_SERVICE";
    public const string ReferredToW12 = "REFERRED_TO_W12";
}

public static class RepairDemandStatuses
{
    public const string Raised = "RAISED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
}

/// <summary>An item with an open defect and no repair flow yet: the "faulty-reported" list the Kote NCO works from.</summary>
public sealed record FaultReported(Guid SerializedItemId, string ItemName, string SerialNumber, IReadOnlyList<string> DefectNumbers, string Description, DateTime ReportedAt, bool IsIssued, Guid UnitId);

public sealed record FaultyFlowSummary(
    Guid FlowId, Guid SerializedItemId, string ItemName, string SerialNumber, string StageCode, string? Classification, string? DemandNumber, DateTime OpenedAt, Guid UnitId, int AgeDays, bool Aged, bool Escalated, bool JcoConfirmed = false, bool QmConfirmed = false);

public sealed record FaultyHistoryRow(int Seq, string? FromStage, string ToStage, DateTime At, string? ByName, string? Note);

public sealed record FaultyFlowView(
    Guid FlowId, Guid SerializedItemId, string ItemName, string SerialNumber, string StageCode, Guid UnitId, string? CaseNumber, DateTime OpenedAt,
    IReadOnlyList<string> DefectNumbers, string? Classification, string? Findings, DateTime? ReviewedAt, DateTime? QmInformedAt,
    Guid? DemandId, string? DemandNumber, string? DemandStatus, string? AuthorityReference, Guid? DemandRaisedByUserId, int Round, string? OutwardDispatchNumber, bool IsClosed, string? CloseOutcome,
    bool JcoConfirmed, bool QmConfirmed, IReadOnlyList<FaultyHistoryRow> History,
    IReadOnlyList<string> DefectDescriptions, string? AssessedByName, DateTime? AssessedAt);

public sealed record RaiseRepairDemand(Guid FlowId, string AuthorityReference);

public sealed record AssessFaulty(Guid FlowId, string Classification, string? Findings, bool NegligenceSuspected);

public sealed record FaultyStepResult(Guid FlowId, string StageCode, string? Reference = null);

/// <summary>What the W4 desk needs from the database. Reads are no-tracking unless the name says Tracked.</summary>
public interface IFaultyItemData
{
    Task<RepairFlow?> FindFlowTrackedAsync(Guid flowId, CancellationToken cancellationToken);

    Task<RepairFlow?> FindOpenFlowForItemAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Defect>> GetOpenDefectsAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Defect>> GetFlowDefectsAsync(Guid flowId, CancellationToken cancellationToken);

    Task<MaintenanceCase?> FindCaseTrackedAsync(Guid caseId, CancellationToken cancellationToken);

    Task<Defect?> FindDefectTrackedAsync(Guid defectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepairAssessment>> GetAssessmentsAsync(Guid flowId, CancellationToken cancellationToken);

    Task<RepairReview?> FindReviewTrackedAsync(Guid assessmentId, CancellationToken cancellationToken);

    Task<RepairDemand?> FindLiveDemandTrackedAsync(Guid flowId, CancellationToken cancellationToken);

    Task<RepairDemand?> FindLatestDemandAsync(Guid flowId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepairStageHistory>> GetHistoryAsync(Guid flowId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepairDispatch>> GetLegsTrackedAsync(Guid flowId, CancellationToken cancellationToken);

    /// <summary>The latest posted TRANSFER dispatch (W6) that carries the serial, effective at or after <paramref name="since"/> and not yet linked to a leg.</summary>
    Task<TransactionDocument?> FindPostedDispatchOfSerialAsync(Guid serializedItemId, DateTime since, Guid? fromStoreId, CancellationToken cancellationToken);

    Task<Guid?> FindToStoreOfDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    Task<Guid?> FindReceiptOfDispatchAsync(Guid dispatchDocumentId, CancellationToken cancellationToken);

    /// <summary>The store that holds the serial now in store (null when it is issued, in transit or held nowhere).</summary>
    Task<Guid?> FindStoreInStoreAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<bool> IsIssuedAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<IReadOnlyList<FaultReported>> ListFaultReportedAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<FaultyFlowSummary>> ListOpenFlowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<FaultyFlowView?> GetViewAsync(Guid flowId, CancellationToken cancellationToken);

    Task<Guid> FindUnitOfItemAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<string?> FindUserNameAsync(Guid userId, CancellationToken cancellationToken);

    void Add(object entity);
}

/// <summary>
/// W4 faulty item (defect, repair, back in service), ten steps, each by its own role and refused for anyone else:
/// <list type="number">
/// <item>Anyone in the chain reports the defect (existing defect report, <c>DEF-…</c>): the item is faulty-reported.</item>
/// <item>Kote NCO takes the item in (an issued item comes back through the W3 return first) and tags it: UNDER ASSESSMENT (<c>rpr.take_in</c>).</item>
/// <item>Armourer assesses and classifies: serviceable, repairable in unit, needs higher workshop or unserviceable (<c>mnt.certify</c>).</item>
/// <item>Kote JCO reviews the classification and informs the Quartermaster (<c>rpr.review</c>).</item>
/// <item>Quartermaster raises the repair demand <c>RPD-…</c> when the repair is beyond the unit (<c>rpr.demand</c>).</item>
/// <item>CO approves or rejects the demand, never the person who raised it (<c>rpr.approve</c>).</item>
/// <item>Kote NCO dispatches through a W6 transfer to the workshop; the desk then records the dispatch: AT WORKSHOP.</item>
/// <item>Quartermaster tracks the case: repair tracker and ageing alert.</item>
/// <item>Armourer gives technical acceptance when the item is back (<c>mnt.certify</c>); a refused item goes back to the workshop and the case stays open.</item>
/// <item>Kote JCO and Quartermaster each confirm their own record; when both have, the case closes and the item is serviceable in the Kote.</item>
/// </list>
/// It writes the existing repair tables (<c>mnt_repair_*</c>), the maintenance case and the defect, and changes no schema. Stock moves only through
/// the ordinary W6 transfer documents; this service never posts one.
/// </summary>
public sealed class FaultyItemService(
    IFaultyItemData data,
    IMaintenanceData maintenance,
    IInventoryData inventory,
    IRecordNumbers numbers,
    IAccessControl access,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    /// <summary>The only value this service passes to the approved close for a serial that is fit again: no fault found, or repaired and confirmed by both owners.</summary>
    private const string ServiceableAfterClose = Serviceabilities.Serviceable;

    // ---- step 2: take in and tag ---------------------------------------------------------------------------------------------------

    public Task<FaultyStepResult> TakeInAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var unit = await data.FindUnitOfItemAsync(serializedItemId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.RepairTakeIn, unit, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var item = Guard.Found(await inventory.FindSerializedItemAsync(serializedItemId, ct).ConfigureAwait(false), "Serialized item", serializedItemId);
                Guard.Rule(!await data.IsIssuedAsync(item.Id, ct).ConfigureAwait(false), "rpr.takein.issued", "This item is issued to a soldier. Take it back through the Return / take back an item desk first, then tag it here.");
                Guard.Rule(await data.FindOpenFlowForItemAsync(item.Id, ct).ConfigureAwait(false) is null, "rpr.flow.already_open", "The item is already being handled as a faulty item.");
                var defects = await data.GetOpenDefectsAsync(item.Id, ct).ConfigureAwait(false);
                Guard.Rule(defects.Count > 0, "rpr.takein.no_defect", "No defect has been reported for this item. Report the defect first.");

                var now = clock.UtcNow;
                var maintenanceCase = new MaintenanceCase
                {
                    CaseNumber = await numbers.NextAsync(RecordSeries.MaintenanceCase, now.Year, ct).ConfigureAwait(false),
                    SerializedItemId = item.Id,
                    OpenedAt = now,
                    OpenedByUserId = user,
                };
                maintenance.Add(maintenanceCase);
                foreach (var defect in defects)
                {
                    var tracked = Guard.Found(await data.FindDefectTrackedAsync(defect.Id, ct).ConfigureAwait(false), "Defect", defect.Id);
                    tracked.CaseId = maintenanceCase.Id;
                    tracked.StatusCode = DefectStatuses.InMaintenance;
                }

                item.ServiceabilityCode = Serviceabilities.UnderMaintenance;
                var flow = new RepairFlow { SerializedItemId = item.Id, CaseId = maintenanceCase.Id, StageCode = FaultyStages.UnderAssessment, OpenedAt = now, OpenedByUserId = user };
                data.Add(flow);
                foreach (var defect in defects)
                {
                    data.Add(new RepairFlowDefect { FlowId = flow.Id, DefectId = defect.Id });
                }

                data.Add(new RepairStageHistory { FlowId = flow.Id, Seq = 1, FromStage = null, ToStage = FaultyStages.UnderAssessment, ChangedAt = now, ChangedByUserId = user, Note = "Taken in and tagged" });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode, maintenanceCase.CaseNumber);
            },
            cancellationToken);

    // ---- step 3: the Armourer classifies -------------------------------------------------------------------------------------------

    public Task<FaultyStepResult> AssessAsync(AssessFaulty command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = await RequireFlowAsync(command.FlowId, FaultyStages.UnderAssessment, "Only an item under assessment can be classified.", ct).ConfigureAwait(false);
                await DemandAsync(flow, PermissionCatalog.MaintenanceCertify, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(FaultyClassifications.All.Contains(command.Classification), "rpr.assess.classification", "Choose one of the four classifications.");
                var findings = Guard.Optional(command.Findings);
                if (command.NegligenceSuspected)
                {
                    // SOP 8: the Armourer records the fact only; the CO decides on proceedings.
                    findings = (findings is null ? string.Empty : findings + " ") + "[Negligence suspected: recorded as a fact only; the CO decides.]";
                }

                var existing = await data.GetAssessmentsAsync(flow.Id, ct).ConfigureAwait(false);
                data.Add(new RepairAssessment
                {
                    FlowId = flow.Id, AssessmentNo = existing.Count + 1, ClassificationCode = command.Classification, Findings = findings, AssessedByUserId = user, AssessedAt = clock.UtcNow,
                });
                await MoveAsync(flow, FaultyStages.Assessed, user, $"Classified: {command.Classification}", ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode);
            },
            cancellationToken);
    }

    // ---- step 4: the Kote JCO reviews and informs the Quartermaster -----------------------------------------------------------------

    public Task<FaultyStepResult> ReviewAsync(Guid flowId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = await RequireFlowAsync(flowId, FaultyStages.Assessed, "Only a classified item can be reviewed.", ct).ConfigureAwait(false);
                await DemandAsync(flow, PermissionCatalog.RepairReview, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var assessment = (await data.GetAssessmentsAsync(flow.Id, ct).ConfigureAwait(false)).MaxBy(a => a.AssessmentNo)!;
                Guard.Rule(assessment.AssessedByUserId != user, "rpr.review.same_person", "The classification must be reviewed by someone other than the Armourer who made it.");
                var now = clock.UtcNow;
                data.Add(new RepairReview
                {
                    AssessmentId = assessment.Id, FlowId = flow.Id, ReviewedByUserId = user, ReviewedAt = now, Remarks = Guard.Optional(remarks),
                    QmInformedByUserId = user, QmInformedAt = now,
                });
                switch (assessment.ClassificationCode)
                {
                    case FaultyClassifications.Serviceable:
                        await CloseFlowAsync(flow, FaultyOutcomes.NoFault, ServiceableAfterClose, DefectStatuses.Rectified, CaseStatuses.ClosedServiceable, "No fault found", user, ct).ConfigureAwait(false);
                        break;
                    case FaultyClassifications.Unserviceable:
                        await CloseFlowAsync(flow, FaultyOutcomes.ReferredToW12, Serviceabilities.Unserviceable, DefectStatuses.NotRectifiable, CaseStatuses.ClosedNotRectifiable, "Unserviceable beyond repair: referred to W12", user, ct).ConfigureAwait(false);
                        break;
                    case FaultyClassifications.RepairableInUnit:
                        await MoveAsync(flow, FaultyStages.InUnitRepair, user, "Reviewed: repair in the unit; Quartermaster informed", ct).ConfigureAwait(false);
                        break;
                    default:
                        await MoveAsync(flow, FaultyStages.Reviewed, user, "Reviewed: needs a higher workshop; Quartermaster informed", ct).ConfigureAwait(false);
                        break;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode);
            },
            cancellationToken);

    // ---- steps 5 and 6: repair demand and the CO's decision -------------------------------------------------------------------------

    public Task<FaultyStepResult> RaiseDemandAsync(RaiseRepairDemand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = await RequireFlowAsync(command.FlowId, FaultyStages.Reviewed, "A repair demand is raised for an item the Kote JCO has reviewed as needing a higher workshop.", ct).ConfigureAwait(false);
                await DemandAsync(flow, PermissionCatalog.RepairDemand, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var demand = new RepairDemand
                {
                    FlowId = flow.Id,
                    DemandNumber = await numbers.NextAsync(RecordSeries.RepairDemand, now.Year, ct).ConfigureAwait(false),
                    RaisedByUserId = user, RaisedAt = now, StatusCode = RepairDemandStatuses.Raised,
                    AuthorityReference = Guard.Required(command.AuthorityReference, "Authority reference"),
                };
                data.Add(demand);
                await MoveAsync(flow, FaultyStages.DemandRaised, user, $"Repair demand {demand.DemandNumber} raised", ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode, demand.DemandNumber);
            },
            cancellationToken);
    }

    public Task<FaultyStepResult> DecideDemandAsync(Guid flowId, bool approve, string? reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = await RequireFlowAsync(flowId, FaultyStages.DemandRaised, "Only a raised repair demand can be decided.", ct).ConfigureAwait(false);
                await DemandAsync(flow, PermissionCatalog.RepairApprove, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var demand = Guard.Found(await data.FindLiveDemandTrackedAsync(flow.Id, ct).ConfigureAwait(false), "Repair demand", flow.Id);
                Guard.Rule(demand.RaisedByUserId != user, "rpr.demand.same_person", "The CO approving the demand cannot be the person who raised it.");
                if (approve)
                {
                    demand.StatusCode = RepairDemandStatuses.Approved;
                    await MoveAsync(flow, FaultyStages.DemandApproved, user, $"Repair demand {demand.DemandNumber} approved", ct).ConfigureAwait(false);
                }
                else
                {
                    var why = Guard.Required(reason, "Reason");
                    demand.StatusCode = RepairDemandStatuses.Rejected;
                    demand.CancelledAt = clock.UtcNow;
                    await MoveAsync(flow, FaultyStages.Reviewed, user, $"Repair demand {demand.DemandNumber} rejected: {why}", ct).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode, demand.DemandNumber);
            },
            cancellationToken);

    // ---- step 7: dispatch through W6 -----------------------------------------------------------------------------------------------

    /// <summary>Records the dispatch once the W6 transfer that carries the item to the workshop has been signed by the carrier (its dispatch is posted).</summary>
    public Task<FaultyStepResult> RecordDispatchedAsync(Guid flowId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = await RequireFlowAsync(flowId, FaultyStages.DemandApproved, "The item can be recorded as dispatched once its repair demand is approved.", ct).ConfigureAwait(false);
                await DemandAsync(flow, PermissionCatalog.RepairTakeIn, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var demand = Guard.Found(await data.FindLatestDemandAsync(flow.Id, ct).ConfigureAwait(false), "Repair demand", flow.Id);
                var dispatch = await data.FindPostedDispatchOfSerialAsync(flow.SerializedItemId, flow.OpenedAt, null, ct).ConfigureAwait(false);
                Guard.Rule(dispatch is not null, "rpr.dispatch.none", "No transfer has taken this item out yet. Raise a transfer to the workshop (Transfer desk) and let the carrier sign it first.");
                var legs = await data.GetLegsTrackedAsync(flow.Id, ct).ConfigureAwait(false);
                data.Add(new RepairDispatch
                {
                    FlowId = flow.Id, LegCode = "OUTWARD", RoundNo = legs.Count(l => l.LegCode == "OUTWARD") + 1, StatusCode = "AUTHORISED", DispatchDocumentId = dispatch!.Id,
                    WorkshopReference = demand.DemandNumber,
                });
                await MoveAsync(flow, FaultyStages.AtWorkshop, user, $"Dispatched on {dispatch.DocumentNumber}", ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode, dispatch.DocumentNumber);
            },
            cancellationToken);

    /// <summary>The item is back in a Kote store (brought back by a W6 transfer from the workshop): it now awaits technical acceptance.</summary>
    public Task<FaultyStepResult> RecordReturnedAsync(Guid flowId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = await RequireFlowAsync(flowId, FaultyStages.AtWorkshop, "Only an item at the workshop can be recorded as back.", ct).ConfigureAwait(false);
                await DemandAsync(flow, PermissionCatalog.RepairTakeIn, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var leg = (await data.GetLegsTrackedAsync(flow.Id, ct).ConfigureAwait(false)).Where(l => l.LegCode == "OUTWARD").MaxBy(l => l.RoundNo);
                var workshopStore = leg?.DispatchDocumentId is { } dispatchId ? (await FindToStoreAsync(dispatchId, ct).ConfigureAwait(false)) : null;
                var holding = await data.FindStoreInStoreAsync(flow.SerializedItemId, ct).ConfigureAwait(false);
                Guard.Rule(holding is not null && holding != workshopStore, "rpr.return.not_back", "The item is not back in a Kote store yet. Bring it back with a transfer from the workshop and let it be received first.");
                if (leg?.DispatchDocumentId is { } dispatch && leg.ReceiptDocumentId is null)
                {
                    leg.ReceiptDocumentId = await data.FindReceiptOfDispatchAsync(dispatch, ct).ConfigureAwait(false);
                }

                // The transfer that brought it back is recorded as the RETURN leg of the same round (and so is never mistaken for a new outward dispatch).
                var back = workshopStore is null ? null : await data.FindPostedDispatchOfSerialAsync(flow.SerializedItemId, flow.OpenedAt, workshopStore, ct).ConfigureAwait(false);
                if (back is not null && leg is not null)
                {
                    data.Add(new RepairDispatch
                    {
                        FlowId = flow.Id, LegCode = "RETURN", RoundNo = leg.RoundNo, StatusCode = "AUTHORISED", DispatchDocumentId = back.Id, ReceiptDocumentId = await data.FindReceiptOfDispatchAsync(back.Id, ct).ConfigureAwait(false),
                        WorkshopReference = leg.WorkshopReference,
                    });
                }

                await MoveAsync(flow, FaultyStages.Returned, user, "Back in the Kote, awaiting technical acceptance", ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode);
            },
            cancellationToken);

    // ---- step 9: technical acceptance ----------------------------------------------------------------------------------------------

    public Task<FaultyStepResult> AcceptAsync(Guid flowId, bool accepted, string? findings, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = Guard.Found(await data.FindFlowTrackedAsync(flowId, ct).ConfigureAwait(false), "Repair flow", flowId);
                Guard.Rule(flow.ClosedAt is null && flow.StageCode is FaultyStages.Returned or FaultyStages.InUnitRepair, "rpr.stage", "Technical acceptance is given when the item is back from the workshop or repaired in the unit.");
                await DemandAsync(flow, PermissionCatalog.MaintenanceCertify, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var legs = await data.GetLegsTrackedAsync(flow.Id, ct).ConfigureAwait(false);
                data.Add(new RepairAcceptance
                {
                    FlowId = flow.Id, DispatchId = legs.Where(l => l.LegCode == "OUTWARD").MaxBy(l => l.RoundNo)?.Id,
                    ResultCode = accepted ? "ACCEPTED" : "NOT_ACCEPTED", Findings = Guard.Optional(findings), AcceptedByUserId = user, AcceptedAt = now,
                });
                if (accepted)
                {
                    await MoveAsync(flow, FaultyStages.Accepted, user, "Technically accepted", ct).ConfigureAwait(false);
                }
                else
                {
                    Guard.Rule(!string.IsNullOrWhiteSpace(findings), "rpr.accept.reason", "Say why the repair was not accepted.");
                    var back = flow.StageCode == FaultyStages.InUnitRepair ? FaultyStages.UnderAssessment : FaultyStages.DemandApproved;
                    await MoveAsync(flow, back, user, "Not accepted: " + findings!.Trim() + (back == FaultyStages.DemandApproved ? " (goes back to the workshop, case stays open)" : " (assess again)"), ct).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode);
            },
            cancellationToken);

    // ---- step 10: each owner updates their own record, then the case closes ----------------------------------------------------------

    public Task<FaultyStepResult> ConfirmRecordsAsync(Guid flowId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var flow = await RequireFlowAsync(flowId, FaultyStages.Accepted, "The records are confirmed after technical acceptance.", ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var unit = await data.FindUnitOfItemAsync(flow.SerializedItemId, ct).ConfigureAwait(false);
                string who;
                try
                {
                    await access.DemandAsync(PermissionCatalog.RepairReview, unit, ct).ConfigureAwait(false);
                    who = "JCO";
                }
                catch (AccessDeniedException)
                {
                    await access.DemandAsync(PermissionCatalog.RepairDemand, unit, ct).ConfigureAwait(false);
                    who = "QM";
                }

                var history = await data.GetHistoryAsync(flow.Id, ct).ConfigureAwait(false);
                var marker = $"Records confirmed ({who})";
                Guard.Rule(!history.Any(h => h.Note == marker), "rpr.records.done", "This record is already confirmed.");
                var seq = history.Max(h => h.Seq) + 1;
                data.Add(new RepairStageHistory { FlowId = flow.Id, Seq = seq, FromStage = FaultyStages.Accepted, ToStage = FaultyStages.Accepted, ChangedAt = clock.UtcNow, ChangedByUserId = user, Note = marker });
                var both = history.Any(h => h.Note == "Records confirmed (JCO)") || who == "JCO";
                both &= history.Any(h => h.Note == "Records confirmed (QM)") || who == "QM";
                if (both)
                {
                    await CloseFlowAsync(flow, FaultyOutcomes.ReturnedToService, ServiceableAfterClose, DefectStatuses.Rectified, CaseStatuses.ClosedServiceable, "Serviceable in the Kote", user, ct, seq + 1).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new FaultyStepResult(flow.Id, flow.StageCode);
            },
            cancellationToken);

    // ---- reading ---------------------------------------------------------------------------------------------------------------------

    public Task<IReadOnlyList<FaultReported>> ReportedAsync(Guid unitId, CancellationToken cancellationToken) =>
        data.ListFaultReportedAsync([unitId], cancellationToken);

    public Task<IReadOnlyList<FaultReported>> ReportedAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        data.ListFaultReportedAsync(unitIds, cancellationToken);

    /// <summary>The repair tracker: open cases with the ageing alert (Quartermaster after the first limit, 2IC after the second; unset = no alert).</summary>
    public Task<IReadOnlyList<FaultyFlowSummary>> OpenAsync(Guid unitId, CancellationToken cancellationToken) => OpenAsync([unitId], cancellationToken);

    public async Task<IReadOnlyList<FaultyFlowSummary>> OpenAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken)
    {
        var rows = await data.ListOpenFlowsAsync(unitIds, cancellationToken).ConfigureAwait(false);
        var limit = await DaysAsync(SettingKeys.RepairAgeingDays, cancellationToken).ConfigureAwait(false);
        var escalation = await DaysAsync(SettingKeys.RepairAgeingEscalationDays, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        return rows.Select(r =>
        {
            var age = (int)(now - r.OpenedAt).TotalDays;
            var aged = limit is { } l && age >= l;
            return r with { AgeDays = age, Aged = aged, Escalated = aged && escalation is { } e && age >= (limit ?? 0) + e };
        }).ToList();
    }

    private async Task<int?> DaysAsync(string key, CancellationToken ct)
    {
        var raw = await administration.GetSettingValueAsync(key, ct).ConfigureAwait(false);
        return int.TryParse(raw, out var days) && days > 0 ? days : null;
    }

    public async Task<FaultyFlowView> GetAsync(Guid flowId, CancellationToken cancellationToken) =>
        Guard.Found(await data.GetViewAsync(flowId, cancellationToken).ConfigureAwait(false), "Repair flow", flowId);

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------

    private async Task<RepairFlow> RequireFlowAsync(Guid flowId, string stage, string message, CancellationToken ct)
    {
        var flow = Guard.Found(await data.FindFlowTrackedAsync(flowId, ct).ConfigureAwait(false), "Repair flow", flowId);
        Guard.Rule(flow.ClosedAt is null && flow.StageCode == stage, "rpr.stage", message);
        return flow;
    }

    private async Task DemandAsync(RepairFlow flow, string permission, CancellationToken ct) =>
        await access.DemandAsync(permission, await data.FindUnitOfItemAsync(flow.SerializedItemId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    private async Task MoveAsync(RepairFlow flow, string to, Guid user, string note, CancellationToken ct)
    {
        var history = await data.GetHistoryAsync(flow.Id, ct).ConfigureAwait(false);
        data.Add(new RepairStageHistory { FlowId = flow.Id, Seq = (history.Count == 0 ? 0 : history.Max(h => h.Seq)) + 1, FromStage = flow.StageCode, ToStage = to, ChangedAt = clock.UtcNow, ChangedByUserId = user, Note = note });
        flow.StageCode = to;
    }

    private async Task CloseFlowAsync(RepairFlow flow, string outcome, string serviceability, string defectStatus, string caseStatus, string note, Guid user, CancellationToken ct, int? seq = null)
    {
        var history = await data.GetHistoryAsync(flow.Id, ct).ConfigureAwait(false);
        data.Add(new RepairStageHistory { FlowId = flow.Id, Seq = seq ?? (history.Count == 0 ? 0 : history.Max(h => h.Seq)) + 1, FromStage = flow.StageCode, ToStage = FaultyStages.Closed, ChangedAt = clock.UtcNow, ChangedByUserId = user, Note = note });
        flow.StageCode = FaultyStages.Closed;
        flow.ClosedAt = clock.UtcNow;
        flow.CloseOutcomeCode = outcome;
        var maintenanceCase = flow.CaseId is { } caseId ? await data.FindCaseTrackedAsync(caseId, ct).ConfigureAwait(false) : null;
        if (maintenanceCase is null)
        {
            throw new NotFoundException("Maintenance case", flow.CaseId ?? flow.Id);
        }

        maintenanceCase.StatusCode = caseStatus;
        maintenanceCase.ClosedAt = clock.UtcNow;
        maintenanceCase.OutcomeRemarks = note;
        // The one approved writer of the serial's serviceability (the same close the return-to-service approval uses).
        await CaseApprovalHandler.CloseAsync(maintenance, inventory, maintenanceCase, serviceability, defectStatus, ct).ConfigureAwait(false);
    }

    private async Task<Guid?> FindToStoreAsync(Guid documentId, CancellationToken ct) =>
        (await data.FindToStoreOfDocumentAsync(documentId, ct).ConfigureAwait(false));
}

/// <summary>Which serials may leave or come back on a W6 transfer although they are not serviceable: those in a faulty-item flow whose repair demand is approved (outward) or that are at the workshop (back).</summary>
public interface IRepairOutwardClearance
{
    Task<bool> IsClearedAsync(Guid serializedItemId, CancellationToken cancellationToken);

    /// <summary>The Armourer accepted a repair of this serial at or after <paramref name="since"/> (W4 step 9 is its technical acceptance).</summary>
    Task<bool> IsAcceptedSinceAsync(Guid serializedItemId, DateTime since, CancellationToken cancellationToken);
}
