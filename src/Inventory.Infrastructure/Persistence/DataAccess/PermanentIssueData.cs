using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Persistence of W1 (permanent issue) and the controls Transactions needs about it. Reads are no-tracking; <c>Find…</c> return tracked entities.</summary>
internal sealed class PermanentIssueData(InventoryDbContext db, IClock clock, IAdministrationReader administration) : IPermanentIssueData, IPermanentIssueControls
{
    public Task<PermanentIssue?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.PermanentIssues.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<PermanentIssue?> FindByDemandAsync(Guid demandId, CancellationToken cancellationToken) =>
        db.PermanentIssues.FirstOrDefaultAsync(x => x.DemandId == demandId, cancellationToken);

    public Task<IssueReservation?> FindActiveReservationAsync(Guid demandId, CancellationToken cancellationToken) =>
        db.IssueReservations.FirstOrDefaultAsync(x => x.DemandId == demandId && x.StateCode == ReservationStates.Active, cancellationToken);

    public Task<bool> IsSerialReservedAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        db.IssueReservations.AnyAsync(x => x.SerializedItemId == serializedItemId && x.StateCode == ReservationStates.Active, cancellationToken);

    public Task<IssueOrder?> FindOpenOrderAsync(Guid demandId, CancellationToken cancellationToken) =>
        db.IssueOrders.FirstOrDefaultAsync(x => x.DemandId == demandId && (x.StatusCode == IssueOrderStatuses.Draft || x.StatusCode == IssueOrderStatuses.Active), cancellationToken);

    public Task<IssueOrder?> FindOrderAsync(Guid id, CancellationToken cancellationToken) =>
        db.IssueOrders.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<IssueHandover?> FindHandoverAsync(Guid id, CancellationToken cancellationToken) =>
        db.IssueHandovers.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<IssueHandover?> FindLiveHandoverAsync(Guid demandId, CancellationToken cancellationToken) =>
        db.IssueHandovers.FirstOrDefaultAsync(x => x.DemandId == demandId && x.StatusCode != HandoverStatuses.Cancelled, cancellationToken);

    public Task<IssueHandover?> FindHandoverByDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.IssueHandovers.FirstOrDefaultAsync(x => x.DocumentId == documentId, cancellationToken);

    public async Task<IReadOnlyList<IssueOrder>> GetDueOrdersAsync(DateTime now, CancellationToken cancellationToken) =>
        await db.IssueOrders.Where(x => x.StatusCode == IssueOrderStatuses.Active && x.ValidUntil != null && x.ValidUntil < now)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ApproverDelegation?> FindDelegationAsync(Guid id, CancellationToken cancellationToken) =>
        db.ApproverDelegations.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<int> CountHeldByPersonAsync(Guid personId, Guid itemTypeId, CancellationToken cancellationToken) =>
        (await db.Holdings.AsNoTracking().Where(h => h.AssignedPersonId == personId && h.ItemTypeId == itemTypeId).SumAsync(h => (int?)h.Quantity, cancellationToken).ConfigureAwait(false)) ?? 0;

    public async Task<EntitlementPosition> GetEntitlementAsync(Guid unitId, Guid itemTypeId, DateOnly date, CancellationToken cancellationToken)
    {
        var chain = new List<Guid> { unitId };
        chain.AddRange(await HierarchyQueries.UnitAncestorsAsync(db, unitId, cancellationToken).ConfigureAwait(false));
        var rows = await db.ItemAuthorizations.AsNoTracking()
            .Where(a => a.ItemTypeId == itemTypeId && chain.Contains(a.UnitId) && a.EffectiveFrom <= date && (a.EffectiveTo == null || a.EffectiveTo >= date))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var nearest = chain.Select(id => rows.FirstOrDefault(r => r.UnitId == id)).FirstOrDefault(r => r is not null);
        if (nearest is null)
        {
            return new EntitlementPosition(EntitlementStatuses.NoAuthorisation, null, null, 0, null);
        }

        var subtree = await DescendantsAsync(nearest.UnitId, cancellationToken).ConfigureAwait(false);
        var held = (await db.Holdings.AsNoTracking().Where(h => h.ItemTypeId == itemTypeId && subtree.Contains(h.OwnerUnitId)).SumAsync(h => (int?)h.Quantity, cancellationToken).ConfigureAwait(false)) ?? 0;
        var status = held < nearest.AuthorizedQuantity ? EntitlementStatuses.Within : EntitlementStatuses.Exceeded;
        return new EntitlementPosition(status, nearest.UnitId, nearest.AuthorizedQuantity, held, nearest.AuthorityReference);
    }

