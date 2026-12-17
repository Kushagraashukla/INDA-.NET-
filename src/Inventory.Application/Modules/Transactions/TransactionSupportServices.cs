using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// Approved document → APPROVED and posted by the System actor in the decision's transaction
/// (§8.2 step 5); rejected document → REJECTED, back to the maker.
/// </summary>
public sealed class DocumentApprovalHandler(
    ITransactionData data, PostingEngine engine, SystemActor systemActor, IApprovalData approvalData, IEnumerable<IDocumentEventHandler> handlers) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.Document;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = Guard.Found(await data.FindDocumentAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Document", request.SubjectId);
        document.StatusCode = DocumentStatuses.Approved;
        var system = await systemActor.GetUserIdAsync(cancellationToken).ConfigureAwait(false);
        await engine.PostAsync(document, system, cancellationToken).ConfigureAwait(false);
    }

    public async Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = Guard.Found(await data.FindDocumentAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Document", request.SubjectId);
        document.StatusCode = DocumentStatuses.Rejected;

        // Modules that track state across the approval (W2 duty issue/return) must hear that it was refused; the approver's reason is
        // the remark of the last decided step. The decision itself (who, when) stays in the approval history.
        var steps = await approvalData.GetRequestStepsTrackedAsync(request.Id, cancellationToken).ConfigureAwait(false);
        var reason = steps.Where(s => s.DecisionCode is not null).MaxBy(s => s.StepNo)?.Remarks;
        foreach (var handler in handlers)
        {
            await handler.OnRejectedAsync(document, reason, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// Holdings-vs-ledger consistency (§7.3): the projection must equal the ledger aggregated by facets.
/// The check records an <c>INTEGRITY_CHECK</c> security event; the rebuild replaces the projection
/// from the ledger (the ledger itself is never changed).
/// </summary>
public sealed class LedgerIntegrityService(
    ITransactionData data,
    IAccessControl access,
    ISecurityEventLog securityEvents,
    IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<HoldingDifference>> CheckAsync(CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.LedgerIntegrity, cancellationToken).ConfigureAwait(false);
        var differences = await CompareAsync(data, cancellationToken).ConfigureAwait(false);
        securityEvents.Record(SecurityEventTypes.IntegrityCheck, null, null, new { check = "holdings_vs_ledger", differences = differences.Count });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return differences;
    }

    /// <summary>Deletes the projection and recreates it from the ledger; returns the number of holding rows.</summary>
    public Task<int> RebuildAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandInstallationWideAsync(PermissionCatalog.LedgerIntegrity, ct).ConfigureAwait(false);
                foreach (var holding in await data.GetAllHoldingsAsync(ct).ConfigureAwait(false))
                {
                    data.Remove(holding);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                var positions = await data.GetLedgerPositionsAsync(ct).ConfigureAwait(false);
                foreach (var position in positions)
                {
                    Guard.Rule(position.Quantity > 0, "trx.ledger.negative", "The ledger has a negative position; the projection cannot be rebuilt.");
                    data.Add(position.Facets.ToHolding(position.Quantity, position.LastEntrySeq));
                }

                securityEvents.Record(SecurityEventTypes.IntegrityCheck, null, null, new { check = "holdings_rebuild", rows = positions.Count });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return positions.Count;
            },
            cancellationToken);

    /// <summary>Differences between the ledger positions and the holdings projection (no permission check; used after a restore too).</summary>
    public static async Task<IReadOnlyList<HoldingDifference>> CompareAsync(ITransactionData data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        var ledger = (await data.GetLedgerPositionsAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.Facets, p => p.Quantity);
        var holdings = (await data.GetAllHoldingsAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(StockFacets.Of).ToDictionary(g => g.Key, g => g.Sum(h => h.Quantity));
        return [.. ledger.Keys.Union(holdings.Keys)
            .Select(f => new HoldingDifference(f, ledger.GetValueOrDefault(f), holdings.GetValueOrDefault(f)))
            .Where(d => d.LedgerQuantity != d.HoldingQuantity)];
    }
}

/// <summary>
/// Accounting periods (T31, PD-14): create, close (security event) and request re-opening, which is
/// an approvable action (<c>TRX.PERIOD_REOPEN</c>) applied when approved.
/// </summary>
public sealed class AccountingPeriodService(
    ITransactionData data,
    IAccessControl access,
    ApprovalService approvals,
    ISecurityEventLog securityEvents,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public const string SubjectType = "trx_accounting_period";

    public async Task<Guid> CreateAsync(Guid unitId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.PeriodManage, unitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(endDate >= startDate, "trx.period.dates", "The period cannot end before it starts.");
        var period = new AccountingPeriod { UnitId = unitId, StartDate = startDate, EndDate = endDate };
        data.Add(period);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return period.Id;
    }

    /// <summary>
    /// Creates the period that follows the unit's latest one, with the length of <c>PERIOD_LENGTH</c>
    /// (PD-14). Periods are never created automatically, and never ahead of the current date.
    /// </summary>
    public async Task<Guid> CreateNextAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.PeriodManage, unitId, cancellationToken).ConfigureAwait(false);
        var latest = (await data.GetPeriodsAsync(unitId, cancellationToken).ConfigureAwait(false)).MaxBy(p => p.EndDate)
            ?? throw new BusinessRuleException("trx.period.none", "The unit has no period yet; create the first period with explicit dates.");
        var start = latest.EndDate.AddDays(1);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        Guard.Rule(start <= today, "trx.period.future", "The next period starts in the future; create it when it begins.");
        var length = await administration.GetTextAsync(SettingKeys.PeriodLength, SettingKeys.PeriodLengthSeed, cancellationToken).ConfigureAwait(false);
        var end = length switch
        {
            "DAILY" => start,
            "WEEKLY" => start.AddDays(6),
            _ => start.AddMonths(1).AddDays(-1),
        };
        var period = new AccountingPeriod { UnitId = unitId, StartDate = start, EndDate = end };
        data.Add(period);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return period.Id;
    }

    public async Task CloseAsync(Guid periodId, CancellationToken cancellationToken)
    {
        var period = Guard.Found(await data.FindPeriodAsync(periodId, cancellationToken).ConfigureAwait(false), "Accounting period", periodId);
        await access.DemandAsync(PermissionCatalog.PeriodManage, period.UnitId, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(period.StatusCode == PeriodStatuses.Open, "trx.period.closed", "The period is already closed.");
        period.StatusCode = PeriodStatuses.Closed;
        period.ClosedAt = clock.UtcNow;
        period.ClosedByUserId = user;
        securityEvents.Record(SecurityEventTypes.PeriodClosed, user, null, new { periodId, period.StartDate, period.EndDate });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Requests re-opening a closed period; it re-opens when the request is approved.</summary>
    public Task<Guid> RequestReopenAsync(Guid periodId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var period = Guard.Found(await data.FindPeriodAsync(periodId, ct).ConfigureAwait(false), "Accounting period", periodId);
                await access.DemandAsync(PermissionCatalog.PeriodManage, period.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(period.StatusCode == PeriodStatuses.Closed, "trx.period.open", "The period is not closed.");
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.PeriodReopen, SubjectType, period.Id, $"{period.StartDate:yyyy-MM-dd}..{period.EndDate:yyyy-MM-dd}", period.UnitId, user),
                    ct).ConfigureAwait(false);
                Guard.Rule(request is not null, "trx.period.reopen_rule", "Re-opening a period always needs an approval rule that requires approval.");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return request!.Id;
            },
            cancellationToken);
}

/// <summary>Approved re-opening request → period OPEN and a <c>PERIOD_REOPENED</c> security event.</summary>
public sealed class PeriodReopenApprovalHandler(ITransactionData data, ISecurityEventLog securityEvents) : IApprovalOutcomeHandler
{
    public string SubjectType => AccountingPeriodService.SubjectType;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var period = Guard.Found(await data.FindPeriodAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Accounting period", request.SubjectId);
        period.StatusCode = PeriodStatuses.Open;
        period.ClosedAt = null;
        period.ClosedByUserId = null;
        securityEvents.Record(SecurityEventTypes.PeriodReopened, request.MakerUserId, null, new { periodId = period.Id, requestId = request.Id });
    }

    public Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken) => Task.CompletedTask;
}
