using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Maintenance;

/// <summary>
/// Training firing (Kote SOP W-07), administrative accounting only. A firing needs the order that authorises it, an inspection of the
/// arms before they are issued (added control), the posted issue of the rounds, an inspection after the return, and the posted return.
/// Rounds issued must equal rounds expended plus rounds returned; any difference leaves the firing in MISMATCH for the discrepancy process.
/// </summary>
public sealed class TrainingService(
    IMaintenanceData data,
    IInventoryData inventory,
    ITransactionData transactions,
    IAccessControl access,
    IRecordNumbers numbers,
    IClock clock,
    IUnitOfWork unitOfWork)
{
    /// <summary>Plans a firing under a training order.</summary>
    public Task<Guid> StartAsync(Guid unitId, DateTime trainingDate, string purpose, string trainingOrderReference, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.TrainingRecord, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var firing = new TrainingFiring
                {
                    FiringNumber = await numbers.NextAsync(RecordSeries.TrainingFiring, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    TrainingDate = trainingDate.ToUniversalTime(),
                    Purpose = Guard.Required(purpose, "Purpose"),
                    AuthorityReference = Guard.Required(trainingOrderReference, "Training order"),
                    CreatedAt = now,
                    CreatedByUserId = user,
                };
                data.Add(firing);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return firing.Id;
            },
            cancellationToken);

    /// <summary>Records the inspection of the arms made before issue; nothing can be issued for the firing without it.</summary>
    public Task RecordPreInspectionAsync(Guid firingId, Guid inspectionId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var firing = await FindAsync(firingId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.TrainingRecord, firing.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(firing.StatusCode == FiringStatuses.Planned, "trn.state", "The pre-training inspection is recorded once, before the rounds are issued.");
                await RequireInspectionAsync(firing, inspectionId, ct).ConfigureAwait(false);
                firing.PreInspectionId = inspectionId;
                firing.StatusCode = FiringStatuses.PreInspected;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Records the cleaning of the arms made before issue (a pre-firing cleaning inspection); the rounds cannot be issued without it.</summary>
    public Task RecordPreCleaningAsync(Guid firingId, Guid inspectionId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var firing = await FindAsync(firingId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.TrainingRecord, firing.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(firing.PreInspectionId is not null, "trn.pre_inspection.required", "Inspect the arms before they are cleaned for the firing.");
                Guard.Rule(firing.StatusCode == FiringStatuses.PreInspected && firing.PreCleaningId is null, "trn.state", "The cleaning before issue is recorded once, after the inspection and before the rounds are issued.");
                await RequireInspectionAsync(firing, inspectionId, ct, FiringCleaningTypes.PreFiring).ConfigureAwait(false);
                firing.PreCleaningId = inspectionId;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Records the cleaning of the arms after the firing (a post-firing cleaning inspection); the firing cannot be closed without it.</summary>
    public Task RecordPostCleaningAsync(Guid firingId, Guid inspectionId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var firing = await FindAsync(firingId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.TrainingRecord, firing.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(firing.StatusCode == FiringStatuses.Issued && firing.PostCleaningId is null, "trn.state", "The cleaning after firing is recorded once, after the rounds are issued and before the firing is closed.");
                await RequireInspectionAsync(firing, inspectionId, ct, FiringCleaningTypes.PostFiring).ConfigureAwait(false);
                firing.PostCleaningId = inspectionId;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Links the posted duty-out document that issued the rounds; needs the pre-training inspection and the cleaning first.</summary>
    public Task LinkIssueAsync(Guid firingId, Guid issueDocumentId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var firing = await FindAsync(firingId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.TrainingRecord, firing.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(firing.PreInspectionId is not null, "trn.pre_inspection.required", "Inspect the arms before the rounds are issued.");
                Guard.Rule(firing.StatusCode == FiringStatuses.PreInspected, "trn.state", "The issue is already linked.");
                Guard.Rule(firing.PreCleaningId is not null, "trn.pre_cleaning.required", "Clean the arms and record the cleaning before the rounds are issued.");
                var document = await RequireDocumentAsync(firing, issueDocumentId, DocumentKinds.DutyOut, ct).ConfigureAwait(false);
                firing.IssuedQuantity = await RoundsAsync(document.Id, line => line.Quantity, ct).ConfigureAwait(false);
                firing.IssueDocumentId = document.Id;
                firing.StatusCode = FiringStatuses.Issued;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Closes the firing with the post-training inspection and the posted return; reconciles the rounds.</summary>
    public Task<string> CloseAsync(Guid firingId, Guid returnDocumentId, Guid postInspectionId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var firing = await FindAsync(firingId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.TrainingRecord, firing.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(firing.StatusCode == FiringStatuses.Issued, "trn.state", "Issue the rounds before closing the firing.");
                Guard.Rule(firing.PostCleaningId is not null, "trn.post_cleaning.required", "Clean the arms and record the cleaning before the firing is closed.");
                await RequireInspectionAsync(firing, postInspectionId, ct).ConfigureAwait(false);
                Guard.Rule(postInspectionId != firing.PreInspectionId, "trn.post_inspection.required", "The inspection after training must be a new inspection, not the one made before.");
                var document = await RequireDocumentAsync(firing, returnDocumentId, DocumentKinds.DutyIn, ct).ConfigureAwait(false);
                firing.ExpendedQuantity = await RoundsAsync(document.Id, line => line.QuantityExpended ?? 0, ct).ConfigureAwait(false);
                firing.ReturnedQuantity = await RoundsAsync(document.Id, line => line.QuantityReturned ?? 0, ct).ConfigureAwait(false);
                firing.ReturnDocumentId = document.Id;
                firing.PostInspectionId = postInspectionId;
                firing.ClosedAt = clock.UtcNow;
                firing.StatusCode = firing.IssuedQuantity == firing.ExpendedQuantity + firing.ReturnedQuantity ? FiringStatuses.Closed : FiringStatuses.Mismatch;
                if (firing.StatusCode == FiringStatuses.Mismatch)
                {
                    await RaiseAmmunitionDiscrepancyAsync(firing, document, ct).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return firing.StatusCode;
            },
            cancellationToken);

    /// <summary>W-11: a round count that does not balance becomes a discrepancy at once, on the return document, for the quartermaster to reconcile.</summary>
    private async Task RaiseAmmunitionDiscrepancyAsync(TrainingFiring firing, TransactionDocument returnDocument, CancellationToken cancellationToken)
    {
        DocumentLine? line = null;
        foreach (var candidate in await transactions.GetLinesAsync(returnDocument.Id, cancellationToken).ConfigureAwait(false))
        {
            if ((await inventory.FindItemTypeAsync(candidate.ItemTypeId, cancellationToken).ConfigureAwait(false))?.IsConsumable == true)
            {
                line = candidate;
                break;
            }
        }

        if (line is null)
        {
            return;
        }

        var unaccounted = (firing.IssuedQuantity ?? 0) - (firing.ExpendedQuantity ?? 0) - (firing.ReturnedQuantity ?? 0);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        data.Add(new Discrepancy
        {
            DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, clock.UtcNow.Year, cancellationToken).ConfigureAwait(false),
            DiscrepancyTypeCode = unaccounted > 0 ? DiscrepancyTypes.QuantityShort : DiscrepancyTypes.QuantityExcess,
            UnitId = firing.UnitId,
            StoreId = returnDocument.ToStoreId,
            ItemTypeId = line.ItemTypeId,
            LotId = line.LotId,
            QuantityDifference = -unaccounted,
            SourceCode = DiscrepancySources.DutyReturn,
            SourceDocumentLineId = line.Id,
            DetectedAt = clock.UtcNow,
            RecordedByUserId = user,
        });
    }

    private async Task<TrainingFiring> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Guard.Found(await data.FindFiringAsync(id, cancellationToken).ConfigureAwait(false), "Training firing", id);

    private async Task RequireInspectionAsync(TrainingFiring firing, Guid inspectionId, CancellationToken cancellationToken, string? requiredTypeCode = null)
    {
        var inspection = Guard.Found(await data.FindInspectionAsync(inspectionId, cancellationToken).ConfigureAwait(false), "Inspection", inspectionId);
        Guard.Rule(inspection.UnitId == firing.UnitId, "trn.inspection.unit", "The inspection belongs to another unit.");
        Guard.Rule(inspection.StatusCode is InspectionStatuses.Submitted or InspectionStatuses.Approved, "trn.inspection.status", "The inspection must be submitted before it counts.");
        if (requiredTypeCode is not null)
        {
            var type = await data.FindInspectionTypeAsync(inspection.InspectionTypeId, cancellationToken).ConfigureAwait(false);
            Guard.Rule(type?.TypeCode == requiredTypeCode, "trn.cleaning.type", "Use an inspection of the cleaning type for this step.");
        }
    }

    private async Task<TransactionDocument> RequireDocumentAsync(TrainingFiring firing, Guid documentId, string kind, CancellationToken cancellationToken)
    {
        var document = Guard.Found(await transactions.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        Guard.Rule(document.DocumentKindCode == kind && document.StatusCode == DocumentStatuses.Posted && document.UnitId == firing.UnitId,
            "trn.document", "Link a posted document of the right kind from the same unit.");
        return document;
    }

    /// <summary>Sums a figure over the document's ammunition lines only (consumable item types); arms lines are not rounds.</summary>
    private async Task<int> RoundsAsync(Guid documentId, Func<DocumentLine, int> figure, CancellationToken cancellationToken)
    {
        var total = 0;
        foreach (var line in await transactions.GetLinesAsync(documentId, cancellationToken).ConfigureAwait(false))
        {
            if ((await inventory.FindItemTypeAsync(line.ItemTypeId, cancellationToken).ConfigureAwait(false))?.IsConsumable == true)
            {
                total += figure(line);
            }
        }

        return total;
    }
}
