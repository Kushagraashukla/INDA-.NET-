using Inventory.Application.Modules.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class WeaponData(InventoryDbContext db) : IWeaponData
{
    public async Task<Guid?> ScopeUnitAsync(Guid serializedItemId, CancellationToken cancellationToken)
    {
        var holding = await db.Holdings.AsNoTracking().Where(h => h.SerializedItemId == serializedItemId && h.Quantity > 0)
            .Select(h => (Guid?)h.OwnerUnitId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (holding is not null)
        {
            return holding;
        }

        return await db.LedgerEntries.AsNoTracking().Where(e => e.SerializedItemId == serializedItemId)
            .OrderByDescending(e => e.EntrySeq).Select(e => (Guid?)e.OwnerUnitId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> HeldWithinScopeOfAsync(Guid serializedItemId, Guid viewingUnitId, CancellationToken cancellationToken)
    {
        var scope = (await HierarchyQueries.UnitAncestorsAsync(db, viewingUnitId, cancellationToken).ConfigureAwait(false)).Append(viewingUnitId).ToList();
        return await (from h in db.Holdings.AsNoTracking()
                      join st in db.Stores.AsNoTracking() on h.StoreId equals st.Id
                      where h.SerializedItemId == serializedItemId && h.Quantity > 0 && scope.Contains(st.UnitId)
                      select h.Id).AnyAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WeaponRecord?> GetAsync(Guid serializedItemId, CancellationToken cancellationToken)
    {
        var identity = await (
            from s in db.SerializedItems.AsNoTracking()
            where s.Id == serializedItemId
            join t in db.ItemTypes on s.ItemTypeId equals t.Id
            join c in db.ItemCategories on t.CategoryId equals c.Id
            select new WeaponIdentity(s.Id, s.AssetId, t.Id, t.ItemCode, t.Nomenclature, c.Name, t.Manufacturer, t.Calibre, t.Description,
                s.SerialNumber, s.ChcNumber, s.ManufacturerSerial, s.ChargeStatusCode, s.ServiceabilityCode, s.Remarks))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (identity is null)
        {
            return null;
        }

        var others = await (
            from i in db.ItemIdentifiers.AsNoTracking()
            where i.SerializedItemId == serializedItemId
            join v in db.LookupValues on i.IdentifierTypeValueId equals v.Id
            orderby v.Name
            select new WeaponIdentifier(v.Name, i.IdentifierValue)).ToListAsync(cancellationToken).ConfigureAwait(false);

        var current = await (
            from h in db.Holdings.AsNoTracking()
            where h.SerializedItemId == serializedItemId && h.Quantity > 0
            join u in db.Units on h.OwnerUnitId equals u.Id
            join st in db.Stores on h.StoreId equals st.Id
            from cu in db.Persons.Where(p => p.Id == h.CustodianPersonId).DefaultIfEmpty()
            from ap in db.Persons.Where(p => p.Id == h.AssignedPersonId).DefaultIfEmpty()
            from at in db.Teams.Where(t => t.Id == h.AssignedTeamId).DefaultIfEmpty()
            select new WeaponPosition(u.Name, st.Name, h.PresenceCode, cu.FullName, ap.FullName, ap.PersonnelNumber, at.Name))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var movements = await (
            from e in db.LedgerEntries.AsNoTracking()
            where e.SerializedItemId == serializedItemId
            join d in db.Documents on e.DocumentId equals d.Id
            join u in db.Units on e.OwnerUnitId equals u.Id
            join st in db.Stores on e.StoreId equals st.Id
            from ap in db.Persons.Where(p => p.Id == e.AssignedPersonId).DefaultIfEmpty()
            from at in db.Teams.Where(t => t.Id == e.AssignedTeamId).DefaultIfEmpty()
            orderby e.EffectiveAt, e.EntrySeq
            select new WeaponMovement(e.EntrySeq, d.Id, d.DocumentNumber, d.DocumentKindCode, e.EffectiveAt, e.PostedAt,
                e.QuantityDelta < 0 ? -1 : 1, u.Name, st.Name, e.PresenceCode, ap.FullName, ap.PersonnelNumber, at.Name))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var cases = await db.MaintenanceCases.AsNoTracking().Where(c => c.SerializedItemId == serializedItemId)
            .Select(c => new WeaponMaintenanceEntry("Case", c.CaseNumber, c.OpenedAt, c.StatusCode, c.OutcomeRemarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var defects = await db.Defects.AsNoTracking().Where(d => d.SerializedItemId == serializedItemId)
            .Select(d => new WeaponMaintenanceEntry("Defect", d.DefectNumber, d.DetectedAt, d.StatusCode, d.Description))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var maintenance = cases.Concat(defects).OrderBy(m => m.At).ToList();

        var inspections = await (
            from ii in db.InspectionItems.AsNoTracking()
            where ii.SerializedItemId == serializedItemId
            join i in db.Inspections on ii.InspectionId equals i.Id
            orderby i.InspectedAt
            select new WeaponInspectionEntry(i.InspectionNumber, i.InspectedAt, ii.ResultCode, i.StatusCode, ii.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new WeaponRecord(identity, others, current, [], movements, maintenance, inspections, null, string.Empty);
    }

    public async Task<IReadOnlyList<WeaponAuditEntry>> AuditAsync(Guid serializedItemId, CancellationToken cancellationToken)
    {
        var id = serializedItemId.ToString();
        return await db.AuditEntries.AsNoTracking()
            .Where(a => a.TableName == "inv_serialized_item" && a.RecordId == id)
            .OrderBy(a => a.EntryId)
            .Select(a => new WeaponAuditEntry(a.EntryId, a.OccurredAt, a.ActorUsername, a.ActionCode, a.Reason))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WeaponRow>> ListAsync(Guid ownerUnitId, string? text, Guid? itemTypeId, CancellationToken cancellationToken)
    {
        var query =
            from h in db.Holdings.AsNoTracking()
            where h.OwnerUnitId == ownerUnitId && h.SerializedItemId != null && h.Quantity > 0
            join s in db.SerializedItems on h.SerializedItemId equals s.Id
            join t in db.ItemTypes on s.ItemTypeId equals t.Id
            join st in db.Stores on h.StoreId equals st.Id
            from ap in db.Persons.Where(p => p.Id == h.AssignedPersonId).DefaultIfEmpty()
            select new { s, t, h, st, ap };
        if (itemTypeId is { } type)
        {
            query = query.Where(r => r.t.Id == type);
        }

        if (text is not null)
        {
            var like = $"%{text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            query = query.Where(r => EF.Functions.Like(r.s.AssetId, like, "\\") || EF.Functions.Like(r.s.SerialNumber, like, "\\")
                || EF.Functions.Like(r.s.ChcNumber, like, "\\") || EF.Functions.Like(r.t.Nomenclature, like, "\\") || EF.Functions.Like(r.ap.FullName, like, "\\"));
        }

        return await query.OrderBy(r => r.t.ItemCode).ThenBy(r => r.s.SerialNumber).Take(WeaponQueries.MaxRows)
            .Select(r => new WeaponRow(r.s.Id, r.s.AssetId, r.t.Id, r.t.ItemCode, r.t.Nomenclature, r.s.SerialNumber, r.s.ChcNumber,
                r.s.ChargeStatusCode, r.s.ServiceabilityCode, r.st.Name, r.h.PresenceCode, r.ap.FullName, r.ap.PersonnelNumber))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
