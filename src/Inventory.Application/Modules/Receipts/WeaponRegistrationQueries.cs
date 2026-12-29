using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Receipts;

namespace Inventory.Application.Modules.Receipts;

/// <summary>
/// Reads of the weapon-registration workflow. Who can read a registration: the NCO who submitted it, the JCO who verifies it (<c>rcp.custody</c>) and the
/// officers who generate the unit's reports (<c>rpt.generate</c>), always scoped to the destination store's unit. Officers get read-only access.
/// </summary>
public sealed class WeaponRegistrationQueries(
    IWeaponRegistrationData data, IInventoryData inventory, IOrganizationData organization, IAccessControl access)
{
    /// <summary>Subject type of notifications and work tasks that point at a registration.</summary>
    public const string SubjectType = "rcp_weapon_registration";

    /// <summary>
    /// Destinations for the working unit, resolved from the organization tree: the working unit and every active unit below it, limited to the units where
    /// the signed-in user holds registration authority (<c>rcp.enter</c>) or verification authority (<c>rcp.custody</c>). A user at a lower level never gains
    /// the parent's or a sibling's store. Units in that scope that have no active store are reported by name.
    /// </summary>
    public async Task<WeaponStoreChoices> StoresAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var units = (await data.UnitsAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(u => u.Id);
        var inScope = new List<Domain.Modules.Organization.Unit>();
        foreach (var unit in units.Values.Where(u => u.IsActive))
        {
            if (unit.Id == unitId || IsBelow(unit, unitId, units))
            {
                inScope.Add(unit);
            }
        }

        var stores = (await data.ActiveStoresAsync(cancellationToken).ConfigureAwait(false)).ToLookup(s => s.UnitId);
        var levels = new Dictionary<Guid, string>();
        var options = new List<WeaponStoreOption>();
        var without = new List<string>();
        foreach (var unit in inScope.OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (!await HasAsync(PermissionCatalog.ReceiptEnter, unit.Id, cancellationToken).ConfigureAwait(false)
                && !await HasAsync(PermissionCatalog.ReceiptCustody, unit.Id, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            if (!levels.TryGetValue(unit.LevelTypeId, out var level))
            {
                levels[unit.LevelTypeId] = level = (await organization.FindLevelTypeAsync(unit.LevelTypeId, cancellationToken).ConfigureAwait(false))?.Name ?? string.Empty;
            }

            var own = stores[unit.Id].ToList();
            if (own.Count == 0)
            {
                without.Add(unit.Name);
            }

            options.AddRange(own.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(s => new WeaponStoreOption(s.Id, s.StoreCode, s.Name, unit.Id, unit.Name, level, unit.Id == unitId, s.CustodianAppointmentId is not null)));
        }

        // Highest level first (the working unit), then its descendants by name.
        return new WeaponStoreChoices([.. options.OrderByDescending(o => o.IsWorkingUnitStore).ThenBy(o => o.UnitName, StringComparer.CurrentCultureIgnoreCase).ThenBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)], without);
    }

    private static bool IsBelow(Domain.Modules.Organization.Unit unit, Guid ancestorId, IReadOnlyDictionary<Guid, Domain.Modules.Organization.Unit> units)
    {
        var guard = 0;
        for (var parent = unit.ParentUnitId; parent is { } id && guard++ < 64; parent = units.TryGetValue(id, out var up) ? up.ParentUnitId : null)
        {
            if (id == ancestorId)
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<WeaponRegistrationRow>> ListAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var visible = new List<WeaponRegistration>();
        var stores = new Dictionary<Guid, Domain.Modules.Organization.Store?>();
        foreach (var registration in await data.ListAsync(unitId, cancellationToken).ConfigureAwait(false))
        {
            if (!stores.TryGetValue(registration.StoreId, out var store))
            {
                stores[registration.StoreId] = store = await organization.FindStoreAsync(registration.StoreId, cancellationToken).ConfigureAwait(false);
            }

            if (store is not null && await CanViewAsync(registration, store.UnitId, user, cancellationToken).ConfigureAwait(false))
            {
                visible.Add(registration);
            }
        }

        var summary = (await data.LineSummaryAsync(visible.Select(r => r.Id).ToList(), cancellationToken).ConfigureAwait(false)).ToLookup(s => s.RegistrationId);
        var rows = new List<WeaponRegistrationRow>();
        foreach (var r in visible)
        {
            var models = new List<string>();
            foreach (var (_, itemTypeId, count) in summary[r.Id])
            {
                var type = await inventory.FindItemTypeAsync(itemTypeId, cancellationToken).ConfigureAwait(false);
                models.Add($"{type?.Nomenclature ?? "?"} × {count}");
            }

            rows.Add(new WeaponRegistrationRow(r.Id, r.RegistrationNumber, r.StatusCode, r.StoreId, stores[r.StoreId]?.Name ?? string.Empty, string.Join(", ", models),
                summary[r.Id].Sum(s => s.Count), r.SubmittedByName, r.SubmittedAt, NextResponsible(r.StatusCode)));
        }

        return rows;
    }

    public async Task<WeaponRegistrationDetail> GetAsync(Guid registrationId, CancellationToken cancellationToken)
    {
        var r = Guard.Found(await data.FindAsync(registrationId, cancellationToken).ConfigureAwait(false), "Weapon registration", registrationId);
        var store = Guard.Found(await organization.FindStoreAsync(r.StoreId, cancellationToken).ConfigureAwait(false), "Store", r.StoreId);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(await CanViewAsync(r, store.UnitId, user, cancellationToken).ConfigureAwait(false), "rcp.registration.no_access", "You do not have access to this registration.");

        var lines = new List<WeaponRegistrationLineView>();
        foreach (var line in (await data.LinesAsync(r.Id, cancellationToken).ConfigureAwait(false)).OrderBy(l => l.LineNo))
        {
            var type = Guard.Found(await inventory.FindItemTypeAsync(line.ItemTypeId, cancellationToken).ConfigureAwait(false), "Item type", line.ItemTypeId);
            var category = await inventory.FindCategoryAsync(type.CategoryId, cancellationToken).ConfigureAwait(false);
            var item = line.SerializedItemId is { } id ? await inventory.FindSerializedItemAsync(id, cancellationToken).ConfigureAwait(false) : null;
            lines.Add(new WeaponRegistrationLineView(line.LineNo, type.Id, type.ItemCode, type.Nomenclature, category?.Name ?? string.Empty, line.SerialNumber, line.ConditionCode,
                line.SerializedItemId, item?.AssetId, item?.AssetId is { } a && AssetIdentityService.IsValidAssetId(a)));
        }

        var events = (await data.EventsAsync(r.Id, cancellationToken).ConfigureAwait(false)).OrderBy(e => e.OccurredAt)
            .Select(e => new WeaponRegistrationEventView(e.OccurredAt, e.ActorName, e.EventCode, e.Remarks)).ToList();
        var unit = await organization.FindUnitAsync(r.UnitId, cancellationToken).ConfigureAwait(false);
        var owner = await organization.FindUnitAsync(r.OwnerUnitId, cancellationToken).ConfigureAwait(false);

        return new WeaponRegistrationDetail(
            r.Id, r.RegistrationNumber, r.UnitId, unit?.Name ?? string.Empty, store.Id, store.Name, store.StoreCode, r.OwnerUnitId, owner?.Name ?? string.Empty,
            r.AuthorityReference, r.VoucherReference, r.Remarks, r.StatusCode, r.Revision, r.SubmittedByUserId, r.SubmittedByName, r.SubmittedByRole, r.SubmittedAt,
            await NameAsync(r.DecisionByUserId, cancellationToken).ConfigureAwait(false), r.DecisionAt, r.DecisionRemarks,
            await NameAsync(r.DocumentGeneratedByUserId, cancellationToken).ConfigureAwait(false), r.DocumentGeneratedAt,
            await NameAsync(r.SignedConfirmedByUserId, cancellationToken).ConfigureAwait(false), r.SignedConfirmedAt, r.SignedNote,
            r.PostedAt, r.PostedDocumentId, r.PostedDocumentId is { } d ? await data.DocumentNumberAsync(d, cancellationToken).ConfigureAwait(false) : null,
            lines, events, await ActionsAsync(r, store.UnitId, user, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Open registrations that wait for the signed-in user, for My tasks.</summary>
    public async Task<IReadOnlyList<WorkTask>> WorkTasksAsync(CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var tasks = new List<WorkTask>();
        foreach (var r in await data.OpenAsync(cancellationToken).ConfigureAwait(false))
        {
            var store = await organization.FindStoreAsync(r.StoreId, cancellationToken).ConfigureAwait(false);
            if (store is null)
            {
                continue;
            }

            var verifier = r.SubmittedByUserId != user && await HasAsync(PermissionCatalog.ReceiptCustody, store.UnitId, cancellationToken).ConfigureAwait(false);
            string? action = r.StatusCode switch
            {
                WeaponRegistrationStatuses.PendingVerification when verifier => "VERIFY",
                WeaponRegistrationStatuses.Approved when verifier => "SIGN_AND_POST",
                WeaponRegistrationStatuses.Returned when r.SubmittedByUserId == user => "CORRECT",
                _ => null,
            };
            if (action is not null)
            {
                tasks.Add(new WorkTask("WEAPON_REGISTRATION", SubjectType, r.Id, r.RegistrationNumber, action, null, PortalCodes.KoteOperations, null, r.UnitId, true, r.UpdatedAt));
            }
        }

        return tasks;
    }

    internal static string? NextResponsible(string status) => status switch
    {
        WeaponRegistrationStatuses.PendingVerification or WeaponRegistrationStatuses.Approved => "KOTE_JCO",
        WeaponRegistrationStatuses.Returned => "KOTE_NCO",
        _ => null,
    };

    private async Task<string?> NameAsync(Guid? userId, CancellationToken ct) => userId is { } id ? await data.UserDisplayNameAsync(id, ct).ConfigureAwait(false) : null;

    private async Task<bool> CanViewAsync(WeaponRegistration r, Guid storeUnitId, Guid user, CancellationToken ct) =>
        r.SubmittedByUserId == user
        || await HasAsync(PermissionCatalog.ReceiptCustody, storeUnitId, ct).ConfigureAwait(false)
        || await HasAsync(PermissionCatalog.ReportGenerate, storeUnitId, ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<string>> ActionsAsync(WeaponRegistration r, Guid storeUnitId, Guid user, CancellationToken ct)
    {
        var actions = new List<string>();
        var own = r.SubmittedByUserId == user;
        var verifier = !own && await HasAsync(PermissionCatalog.ReceiptCustody, storeUnitId, ct).ConfigureAwait(false);
        if (own && r.StatusCode == WeaponRegistrationStatuses.Returned && await HasAsync(PermissionCatalog.ReceiptEnter, r.UnitId, ct).ConfigureAwait(false))
        {
            actions.Add(WeaponRegistrationActions.Edit);
        }

        if (verifier && r.StatusCode == WeaponRegistrationStatuses.PendingVerification)
        {
            actions.AddRange([WeaponRegistrationActions.Approve, WeaponRegistrationActions.Reject, WeaponRegistrationActions.Return]);
        }

        if (r.StatusCode == WeaponRegistrationStatuses.Approved && verifier)
        {
            actions.Add(WeaponRegistrationActions.Print);
            if (r.DocumentGeneratedAt is not null)
            {
                actions.Add(WeaponRegistrationActions.ConfirmSigned);
            }
        }

        if (r.StatusCode == WeaponRegistrationStatuses.Posted)
        {
            actions.Add(WeaponRegistrationActions.Print);
        }

        return actions;
    }

    private async Task<bool> HasAsync(string permission, Guid unitId, CancellationToken ct)
    {
        try
        {
            await access.DemandAsync(permission, unitId, ct).ConfigureAwait(false);
            return true;
        }
        catch (AccessDeniedException)
        {
            return false;
        }
    }
}
