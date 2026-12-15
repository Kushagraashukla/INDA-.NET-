using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>
/// Decisions of the monthly review (Kote SOP Annex E) become tracked actions: every action has an owner and a target date, stays on the
/// pending tracker until its owner says it is done, and is never edited or deleted.
/// </summary>
public sealed class ReviewActionService(
    IReconciliationData data,
    IPersonnelData personnel,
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
                Guard.Found(await personnel.FindPersonAsync(ownerPersonId, ct).ConfigureAwait(false), "Person", ownerPersonId);
                var now = clock.UtcNow;
                var action = new ReviewAction
                {
                    ActionNumber = await numbers.NextAsync(RecordSeries.ReviewAction, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    ReviewMonth = now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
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

    /// <summary>Annex C: the reviewing authority accepts the closure evidence of an observation; it cannot be the person who recorded it.</summary>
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
                Guard.Rule(action.RecordedByUserId != user, "rec.action.reviewer", "The reviewing authority must be someone other than the person who recorded the observation.");
                action.ReviewedByUserId = user;
                action.ReviewedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    public Task CompleteAsync(Guid actionId, string remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var action = Guard.Found(await data.FindReviewActionAsync(actionId, ct).ConfigureAwait(false), "Review action", actionId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, action.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(action.StatusCode == ReviewActionStatuses.Open, "rec.action.done", "The action is already done.");
                action.CompletionRemarks = Guard.Required(remarks, "Remarks");
                action.CompletedAt = clock.UtcNow;
                action.StatusCode = ReviewActionStatuses.Done;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
}
