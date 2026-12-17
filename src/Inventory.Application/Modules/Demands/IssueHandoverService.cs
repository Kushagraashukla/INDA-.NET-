using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// W1 steps 9–13, after the Commanding Officer's Issue Order: voucher (Kote NCO), serviceability (Armourer), physical verification
/// (Kote JCO), the soldier's acknowledgement (recorded at the counter) with the Havildar's witness, which is the moment the item is
/// ISSUED, and the Quartermaster's account entry. The voucher is an ordinary ISSUE document that is only drafted until the
/// witness completes it; the order's approval never posts anything. Each step checks the stage, the role's permission on the
/// backend and that the same person did not do the neighbouring steps.
/// </summary>
public sealed class IssueHandoverService(
    IPermanentIssueData data,
    IDemandData demands,
    IInventoryData inventory,
    IOrganizationData organization,
    ITransactionData transactions,
    AssignmentService assignments,
    DocumentService documents,
    PostingEngine engine,
    MaintenanceService maintenance,
    SystemActor systemActor,
    IAccessControl access,
    IRecordNumbers numbers,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock,
    IEnumerable<IDocumentEventHandler> documentHandlers)
{
    /// <summary>Step 9: the Kote NCO prepares the voucher against the reserved serial and the active Issue Order.</summary>
    public Task<Guid> PrepareVoucherAsync(Guid demandId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await ExpireDueAsync(ct).ConfigureAwait(false);
                var (demand, issue) = await LoadAsync(demandId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.HandoverPrepare, demand.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(issue.StageCode == PermanentIssueStages.CoApproved, "dmd.handover.stage", "A voucher is prepared after the Commanding Officer's approval.");
                var order = await ActiveOrderAsync(demandId, ct).ConfigureAwait(false);
                var reservation = Guard.Found(await data.FindActiveReservationAsync(demandId, ct).ConfigureAwait(false), "Reservation", demandId);
                Guard.Rule(await data.FindLiveHandoverAsync(demandId, ct).ConfigureAwait(false) is null, "dmd.handover.exists", "A voucher has already been prepared for this order.");
                var freeHolding = await data.FindFreeHoldingAsync(reservation.SerializedItemId, ct).ConfigureAwait(false);
                Guard.Rule(freeHolding is not null, "dmd.permanent.not_free", "The reserved serial is no longer free in a store.");
                var free = freeHolding!.Value;
                var store = Guard.Found(await organization.FindStoreAsync(free.StoreId, ct).ConfigureAwait(false), "Store", free.StoreId);

                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var voucherNumber = await numbers.NextAsync(RecordSeries.IssueVoucher, local.Year, ct).ConfigureAwait(false);
                var created = await assignments.IssueAsync(
                    new IssueOnAssignment(
                        store.UnitId, store.Id, issue.PersonId, null, now, local,
                        [new DocumentLineInput(issue.ItemTypeId, 1, reservation.SerializedItemId)],
                        OwnerUnitId: free.OwnerUnitId, AuthorizationReference: order.OrderNumber, SourceReference: voucherNumber,
                        Remarks: $"Permanent issue {demand.DemandNumber}"),
                    ct).ConfigureAwait(false);
                var handover = new IssueHandover
                {
                    DemandId = demandId, OrderId = order.Id, VoucherNumber = voucherNumber, DocumentId = created.IssueDocumentId, AssignmentId = created.AssignmentId,
                    SerializedItemId = reservation.SerializedItemId, PreparedByUserId = user, PreparedAt = now,
                };
                data.Add(handover);
                issue.StageCode = PermanentIssueStages.VoucherDraft;
                Log(demandId, "VOUCHER_PREPARED", user, issue.StageCode, $"{voucherNumber} against {order.OrderNumber}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return handover.Id;
            },
            cancellationToken);

    /// <summary>
    /// Step 10: the Armourer confirms the serial is technically serviceable. A faulty serial is not issued: its reservation is
    /// released, the voucher is cancelled, and a defect and a maintenance case are opened (W4) so the Kote JCO reserves another.
    /// </summary>
    public Task<string> ConfirmServiceabilityAsync(Guid handoverId, ServiceabilityRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (handover, demand, issue, document) = await LoadHandoverAsync(handoverId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.MaintenanceCertify, document.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(handover.StatusCode == HandoverStatuses.VoucherDraft, "dmd.handover.stage", "Serviceability is confirmed on a voucher that has just been prepared.");
                Guard.Rule(handover.PreparedByUserId != user, "dmd.handover.same_person", "The person who prepared the voucher cannot also confirm its serviceability.");
                await ActiveOrderAsync(demand.Id, ct).ConfigureAwait(false);
                var item = Guard.Found(await inventory.FindSerializedItemAsync(handover.SerializedItemId, ct).ConfigureAwait(false), "Serialized item", handover.SerializedItemId);
                var now = clock.UtcNow;
                var remarks = Guard.Optional(request.Remarks);

                if (request.Serviceable)
                {
                    Guard.Rule(item.ServiceabilityCode == Serviceabilities.Serviceable, "dmd.handover.not_serviceable",
                        $"Serial {item.SerialNumber} is recorded as {item.ServiceabilityCode}; it cannot be confirmed serviceable here.");
                    handover.ArmourerUserId = user;
                    handover.ArmourerAt = now;
                    handover.ArmourerRemarks = remarks;
                    handover.StatusCode = HandoverStatuses.ArmourerConfirmed;
                    issue.StageCode = PermanentIssueStages.ArmourerConfirmed;
                    Log(demand.Id, "SERVICEABILITY_CONFIRMED", user, issue.StageCode, remarks);
                    await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                    return handover.StatusCode;
                }

                var description = Guard.Required(request.DefectDescription ?? request.Remarks, "Defect description");
                var defectId = await maintenance.ReportDefectAsync(new ReportDefect(item.Id, description, now, DefectSources.Other), ct).ConfigureAwait(false);
                await maintenance.OpenCaseAsync(item.Id, [defectId], ct).ConfigureAwait(false);
                handover.ArmourerUserId = user;
                handover.ArmourerAt = now;
                handover.ArmourerRemarks = description;
                await CancelVoucherAsync(handover, document, $"Faulty serial {item.SerialNumber}: {description}", ct).ConfigureAwait(false);
                await ReleaseReservationAsync(demand.Id, user, $"Faulty at the Armourer's check: {description}", ct).ConfigureAwait(false);
                issue.StageCode = PermanentIssueStages.CoApproved;
                Log(demand.Id, "SERIAL_FAULTY", user, issue.StageCode, $"Serial {item.SerialNumber}: {description}. Defect and maintenance case opened; reserve another serial.");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return handover.StatusCode;
            },
            cancellationToken);
    }

    /// <summary>Step 11: the Kote JCO physically verifies item, serial, voucher and order; never the person who prepared or confirmed it.</summary>
    public Task VerifyAsync(Guid handoverId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (handover, demand, issue, document) = await LoadHandoverAsync(handoverId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.HandoverVerify, document.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(handover.StatusCode == HandoverStatuses.ArmourerConfirmed, "dmd.handover.stage", "The Armourer must confirm serviceability before the item is verified.");
                Guard.Rule(user != handover.PreparedByUserId && user != handover.ArmourerUserId, "dmd.handover.same_person", "The verifier must be someone other than the person who prepared the voucher and the Armourer.");
                await ActiveOrderAsync(demand.Id, ct).ConfigureAwait(false);
                var reservation = Guard.Found(await data.FindActiveReservationAsync(demand.Id, ct).ConfigureAwait(false), "Reservation", demand.Id);
                var line = (await transactions.GetLinesAsync(document.Id, ct).ConfigureAwait(false)).Single();
                Guard.Rule(line.SerializedItemId == reservation.SerializedItemId && handover.SerializedItemId == reservation.SerializedItemId, "dmd.handover.serial_mismatch",
                    "The serial on the voucher is not the reserved serial.");
                var item = Guard.Found(await inventory.FindSerializedItemAsync(handover.SerializedItemId, ct).ConfigureAwait(false), "Serialized item", handover.SerializedItemId);
                Guard.Rule(item.ServiceabilityCode == Serviceabilities.Serviceable && await data.FindFreeHoldingAsync(item.Id, ct).ConfigureAwait(false) is not null,
                    "dmd.handover.serial_changed", $"Serial {item.SerialNumber} is no longer serviceable and free in a store.");

                handover.VerifiedByUserId = user;
                handover.VerifiedAt = clock.UtcNow;
                handover.VerifiedRemarks = Guard.Optional(remarks);
                handover.StatusCode = HandoverStatuses.Verified;
                issue.StageCode = PermanentIssueStages.Verified;
                Log(demand.Id, "VOUCHER_VERIFIED", user, issue.StageCode, handover.VerifiedRemarks);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Step 12 (first half): the soldier checks the serial and acknowledges custody at the counter; the Kote NCO records it.</summary>
    public Task AcknowledgeAsync(Guid handoverId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (handover, demand, issue, document) = await LoadHandoverAsync(handoverId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.HandoverAcknowledge, document.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(handover.StatusCode == HandoverStatuses.Verified, "dmd.handover.stage", "The item must be verified by the Kote JCO before the soldier acknowledges it.");
                await ActiveOrderAsync(demand.Id, ct).ConfigureAwait(false);
                await documents.AcknowledgeAsync(document.Id, issue.PersonId, ct).ConfigureAwait(false);
                handover.AcknowledgedPersonId = issue.PersonId;
                handover.AcknowledgementRecordedByUserId = user;
                handover.AcknowledgedAt = clock.UtcNow;
                handover.StatusCode = HandoverStatuses.Acknowledged;
                issue.StageCode = PermanentIssueStages.Acknowledged;
                Log(demand.Id, "SOLDIER_ACKNOWLEDGED", user, issue.StageCode, Guard.Optional(remarks));
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Step 12 (second half): the Company Havildar witnesses the acknowledgement; this completes the voucher and the item becomes ISSUED.</summary>
    public Task WitnessAsync(Guid handoverId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (handover, demand, issue, document) = await LoadHandoverAsync(handoverId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.HandoverWitness, demand.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(handover.StatusCode == HandoverStatuses.Acknowledged, "dmd.handover.stage", "The soldier must acknowledge the item before it is witnessed.");
                Guard.Rule(handover.AcknowledgementRecordedByUserId != user, "dmd.handover.same_person", "The witness must be someone other than the person who recorded the acknowledgement.");
                var order = await ActiveOrderAsync(demand.Id, ct).ConfigureAwait(false);
                var reservation = Guard.Found(await data.FindActiveReservationAsync(demand.Id, ct).ConfigureAwait(false), "Reservation", demand.Id);
                Guard.Rule(await transactions.FindAcknowledgementAsync(document.Id, ct).ConfigureAwait(false) is not null, "trx.acknowledge.required", "The voucher has no recorded acknowledgement.");

                var now = clock.UtcNow;
                await engine.PostAsync(document, await systemActor.GetUserIdAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
                reservation.StateCode = ReservationStates.Consumed;
                reservation.ReleasedAt = now;
                order.StatusCode = IssueOrderStatuses.Fulfilled;
                handover.WitnessUserId = user;
                handover.WitnessedAt = now;
                handover.WitnessRemarks = Guard.Optional(remarks);
                handover.IssuedAt = now;
                handover.StatusCode = HandoverStatuses.Issued;
                issue.StageCode = PermanentIssueStages.Issued;
                demand.StatusCode = DemandStatuses.Received;
                demands.Add(new DemandEvent { DemandId = demand.Id, EventCode = DemandEvents.Received, ActorUserId = user, OccurredAt = now, DocumentId = document.Id });
                Log(demand.Id, "ISSUED", user, issue.StageCode, $"{handover.VoucherNumber} witnessed. {handover.WitnessRemarks}".TrimEnd());
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Step 13: the Quartermaster records the primary account entry with the voucher reference (once). The company ledger is the same ledger.</summary>
    public Task AccountAsync(Guid handoverId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (handover, demand, issue, document) = await LoadHandoverAsync(handoverId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.HandoverAccount, document.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(handover.StatusCode == HandoverStatuses.Issued, "dmd.handover.stage", "Only an issued item is entered in the account, and only once.");
                Guard.Rule(document.StatusCode == DocumentStatuses.Posted && (await transactions.GetLedgerEntriesAsync(document.Id, ct).ConfigureAwait(false)).Count > 0,
                    "dmd.handover.not_posted", "The issue has no ledger entry yet.");
                handover.AccountedByUserId = user;
                handover.AccountedAt = clock.UtcNow;
                handover.AccountReference = document.DocumentNumber;
                handover.StatusCode = HandoverStatuses.Accounted;
                // An item already returned (W3) before the entry was made keeps its CLOSED stage; the account entry is still recorded.
                if (issue.StageCode != PermanentIssueStages.Closed)
                {
                    issue.StageCode = PermanentIssueStages.Accounted;
                }

                Log(demand.Id, "ACCOUNTED", user, issue.StageCode, $"Voucher {handover.VoucherNumber}, entry {document.DocumentNumber}. {Guard.Optional(remarks)}".TrimEnd());
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Releases the demand's active reservation; returns false when there was none.</summary>
    internal async Task<bool> ReleaseReservationAsync(Guid demandId, Guid actor, string reason, CancellationToken cancellationToken)
    {
        var reservation = await data.FindActiveReservationAsync(demandId, cancellationToken).ConfigureAwait(false);
        if (reservation is null)
        {
            return false;
        }

        reservation.StateCode = ReservationStates.Released;
        reservation.ReleasedAt = clock.UtcNow;
        reservation.ReleasedByUserId = actor;
        reservation.ReleaseReason = reason;
        Log(demandId, "RESERVATION_RELEASED", actor, null, reason);
        return true;
    }

    /// <summary>
    /// Expired orders: an order past its validity (when the unit has set one) is closed as EXPIRED, its reservation is released and
    /// an unfinished voucher is cancelled. Run as the System actor when a screen or a step looks at the demands.
    /// </summary>
    public async Task ExpireDueAsync(CancellationToken cancellationToken)
    {
        var due = await data.GetDueOrdersAsync(clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (due.Count == 0)
        {
            return;
        }

        var system = await systemActor.GetUserIdAsync(cancellationToken).ConfigureAwait(false);
        foreach (var order in due)
        {
            order.StatusCode = IssueOrderStatuses.Expired;
            var demand = Guard.Found(await demands.FindAsync(order.DemandId, cancellationToken).ConfigureAwait(false), "Demand", order.DemandId);
            var issue = Guard.Found(await data.FindByDemandAsync(order.DemandId, cancellationToken).ConfigureAwait(false), "Permanent issue", order.DemandId);
            if (await data.FindLiveHandoverAsync(order.DemandId, cancellationToken).ConfigureAwait(false) is { } handover && handover.StatusCode != HandoverStatuses.Issued && handover.StatusCode != HandoverStatuses.Accounted)
            {
                var document = Guard.Found(await transactions.FindDocumentAsync(handover.DocumentId, cancellationToken).ConfigureAwait(false), "Document", handover.DocumentId);
                await CancelVoucherAsync(handover, document, $"Issue order {order.OrderNumber} expired", cancellationToken).ConfigureAwait(false);
            }

            await ReleaseReservationAsync(order.DemandId, system, $"Issue order {order.OrderNumber} expired uncollected", cancellationToken).ConfigureAwait(false);
            issue.StageCode = PermanentIssueStages.Expired;
            demand.StatusCode = DemandStatuses.Cancelled;
            demands.Add(new DemandEvent { DemandId = demand.Id, EventCode = DemandEvents.Cancelled, ActorUserId = system, OccurredAt = clock.UtcNow, Remarks = $"Issue order {order.OrderNumber} expired uncollected" });
            Log(demand.Id, "ORDER_EXPIRED", system, issue.StageCode, $"Order {order.OrderNumber} passed its validity; the reservation was released.");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task CancelVoucherAsync(IssueHandover handover, TransactionDocument document, string reason, CancellationToken cancellationToken)
    {
        handover.StatusCode = HandoverStatuses.Cancelled;
        handover.CancelReason = reason;
        document.StatusCode = DocumentStatuses.Cancelled;
        document.Remarks = document.Remarks is null ? $"Cancelled: {reason}" : $"{document.Remarks} | Cancelled: {reason}";
        foreach (var handler in documentHandlers)
        {
            await handler.OnCancelledAsync(document, cancellationToken).ConfigureAwait(false);
        }

        Log(handover.DemandId, "VOUCHER_CANCELLED", handover.ArmourerUserId ?? handover.PreparedByUserId, null, $"{handover.VoucherNumber}: {reason}");
    }

    private async Task<IssueOrder> ActiveOrderAsync(Guid demandId, CancellationToken cancellationToken)
    {
        var order = await data.FindOpenOrderAsync(demandId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(order is { StatusCode: IssueOrderStatuses.Active }, "dmd.order.not_active", "There is no active Issue Order for this demand (it may have expired).");
        Guard.Rule(order!.ValidUntil is null || order.ValidUntil > clock.UtcNow, "dmd.order.expired", "The Issue Order has expired.");
        return order;
    }

    private async Task<(Demand, PermanentIssue)> LoadAsync(Guid demandId, CancellationToken cancellationToken) =>
        (Guard.Found(await demands.FindAsync(demandId, cancellationToken).ConfigureAwait(false), "Demand", demandId),
         Guard.Found(await data.FindByDemandAsync(demandId, cancellationToken).ConfigureAwait(false), "Permanent issue", demandId));

    private async Task<(IssueHandover, Demand, PermanentIssue, TransactionDocument)> LoadHandoverAsync(Guid handoverId, CancellationToken cancellationToken)
    {
        await ExpireDueAsync(cancellationToken).ConfigureAwait(false);
        var handover = Guard.Found(await data.FindHandoverAsync(handoverId, cancellationToken).ConfigureAwait(false), "Handover", handoverId);
        Guard.Rule(handover.StatusCode != HandoverStatuses.Cancelled, "dmd.handover.cancelled", "The voucher has been cancelled.");
        var (demand, issue) = await LoadAsync(handover.DemandId, cancellationToken).ConfigureAwait(false);
        var document = Guard.Found(await transactions.FindDocumentAsync(handover.DocumentId, cancellationToken).ConfigureAwait(false), "Document", handover.DocumentId);
        return (handover, demand, issue, document);
    }

    private void Log(Guid demandId, string code, Guid actor, string? stage, string? remarks) =>
        data.Add(new IssueEvent { DemandId = demandId, EventCode = code, StageCode = stage, ActorUserId = actor, OccurredAt = clock.UtcNow, Remarks = remarks });
}
