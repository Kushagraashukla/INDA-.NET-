using Inventory.Desktop.Api;

namespace Inventory.Desktop.Services;

/// <summary>
/// Works out what the account may do in a unit from its own grants (<c>GET /api/session/me</c>),
/// applying the same scope rule as the API (ADR-19): a grant covers its unit, and the units below
/// it when <c>includeSubunits</c> is set; "installation-wide" means such a grant on a top unit.
/// </summary>
public sealed class CapabilityProbe(InventoryApi api)
{
    public Task<SessionProfile> ProfileAsync(CancellationToken ct) => api.MeAsync(ct);

    /// <summary>Capabilities of the profile in <paramref name="unit"/> (installation-wide ones regardless of unit).</summary>
    public static IReadOnlySet<Capability> Resolve(SessionProfile profile, UnitListItem? unit, IReadOnlyList<UnitListItem> units)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var parents = units.ToDictionary(u => u.Id, u => u.ParentUnitId);
        bool On(string code) => unit is not null && Covers(profile, code, unit.Id, parents);
        bool Wide(string code) => profile.Grants.Any(g => g.IncludeSubunits && g.Permissions.Contains(code)
            && parents.TryGetValue(g.ScopeUnitId, out var parent) && parent is null);

        var result = new HashSet<Capability>();
        void Add(Capability c, bool when)
        {
            if (when)
            {
                result.Add(c);
            }
        }

