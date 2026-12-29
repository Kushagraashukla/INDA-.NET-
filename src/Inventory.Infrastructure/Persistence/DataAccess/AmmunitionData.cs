using System.Globalization;
using Inventory.Application.Modules.Ammunition;
using Inventory.Domain.Modules.Ammunition;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Persistence and read models of the Ammunition Accounts module.</summary>
internal sealed class AmmunitionData(InventoryDbContext db) : IAmmunitionData
{
    public void Add(object entity) => db.Add(entity);

    // ---- tracked entities ----
    public Task<AmmunitionAccount?> FindAccountAsync(Guid id, CancellationToken ct) => db.AmmunitionAccounts.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<AmmunitionAccount?> FindAccountByKeyAsync(Guid unitId, Guid itemTypeId, string lotReference, CancellationToken ct) =>
        db.AmmunitionAccounts.FirstOrDefaultAsync(x => x.UnitId == unitId && x.ItemTypeId == itemTypeId && x.LotReference == lotReference, ct);

    public Task<AmmunitionRequirement?> FindRequirementAsync(Guid id, CancellationToken ct) => db.AmmunitionRequirements.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<AmmunitionReconciliation?> FindReconciliationAsync(Guid id, CancellationToken ct) => db.AmmunitionReconciliations.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<AmmunitionEntry?> FindEntryOfRequirementAsync(Guid requirementId, string kindCode, CancellationToken ct) =>
        db.AmmunitionEntries.FirstOrDefaultAsync(x => x.RequirementId == requirementId && x.KindCode == kindCode, ct);

    public async Task<bool> IsAmmunitionTypeAsync(Guid itemTypeId, IReadOnlyCollection<string> categoryCodes, CancellationToken ct)
    {
        var categories = await CategoryIdsAsync(categoryCodes, ct).ConfigureAwait(false);
        return categories.Count > 0
            && await db.ItemTypes.AsNoTracking().AnyAsync(t => t.Id == itemTypeId && t.IsActive && t.IsLotTracked && t.IsConsumable && t.TrackingModeCode != "SERIALIZED" && categories.Contains(t.CategoryId), ct).ConfigureAwait(false);
    }

    /// <summary>Ids of the configured ammunition categories and all their active sub-categories (the tree is small and configured by the unit).</summary>
    private async Task<HashSet<Guid>> CategoryIdsAsync(IReadOnlyCollection<string> categoryCodes, CancellationToken ct)
    {
        var result = new HashSet<Guid>();
        if (categoryCodes.Count == 0)
        {
            return result;
        }

        var all = await db.ItemCategories.AsNoTracking().Where(c => c.IsActive).Select(c => new { c.Id, c.ParentCategoryId, c.CategoryCode }).ToListAsync(ct).ConfigureAwait(false);
        var wanted = categoryCodes.Select(c => c.ToUpperInvariant()).ToHashSet();
        var frontier = all.Where(c => wanted.Contains(c.CategoryCode.ToUpperInvariant())).Select(c => c.Id).ToList();
        while (frontier.Count > 0)
        {
            foreach (var id in frontier)
            {
                result.Add(id);
            }

            frontier = all.Where(c => c.ParentCategoryId is { } p && frontier.Contains(p) && !result.Contains(c.Id)).Select(c => c.Id).ToList();
        }

        return result;
    }

    public async Task<int> BalanceAsync(Guid accountId, CancellationToken ct)
    {
        var sums = await db.AmmunitionEntries.AsNoTracking().Where(e => e.AccountId == accountId).GroupBy(e => e.KindCode)
            .Select(g => new { Kind = g.Key, Total = g.Sum(x => x.Quantity) }).ToListAsync(ct).ConfigureAwait(false);
        return sums.Sum(s => AmmunitionEntryKinds.Effect(s.Kind) * s.Total);
    }

