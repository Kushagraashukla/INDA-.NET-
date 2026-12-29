using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// Reads for the HAV portal, the issue desk, the Ammunition Custodian portal and the leave roster. Each read checks the caller's
/// permission for the unit on the backend: a role sees only the records of the units where it holds one of the relevant permissions,
/// and the actions offered to it are those its own permissions and the stage allow (the same checks the steps repeat when called).
/// </summary>
public sealed class PermanentIssueQueries(
    IPermanentIssueData data,
    IssueHandoverService handovers,
    ApprovalService approvals,
    IAccessControl access,
    IAdministrationReader administration,
    IClock clock,
    IUnitOfWork unitOfWork)
{
    private static readonly string[] Readers =
    [
        PermissionCatalog.DemandRaise, PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView, PermissionCatalog.DemandReserve,
        PermissionCatalog.HandoverPrepare, PermissionCatalog.HandoverVerify, PermissionCatalog.HandoverAcknowledge, PermissionCatalog.HandoverWitness,
        PermissionCatalog.HandoverAccount, PermissionCatalog.MaintenanceCertify, PermissionCatalog.DemandUrgent,
    ];

    public async Task<IReadOnlyList<PermanentIssueListItem>> ListAsync(Guid unitId, string? stageCode, int skip, int take, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, Readers, cancellationToken).ConfigureAwait(false);
        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var units = await UnitTreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.ListAsync(units, stageCode, null, null, Math.Max(0, skip), Math.Clamp(take, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PermanentIssueDetail> DetailAsync(Guid demandId, CancellationToken cancellationToken)
    {
        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var detail = Guard.Found(await data.DetailAsync(demandId, cancellationToken).ConfigureAwait(false), "Permanent issue", demandId);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        if (detail.Item.MakerUserId != user)
        {
            await RequireAnyAsync(detail.Item.UnitId, Readers, cancellationToken).ConfigureAwait(false);
        }

        var actions = await ActionsAsync(detail.Item, detail.Reservation is { StateCode: ReservationStates.Active }, detail.Order, detail.Handover?.StatusCode, user, cancellationToken).ConfigureAwait(false);
        return detail with { NextActions = actions };
    }

    public async Task<IReadOnlyList<ReservableSerial>> ReservableSerialsAsync(Guid demandId, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.DetailAsync(demandId, cancellationToken).ConfigureAwait(false), "Permanent issue", demandId);
        await access.DemandAsync(PermissionCatalog.DemandReserve, detail.Item.UnitId, cancellationToken).ConfigureAwait(false);
        return await data.GetReservableSerialsAsync(detail.Item.ItemTypeId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SoldierListItem>> SoldiersAsync(Guid unitId, string? search, int take, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.DemandRaise, unitId, cancellationToken).ConfigureAwait(false);
        return await data.GetSoldiersAsync(await UnitTreeAsync(unitId, cancellationToken).ConfigureAwait(false), search, Math.Clamp(take, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The quick view of one soldier for the people who pick soldiers (demand or duty-indent raisers) in the soldier's unit; it shows only
    /// identity, unit and items on charge, never remarks, history or contact data.
    /// </summary>
    public async Task<SoldierSummary> SoldierSummaryAsync(Guid personId, CancellationToken cancellationToken)
    {
        var summary = Guard.Found(await data.GetSoldierSummaryAsync(personId, cancellationToken).ConfigureAwait(false), "Soldier", personId);
        await RequireAnyAsync(summary.UnitId, [PermissionCatalog.DemandRaise, PermissionCatalog.DutyRaise], cancellationToken).ConfigureAwait(false);
        return summary;
    }

    public async Task<IReadOnlyList<DelegationListItem>> DelegationsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, [PermissionCatalog.RosterManage, PermissionCatalog.ApprovalDecide], cancellationToken).ConfigureAwait(false);
        return await data.GetDelegationsAsync(await UnitTreeAsync(unitId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The Havildar's dashboard: the units under their grant, counts by situation and the latest demands (their own and their unit's).</summary>
    /// <summary>Approvers the Adjutant can name on the roster (absent approver or delegate) for a unit; needs the roster permission.</summary>
    public async Task<IReadOnlyList<ApproverCandidate>> RosterCandidatesAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.RosterManage, unitId, cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        return await data.GetApproverCandidatesAsync(unitId, today, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HavDashboard> HavDashboardAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.DemandRaise, unitId, cancellationToken).ConfigureAwait(false);
        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var tree = await UnitTreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        var found = await data.FindUnitSummaryAsync(unitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(found is not null, "unit.notFound", "The unit does not exist.");
        var summary = found!.Value;
        var soldiers = await data.GetSoldiersAsync(tree, null, 1000, cancellationToken).ConfigureAwait(false);
        var all = await data.ListAsync(tree, null, null, null, 0, 500, cancellationToken).ConfigureAwait(false);
        var open = all.Where(i => i.StageCode is not (PermanentIssueStages.Closed or PermanentIssueStages.Cancelled or PermanentIssueStages.Expired or PermanentIssueStages.Draft)).ToList();
        return new HavDashboard(
            [new HavUnit(summary.UnitId, summary.UnitCode, summary.UnitName, soldiers.Count)],
            open.Count(i => i.StageCode is not (PermanentIssueStages.Returned or PermanentIssueStages.Accounted)),
            all.Count(i => i.StageCode == PermanentIssueStages.Returned),
            all.Count(i => i.StageCode == PermanentIssueStages.Acknowledged),
            all.Count(i => i.StageCode == PermanentIssueStages.Accounted || i.StageCode == PermanentIssueStages.Issued),
            open.Count(i => i.IsUrgent),
            [.. all.Take(25)]);
    }

    /// <summary>What waits for the signed-in user in this unit: the items whose next stage is theirs, and the requests nobody can decide.</summary>
    public async Task<IssueDesk> DeskAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, Readers, cancellationToken).ConfigureAwait(false);
        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var open = await data.GetOpenAsync(await UnitTreeAsync(unitId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return new IssueDesk(await DeskItemsAsync(open, user, cancellationToken).ConfigureAwait(false), [.. open.Where(i => i.NoDelegateFlag)]);
    }

    /// <summary>
    /// The steps of the permanent-issue handover that wait for the signed-in user in any of the given units (Home "pending work"): reserve a serial,
    /// prepare the voucher, confirm serviceability, verify, acknowledge, witness and account. Approval decisions and the maker's own corrections are
    /// left out because the approval list and the demand list already carry them. Nothing is checked against a unit the user has no grant on.
    /// </summary>
    public async Task<IReadOnlyList<IssueDeskItem>> PendingForUserAsync(IReadOnlyCollection<Guid> scopeUnitIds, CancellationToken cancellationToken)
    {
        var tree = new List<Guid>();
        var seen = new HashSet<Guid>();
        foreach (var scope in scopeUnitIds)
        {
            foreach (var id in await UnitTreeAsync(scope, cancellationToken).ConfigureAwait(false))
            {
                if (seen.Add(id))
                {
                    tree.Add(id);
                }
            }
        }

        if (tree.Count == 0)
        {
            return [];
        }

        await SweepAsync(cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var open = await data.GetOpenAsync(tree, cancellationToken).ConfigureAwait(false);
        return [.. (await DeskItemsAsync(open, user, cancellationToken).ConfigureAwait(false))
            .Where(i => i.ActionCode is not (IssueActions.Decide or IssueActions.Mark or IssueActions.Correct))];
    }

    private async Task<List<IssueDeskItem>> DeskItemsAsync(IReadOnlyList<PermanentIssueListItem> open, Guid user, CancellationToken cancellationToken)
    {
        var mine = new List<IssueDeskItem>();
        foreach (var item in open)
        {
            var reservation = await data.FindActiveReservationAsync(item.DemandId, cancellationToken).ConfigureAwait(false);
            var order = await data.FindOpenOrderAsync(item.DemandId, cancellationToken).ConfigureAwait(false);
            var orderView = order is null ? null : new IssueOrderView(order.Id, order.OrderNumber, order.StatusCode, order.PreparedAt, null, order.ApprovedAt, order.ValidUntil, order.ValidUntil is not null);
            foreach (var action in await ActionsAsync(item, reservation is not null, orderView, item.HandoverStatusCode, user, cancellationToken).ConfigureAwait(false))
            {
                mine.Add(new IssueDeskItem(item, action));
            }
        }

        return mine;
    }

    /// <summary>Ammunition Custodian portal: stock, receipts and issues, pending work and report links, for the units where the account may keep the ammunition account.</summary>
    public async Task<AmmunitionPortal> AmmunitionPortalAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.AmmunitionAccount, unitId, cancellationToken).ConfigureAwait(false);
        var tree = await UnitTreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        var found = await data.FindUnitSummaryAsync(unitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(found is not null, "unit.notFound", "The unit does not exist.");
        var summary = found!.Value;
        return new AmmunitionPortal(
            summary.UnitId, summary.UnitName,
            await data.GetAmmunitionStockAsync(tree, cancellationToken).ConfigureAwait(false),
            await data.GetAmmunitionDocumentsAsync(tree, 50, cancellationToken).ConfigureAwait(false),
            await data.GetAmmunitionPendingAsync(tree, cancellationToken).ConfigureAwait(false),
            ["AMMUNITION_ACCOUNT", "TRAINING_REGISTER"]);
    }

    /// <summary>The actions the user may take on the item now: the stage's owner role and the user's own permissions on the unit.</summary>
    private async Task<IReadOnlyList<string>> ActionsAsync(PermanentIssueListItem item, bool reserved, IssueOrderView? order, string? handoverStatus, Guid user, CancellationToken cancellationToken)
    {
        var actions = new List<string>();
        async Task AddIf(string permission, string action)
        {
            if (await CanAsync(permission, item.UnitId, cancellationToken).ConfigureAwait(false))
            {
                actions.Add(action);
            }
        }

        var orderActive = order is { StatusCode: IssueOrderStatuses.Active };
        switch (item.StageCode)
        {
            case PermanentIssueStages.Draft or PermanentIssueStages.Returned when item.MakerUserId == user:
                actions.Add(IssueActions.Correct);
                break;
            case PermanentIssueStages.CompanyApproved when item.WaitingForRoleCode == PermanentIssueService.KoteJcoRole && !reserved:
                await AddIf(PermissionCatalog.DemandReserve, IssueActions.Reserve).ConfigureAwait(false);
                break;
            case PermanentIssueStages.CoApproved when orderActive && !reserved && handoverStatus is null or HandoverStatuses.Cancelled:
                await AddIf(PermissionCatalog.DemandReserve, IssueActions.Reserve).ConfigureAwait(false);
                break;
            case PermanentIssueStages.CoApproved when orderActive && reserved && handoverStatus is null or HandoverStatuses.Cancelled:
                await AddIf(PermissionCatalog.HandoverPrepare, IssueActions.PrepareVoucher).ConfigureAwait(false);
                break;
            case PermanentIssueStages.VoucherDraft:
                await AddIf(PermissionCatalog.MaintenanceCertify, IssueActions.ConfirmServiceability).ConfigureAwait(false);
                break;
            case PermanentIssueStages.ArmourerConfirmed:
                await AddIf(PermissionCatalog.HandoverVerify, IssueActions.Verify).ConfigureAwait(false);
                break;
            case PermanentIssueStages.Verified:
                await AddIf(PermissionCatalog.HandoverAcknowledge, IssueActions.Acknowledge).ConfigureAwait(false);
                break;
            case PermanentIssueStages.Acknowledged:
                await AddIf(PermissionCatalog.HandoverWitness, IssueActions.Witness).ConfigureAwait(false);
                break;
            case PermanentIssueStages.Issued:
                await AddIf(PermissionCatalog.HandoverAccount, IssueActions.Account).ConfigureAwait(false);
                break;
            default:
                break;
        }

        if (item.DemandStatusCode == DemandStatuses.Submitted && item.WaitingForRoleCode is not null)
        {
            if (await CanDecideAsync(item, user, cancellationToken).ConfigureAwait(false))
            {
                actions.Add(IssueActions.Decide);
                if (item.WaitingForRoleCode == PermanentIssueService.SubedarMajorRole && !item.IsUrgent)
                {
                    await AddIf(PermissionCatalog.DemandUrgent, IssueActions.Mark).ConfigureAwait(false);
                }
            }
        }

        return actions;
    }

    private async Task<bool> CanDecideAsync(PermanentIssueListItem item, Guid user, CancellationToken cancellationToken) =>
        await data.FindRequestIdAsync(item.DemandId, cancellationToken).ConfigureAwait(false) is { } requestId
        && (await approvals.GetEligibleApproversAsync(requestId, cancellationToken).ConfigureAwait(false)).Contains(user);

    private async Task<bool> CanAsync(string permission, Guid unitId, CancellationToken cancellationToken)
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

    private async Task RequireAnyAsync(Guid unitId, IReadOnlyList<string> permissions, CancellationToken cancellationToken)
    {
        foreach (var permission in permissions)
        {
            if (await CanAsync(permission, unitId, cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }

        throw new AccessDeniedException(permissions[0]);
    }

    private async Task<IReadOnlyList<Guid>> UnitTreeAsync(Guid unitId, CancellationToken cancellationToken) =>
        [unitId, .. await data.GetDescendantUnitIdsAsync(unitId, cancellationToken).ConfigureAwait(false)];

    /// <summary>Expired orders are closed whenever the demands are looked at (run as the System actor, in its own transaction).</summary>
    private Task SweepAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await handovers.ExpireDueAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
}