        Add(Capability.StockView, On("inv.stock.view"));
        Add(Capability.RecordStock, On("inv.stock.view") && On("trx.document.create"));
        Add(Capability.ApprovalDecide, On("apr.decide"));
        Add(Capability.PersonnelView, On("per.manage") || On("asg.manage"));
        Add(Capability.PersonnelManage, On("per.manage"));
        Add(Capability.MaintenanceView, Wide("mnt.record") || Wide("mnt.manage"));
        Add(Capability.MaintenanceRecord, On("mnt.record"));
        Add(Capability.DefectReport, On("mnt.defect.report"));
        Add(Capability.ReconciliationView, On("rec.record") || On("inv.stock.view"));
        Add(Capability.ReconciliationRecord, On("rec.record"));
        Add(Capability.PrivateArmsRecord, On("pvt.record"));
        Add(Capability.MaintenanceManage, Wide("mnt.manage"));
        Add(Capability.BoardOrder, On("rec.board.order"));
        Add(Capability.TrainingRecord, On("trn.record"));
        Add(Capability.Reports, On("rpt.generate"));
        Add(Capability.PeriodManage, On("trx.period.manage"));
        Add(Capability.CatalogueManage, Wide("inv.catalogue.manage"));
        Add(Capability.ApprovalRuleManage, Wide("apr.rule.manage"));
        Add(Capability.OrganizationManage, Wide("org.manage"));
        Add(Capability.UserManage, Wide("idn.user.manage"));
        Add(Capability.RoleManage, Wide("idn.role.manage"));
        Add(Capability.SettingsManage, Wide("adm.settings.manage"));
        Add(Capability.AuditView, Wide("aud.view"));
        Add(Capability.BackupRestore, Wide("adm.backup.restore"));
        Add(Capability.DemandRaise, On("dmd.raise"));
        Add(Capability.IssueDesk, On("dmd.reserve") || On("hnd.prepare") || On("hnd.verify") || On("hnd.acknowledge") || On("hnd.account") || On("mnt.certify") || On("dmd.urgent"));
        Add(Capability.HandoverWitness, On("hnd.witness"));
        Add(Capability.RosterManage, On("dmd.roster.manage"));
        Add(Capability.AmmunitionAccount, On("amm.account"));
        Add(Capability.AmmunitionRequire, On("amm.require"));
        Add(Capability.AmmunitionLedger, On("amm.view") || On("amm.account") || On("amm.reconcile") || On("amm.verify"));
        Add(Capability.AmmunitionAny, On("amm.require") || On("amm.approve") || On("amm.receive") || On("amm.view") || On("amm.account") || On("amm.reconcile") || On("amm.verify"));
        Add(Capability.DutyRaise, On("duty.raise") || On("duty.acknowledge"));
        Add(Capability.DutyIssue, On("duty.issue"));
        Add(Capability.DutyVerify, On("duty.verify"));
        Add(Capability.ReturnRaise, On("ret.raise"));
        Add(Capability.ReturnReceive, On("ret.receive"));
        Add(Capability.ReturnVerify, On("ret.verify"));
        Add(Capability.ReturnAcknowledge, On("ret.acknowledge"));
        Add(Capability.ReturnAccount, On("ret.account"));
        Add(Capability.TransferRaise, On("trf.raise"));
        Add(Capability.TransferApprove, On("trf.approve"));
        Add(Capability.TransferPrepare, On("trf.prepare"));
        Add(Capability.TransferVerify, On("trf.verify"));
        Add(Capability.TransferReceive, On("trf.receive"));
        Add(Capability.TransferAccount, On("trf.account"));
        Add(Capability.RepairTakeIn, On("rpr.take_in"));
        Add(Capability.RepairReview, On("rpr.review"));
        Add(Capability.RepairDemand, On("rpr.demand"));
        Add(Capability.RepairApprove, On("rpr.approve"));
        Add(Capability.MaintenanceCertify, On("mnt.certify"));
        Add(Capability.ReceiptRegister, On("rcp.register"));
        Add(Capability.ReceiptCatalogueCreate, On("rcp.catalogue.create"));
        Add(Capability.ReceiptEnter, On("rcp.enter"));
        Add(Capability.ReceiptAccept, On("rcp.accept"));
        Add(Capability.ReceiptCustody, On("rcp.custody"));
        Add(Capability.VerificationCoordinate, On("ver.coordinate"));
        Add(Capability.VerificationInspect, On("ver.inspect"));
        Add(Capability.VerificationReview, On("ver.review"));
        Add(Capability.VerificationSchedule, On("ver.schedule.manage"));
        Add(Capability.VerificationSpecial, On("ver.special"));
        Add(Capability.VerificationView, On("ver.view"));
        Add(Capability.VerificationVerify, On("ver.verify"));
        Add(Capability.VerificationOwnActions, On("ver.action.own"));
        Add(Capability.VerificationAuthority, On("ver.authority.manage"));
        Add(Capability.DutyDirect, On("duty.direct"));
        Add(Capability.DutySheetApprove, On("duty.sheet.approve"));
        Add(Capability.OwnCharge, profile.PersonId is not null);
        return result;
    }

    /// <summary>True when a grant holding <paramref name="code"/> covers <paramref name="unitId"/>.</summary>
    public static bool Covers(SessionProfile profile, string code, Guid unitId, IReadOnlyDictionary<Guid, Guid?> parents)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(parents);
        foreach (var grant in profile.Grants.Where(g => g.Permissions.Contains(code)))
        {
            if (grant.ScopeUnitId == unitId)
            {
                return true;
            }

            if (!grant.IncludeSubunits)
            {
                continue;
            }

            var depth = 0;
            for (var current = parents.GetValueOrDefault(unitId); current is { } id && depth++ < 64; current = parents.GetValueOrDefault(id))
            {
                if (id == grant.ScopeUnitId)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The unit to start in: the last unit if still present, otherwise the highest unit the account has a
    /// grant on, otherwise the top unit.
    /// </summary>
    public static UnitListItem? ChooseInitialUnit(SessionProfile profile, IReadOnlyList<UnitListItem> units, Guid? lastUnitId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // The remembered unit is used only while the account still has a grant that covers it; otherwise sign-in would land
        // on a unit where the user can do nothing (for example the battalion for a company havildar).
        if (lastUnitId is { } last && units.FirstOrDefault(u => u.Id == last && u.IsActive) is { } remembered && IsCovered(profile, units, remembered.Id))
        {
            return remembered;
        }

        var granted = profile.Grants.Select(g => g.ScopeUnitId).ToHashSet();
        var ordered = TopDown(units).Where(u => u.IsActive).ToList();
        return ordered.FirstOrDefault(u => granted.Contains(u.Id)) ?? ordered.FirstOrDefault();
    }

    private static bool IsCovered(SessionProfile profile, IReadOnlyList<UnitListItem> units, Guid unitId)
    {
        var parents = units.ToDictionary(u => u.Id, u => u.ParentUnitId);
        foreach (var grant in profile.Grants)
        {
            Guid? current = unitId;
            while (current is { } id)
            {
                if (id == grant.ScopeUnitId && (id == unitId || grant.IncludeSubunits))
                {
                    return true;
                }

                current = parents.TryGetValue(id, out var parent) ? parent : null;
            }
        }

        return false;
    }

    /// <summary>Units in breadth-first order from the top of the hierarchy.</summary>
    public static IEnumerable<UnitListItem> TopDown(IReadOnlyList<UnitListItem> units)
    {
        var children = units.ToLookup(u => u.ParentUnitId);
        var ids = units.Select(u => u.Id).ToHashSet();
        var queue = new Queue<UnitListItem>(units.Where(u => u.ParentUnitId is null || !ids.Contains(u.ParentUnitId.Value)).OrderBy(u => u.UnitCode, StringComparer.OrdinalIgnoreCase));
        while (queue.TryDequeue(out var unit))
        {
            yield return unit;
            foreach (var child in children[unit.Id].OrderBy(u => u.UnitCode, StringComparer.OrdinalIgnoreCase))
            {
                queue.Enqueue(child);
            }
        }
    }
}