    public async Task<IReadOnlyList<AmmunitionRequirement>> OpenRequirementsOfAccountAsync(Guid accountId, CancellationToken ct) =>
        await db.AmmunitionRequirements.Where(r => r.AccountId == accountId
            && (r.StatusCode == AmmunitionRequirementStatuses.Issued || r.StatusCode == AmmunitionRequirementStatuses.Acknowledged || r.StatusCode == AmmunitionRequirementStatuses.Accounted))
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<int> CountDocumentsAsync(string ownerKind, Guid ownerId, CancellationToken ct) =>
        db.AmmunitionDocumentRefs.CountAsync(d => d.OwnerKind == ownerKind && d.OwnerId == ownerId, ct);

    public async Task<int> SumEntriesAsync(Guid requirementId, string kindCode, CancellationToken ct) =>
        await db.AmmunitionEntries.AsNoTracking().Where(e => e.RequirementId == requirementId && e.KindCode == kindCode).SumAsync(e => (int?)e.Quantity, ct).ConfigureAwait(false) ?? 0;

    public Task<bool> OpenDuplicateRequirementExistsAsync(Guid unitId, Guid itemTypeId, string authorityReference, DateOnly activityDate, int quantity, Guid submittedByUserId, CancellationToken ct) =>
        db.AmmunitionRequirements.AsNoTracking().AnyAsync(r => r.UnitId == unitId && r.ItemTypeId == itemTypeId && r.AuthorityReference == authorityReference && r.ActivityDate == activityDate
            && r.Quantity == quantity && r.SubmittedByUserId == submittedByUserId && r.StatusCode == AmmunitionRequirementStatuses.Submitted, ct);

