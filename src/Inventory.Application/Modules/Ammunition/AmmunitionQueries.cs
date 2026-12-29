using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Ammunition;

namespace Inventory.Application.Modules.Ammunition;

/// <summary>
/// Authorised reads of Ammunition Accounts. Every list is limited to the units the caller holds an ammunition permission for (or, for a training authority's
/// own requirements and a named receiving authority, to the records that concern them), and carries the caller's own next step in the shared stage vocabulary.
/// </summary>
public sealed class AmmunitionQueries(
    IAmmunitionData data,
    IOrganizationData organization,
    IAdministrationReader administration,
    IAccessControl access,
    IClock clock)
{
    private static readonly string[] AnyPermission =
    [
        PermissionCatalog.AmmunitionView, PermissionCatalog.AmmunitionRequire, PermissionCatalog.AmmunitionApprove, PermissionCatalog.AmmunitionAccount,
        PermissionCatalog.AmmunitionReceive, PermissionCatalog.AmmunitionReconcile, PermissionCatalog.AmmunitionVerify,
    ];

    public async Task<IReadOnlyList<AmmTypeItem>> TypesAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.TypesAsync(await AmmunitionTypeRules.CategoryCodesAsync(administration, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>People who can acknowledge ammunition for the unit (the training authority names one of them on a requirement).</summary>
    public async Task<IReadOnlyList<AmmPerson>> ReceivingAuthoritiesAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.AmmunitionRequire, PermissionCatalog.AmmunitionView).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var ancestors = await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        return [.. (await data.PeopleHoldingAsync(PermissionCatalog.AmmunitionReceive, unitId, ancestors, today, cancellationToken).ConfigureAwait(false)).Where(p => p.UserId != user)];
    }

    public async Task<IReadOnlyList<AmmRequirementItem>> RequirementsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var scope = await data.UnitAndDescendantIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        var rows = await data.RequirementsAsync(scope, cancellationToken).ConfigureAwait(false);
        var seeing = new List<AmmRequirementItem>();
        var checker = new Checker(access, cancellationToken);
        foreach (var row in rows)
        {
            if (row.SubmittedByUserId == user || row.ReceivingAuthorityUserId == user || await checker.HoldsAnyAsync(AnyPermission, row.UnitId).ConfigureAwait(false))
            {
                seeing.Add(await WithStepAsync(row, user, checker).ConfigureAwait(false));
            }
        }

        return seeing;
    }

    public async Task<AmmRequirementDetail> RequirementAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var detail = Guard.Found(await data.RequirementDetailAsync(id, cancellationToken).ConfigureAwait(false), "Ammunition requirement", id);
        var checker = new Checker(access, cancellationToken);
        if (detail.Item.SubmittedByUserId != user && detail.Item.ReceivingAuthorityUserId != user && !await checker.HoldsAnyAsync(AnyPermission, detail.Item.UnitId).ConfigureAwait(false))
        {
            throw new AccessDeniedException(PermissionCatalog.AmmunitionView);
        }

        return detail with { Item = await WithStepAsync(detail.Item, user, checker).ConfigureAwait(false) };
    }

    public async Task<IReadOnlyList<AmmAccountItem>> AccountsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.AmmunitionView, PermissionCatalog.AmmunitionAccount, PermissionCatalog.AmmunitionReconcile, PermissionCatalog.AmmunitionVerify).ConfigureAwait(false);
        var scope = await data.UnitAndDescendantIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.AccountsAsync(scope, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AmmAccountDetail> AccountAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.AccountDetailAsync(id, cancellationToken).ConfigureAwait(false), "Ammunition account", id);
        await DemandAnyAsync(detail.Account.UnitId, cancellationToken, PermissionCatalog.AmmunitionView, PermissionCatalog.AmmunitionAccount, PermissionCatalog.AmmunitionReconcile, PermissionCatalog.AmmunitionVerify).ConfigureAwait(false);
        return detail;
    }

    public async Task<IReadOnlyList<AmmReconciliationItem>> ReconciliationsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.AmmunitionView, PermissionCatalog.AmmunitionAccount, PermissionCatalog.AmmunitionReconcile, PermissionCatalog.AmmunitionVerify).ConfigureAwait(false);
        var scope = await data.UnitAndDescendantIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        var checker = new Checker(access, cancellationToken);
        var result = new List<AmmReconciliationItem>();
        foreach (var item in await data.ReconciliationsAsync(scope, cancellationToken).ConfigureAwait(false))
        {
            result.Add(await WithStepAsync(item, user, checker).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<AmmReconciliationDetail> ReconciliationAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var detail = Guard.Found(await data.ReconciliationDetailAsync(id, cancellationToken).ConfigureAwait(false), "Reconciliation", id);
        await DemandAnyAsync(detail.Item.UnitId, cancellationToken, PermissionCatalog.AmmunitionView, PermissionCatalog.AmmunitionAccount, PermissionCatalog.AmmunitionReconcile, PermissionCatalog.AmmunitionVerify).ConfigureAwait(false);
        return detail with { Item = await WithStepAsync(detail.Item, user, new Checker(access, cancellationToken)).ConfigureAwait(false) };
    }

    public async Task<AmmOverview> OverviewAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        await DemandAnyAsync(unitId, cancellationToken, AnyPermission).ConfigureAwait(false);
        var scope = await data.UnitAndDescendantIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        var overview = await data.OverviewAsync(scope, user, cancellationToken).ConfigureAwait(false);
        return overview with { WaitingForMe = (await TasksAsync(cancellationToken).ConfigureAwait(false)).Count };
    }

    /// <summary>Work waiting for the signed-in user, derived from persisted state and the same permission rules the actions enforce.</summary>
    public async Task<IReadOnlyList<AmmTask>> TasksAsync(CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var checker = new Checker(access, cancellationToken);
        var tasks = new List<AmmTask>();
        foreach (var row in await data.RequirementsAsync(null, cancellationToken).ConfigureAwait(false))
        {
            var item = await WithStepAsync(row, user, checker).ConfigureAwait(false);
            if (item.CanActNow)
            {
                tasks.Add(new AmmTask("amm_requirement", item.Id, item.Number, item.MyNext!, item.UnitId, true, item.SubmittedAt, $"{item.ItemName} × {item.Quantity}", item.StatusCode,
                    item.StatusCode == AmmunitionRequirementStatuses.Returned ? item.DecisionRemarks : item.Purpose));
            }
        }

        foreach (var row in await data.ReconciliationsAsync(null, cancellationToken).ConfigureAwait(false))
        {
            var item = await WithStepAsync(row, user, checker).ConfigureAwait(false);
            if (item.CanActNow)
            {
                tasks.Add(new AmmTask("amm_reconciliation", item.Id, item.Number, item.MyNext!, item.UnitId, true, item.DeclaredAt, $"{item.ItemName}: {item.AccountNumber}", item.StatusCode,
                    $"Declared {item.DeclaredBalance} round(s) by {item.CustodianName}"));
            }
        }

        return tasks;
    }

    public async Task<string> DocumentAsync(string kind, Guid id, CancellationToken cancellationToken)
    {
        var template = await TemplateAsync(cancellationToken).ConfigureAwait(false);
        if (kind == AmmunitionDocuments.Balance)
        {
            var account = await AccountAsync(id, cancellationToken).ConfigureAwait(false);
            var details = new List<AmmReconciliationDetail>();
            foreach (var recon in account.Reconciliations)
            {
                var detail = await data.ReconciliationDetailAsync(recon.Id, cancellationToken).ConfigureAwait(false);
                if (detail is not null)
                {
                    details.Add(detail);
                }
            }

            return AmmunitionDocuments.RenderBalance(new AmmunitionBalanceData(account, details, account.Account.OutstandingWithActivity), template, clock.UtcNow);
        }

        Guard.Rule(kind is AmmunitionDocuments.Voucher or AmmunitionDocuments.Expenditure, "amm.document.kind", "Choose the issue voucher, the expenditure support sheet or the balance statement.");
        var requirement = await RequirementAsync(id, cancellationToken).ConfigureAwait(false);
        var issue = requirement.Entries.FirstOrDefault(e => e.KindCode == AmmunitionEntryKinds.Issue);
        Guard.Rule(issue is not null, "amm.document.not_issued", "The document can be printed once the rounds have been issued.");
        var voucher = new AmmunitionVoucherData(requirement, issue!, requirement.Entries.FirstOrDefault(e => e.KindCode == AmmunitionEntryKinds.Expenditure),
            requirement.Entries.FirstOrDefault(e => e.KindCode == AmmunitionEntryKinds.Return), requirement.Item.UnitName);
        if (kind == AmmunitionDocuments.Expenditure)
        {
            Guard.Rule(requirement.Item.StatusCode is AmmunitionRequirementStatuses.Accounted or AmmunitionRequirementStatuses.Reconciled, "amm.document.not_accounted", "The expenditure support sheet can be printed once the expenditure and return are recorded.");
            return AmmunitionDocuments.RenderExpenditure(voucher, template);
        }

        return AmmunitionDocuments.RenderVoucher(voucher, template);
    }

    private async Task<AmmunitionDocumentTemplate> TemplateAsync(CancellationToken ct)
    {
        async Task<string> Get(string key, string fallback) => (await administration.GetSettingValueAsync(key, ct).ConfigureAwait(false)) is { Length: > 0 } v ? v : fallback;
        var d = AmmunitionDocumentTemplate.Default;
        return new AmmunitionDocumentTemplate(
            await Get(AmmunitionDocumentTemplate.VoucherKey, d.VoucherTitle), await Get(AmmunitionDocumentTemplate.ExpenditureKey, d.ExpenditureTitle),
            await Get(AmmunitionDocumentTemplate.BalanceKey, d.BalanceTitle), await Get(AmmunitionDocumentTemplate.NoteKey, d.FormatNote));
    }

    // ---- the signed-in user's role on a record ----
    private static async Task<AmmRequirementItem> WithStepAsync(AmmRequirementItem item, Guid user, Checker checker)
    {
        var roles = new List<string>();
        if (item.SubmittedByUserId == user)
        {
            roles.Add(AmmunitionStage.Submitter);
        }

        if (await checker.HoldsAsync(PermissionCatalog.AmmunitionApprove, item.UnitId).ConfigureAwait(false) && item.SubmittedByUserId != user)
        {
            roles.Add(AmmunitionStage.Commander);
        }

        if (await checker.HoldsAsync(PermissionCatalog.AmmunitionAccount, item.UnitId).ConfigureAwait(false))
        {
            roles.Add(AmmunitionStage.Custodian);
        }

        if (item.ReceivingAuthorityUserId == user && await checker.HoldsAsync(PermissionCatalog.AmmunitionReceive, item.UnitId).ConfigureAwait(false))
        {
            roles.Add(AmmunitionStage.Receiving);
        }

        var reconciling = item.ReconciliationStatus is AmmunitionReconciliationStatuses.Declared or AmmunitionReconciliationStatuses.Matched;
        string? bestRole = null;
        (string Next, bool Act) best = ("WAIT", false);
        foreach (var role in roles)
        {
            var step = AmmunitionStage.ForRequirement(role, item.StatusCode, reconciling);
            if (bestRole is null || (step.Act && !best.Act))
            {
                bestRole = role;
                best = step;
            }
        }

        if (bestRole is null)
        {
            best = AmmunitionStage.ForRequirement(string.Empty, item.StatusCode, reconciling);
        }

        return item with { MyRole = bestRole, MyNext = best.Next, CanActNow = best.Act };
    }

    private static async Task<AmmReconciliationItem> WithStepAsync(AmmReconciliationItem item, Guid user, Checker checker)
    {
        var roles = new List<string>();
        if (await checker.HoldsAsync(PermissionCatalog.AmmunitionReconcile, item.UnitId).ConfigureAwait(false) && item.CustodianUserId != user)
        {
            roles.Add(AmmunitionStage.Quartermaster);
        }

        if (await checker.HoldsAsync(PermissionCatalog.AmmunitionVerify, item.UnitId).ConfigureAwait(false) && item.CustodianUserId != user)
        {
            roles.Add(AmmunitionStage.Checker);
        }

        if (item.CustodianUserId == user)
        {
            roles.Add(AmmunitionStage.Custodian);
        }

        string? bestRole = null;
        (string Next, bool Act) best = ("WAIT", false);
        foreach (var role in roles)
        {
            var step = AmmunitionStage.ForReconciliation(role, item.StatusCode);
            if (bestRole is null || (step.Act && !best.Act))
            {
                bestRole = role;
                best = step;
            }
        }

        if (bestRole is null)
        {
            best = AmmunitionStage.ForReconciliation(string.Empty, item.StatusCode);
        }

        return item with { MyRole = bestRole, MyNext = best.Next, CanActNow = best.Act };
    }

    private async Task DemandAnyAsync(Guid unitId, CancellationToken ct, params string[] permissions)
    {
        AccessDeniedException? last = null;
        foreach (var permission in permissions)
        {
            try
            {
                await access.DemandAsync(permission, unitId, ct).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException ex)
            {
                last = ex;
            }
        }

        throw last ?? new AccessDeniedException(permissions[0]);
    }

    /// <summary>Caches whether the signed-in user holds a permission in a unit.</summary>
    private sealed class Checker(IAccessControl access, CancellationToken ct)
    {
        private readonly Dictionary<(string, Guid), bool> cache = [];

        public async Task<bool> HoldsAsync(string permission, Guid unitId)
        {
            if (!cache.TryGetValue((permission, unitId), out var held))
            {
                try
                {
                    await access.DemandAsync(permission, unitId, ct).ConfigureAwait(false);
                    held = true;
                }
                catch (AccessDeniedException)
                {
                    held = false;
                }

                cache[(permission, unitId)] = held;
            }

            return held;
        }

        public async Task<bool> HoldsAnyAsync(IEnumerable<string> permissions, Guid unitId)
        {
            foreach (var permission in permissions)
            {
                if (await HoldsAsync(permission, unitId).ConfigureAwait(false))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