    public async Task<(Guid StoreId, Guid OwnerUnitId)?> FindFreeHoldingAsync(Guid serializedItemId, CancellationToken cancellationToken)
    {
        var h = await db.Holdings.AsNoTracking()
            .Where(x => x.SerializedItemId == serializedItemId && x.Quantity > 0 && x.PresenceCode == HoldingPresences.InStore && x.AssignedPersonId == null && x.AssignedTeamId == null)
            .Select(x => new { x.StoreId, x.OwnerUnitId }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return h is null ? null : (h.StoreId, h.OwnerUnitId);
    }

    public async Task<bool> UserHoldsPermissionAsync(Guid userId, string permissionCode, Guid unitId, DateOnly date, CancellationToken cancellationToken)
    {
        var scopes = await CoveringScopesAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await (from ur in db.UserRoles.AsNoTracking()
                      join rp in db.RolePermissions.AsNoTracking() on ur.RoleId equals rp.RoleId
                      join p in db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                      join u in db.Users.AsNoTracking() on ur.UserId equals u.Id
                      where ur.UserId == userId && p.PermissionCode == permissionCode && u.StatusCode == UserStatuses.Active
                            && ur.ValidFrom <= date && (ur.ValidTo == null || ur.ValidTo >= date)
                            && (ur.ScopeUnitId == unitId || (ur.IncludeSubunits && scopes.Contains(ur.ScopeUnitId)))
                      select ur.Id).AnyAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> GetRoleHolderUserIdsAsync(string roleCode, Guid unitId, DateOnly date, CancellationToken cancellationToken)
    {
        var scopes = await CoveringScopesAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await (from ur in db.UserRoles.AsNoTracking()
                      join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                      join u in db.Users.AsNoTracking() on ur.UserId equals u.Id
                      where r.RoleCode == roleCode && u.StatusCode == UserStatuses.Active
                            && ur.ValidFrom <= date && (ur.ValidTo == null || ur.ValidTo >= date)
                            && (ur.ScopeUnitId == unitId || (ur.IncludeSubunits && scopes.Contains(ur.ScopeUnitId)))
                      select ur.UserId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PermanentIssueListItem>> ListAsync(
        IReadOnlyCollection<Guid> unitIds, string? stageCode, Guid? personId, Guid? makerUserId, int skip, int take, CancellationToken cancellationToken)
    {
        var query = from p in db.PermanentIssues.AsNoTracking()
                    join d in db.Demands.AsNoTracking() on p.DemandId equals d.Id
                    where unitIds.Contains(d.UnitId)
                    select new { p, d };
        if (stageCode is not null)
        {
            query = query.Where(x => x.p.StageCode == stageCode);
        }

        if (personId is not null)
        {
            query = query.Where(x => x.p.PersonId == personId);
        }

        if (makerUserId is not null)
        {
            query = query.Where(x => x.d.MakerUserId == makerUserId);
        }

        var rows = await query.OrderByDescending(x => x.d.CreatedAt).Skip(skip).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(rows.Select(x => (x.p, x.d)).ToList(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PermanentIssueDetail?> DetailAsync(Guid demandId, CancellationToken cancellationToken)
    {
        // An approval request names the permanent issue by its own id, so either id is accepted.
        var p = await db.PermanentIssues.AsNoTracking().FirstOrDefaultAsync(x => x.DemandId == demandId || x.Id == demandId, cancellationToken).ConfigureAwait(false);
        if (p is not null)
        {
            demandId = p.DemandId;
        }

        var d = await db.Demands.AsNoTracking().FirstOrDefaultAsync(x => x.Id == demandId, cancellationToken).ConfigureAwait(false);
        if (p is null || d is null)
        {
            return null;
        }

        var item = (await ProjectAsync([(p, d)], cancellationToken).ConfigureAwait(false))[0];
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var entitlement = await GetEntitlementAsync(d.UnitId, p.ItemTypeId, today, cancellationToken).ConfigureAwait(false);
        var held = await CountHeldByPersonAsync(p.PersonId, p.ItemTypeId, cancellationToken).ConfigureAwait(false);

        var stages = await (from r in db.ApprovalRequests.AsNoTracking()
                            join s in db.ApprovalRequestSteps.AsNoTracking() on r.Id equals s.RequestId
                            where r.SubjectType == ApprovalSubjects.PermanentIssue && r.SubjectId == p.Id
                            orderby r.SubmittedAt, r.Id, s.StepNo
                            select new IssueStageView(
                                s.StepNo, s.StepActionCode,
                                db.Roles.Where(x => x.Id == s.RequiredRoleId).Select(x => x.RoleCode).FirstOrDefault(),
                                s.DecisionCode,
                                db.Users.Where(u => u.Id == s.DecidedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
                                s.DecidedAt, s.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var events = await db.IssueEvents.AsNoTracking().Where(e => e.DemandId == demandId).OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => new IssueEventView(e.EventCode, e.StageCode, db.Users.Where(u => u.Id == e.ActorUserId).Select(u => u.DisplayName).FirstOrDefault(), e.OccurredAt, e.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var reservation = await db.IssueReservations.AsNoTracking().Where(x => x.DemandId == demandId).OrderByDescending(x => x.ReservedAt)
            .Select(x => new ReservationView(
                x.Id, x.SerializedItemId, db.SerializedItems.Where(s => s.Id == x.SerializedItemId).Select(s => s.SerialNumber).First(), x.StateCode,
                db.Users.Where(u => u.Id == x.ReservedByUserId).Select(u => u.DisplayName).FirstOrDefault(), x.ReservedAt, x.ReleasedAt, x.ReleaseReason))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        var validityConfigured = int.TryParse(await administration.GetSettingValueAsync(SettingKeys.IssueOrderValidityDays, cancellationToken).ConfigureAwait(false), out var days) && days > 0;
        var order = await db.IssueOrders.AsNoTracking().Where(x => x.DemandId == demandId).OrderByDescending(x => x.PreparedAt)
            .Select(x => new IssueOrderView(
                x.Id, x.OrderNumber, x.StatusCode, x.PreparedAt, db.Users.Where(u => u.Id == x.ApprovedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
                x.ApprovedAt, x.ValidUntil, validityConfigured))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        var handover = await db.IssueHandovers.AsNoTracking().Where(x => x.DemandId == demandId).OrderByDescending(x => x.PreparedAt)
            .Select(x => new HandoverView(
                x.Id, x.VoucherNumber, x.DocumentId, db.Documents.Where(t => t.Id == x.DocumentId).Select(t => t.DocumentNumber).FirstOrDefault(), x.AssignmentId,
                x.SerializedItemId, db.SerializedItems.Where(s => s.Id == x.SerializedItemId).Select(s => s.SerialNumber).First(), x.StatusCode,
                db.Users.Where(u => u.Id == x.PreparedByUserId).Select(u => u.DisplayName).FirstOrDefault(), x.PreparedAt,
                db.Users.Where(u => u.Id == x.ArmourerUserId).Select(u => u.DisplayName).FirstOrDefault(), x.ArmourerAt, x.ArmourerRemarks,
                db.Users.Where(u => u.Id == x.VerifiedByUserId).Select(u => u.DisplayName).FirstOrDefault(), x.VerifiedAt, x.VerifiedRemarks,
                db.Persons.Where(q => q.Id == x.AcknowledgedPersonId).Select(q => q.FullName).FirstOrDefault(),
                db.Users.Where(u => u.Id == x.AcknowledgementRecordedByUserId).Select(u => u.DisplayName).FirstOrDefault(), x.AcknowledgedAt,
                db.Users.Where(u => u.Id == x.WitnessUserId).Select(u => u.DisplayName).FirstOrDefault(), x.WitnessedAt, x.IssuedAt,
                db.Users.Where(u => u.Id == x.AccountedByUserId).Select(u => u.DisplayName).FirstOrDefault(), x.AccountedAt, x.AccountReference, x.CancelReason))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return new PermanentIssueDetail(item, d.Purpose, p.EntitlementBasis, d.RequiredBy, d.Remarks, entitlement, held, stages, events, reservation, order, handover, []);
    }

    public async Task<Guid?> FindRequestIdAsync(Guid demandId, CancellationToken cancellationToken) =>
        await db.ApprovalRequests.AsNoTracking()
            .Where(r => r.SubjectType == ApprovalSubjects.PermanentIssue && r.StatusCode == ApprovalRequestStatuses.Pending
                        && db.PermanentIssues.Any(i => i.Id == r.SubjectId && i.DemandId == demandId))
            .Select(r => (Guid?)r.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReservableSerial>> GetReservableSerialsAsync(Guid itemTypeId, CancellationToken cancellationToken) =>
        await (from s in db.SerializedItems.AsNoTracking()
               join h in db.Holdings.AsNoTracking() on s.Id equals h.SerializedItemId
               join st in db.Stores.AsNoTracking() on h.StoreId equals st.Id
               where s.ItemTypeId == itemTypeId && s.ChargeStatusCode == ChargeStatuses.OnCharge && s.ServiceabilityCode == Serviceabilities.Serviceable
                     && h.Quantity > 0 && h.PresenceCode == HoldingPresences.InStore && h.AssignedPersonId == null && h.AssignedTeamId == null
                     && !db.IssueReservations.Any(r => r.SerializedItemId == s.Id && r.StateCode == ReservationStates.Active)
               orderby s.SerialNumber
               select new ReservableSerial(s.Id, s.SerialNumber, st.Id, st.Name)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SoldierListItem>> GetSoldiersAsync(IReadOnlyCollection<Guid> unitIds, string? search, int take, CancellationToken cancellationToken)
    {
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var query = from po in db.Postings.AsNoTracking()
                    join pe in db.Persons.AsNoTracking() on po.PersonId equals pe.Id
                    join un in db.Units.AsNoTracking() on po.UnitId equals un.Id
                    where unitIds.Contains(po.UnitId) && po.FromDate <= today && (po.ToDate == null || po.ToDate >= today)
                    select new { pe, un };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(x => x.pe.FullName.Contains(s) || x.pe.PersonnelNumber.Contains(s));
        }

        var rows = await query.OrderBy(x => x.pe.FullName).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
        var ids = rows.Select(r => r.pe.Id).Distinct().ToList();
        var held = await db.Holdings.AsNoTracking().Where(h => h.AssignedPersonId != null && ids.Contains(h.AssignedPersonId.Value))
            .GroupBy(h => h.AssignedPersonId!.Value).Select(g => new { g.Key, Total = g.Sum(h => h.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Total, cancellationToken).ConfigureAwait(false);
        var rankIds = rows.Where(r => r.pe.RankValueId != null).Select(r => r.pe.RankValueId!.Value).Distinct().ToList();
        var ranks = await db.LookupValues.AsNoTracking().Where(v => rankIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name, cancellationToken).ConfigureAwait(false);
        return rows.DistinctBy(r => r.pe.Id).Select(r => new SoldierListItem(
            r.pe.Id, r.pe.PersonnelNumber, r.pe.FullName, r.pe.RankValueId is { } rk && ranks.TryGetValue(rk, out var rn) ? rn : null,
            r.un.Id, r.un.Name, held.GetValueOrDefault(r.pe.Id))).ToList();
    }

    public async Task<SoldierSummary?> GetSoldierSummaryAsync(Guid personId, CancellationToken cancellationToken)
    {
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var row = await (from po in db.Postings.AsNoTracking()
                         join pe in db.Persons.AsNoTracking() on po.PersonId equals pe.Id
                         join un in db.Units.AsNoTracking() on po.UnitId equals un.Id
                         where pe.Id == personId && po.FromDate <= today && (po.ToDate == null || po.ToDate >= today)
                         orderby po.FromDate descending
                         select new { pe, un }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var rank = row.pe.RankValueId is { } rk
            ? await db.LookupValues.AsNoTracking().Where(v => v.Id == rk).Select(v => v.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var path = new List<string> { row.un.Name };
        var parent = row.un.ParentUnitId;
        while (parent is { } pid && path.Count < 12)
        {
            var up = await db.Units.AsNoTracking().Where(u => u.Id == pid).Select(u => new { u.Name, u.ParentUnitId }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (up is null)
            {
                break;
            }

            path.Insert(0, up.Name);
            parent = up.ParentUnitId;
        }

        var held = await (from h in db.Holdings.AsNoTracking()
                          join i in db.ItemTypes.AsNoTracking() on h.ItemTypeId equals i.Id
                          where h.AssignedPersonId == personId && h.Quantity > 0
                          orderby i.Nomenclature
                          select new SoldierHeldItem(
                              i.ItemCode, i.Nomenclature,
                              db.SerializedItems.Where(s => s.Id == h.SerializedItemId).Select(s => s.SerialNumber).FirstOrDefault(),
                              db.Lots.Where(l => l.Id == h.LotId).Select(l => l.LotNumber).FirstOrDefault(),
                              h.Quantity)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new SoldierSummary(row.pe.Id, row.pe.PersonnelNumber, row.pe.FullName, rank, row.pe.StatusCode, row.un.Id, row.un.Name, string.Join(" › ", path), held);
    }

    public async Task<IReadOnlyList<ApproverCandidate>> GetApproverCandidatesAsync(Guid unitId, DateOnly date, CancellationToken cancellationToken)
    {
        var scopes = await CoveringScopesAsync(unitId, cancellationToken).ConfigureAwait(false);
        var rows = await (from ur in db.UserRoles.AsNoTracking()
                          join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                          join rp in db.RolePermissions.AsNoTracking() on r.Id equals rp.RoleId
                          join p in db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                          join u in db.Users.AsNoTracking() on ur.UserId equals u.Id
                          where p.PermissionCode == "apr.decide" && u.StatusCode == UserStatuses.Active && ur.ValidFrom <= date && (ur.ValidTo == null || ur.ValidTo >= date)
                                && (ur.ScopeUnitId == unitId || (ur.IncludeSubunits && scopes.Contains(ur.ScopeUnitId)))
                          select new { u.Id, u.DisplayName, u.Username, r.RoleCode }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(x => x.Id).Select(g => new ApproverCandidate(g.Key, g.First().DisplayName, g.First().Username, g.Select(x => x.RoleCode).Distinct().Order(StringComparer.Ordinal).ToList()))
            .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<DelegationListItem>> GetDelegationsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.ApproverDelegations.AsNoTracking().Where(x => unitIds.Contains(x.ScopeUnitId)).OrderByDescending(x => x.FromDate)
            .Select(x => new DelegationListItem(
                x.Id, x.AbsentUserId, db.Users.Where(u => u.Id == x.AbsentUserId).Select(u => u.DisplayName).First(), x.DelegateUserId,
                db.Users.Where(u => u.Id == x.DelegateUserId).Select(u => u.DisplayName).FirstOrDefault(), x.ScopeUnitId, x.FromDate, x.ToDate, x.Remarks, x.CancelledAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PermanentIssueListItem>> GetOpenAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken)
    {
        string[] closed = [PermanentIssueStages.Closed, PermanentIssueStages.Cancelled, PermanentIssueStages.Expired, PermanentIssueStages.Accounted, PermanentIssueStages.Draft];
        var rows = await (from p in db.PermanentIssues.AsNoTracking()
                          join d in db.Demands.AsNoTracking() on p.DemandId equals d.Id
                          where unitIds.Contains(d.UnitId) && !closed.Contains(p.StageCode)
                          orderby d.CreatedAt descending
                          select new { p, d }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(rows.Select(x => (x.p, x.d)).ToList(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> GetDescendantUnitIdsAsync(Guid unitId, CancellationToken cancellationToken) =>
        await DescendantsAsync(unitId, cancellationToken).ConfigureAwait(false);

    public async Task<(Guid UnitId, string UnitCode, string UnitName)?> FindUnitSummaryAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var u = await db.Units.AsNoTracking().Where(x => x.Id == unitId).Select(x => new { x.Id, x.UnitCode, x.Name }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return u is null ? null : (u.Id, u.UnitCode, u.Name);
    }

    public async Task<IReadOnlyList<AmmunitionStockLine>> GetAmmunitionStockAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await (from h in db.Holdings.AsNoTracking()
               join t in db.ItemTypes.AsNoTracking() on h.ItemTypeId equals t.Id
               join st in db.Stores.AsNoTracking() on h.StoreId equals st.Id
               join l in db.Lots.AsNoTracking() on h.LotId equals l.Id into lots
               from lot in lots.DefaultIfEmpty()
               where unitIds.Contains(h.OwnerUnitId) && h.Quantity > 0 && t.IsLotTracked && t.IsConsumable && t.TrackingModeCode != TrackingModes.Serialized
               orderby t.ItemCode, lot.LotNumber
               select new AmmunitionStockLine(t.Id, t.ItemCode, t.Nomenclature, h.LotId, lot.LotNumber, lot.ExpiryDate, st.Name, h.Quantity))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AmmunitionDocumentLine>> GetAmmunitionDocumentsAsync(IReadOnlyCollection<Guid> unitIds, int take, CancellationToken cancellationToken) =>
        await (from l in db.DocumentLines.AsNoTracking()
               join d in db.Documents.AsNoTracking() on l.DocumentId equals d.Id
               join t in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals t.Id
               join lt in db.Lots.AsNoTracking() on l.LotId equals lt.Id into lots
               from lot in lots.DefaultIfEmpty()
               where unitIds.Contains(d.UnitId) && t.IsLotTracked && t.IsConsumable && t.TrackingModeCode != TrackingModes.Serialized
               orderby d.EffectiveAt descending
               select new AmmunitionDocumentLine(d.Id, d.DocumentNumber, d.DocumentKindCode, d.StatusCode, d.EffectiveAt, t.ItemCode, lot.LotNumber, l.Quantity, d.SourceReference))
            .Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AmmunitionPending>> GetAmmunitionPendingAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken)
    {
        string[] open = [DocumentStatuses.Draft, DocumentStatuses.Submitted, DocumentStatuses.Approved];
        var rows = await (from d in db.Documents.AsNoTracking()
                          where unitIds.Contains(d.UnitId) && open.Contains(d.StatusCode)
                                && db.DocumentLines.Any(l => l.DocumentId == d.Id
                                    && db.ItemTypes.Any(t => t.Id == l.ItemTypeId && t.IsLotTracked && t.IsConsumable && t.TrackingModeCode != TrackingModes.Serialized))
                          orderby d.CreatedAt descending
                          select new { d.DocumentKindCode, d.DocumentNumber, d.StatusCode, d.CreatedAt }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new AmmunitionPending(r.DocumentKindCode, r.DocumentNumber, r.StatusCode, r.CreatedAt)).ToList();
    }

    public void Add(object entity) => db.Add(entity);

    // ---- IPermanentIssueControls ----

    public Task<bool> IsHandoverVoucherAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.IssueHandovers.AsNoTracking().AnyAsync(x => x.DocumentId == documentId && x.StatusCode != HandoverStatuses.Cancelled, cancellationToken);

    public async Task<bool> IsReservedForAnotherAsync(Guid serializedItemId, Guid documentId, CancellationToken cancellationToken)
    {
        var reservedFor = await db.IssueReservations.AsNoTracking()
            .Where(r => r.SerializedItemId == serializedItemId && r.StateCode == ReservationStates.Active).Select(r => (Guid?)r.DemandId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (reservedFor is null)
        {
            return false;
        }

        return !await db.IssueHandovers.AsNoTracking()
            .AnyAsync(h => h.DocumentId == documentId && h.DemandId == reservedFor && h.StatusCode != HandoverStatuses.Cancelled, cancellationToken).ConfigureAwait(false);
    }

    // ---- helpers ----

    private async Task<List<Guid>> CoveringScopesAsync(Guid unitId, CancellationToken cancellationToken) =>
        [.. await HierarchyQueries.UnitAncestorsAsync(db, unitId, cancellationToken).ConfigureAwait(false)];

    private async Task<List<Guid>> DescendantsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var pairs = await db.Units.AsNoTracking().Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var children = pairs.Where(p => p.ParentUnitId != null).ToLookup(p => p.ParentUnitId!.Value, p => p.Id);
        var result = new List<Guid> { unitId };
        for (var i = 0; i < result.Count && result.Count <= 10000; i++)
        {
            result.AddRange(children[result[i]]);
        }

        return result;
    }

    private async Task<IReadOnlyList<PermanentIssueListItem>> ProjectAsync(IReadOnlyList<(PermanentIssue P, Demand D)> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var now = clock.UtcNow;
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var demandIds = rows.Select(r => r.D.Id).ToList();
        var personIds = rows.Select(r => r.P.PersonId).Distinct().ToList();
        var typeIds = rows.Select(r => r.P.ItemTypeId).Distinct().ToList();
        var unitIds = rows.Select(r => r.D.UnitId).Distinct().ToList();
        var userIds = rows.Select(r => r.D.MakerUserId).Distinct().ToList();

        var persons = await db.Persons.AsNoTracking().Where(x => personIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken).ConfigureAwait(false);
        var types = await db.ItemTypes.AsNoTracking().Where(x => typeIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken).ConfigureAwait(false);
        var units = await db.Units.AsNoTracking().Where(x => unitIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken).ConfigureAwait(false);
        var makers = await db.Users.AsNoTracking().Where(x => userIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, cancellationToken).ConfigureAwait(false);
        var handovers = (await db.IssueHandovers.AsNoTracking().Where(x => demandIds.Contains(x.DemandId) && x.StatusCode != HandoverStatuses.Cancelled).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(x => x.DemandId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.PreparedAt).First());
        var orders = (await db.IssueOrders.AsNoTracking().Where(x => demandIds.Contains(x.DemandId) && x.OrderNumber != null).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(x => x.DemandId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.PreparedAt).First().OrderNumber);

        // The waiting role is the role of the first undecided step of the pending request.
        var pending = await (from r in db.ApprovalRequests.AsNoTracking()
                             join s in db.ApprovalRequestSteps.AsNoTracking() on r.Id equals s.RequestId
                             join i in db.PermanentIssues.AsNoTracking() on r.SubjectId equals i.Id
                             where r.SubjectType == ApprovalSubjects.PermanentIssue && demandIds.Contains(i.DemandId) && r.StatusCode == ApprovalRequestStatuses.Pending && s.DecisionCode == null
                             select new { SubjectId = i.DemandId, s.StepNo, RoleCode = db.Roles.Where(x => x.Id == s.RequiredRoleId).Select(x => x.RoleCode).FirstOrDefault() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var waiting = pending.GroupBy(x => x.SubjectId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.StepNo).First().RoleCode);

        // Last reason: the latest remark attached to a RETURNED / REJECTED decision, else the latest returned event.
        var reasons = await db.IssueEvents.AsNoTracking().Where(e => demandIds.Contains(e.DemandId) && e.Remarks != null && (e.EventCode == "RETURNED" || e.EventCode == "REJECTED" || e.EventCode == "CANCELLED" || e.EventCode == "ORDER_EXPIRED"))
            .OrderBy(e => e.OccurredAt).ToListAsync(cancellationToken).ConfigureAwait(false);
        var lastReason = reasons.GroupBy(e => e.DemandId).ToDictionary(g => g.Key, g => g.Last().Remarks);
        // A reason belongs to the demand only while it is in the state the reason explains (not after it was corrected and resent).
        static bool ShowsReason(string stage) => stage is PermanentIssueStages.Returned or PermanentIssueStages.Cancelled or PermanentIssueStages.Expired;

        // No delegate flag: nobody can currently decide the waiting step.
        var flagged = new Dictionary<Guid, bool>();
        foreach (var (p, d) in rows)
        {
            if (!waiting.TryGetValue(d.Id, out var role) || role is null)
            {
                continue;
            }

            var holders = await GetRoleHolderUserIdsAsync(role, d.UnitId, today, cancellationToken).ConfigureAwait(false);
            var absent = await db.ApproverDelegations.AsNoTracking()
                .Where(x => x.CancelledAt == null && x.FromDate <= today && x.ToDate >= today && holders.Contains(x.AbsentUserId)).ToListAsync(cancellationToken).ConfigureAwait(false);
            var available = holders.Count(h => absent.All(a => a.AbsentUserId != h)) + absent.Count(a => a.DelegateUserId != null);
            flagged[d.Id] = available == 0;
        }

        return rows.Select(r =>
        {
            var (p, d) = r;
            var person = persons[p.PersonId];
            var type = types[p.ItemTypeId];
            handovers.TryGetValue(d.Id, out var handover);
            return new PermanentIssueListItem(
                d.Id, p.Id, d.DemandNumber, d.UnitId, units.GetValueOrDefault(d.UnitId, string.Empty), p.PersonId, person.FullName, person.PersonnelNumber,
                p.ItemTypeId, type.ItemCode, type.Nomenclature, p.StageCode, d.StatusCode, p.IsUrgent, p.UrgentDueAt,
                p.IsUrgent && p.UrgentDueAt is { } due && due < now && p.StageCode is not (PermanentIssueStages.Issued or PermanentIssueStages.Accounted or PermanentIssueStages.Closed),
                p.IdenticalItemHeld, d.CreatedAt, d.SubmittedAt, d.MakerUserId, makers.GetValueOrDefault(d.MakerUserId), waiting.GetValueOrDefault(d.Id),
                flagged.GetValueOrDefault(d.Id), ShowsReason(p.StageCode) ? lastReason.GetValueOrDefault(d.Id) : null, handover?.Id, handover?.StatusCode, orders.GetValueOrDefault(d.Id));
        }).ToList();
    }
}