    public async Task<string> NextNumberAsync(string prefix, int year, CancellationToken ct)
    {
        // PREFIX/YYYY/NNNNN: the highest suffix used (saved or pending) plus one.
        var start = FormattableString.Invariant($"{prefix}/{year}/");
        List<string> numbers = prefix switch
        {
            "AMR" => await db.AmmunitionRequirements.Where(x => x.RequirementNumber.StartsWith(start)).Select(x => x.RequirementNumber).ToListAsync(ct).ConfigureAwait(false),
            "AAC" => await db.AmmunitionAccounts.Where(x => x.AccountNumber.StartsWith(start)).Select(x => x.AccountNumber).ToListAsync(ct).ConfigureAwait(false),
            "ARE" => await db.AmmunitionReconciliations.Where(x => x.ReconciliationNumber.StartsWith(start)).Select(x => x.ReconciliationNumber).ToListAsync(ct).ConfigureAwait(false),
            "ATR" => await db.AmmunitionEntries.Where(x => x.TransferReference != null && x.TransferReference.StartsWith(start)).Select(x => x.TransferReference!).ToListAsync(ct).ConfigureAwait(false),
            _ => await db.AmmunitionEntries.Where(x => x.EntryNumber.StartsWith(start)).Select(x => x.EntryNumber).ToListAsync(ct).ConfigureAwait(false),
        };
        IEnumerable<string> pending = prefix switch
        {
            "AMR" => db.ChangeTracker.Entries<AmmunitionRequirement>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.RequirementNumber),
            "AAC" => db.ChangeTracker.Entries<AmmunitionAccount>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.AccountNumber),
            "ARE" => db.ChangeTracker.Entries<AmmunitionReconciliation>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.ReconciliationNumber),
            "ATR" => db.ChangeTracker.Entries<AmmunitionEntry>().Where(e => e.State == EntityState.Added && e.Entity.TransferReference != null).Select(e => e.Entity.TransferReference!),
            _ => db.ChangeTracker.Entries<AmmunitionEntry>().Where(e => e.State == EntityState.Added).Select(e => e.Entity.EntryNumber),
        };
        numbers.AddRange(pending.Where(n => n.StartsWith(start, StringComparison.Ordinal)));
        var highest = numbers.Select(n => int.TryParse(n.AsSpan(start.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty(0).Max();
        return FormattableString.Invariant($"{start}{highest + 1:D5}");
    }

    public async Task<IReadOnlyList<Guid>> UnitAndDescendantIdsAsync(Guid unitId, CancellationToken ct)
    {
        var parents = await db.Units.AsNoTracking().Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(ct).ConfigureAwait(false);
        var result = new List<Guid> { unitId };
        for (var i = 0; i < result.Count; i++)
        {
            result.AddRange(parents.Where(p => p.ParentUnitId == result[i]).Select(p => p.Id));
        }

        return result;
    }

    public async Task<string?> OpenDiscrepancyOfAccountAsync(Guid accountId, CancellationToken ct) =>
        await (from r in db.AmmunitionReconciliations.AsNoTracking()
               where r.AccountId == accountId && r.DiscrepancyId != null
               join d in db.Discrepancies.AsNoTracking() on r.DiscrepancyId equals d.Id
               where d.StatusCode != DiscrepancyStatuses.Resolved && d.StatusCode != DiscrepancyStatuses.Cancelled
               select d.DiscrepancyNumber).FirstOrDefaultAsync(ct).ConfigureAwait(false);

    // ---- read models ----
    public async Task<IReadOnlyList<AmmTypeItem>> TypesAsync(IReadOnlyCollection<string> categoryCodes, CancellationToken ct)
    {
        var categories = await CategoryIdsAsync(categoryCodes, ct).ConfigureAwait(false);
        if (categories.Count == 0)
        {
            return [];
        }

        return await (from t in db.ItemTypes.AsNoTracking()
                      join c in db.ItemCategories.AsNoTracking() on t.CategoryId equals c.Id
                      where t.IsActive && t.IsLotTracked && t.IsConsumable && t.TrackingModeCode != "SERIALIZED" && categories.Contains(t.CategoryId)
                      orderby c.Name, t.Nomenclature
                      select new AmmTypeItem(t.Id, t.ItemCode, t.Nomenclature, c.Name)).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AmmPerson>> PeopleHoldingAsync(string permissionCode, Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken ct) =>
        await (from u in db.Users.AsNoTracking()
               where u.StatusCode == UserStatuses.Active && !u.IsSystem
                     && db.UserRoles.Any(g => g.UserId == u.Id && g.ValidFrom <= date && (g.ValidTo == null || g.ValidTo >= date)
                                              && (g.ScopeUnitId == unitId || (g.IncludeSubunits && unitAncestors.Contains(g.ScopeUnitId)))
                                              && db.Roles.Any(r => r.Id == g.RoleId && r.IsActive)
                                              && db.RolePermissions.Any(rp => rp.RoleId == g.RoleId && db.Permissions.Any(p => p.Id == rp.PermissionId && p.PermissionCode == permissionCode)))
               orderby u.DisplayName
               select new AmmPerson(u.Id, u.Username, u.DisplayName)).ToListAsync(ct).ConfigureAwait(false);

    private sealed record RequirementRow(AmmunitionRequirement R, string UnitName, string ItemName, string SubmittedBy, string Receiving, string? AccountNumber, string? ReconNumber, string? ReconStatus);

    private async Task<List<RequirementRow>> RequirementRowsAsync(IReadOnlyCollection<Guid>? scope, Guid? id, CancellationToken ct)
    {
        var rows = await (from r in db.AmmunitionRequirements.AsNoTracking()
                          where (scope == null || scope.Contains(r.UnitId)) && (id == null || r.Id == id)
                          join u in db.Units.AsNoTracking() on r.UnitId equals u.Id
                          join t in db.ItemTypes.AsNoTracking() on r.ItemTypeId equals t.Id
                          join s in db.Users.AsNoTracking() on r.SubmittedByUserId equals s.Id
                          join v in db.Users.AsNoTracking() on r.ReceivingAuthorityUserId equals v.Id
                          join a in db.AmmunitionAccounts.AsNoTracking() on r.AccountId equals a.Id into accounts
                          from a in accounts.DefaultIfEmpty()
                          join c in db.AmmunitionReconciliations.AsNoTracking() on r.ReconciliationId equals c.Id into recs
                          from c in recs.DefaultIfEmpty()
                          orderby r.SubmittedAt descending
                          select new RequirementRow(r, u.Name, t.Nomenclature, s.DisplayName, v.DisplayName, a == null ? null : a.AccountNumber, c == null ? null : c.ReconciliationNumber, c == null ? null : c.StatusCode))
            .Take(1000).ToListAsync(ct).ConfigureAwait(false);
        return rows;
    }

    private async Task<Dictionary<Guid, Dictionary<string, int>>> EntryTotalsAsync(IReadOnlyCollection<Guid> requirementIds, CancellationToken ct)
    {
        var rows = await db.AmmunitionEntries.AsNoTracking().Where(e => e.RequirementId != null && requirementIds.Contains(e.RequirementId.Value))
            .Select(e => new { Id = e.RequirementId!.Value, e.KindCode, e.Quantity }).ToListAsync(ct).ConfigureAwait(false);
        return rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.GroupBy(x => x.KindCode).ToDictionary(k => k.Key, k => k.Sum(x => x.Quantity)));
    }

    private static AmmRequirementItem ToItem(RequirementRow row, Dictionary<Guid, Dictionary<string, int>> totals)
    {
        var r = row.R;
        totals.TryGetValue(r.Id, out var t);
        int? Of(string kind) => t is not null && t.TryGetValue(kind, out var q) ? q : null;
        var accounted = r.StatusCode is AmmunitionRequirementStatuses.Accounted or AmmunitionRequirementStatuses.Reconciled;
        return new AmmRequirementItem(
            r.Id, r.RequirementNumber, r.UnitId, row.UnitName, r.ItemTypeId, row.ItemName, r.Quantity, r.Purpose, r.ActivityDate, r.AuthorityReference, r.StatusCode,
            row.SubmittedBy, r.SubmittedByUserId, row.Receiving, r.ReceivingAuthorityUserId, r.AccountId, row.AccountNumber,
            Of(AmmunitionEntryKinds.Issue), accounted ? Of(AmmunitionEntryKinds.Expenditure) ?? 0 : null, accounted ? Of(AmmunitionEntryKinds.Return) ?? 0 : null,
            row.ReconNumber, row.ReconStatus, r.DecisionRemarks, r.SubmittedAt, HeldByName(row));
    }

    private static string HeldByName(RequirementRow row) => row.R.StatusCode switch
    {
        AmmunitionRequirementStatuses.Submitted => "Company Commander",
        AmmunitionRequirementStatuses.Returned => row.SubmittedBy,
        AmmunitionRequirementStatuses.Approved or AmmunitionRequirementStatuses.Acknowledged or AmmunitionRequirementStatuses.Accounted => "Ammunition Custodian",
        AmmunitionRequirementStatuses.Issued => row.Receiving,
        _ => string.Empty,
    };

    public async Task<IReadOnlyList<AmmRequirementItem>> RequirementsAsync(IReadOnlyCollection<Guid>? unitScope, CancellationToken ct)
    {
        var rows = await RequirementRowsAsync(unitScope, null, ct).ConfigureAwait(false);
        var totals = await EntryTotalsAsync([.. rows.Select(r => r.R.Id)], ct).ConfigureAwait(false);
        return [.. rows.Select(r => ToItem(r, totals))];
    }

    public async Task<AmmRequirementDetail?> RequirementDetailAsync(Guid id, CancellationToken ct)
    {
        var rows = await RequirementRowsAsync(null, id, ct).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return null;
        }

        var totals = await EntryTotalsAsync([id], ct).ConfigureAwait(false);
        var item = ToItem(rows[0], totals);
        var entryIds = await db.AmmunitionEntries.AsNoTracking().Where(e => e.RequirementId == id).Select(e => e.Id).ToListAsync(ct).ConfigureAwait(false);
        var ackIds = await db.AmmunitionAcknowledgements.AsNoTracking().Where(a => a.RequirementId == id).Select(a => a.Id).ToListAsync(ct).ConfigureAwait(false);
        var owners = new List<Guid> { id };
        owners.AddRange(entryIds);
        owners.AddRange(ackIds);
        var documents = await DocumentsAsync(owners, ct).ConfigureAwait(false);
        var approvals = await (from a in db.AmmunitionApprovals.AsNoTracking() where a.RequirementId == id
                               join u in db.Users.AsNoTracking() on a.DecidedByUserId equals u.Id
                               orderby a.DecidedAt
                               select new AmmApprovalItem(a.DecisionCode, u.DisplayName, a.DecidedAt, a.Remarks, a.AuthorityReference, a.SubmissionNo)).ToListAsync(ct).ConfigureAwait(false);
        var ack = await (from a in db.AmmunitionAcknowledgements.AsNoTracking() where a.RequirementId == id
                         join u in db.Users.AsNoTracking() on a.AcknowledgedByUserId equals u.Id
                         select new AmmAcknowledgementItem(u.DisplayName, a.AcknowledgedAt, a.QuantityReceived, a.Remarks)).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var entries = await EntryItemsAsync(db.AmmunitionEntries.AsNoTracking().Where(e => e.RequirementId == id), ct).ConfigureAwait(false);
        var linkedReconciliation = rows[0].R.ReconciliationId;
        var events = await EventsAsync(e => e.RequirementId == id
            || (linkedReconciliation != null && e.ReconciliationId == linkedReconciliation && e.ActionCode == "W7_RAISED"), ct).ConfigureAwait(false);
        AmmDiscrepancyRef? discrepancy = null;
        if (rows[0].R.ReconciliationId is { } reconId)
        {
            discrepancy = await DiscrepancyOfAsync(reconId, ct).ConfigureAwait(false);
        }

        return new AmmRequirementDetail(item, documents, approvals, ack, entries, events, discrepancy);
    }

    private async Task<AmmDiscrepancyRef?> DiscrepancyOfAsync(Guid reconciliationId, CancellationToken ct) =>
        await (from r in db.AmmunitionReconciliations.AsNoTracking() where r.Id == reconciliationId && r.DiscrepancyId != null
               join d in db.Discrepancies.AsNoTracking() on r.DiscrepancyId equals d.Id
               select new AmmDiscrepancyRef(d.Id, d.DiscrepancyNumber, d.StatusCode, d.QuantityDifference)).FirstOrDefaultAsync(ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<AmmDocumentItem>> DocumentsAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken ct) =>
        await (from d in db.AmmunitionDocumentRefs.AsNoTracking() where ownerIds.Contains(d.OwnerId)
               join u in db.Users.AsNoTracking() on d.AddedByUserId equals u.Id
               orderby d.AddedAt
               select new AmmDocumentItem(d.Id, d.OwnerKind, d.Title, d.Reference, u.DisplayName, d.AddedAt)).ToListAsync(ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<AmmEventItem>> EventsAsync(System.Linq.Expressions.Expression<Func<AmmunitionEvent, bool>> filter, CancellationToken ct) =>
        await (from e in db.AmmunitionEvents.AsNoTracking().Where(filter)
               join u in db.Users.AsNoTracking() on e.ActorUserId equals u.Id
               orderby e.At, e.Id
               select new AmmEventItem(e.ActionCode, e.FromStatus, e.ToStatus, u.DisplayName, e.At, e.Detail)).ToListAsync(ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<AmmEntryItem>> EntryItemsAsync(IQueryable<AmmunitionEntry> source, CancellationToken ct)
    {
        var rows = await (from e in source
                          join a in db.AmmunitionAccounts.AsNoTracking() on e.AccountId equals a.Id
                          join u in db.Users.AsNoTracking() on e.RecordedByUserId equals u.Id
                          join r in db.AmmunitionRequirements.AsNoTracking() on e.RequirementId equals r.Id into reqs
                          from r in reqs.DefaultIfEmpty()
                          orderby e.RecordedAt, e.EntryNumber
                          select new { e, a.AccountNumber, u.DisplayName, Req = r == null ? null : r.RequirementNumber }).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(x => new AmmEntryItem(x.e.Id, x.e.EntryNumber, x.e.AccountId, x.AccountNumber, x.e.KindCode, x.e.Quantity, AmmunitionEntryKinds.Effect(x.e.KindCode),
            x.e.AuthorityReference, x.Req, x.e.TransferReference, x.e.Remarks, x.DisplayName, x.e.RecordedAt, 0))];
    }

    public async Task<IReadOnlyList<AmmEntryItem>> EntriesOfAccountAsync(Guid accountId, CancellationToken ct)
    {
        var entries = await EntryItemsAsync(db.AmmunitionEntries.AsNoTracking().Where(e => e.AccountId == accountId), ct).ConfigureAwait(false);
        var running = 0;
        return [.. entries.Select(e =>
        {
            running += e.Effect * e.Quantity;
            return e with { RunningBalance = running };
        })];
    }

    public async Task<IReadOnlyList<AmmAccountItem>> AccountsAsync(IReadOnlyCollection<Guid>? unitScope, CancellationToken ct)
    {
        var rows = await (from a in db.AmmunitionAccounts.AsNoTracking()
                          where unitScope == null || unitScope.Contains(a.UnitId)
                          join u in db.Units.AsNoTracking() on a.UnitId equals u.Id
                          join t in db.ItemTypes.AsNoTracking() on a.ItemTypeId equals t.Id
                          orderby u.Name, t.Nomenclature, a.LotReference
                          select new { a, UnitName = u.Name, ItemName = t.Nomenclature }).ToListAsync(ct).ConfigureAwait(false);
        var ids = rows.Select(r => r.a.Id).ToList();
        var entries = await db.AmmunitionEntries.AsNoTracking().Where(e => ids.Contains(e.AccountId)).GroupBy(e => new { e.AccountId, e.KindCode })
            .Select(g => new { g.Key.AccountId, g.Key.KindCode, Total = g.Sum(x => x.Quantity) }).ToListAsync(ct).ConfigureAwait(false);
        var open = await db.AmmunitionReconciliations.AsNoTracking().Where(r => ids.Contains(r.AccountId) && (r.StatusCode == AmmunitionReconciliationStatuses.Declared || r.StatusCode == AmmunitionReconciliationStatuses.Matched))
            .Select(r => new { r.AccountId, r.ReconciliationNumber }).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r =>
        {
            var mine = entries.Where(e => e.AccountId == r.a.Id).ToList();
            var balance = mine.Sum(e => AmmunitionEntryKinds.Effect(e.KindCode) * e.Total);
            var withActivity = mine.Where(e => e.KindCode == AmmunitionEntryKinds.Issue).Sum(e => e.Total)
                - mine.Where(e => e.KindCode is AmmunitionEntryKinds.Expenditure or AmmunitionEntryKinds.Return).Sum(e => e.Total);
            return new AmmAccountItem(r.a.Id, r.a.AccountNumber, r.a.UnitId, r.UnitName, r.a.ItemTypeId, r.ItemName, r.a.LotReference, balance, Math.Max(0, withActivity),
                open.FirstOrDefault(o => o.AccountId == r.a.Id)?.ReconciliationNumber);
        })];
    }

    public async Task<AmmAccountDetail?> AccountDetailAsync(Guid id, CancellationToken ct)
    {
        var unit = await db.AmmunitionAccounts.AsNoTracking().Where(a => a.Id == id).Select(a => (Guid?)a.UnitId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (unit is null)
        {
            return null;
        }

        var account = (await AccountsAsync([unit.Value], ct).ConfigureAwait(false)).First(a => a.Id == id);
        var entries = await EntriesOfAccountAsync(id, ct).ConfigureAwait(false);
        var recs = (await ReconciliationsAsync([unit.Value], ct).ConfigureAwait(false)).Where(r => r.AccountId == id).ToList();
        return new AmmAccountDetail(account, entries, recs);
    }

    public async Task<IReadOnlyList<AmmReconciliationItem>> ReconciliationsAsync(IReadOnlyCollection<Guid>? unitScope, CancellationToken ct)
    {
        var rows = await (from r in db.AmmunitionReconciliations.AsNoTracking()
                          where unitScope == null || unitScope.Contains(r.UnitId)
                          join a in db.AmmunitionAccounts.AsNoTracking() on r.AccountId equals a.Id
                          join t in db.ItemTypes.AsNoTracking() on a.ItemTypeId equals t.Id
                          join un in db.Units.AsNoTracking() on r.UnitId equals un.Id
                          join c in db.Users.AsNoTracking() on r.CustodianUserId equals c.Id
                          join q in db.Users.AsNoTracking() on r.QuartermasterUserId equals q.Id into qms
                          from q in qms.DefaultIfEmpty()
                          join ic in db.AmmunitionIndependentChecks.AsNoTracking() on r.Id equals ic.ReconciliationId into checks
                          from ic in checks.DefaultIfEmpty()
                          join cu in db.Users.AsNoTracking() on (ic == null ? (Guid?)null : ic.CheckedByUserId) equals (Guid?)cu.Id into checkers
                          from cu in checkers.DefaultIfEmpty()
                          join d in db.Discrepancies.AsNoTracking() on r.DiscrepancyId equals d.Id into ds
                          from d in ds.DefaultIfEmpty()
                          orderby r.DeclaredAt descending
                          select new
                          {
                              r, a.AccountNumber, ItemName = t.Nomenclature, UnitName = un.Name, Custodian = c.DisplayName, Qm = q == null ? null : q.DisplayName,
                              Checker = cu == null ? null : cu.DisplayName, Dnum = d == null ? null : d.DiscrepancyNumber, Dstat = d == null ? null : d.StatusCode,
                          }).Take(500).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(x => new AmmReconciliationItem(
            x.r.Id, x.r.ReconciliationNumber, x.r.AccountId, x.AccountNumber, x.ItemName, x.r.UnitId, x.UnitName, x.r.PeriodFrom, x.r.PeriodTo, x.r.StatusCode, x.Custodian,
            x.r.CustodianUserId, x.r.DeclaredBalance, x.r.DeclaredAt, x.Qm, x.r.BookBalance, x.r.UnaccountedRounds, x.r.BalanceDifference, x.r.ComparedAt, x.Checker, x.r.CompletedAt, x.Dnum, x.Dstat))];
    }

    public async Task<AmmReconciliationDetail?> ReconciliationDetailAsync(Guid id, CancellationToken ct)
    {
        var recon = await db.AmmunitionReconciliations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct).ConfigureAwait(false);
        if (recon is null)
        {
            return null;
        }

        var item = (await ReconciliationsAsync([recon.UnitId], ct).ConfigureAwait(false)).First(r => r.Id == id);
        var check = await db.AmmunitionIndependentChecks.AsNoTracking().FirstOrDefaultAsync(c => c.ReconciliationId == id, ct).ConfigureAwait(false);
        var documents = await DocumentsAsync([id], ct).ConfigureAwait(false);
        var requirements = (await RequirementsAsync([recon.UnitId], ct).ConfigureAwait(false)).Where(r => r.AccountId == recon.AccountId && r.ReconciliationNumber == recon.ReconciliationNumber).ToList();
        var events = await EventsAsync(e => e.ReconciliationId == id, ct).ConfigureAwait(false);
        return new AmmReconciliationDetail(item, recon.DeclaredRemarks, recon.ComparisonRemarks, check?.CheckedBalance, check?.Remarks, documents, requirements, events, await DiscrepancyOfAsync(id, ct).ConfigureAwait(false));
    }

    public async Task<AmmOverview> OverviewAsync(IReadOnlyCollection<Guid> unitScope, Guid userId, CancellationToken ct)
    {
        var open = await db.AmmunitionRequirements.AsNoTracking().CountAsync(r => unitScope.Contains(r.UnitId)
            && r.StatusCode != AmmunitionRequirementStatuses.Reconciled && r.StatusCode != AmmunitionRequirementStatuses.Cancelled, ct).ConfigureAwait(false);
        var accounts = await db.AmmunitionAccounts.AsNoTracking().CountAsync(a => unitScope.Contains(a.UnitId), ct).ConfigureAwait(false);
        var pending = await db.AmmunitionReconciliations.AsNoTracking().CountAsync(r => unitScope.Contains(r.UnitId)
            && (r.StatusCode == AmmunitionReconciliationStatuses.Declared || r.StatusCode == AmmunitionReconciliationStatuses.Matched), ct).ConfigureAwait(false);
        var discrepancies = await (from r in db.AmmunitionReconciliations.AsNoTracking() where unitScope.Contains(r.UnitId) && r.DiscrepancyId != null
                                   join d in db.Discrepancies.AsNoTracking() on r.DiscrepancyId equals d.Id
                                   where d.StatusCode != DiscrepancyStatuses.Resolved && d.StatusCode != DiscrepancyStatuses.Cancelled
                                   select d.Id).CountAsync(ct).ConfigureAwait(false);
        return new AmmOverview(0, open, accounts, discrepancies, pending);
    }
}
