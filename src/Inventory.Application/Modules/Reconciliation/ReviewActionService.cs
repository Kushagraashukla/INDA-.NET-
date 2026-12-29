using System.Globalization;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>
/// Decisions of the monthly review (Kote SOP Annex E) and inspection observations (Annex C).
/// Every observation requires an owner and a due date, accepts corrective action and uploaded evidence,
/// and is accepted as closed or reopened by a reviewing authority other than the recorder or owner.
/// </summary>
public sealed class ReviewActionService(
    IReconciliationData data,
    IPersonnelData personnel,
    IMaintenanceData maintenance,
    IIdentityData identity,
    IObservationEvidenceStore evidence,
    IAccessControl access,
    IRecordNumbers numbers,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<Guid> RecordAsync(Guid unitId, string reviewMonth, string decision, Guid ownerPersonId, DateOnly targetDate, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(
                    reviewMonth.Length == 7 && reviewMonth[4] == '-' && int.TryParse(reviewMonth.AsSpan(0, 4), out _) && int.TryParse(reviewMonth.AsSpan(5, 2), out var month) && month is >= 1 and <= 12,
                    "rec.action.month", "Give the month reviewed as YYYY-MM.");
                Guard.Rule(ownerPersonId != Guid.Empty, "rec.action.owner_required", "Every action must have an owner.");
                Guard.Rule(targetDate != default, "rec.action.due_date_required", "Every action must have a target date.");
                Guard.Found(await personnel.FindPersonAsync(ownerPersonId, ct).ConfigureAwait(false), "Person", ownerPersonId);
                var now = clock.UtcNow;
                var action = new ReviewAction
                {
                    ActionNumber = await numbers.NextAsync(RecordSeries.ReviewAction, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    ReviewMonth = reviewMonth,
                    Decision = Guard.Required(decision, "Decision"),
                    OwnerPersonId = ownerPersonId,
                    TargetDate = targetDate,
                    RecordedAt = now,
                    RecordedByUserId = user,
                };
                data.Add(action);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return action.Id;
            },
            cancellationToken);

    /// <summary>Annex C: an observation from an inspection, with its risk, the corrective action, an owner and a due date.</summary>
    public Task<Guid> RecordObservationAsync(Guid unitId, string observation, string risk, string correctiveAction, Guid ownerPersonId, DateOnly dueDate, Guid? inspectionId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(ownerPersonId != Guid.Empty, "rec.action.owner_required", "Every observation must have an action owner.");
                Guard.Rule(dueDate != default, "rec.action.due_date_required", "Every observation must have a due date.");
                Guard.Found(await personnel.FindPersonAsync(ownerPersonId, ct).ConfigureAwait(false), "Person", ownerPersonId);
                if (inspectionId is { } id)
                {
                    var inspection = Guard.Found(await maintenance.FindInspectionAsync(id, ct).ConfigureAwait(false), "Inspection", id);
                    Guard.Rule(inspection.UnitId == unitId, "rec.action.inspection_unit", "The linked inspection belongs to another unit.");
                }

                var now = clock.UtcNow;
                Guard.Rule(dueDate >= DateOnly.FromDateTime(now), "rec.action.due_date_past", "The due date cannot be in the past.");
                var action = new ReviewAction
                {
                    ActionNumber = await numbers.NextAsync(RecordSeries.ReviewAction, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    ReviewMonth = now.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    KindCode = ReviewActionKinds.Observation,
                    Observation = Guard.Required(observation, "Observation"),
                    Risk = Guard.Required(risk, "Risk"),
                    Decision = Guard.Required(correctiveAction, "Corrective action"),
                    OwnerPersonId = ownerPersonId,
                    TargetDate = dueDate,
                    InspectionId = inspectionId,
                    RecordedAt = now,
                    RecordedByUserId = user,
                };
                data.Add(action);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return action.Id;
            },
            cancellationToken);

    /// <summary>Annex C: the reviewing authority accepts the closure evidence of an observation; it cannot be the recorder or owner.</summary>
    public Task ReviewAsync(Guid actionId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var action = Guard.Found(await data.FindReviewActionAsync(actionId, ct).ConfigureAwait(false), "Review action", actionId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, action.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(action.KindCode == ReviewActionKinds.Observation, "rec.action.kind", "Only an inspection observation is reviewed this way.");
                Guard.Rule(action.StatusCode == ReviewActionStatuses.Done, "rec.action.not_done", "The corrective action is not reported done yet.");
                Guard.Rule(action.ReviewedAt is null, "rec.action.reviewed", "The closure is already reviewed.");
                var userEntity = await identity.FindUserAsync(user, ct).ConfigureAwait(false);
                Guard.Rule(
                    action.RecordedByUserId != user && (userEntity?.PersonId is null || userEntity.PersonId != action.OwnerPersonId),
                    "rec.action.reviewer",
                    "The reviewing authority must be someone other than the person who recorded or owns the observation.");
                action.ReviewedByUserId = user;
                action.ReviewedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Annex C: the reviewing authority reopens an observation (awaiting review or already closed) back to OPEN with a required reason.
    /// Previous completion remarks and review timestamps are preserved in the append-only audit trail.
    /// </summary>
    public Task ReopenAsync(Guid actionId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var action = Guard.Found(await data.FindReviewActionAsync(actionId, ct).ConfigureAwait(false), "Review action", actionId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, action.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(action.KindCode == ReviewActionKinds.Observation, "rec.action.kind", "Only an inspection observation can be reopened.");
                Guard.Rule(action.StatusCode == ReviewActionStatuses.Done, "rec.action.already_open", "The observation is already open.");
                var userEntity = await identity.FindUserAsync(user, ct).ConfigureAwait(false);
                Guard.Rule(
                    action.RecordedByUserId != user && (userEntity?.PersonId is null || userEntity.PersonId != action.OwnerPersonId),
                    "rec.action.reviewer",
                    "The reviewing authority must be someone other than the person who recorded or owns the observation.");
                var cleanReason = Guard.Required(reason, "Reason");
                var now = clock.UtcNow;
                data.Add(new AuditEntry
                {
                    OccurredAt = now,
                    ActorUserId = user,
                    ActorUsername = userEntity?.Username ?? user.ToString(),
                    CorrelationId = Guid.CreateVersion7().ToString(),
                    ActionCode = AuditActions.Update,
                    TableName = "rec_review_action",
                    RecordId = action.Id.ToString().ToUpperInvariant(),
                    ChangesJson = JsonSerializer.Serialize(new
                    {
                        event_code = "REOPENED",
                        previous_completion_remarks = action.CompletionRemarks,
                        previous_completed_at = action.CompletedAt,
                        previous_reviewed_at = action.ReviewedAt,
                        status_code = new[] { action.StatusCode, ReviewActionStatuses.Open },
                    }),
                    Reason = cleanReason,
                });
                action.StatusCode = ReviewActionStatuses.Open;
                action.CompletedAt = null;
                action.CompletionRemarks = null;
                action.ReviewedByUserId = null;
                action.ReviewedAt = null;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Reports a review decision or inspection observation done with closure remarks/evidence summary.</summary>
    public Task CompleteAsync(Guid actionId, string remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var action = Guard.Found(await data.FindReviewActionAsync(actionId, ct).ConfigureAwait(false), "Review action", actionId);
                await DemandOwnerOrReconciliationAsync(action, ct).ConfigureAwait(false);
                Guard.Rule(action.StatusCode == ReviewActionStatuses.Open, "rec.action.done", "The action is already done.");
                action.CompletionRemarks = Guard.Required(remarks, "Remarks");
                action.CompletedAt = clock.UtcNow;
                action.StatusCode = ReviewActionStatuses.Done;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Uploads a corrective-action evidence file (PDF, PNG, JPEG or TXT up to 5 MB) for an observation.</summary>
    public Task<ObservationEvidenceItem> UploadEvidenceAsync(
        Guid actionId, string fileName, byte[] content, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var action = Guard.Found(await data.FindReviewActionAsync(actionId, ct).ConfigureAwait(false), "Review action", actionId);
                await DemandOwnerOrReconciliationAsync(action, ct).ConfigureAwait(false);
                Guard.Rule(action.KindCode == ReviewActionKinds.Observation, "rec.action.kind", "Evidence can only be attached to an inspection observation.");
                Guard.Rule(action.ReviewedAt is null, "rec.action.closed", "The observation is closed; reopen it before uploading new evidence.");
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var userEntity = await identity.FindUserAsync(user, ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var saved = await evidence.SaveAsync(action.Id, fileName, content, remarks, user, now, ct).ConfigureAwait(false);
                data.Add(new AuditEntry
                {
                    OccurredAt = now,
                    ActorUserId = user,
                    ActorUsername = userEntity?.Username ?? user.ToString(),
                    CorrelationId = Guid.CreateVersion7().ToString(),
                    ActionCode = AuditActions.Insert,
                    TableName = "rec_review_action_evidence",
                    RecordId = saved.Id.ToString().ToUpperInvariant(),
                    ChangesJson = JsonSerializer.Serialize(new
                    {
                        action_id = saved.ActionId,
                        file_name = saved.FileName,
                        content_type = saved.ContentType,
                        byte_length = saved.ByteLength,
                        content_sha256 = saved.ContentSha256,
                    }),
                    Reason = Guard.Optional(remarks),
                });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return saved;
            },
            cancellationToken);

    public async Task<IReadOnlyList<ObservationEvidenceItem>> ListEvidenceAsync(Guid actionId, CancellationToken cancellationToken)
    {
        var action = Guard.Found(await data.FindReviewActionAsync(actionId, cancellationToken).ConfigureAwait(false), "Review action", actionId);
        await DemandReadableOrOwnerAsync(action, cancellationToken).ConfigureAwait(false);
        return await evidence.ListAsync(action.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ObservationEvidenceFile> GetEvidenceFileAsync(Guid actionId, Guid evidenceId, CancellationToken cancellationToken)
    {
        var action = Guard.Found(await data.FindReviewActionAsync(actionId, cancellationToken).ConfigureAwait(false), "Review action", actionId);
        await DemandReadableOrOwnerAsync(action, cancellationToken).ConfigureAwait(false);
        return Guard.Found(await evidence.GetAsync(action.Id, evidenceId, cancellationToken).ConfigureAwait(false), "Evidence", evidenceId);
    }

    private async Task DemandOwnerOrReconciliationAsync(ReviewAction action, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var userEntity = await identity.FindUserAsync(user, cancellationToken).ConfigureAwait(false);
        if (userEntity?.PersonId is { } personId && personId == action.OwnerPersonId)
        {
            return;
        }

        await access.DemandAsync(PermissionCatalog.ReconciliationRecord, action.UnitId, cancellationToken).ConfigureAwait(false);
    }

    private async Task DemandReadableOrOwnerAsync(ReviewAction action, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var userEntity = await identity.FindUserAsync(user, cancellationToken).ConfigureAwait(false);
        if (userEntity?.PersonId is { } personId && personId == action.OwnerPersonId)
        {
            return;
        }

        string[] allowed = [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView, PermissionCatalog.AuditView];
        for (var i = 0; ; i++)
        {
            try
            {
                await access.DemandAsync(allowed[i], action.UnitId, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException) when (i < allowed.Length - 1)
            {
            }
        }
    }
}
