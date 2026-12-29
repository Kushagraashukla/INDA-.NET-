using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Persistence and read models of W2 (daily duty issue and return). Reads are no-tracking; <c>Find…</c> return tracked entities.</summary>
internal sealed class DutyData(InventoryDbContext db, IPermanentIssueData permanentIssue, IAdministrationReader administration, IClock clock) : IDutyData
{
    private static readonly string[] LiveStatuses =
        [DutyIssueStatuses.Prepared, DutyIssueStatuses.Verified, DutyIssueStatuses.Issued, DutyIssueStatuses.HandedOver, DutyIssueStatuses.ReturnPrepared];

    public void Add(object entity) => db.Add(entity);

    public Task<DutyIndent?> FindIndentAsync(Guid id, CancellationToken cancellationToken) =>
        db.DutyIndents.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DutyIndentLine>> GetIndentLinesAsync(Guid indentId, CancellationToken cancellationToken) =>
        await db.DutyIndentLines.Where(x => x.IndentId == indentId).OrderBy(x => x.LineNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void RemoveIndentLines(IEnumerable<DutyIndentLine> lines) => db.DutyIndentLines.RemoveRange(lines);

    public Task<DutyIndentLine?> FindIndentLineAsync(Guid id, CancellationToken cancellationToken) =>
        db.DutyIndentLines.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<DutyIssueLine?> FindIssueLineAsync(Guid id, CancellationToken cancellationToken) =>
        db.DutyIssueLines.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DutyIssueLine>> GetIssueLinesAsync(Guid indentId, CancellationToken cancellationToken) =>
        await db.DutyIssueLines.Where(x => x.IndentId == indentId).OrderBy(x => x.PreparedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<DutyIssueLine?> FindLiveIssueLineBySerialAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        db.DutyIssueLines.FirstOrDefaultAsync(x => x.SerializedItemId == serializedItemId && LiveStatuses.Contains(x.StatusCode), cancellationToken);

    public Task<DutyIssueLine?> FindIssueLineByIssueDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.DutyIssueLines.FirstOrDefaultAsync(x => x.IssueDocumentId == documentId, cancellationToken);

    public Task<DutyIssueLine?> FindIssueLineByReturnDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.DutyIssueLines.FirstOrDefaultAsync(x => x.ReturnDocumentId == documentId, cancellationToken);

    public async Task<IReadOnlyList<DutyHandover>> GetHandoversAsync(Guid issueLineId, CancellationToken cancellationToken) =>
        await db.DutyHandovers.Where(x => x.IssueLineId == issueLineId).OrderBy(x => x.RecordedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<DutyHandover?> FindHandoverAsync(Guid id, CancellationToken cancellationToken) =>
        db.DutyHandovers.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<string>> FindDuplicateRequestsAsync(Guid personId, Guid itemTypeId, Guid? exceptIndentId, CancellationToken cancellationToken)
    {
        var live = new[] { DutyIndentStatuses.Draft, DutyIndentStatuses.Raised, DutyIndentStatuses.Approved, DutyIndentStatuses.Returned };
        return await (from l in db.DutyIndentLines.AsNoTracking()
                      join i in db.DutyIndents.AsNoTracking() on l.IndentId equals i.Id
                      where l.PersonId == personId && l.ItemTypeId == itemTypeId && l.StatusCode == DutyIndentLineStatuses.Open && live.Contains(i.StatusCode)
                            && (exceptIndentId == null || i.Id != exceptIndentId)
                      select i.IndentNumber).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid?> FindLookupValueIdAsync(string listCode, string valueCode, CancellationToken cancellationToken) =>
        await (from v in db.LookupValues.AsNoTracking()
               join l in db.LookupLists.AsNoTracking() on v.LookupListId equals l.Id
               where l.ListCode == listCode && v.ValueCode == valueCode
               select (Guid?)v.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DutyIssueLine>> GetDayCloseCandidatesAsync(Guid unitId, CancellationToken cancellationToken) =>
        await (from l in db.DutyIssueLines
               join i in db.DutyIndents on l.IndentId equals i.Id
               where i.UnitId == unitId && l.StatusCode != DutyIssueStatuses.Rejected && l.StatusCode != DutyIssueStatuses.Cancelled
                     && (l.DayCloseId == null || LiveStatuses.Contains(l.StatusCode))
               select l).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<DutyDayClose?> FindDayCloseAsync(Guid unitId, DateOnly date, CancellationToken cancellationToken) =>
        db.DutyDayCloses.FirstOrDefaultAsync(x => x.UnitId == unitId && x.DutyDate == date, cancellationToken);

    public Task<IReadOnlyList<Guid>> GetRoleHolderUserIdsAsync(string roleCode, Guid unitId, DateOnly date, CancellationToken cancellationToken) =>
        permanentIssue.GetRoleHolderUserIdsAsync(roleCode, unitId, date, cancellationToken);

    public Task<bool> NotificationExistsAsync(string dedupeKey, CancellationToken cancellationToken) =>
        db.Notifications.AsNoTracking().AnyAsync(x => x.DedupeKey == dedupeKey, cancellationToken);

    public async Task<(Guid? PersonId, string? Name)> FindUserPersonAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.PersonId, u.DisplayName }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return (user?.PersonId, user?.DisplayName);
    }

    // ---- read models ----------------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<DutyIndentListItem>> ListIndentsAsync(Guid? unitId, string? statusCode, Guid? raisedByUserId, CancellationToken cancellationToken)
    {
        var query = db.DutyIndents.AsNoTracking().AsQueryable();
        if (unitId is { } u)
        {
            query = query.Where(i => i.UnitId == u);
        }

        if (!string.IsNullOrWhiteSpace(statusCode))
        {
            query = query.Where(i => i.StatusCode == statusCode);
        }

        if (raisedByUserId is { } r)
        {
            query = query.Where(i => i.RaisedByUserId == r);
        }

        var rows = await query.OrderByDescending(i => i.CreatedAt).Take(500).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ToListItemsAsync(rows, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<DutyIndentListItem>> ToListItemsAsync(IReadOnlyList<DutyIndent> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToList();
        var units = await db.Units.AsNoTracking().Where(x => rows.Select(r => r.UnitId).Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct).ConfigureAwait(false);
        var users = await db.Users.AsNoTracking().Where(x => rows.Select(r => r.RaisedByUserId).Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct).ConfigureAwait(false);
        var lineCounts = await db.DutyIndentLines.AsNoTracking().Where(l => ids.Contains(l.IndentId)).GroupBy(l => l.IndentId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct).ConfigureAwait(false);
        var issue = await db.DutyIssueLines.AsNoTracking().Where(l => ids.Contains(l.IndentId) && l.StatusCode != DutyIssueStatuses.Rejected && l.StatusCode != DutyIssueStatuses.Cancelled)
            .Select(l => new { l.IndentId, l.StatusCode }).ToListAsync(ct).ConfigureAwait(false);
        var waiting = await WaitingRolesAsync(rows, ct).ConfigureAwait(false);
        return rows.Select(r => new DutyIndentListItem(
            r.Id, r.IndentNumber, r.UnitId, units.GetValueOrDefault(r.UnitId, string.Empty), r.ActivityTypeCode, r.DutyReference, r.ExpectedIssueAt, r.ExpectedReturnAt, r.StatusCode,
            users.GetValueOrDefault(r.RaisedByUserId), r.CreatedAt, r.SubmittedAt, waiting.GetValueOrDefault(r.Id), r.StatusCode == DutyIndentStatuses.Cancelled ? r.CancelReason ?? r.DecisionReason : r.DecisionReason ?? r.CancelReason, lineCounts.GetValueOrDefault(r.Id),
            issue.Count(i => i.IndentId == r.Id && i.StatusCode is DutyIssueStatuses.Issued or DutyIssueStatuses.HandedOver or DutyIssueStatuses.ReturnPrepared or DutyIssueStatuses.Returned),
            issue.Count(i => i.IndentId == r.Id && DutyIssueStatuses.IsOut(i.StatusCode)), r.IsDirect)).ToList();
    }

    private async Task<Dictionary<Guid, string>> WaitingRolesAsync(IReadOnlyList<DutyIndent> rows, CancellationToken ct)
    {
        var requestIds = rows.Where(r => r.StatusCode == DutyIndentStatuses.Raised && r.ApprovalRequestId != null).Select(r => r.ApprovalRequestId!.Value).ToList();
        if (requestIds.Count == 0)
        {
            return [];
        }

        var steps = await (from s in db.ApprovalRequestSteps.AsNoTracking()
                           join ro in db.Roles.AsNoTracking() on s.RequiredRoleId equals ro.Id
                           where requestIds.Contains(s.RequestId) && s.DecisionCode == null
                           select new { s.RequestId, s.StepNo, ro.RoleCode }).ToListAsync(ct).ConfigureAwait(false);
        var byRequest = steps.GroupBy(s => s.RequestId).ToDictionary(g => g.Key, g => g.OrderBy(s => s.StepNo).First().RoleCode);
        return rows.Where(r => r.ApprovalRequestId != null && byRequest.ContainsKey(r.ApprovalRequestId.Value)).ToDictionary(r => r.Id, r => byRequest[r.ApprovalRequestId!.Value]);
    }

    public async Task<DutyIndentDetail?> GetIndentDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var indent = await db.DutyIndents.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, cancellationToken).ConfigureAwait(false);
        if (indent is null)
        {
            return null;
        }

        var item = (await ToListItemsAsync([indent], cancellationToken).ConfigureAwait(false))[0];
        var lines = await (from l in db.DutyIndentLines.AsNoTracking()
                           join t in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals t.Id
                           join p in db.Persons.AsNoTracking() on l.PersonId equals p.Id
                           where l.IndentId == id
                           orderby l.LineNo
                           select new { l, t, p }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var issuedByLine = (await db.DutyIssueLines.AsNoTracking()
            .Where(x => x.IndentId == id && x.StatusCode != DutyIssueStatuses.Rejected && x.StatusCode != DutyIssueStatuses.Cancelled && x.StatusCode != DutyIssueStatuses.Prepared && x.StatusCode != DutyIssueStatuses.Verified)
            .Select(x => new { x.IndentLineId, x.Quantity }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(x => x.IndentLineId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var lineViews = lines.Select(x => new DutyIndentLineView(
            x.l.Id, x.l.LineNo, x.t.Id, x.t.ItemCode, x.t.Nomenclature, x.t.IsSerialized, x.p.Id, x.p.FullName, x.p.PersonnelNumber, x.l.RequestedQuantity, x.l.ApprovedQuantity,
            issuedByLine.GetValueOrDefault(x.l.Id), x.l.ActivityDescription, x.l.StatusCode)).ToList();
        IReadOnlyList<IssueStageView> stages = [];
        if (indent.ApprovalRequestId is { } requestId)
        {
            stages = (await (from s in db.ApprovalRequestSteps.AsNoTracking()
                             join ro in db.Roles.AsNoTracking() on s.RequiredRoleId equals ro.Id into roles
                             from ro in roles.DefaultIfEmpty()
                             join u in db.Users.AsNoTracking() on s.DecidedByUserId equals u.Id into users
                             from u in users.DefaultIfEmpty()
                             where s.RequestId == requestId
                             orderby s.StepNo
                             select new IssueStageView(s.StepNo, s.StepActionCode, ro == null ? null : ro.RoleCode, s.DecisionCode, u == null ? null : u.DisplayName, s.DecidedAt, s.Remarks))
                .ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        var issueLines = await ListIssueLinesAsync(null, null, id, cancellationToken).ConfigureAwait(false);
        var actions = indent.StatusCode switch
        {
            DutyIndentStatuses.Draft or DutyIndentStatuses.Returned => new[] { "EDIT", "SUBMIT", "CANCEL" },
            DutyIndentStatuses.Approved => new[] { "PREPARE_ISSUE", "CANCEL" },
            _ => Array.Empty<string>(),
        };
        return new DutyIndentDetail(item, indent.Remarks, indent.AuthorityReference, indent.DecisionReason, indent.CancelReason, lineViews, stages, issueLines, actions);
    }

    public async Task<IReadOnlyList<DutyIssueLineView>> ListIssueLinesAsync(Guid? unitId, IReadOnlyCollection<string>? statuses, Guid? indentId, CancellationToken cancellationToken)
    {
        var query = from l in db.DutyIssueLines.AsNoTracking() join i in db.DutyIndents.AsNoTracking() on l.IndentId equals i.Id select new { l, i };
        if (unitId is { } u)
        {
            query = query.Where(x => x.i.UnitId == u);
        }

        if (indentId is { } ind)
        {
            query = query.Where(x => x.i.Id == ind);
        }

        if (statuses is { Count: > 0 })
        {
            query = query.Where(x => statuses.Contains(x.l.StatusCode));
        }

        var rows = await query.OrderByDescending(x => x.l.PreparedAt).Take(1000).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(rows.Select(r => (r.l, r.i)).ToList(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<DutyIssueLineView?> GetIssueLineViewAsync(Guid id, CancellationToken cancellationToken)
    {
        var line = await db.DutyIssueLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellationToken).ConfigureAwait(false);
        if (line is null)
        {
            return null;
        }

        var indent = await db.DutyIndents.AsNoTracking().FirstAsync(i => i.Id == line.IndentId, cancellationToken).ConfigureAwait(false);
        return (await ProjectAsync([(line, indent)], cancellationToken).ConfigureAwait(false))[0];
    }

    private async Task<IReadOnlyList<DutyIssueLineView>> ProjectAsync(IReadOnlyList<(DutyIssueLine Line, DutyIndent Indent)> rows, CancellationToken ct)
    {
        var lines = rows.Select(r => r.Line).ToList();
        var userIds = lines.SelectMany(l => new[] { l.PreparedByUserId, l.VerifiedByUserId, l.AcknowledgementRecordedByUserId, l.ReturnedByUserId, l.ReturnVerifiedByUserId }).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var personIds = lines.Select(l => l.PersonId).Concat(lines.Where(l => l.AcknowledgedPersonId != null).Select(l => l.AcknowledgedPersonId!.Value)).Distinct().ToList();
        var itemIds = lines.Select(l => l.ItemTypeId).Distinct().ToList();
        var serialIds = lines.Where(l => l.SerializedItemId != null).Select(l => l.SerializedItemId!.Value).Distinct().ToList();
        var lotIds = lines.Where(l => l.LotId != null).Select(l => l.LotId!.Value).Distinct().ToList();
        var docIds = lines.Select(l => l.IssueDocumentId).Distinct().ToList();
        var defectIds = lines.Where(l => l.DefectId != null).Select(l => l.DefectId!.Value).Distinct().ToList();
        var discIds = lines.Where(l => l.DiscrepancyId != null).Select(l => l.DiscrepancyId!.Value).Distinct().ToList();
        var unitIds = rows.Select(r => r.Indent.UnitId).Distinct().ToList();
        var lineIds = lines.Select(l => l.Id).ToList();

        var users = await db.Users.AsNoTracking().Where(x => userIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct).ConfigureAwait(false);
        var persons = await db.Persons.AsNoTracking().Where(x => personIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => new { x.FullName, x.PersonnelNumber }, ct).ConfigureAwait(false);
        var items = await db.ItemTypes.AsNoTracking().Where(x => itemIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nomenclature, ct).ConfigureAwait(false);
        var serials = await db.SerializedItems.AsNoTracking().Where(x => serialIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.SerialNumber, ct).ConfigureAwait(false);
        var lots = await db.Lots.AsNoTracking().Where(x => lotIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.LotNumber, ct).ConfigureAwait(false);
        var docs = await db.Documents.AsNoTracking().Where(x => docIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => new { x.DocumentNumber, x.StatusCode }, ct).ConfigureAwait(false);
        var defects = await db.Defects.AsNoTracking().Where(x => defectIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => new { x.DefectNumber, x.StatusCode }, ct).ConfigureAwait(false);
        var discs = await db.Discrepancies.AsNoTracking().Where(x => discIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DiscrepancyNumber, ct).ConfigureAwait(false);
        var units = await db.Units.AsNoTracking().Where(x => unitIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct).ConfigureAwait(false);
        var handovers = (await db.DutyHandovers.AsNoTracking().Where(h => lineIds.Contains(h.IssueLineId)).OrderBy(h => h.RecordedAt).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(h => h.IssueLineId).ToDictionary(g => g.Key, g => g.Last().ToPersonId);
        var handoverNames = await db.Persons.AsNoTracking().Where(x => handovers.Values.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.FullName, ct).ConfigureAwait(false);

        var cutoff = DutyRules.ParseCutoff(await administration.GetSettingValueAsync(SettingKeys.DutyReturnCutoffTime, ct).ConfigureAwait(false));
        var offset = await administration.GetUtcOffsetAsync(ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        string? UserName(Guid? id) => id is { } v ? users.GetValueOrDefault(v) : null;

        return rows.Select(r =>
        {
            var l = r.Line;
            var person = persons.GetValueOrDefault(l.PersonId);
            var overdue = cutoff is { } c && r.Indent.ActivityTypeCode != DutyActivityTypes.Training && DutyIssueStatuses.IsOut(l.StatusCode) && l.IssuedAt is { } at && now >= DutyRules.DueAt(at, c, offset);
            var doc = docs.GetValueOrDefault(l.IssueDocumentId);
            var defect = l.DefectId is { } d ? defects.GetValueOrDefault(d) : null;
            return new DutyIssueLineView(
                l.Id, r.Indent.Id, r.Indent.IndentNumber, r.Indent.ActivityTypeCode, l.IndentLineId, r.Indent.UnitId, units.GetValueOrDefault(r.Indent.UnitId, string.Empty), l.PersonId,
                person?.FullName ?? string.Empty, person?.PersonnelNumber ?? string.Empty, l.ItemTypeId, items.GetValueOrDefault(l.ItemTypeId, string.Empty), l.SerializedItemId,
                l.SerializedItemId is { } s ? serials.GetValueOrDefault(s) : null, l.LotId, l.LotId is { } lot ? lots.GetValueOrDefault(lot) : null, l.Quantity, l.ReturnedQuantity,
                l.StatusCode, l.IssueDocumentId, doc?.DocumentNumber, UserName(l.PreparedByUserId), l.PreparedAt, UserName(l.VerifiedByUserId), l.VerifiedAt, l.VerifyRemarks, l.IssuedAt,
                l.AcknowledgedPersonId is { } ap ? persons.GetValueOrDefault(ap)?.FullName : null, l.AcknowledgedAt, UserName(l.AcknowledgementRecordedByUserId), UserName(l.ReturnedByUserId),
                l.ReturnedAt, UserName(l.ReturnVerifiedByUserId), l.ReturnVerifiedAt, l.ReturnConditionCode, l.ConditionRemarks, l.DefectId, defect?.DefectNumber, defect?.StatusCode,
                l.MismatchSerialNumber, l.MismatchAt, l.MismatchCount, l.DispositionCode, l.DispositionReason, l.DiscrepancyId is { } dc ? discs.GetValueOrDefault(dc) : null,
                handovers.TryGetValue(l.Id, out var to) ? handoverNames.GetValueOrDefault(to) : null, overdue, l.RejectReason, doc?.StatusCode == "SUBMITTED", l.IsDirect);
        }).ToList();
    }

    public async Task<IReadOnlyList<DutyAvailableSerial>> ListAvailableSerialsAsync(Guid unitId, Guid itemTypeId, CancellationToken cancellationToken)
    {
        var scope = (await HierarchyQueries.UnitAncestorsAsync(db, unitId, cancellationToken).ConfigureAwait(false)).Append(unitId).ToList();
        var busy = LiveStatuses;
        return await (from h in db.Holdings.AsNoTracking()
                      join s in db.SerializedItems.AsNoTracking() on h.SerializedItemId equals s.Id
                      join st in db.Stores.AsNoTracking() on h.StoreId equals st.Id
                      where h.ItemTypeId == itemTypeId && h.PresenceCode == HoldingPresences.InStore && h.Quantity > 0 && h.AssignedPersonId == null && h.AssignedTeamId == null
                            && s.ServiceabilityCode == Serviceabilities.Serviceable && s.ChargeStatusCode == ChargeStatuses.OnCharge && scope.Contains(st.UnitId)
                            && !db.IssueReservations.Any(r => r.SerializedItemId == s.Id && r.StateCode == ReservationStates.Active)
                            && !db.DutyIssueLines.Any(l => l.SerializedItemId == s.Id && busy.Contains(l.StatusCode))
                      orderby s.SerialNumber
                      select new DutyAvailableSerial(s.Id, s.SerialNumber, st.Id, st.Name)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<DutyScannedWeapon?> FindScannedWeaponAsync(Guid unitId, string assetId, CancellationToken cancellationToken)
    {
        var scope = (await HierarchyQueries.UnitAncestorsAsync(db, unitId, cancellationToken).ConfigureAwait(false)).Append(unitId).ToList();
        var key = assetId.ToUpperInvariant();
        return await (from s in db.SerializedItems.AsNoTracking()
                      join h in db.Holdings.AsNoTracking() on s.Id equals h.SerializedItemId
                      join st in db.Stores.AsNoTracking() on h.StoreId equals st.Id
                      join t in db.ItemTypes.AsNoTracking() on s.ItemTypeId equals t.Id
                      join c in db.ItemCategories.AsNoTracking() on t.CategoryId equals c.Id
                      where s.AssetId != null && s.AssetId!.ToUpper() == key && h.Quantity > 0 && scope.Contains(st.UnitId)
                      select new DutyScannedWeapon(s.Id, s.AssetId!, t.Id, t.Nomenclature, c.Name, s.SerialNumber, st.Name, h.PresenceCode,
                          s.ServiceabilityCode, h.AssignedPersonId != null || h.AssignedTeamId != null)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DutyAvailableLot>> ListAvailableLotsAsync(Guid unitId, Guid itemTypeId, CancellationToken cancellationToken)
    {
        var scope = (await HierarchyQueries.UnitAncestorsAsync(db, unitId, cancellationToken).ConfigureAwait(false)).Append(unitId).ToList();
        return await (from h in db.Holdings.AsNoTracking()
                      join l in db.Lots.AsNoTracking() on h.LotId equals l.Id
                      join st in db.Stores.AsNoTracking() on h.StoreId equals st.Id
                      where h.ItemTypeId == itemTypeId && h.PresenceCode == HoldingPresences.InStore && h.Quantity > 0 && h.AssignedPersonId == null && h.AssignedTeamId == null && scope.Contains(st.UnitId)
                      orderby l.LotNumber
                      select new DutyAvailableLot(l.Id, l.LotNumber, h.Quantity, st.Id, st.Name)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DutyHandoverView>> ListHandoversAsync(Guid? unitId, Guid? issueLineId, CancellationToken cancellationToken)
    {
        var rows = await (from h in db.DutyHandovers.AsNoTracking()
                          join l in db.DutyIssueLines.AsNoTracking() on h.IssueLineId equals l.Id
                          join i in db.DutyIndents.AsNoTracking() on l.IndentId equals i.Id
                          join t in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals t.Id
                          join f in db.Persons.AsNoTracking() on h.FromPersonId equals f.Id
                          join to in db.Persons.AsNoTracking() on h.ToPersonId equals to.Id
                          join s in db.SerializedItems.AsNoTracking() on h.SerializedItemId equals s.Id into serials
                          from s in serials.DefaultIfEmpty()
                          join rb in db.Users.AsNoTracking() on h.RecordedByUserId equals rb.Id
                          join vb in db.Users.AsNoTracking() on h.VerifiedByUserId equals vb.Id into verifiers
                          from vb in verifiers.DefaultIfEmpty()
                          where (unitId == null || i.UnitId == unitId) && (issueLineId == null || h.IssueLineId == issueLineId)
                          orderby h.RecordedAt descending
                          select new DutyHandoverView(h.Id, h.IssueLineId, i.IndentNumber, s == null ? null : s.SerialNumber, t.Nomenclature, f.FullName, to.FullName, h.HandoverAt, h.Reason,
                              rb.DisplayName, h.RecordedAt, vb == null ? null : vb.DisplayName, h.VerifiedAt)).Take(500).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows;
    }

    public async Task<IReadOnlyList<DutyDayCloseView>> ListDayClosesAsync(Guid? unitId, CancellationToken cancellationToken) =>
        await (from c in db.DutyDayCloses.AsNoTracking()
               join u in db.Units.AsNoTracking() on c.UnitId equals u.Id
               join b in db.Users.AsNoTracking() on c.ClosedByUserId equals b.Id
               where unitId == null || c.UnitId == unitId
               orderby c.DutyDate descending
               select new DutyDayCloseView(c.Id, c.UnitId, u.Name, c.DutyDate, b.DisplayName, c.ClosedAt, c.TotalIssueLines, c.ReturnedLines, c.OutstandingLines, c.HandoverLines,
                   c.DamagedLines, c.ExceptionCount, c.Summary)).Take(200).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DutyDayCloseView?> GetDayCloseAsync(Guid id, CancellationToken cancellationToken) =>
        await (from c in db.DutyDayCloses.AsNoTracking()
               join u in db.Units.AsNoTracking() on c.UnitId equals u.Id
               join b in db.Users.AsNoTracking() on c.ClosedByUserId equals b.Id
               where c.Id == id
               select new DutyDayCloseView(c.Id, c.UnitId, u.Name, c.DutyDate, b.DisplayName, c.ClosedAt, c.TotalIssueLines, c.ReturnedLines, c.OutstandingLines, c.HandoverLines,
                   c.DamagedLines, c.ExceptionCount, c.Summary)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DutyIssueLineView>> ListDayCloseLinesAsync(Guid dayCloseId, CancellationToken cancellationToken)
    {
        var rows = await (from l in db.DutyIssueLines.AsNoTracking() join i in db.DutyIndents.AsNoTracking() on l.IndentId equals i.Id where l.DayCloseId == dayCloseId select new { l, i })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ProjectAsync(rows.Select(r => (r.l, r.i)).ToList(), cancellationToken).ConfigureAwait(false);
    }

    public Task<int> CountApprovedIndentsAsync(Guid unitId, CancellationToken cancellationToken) =>
        db.DutyIndents.AsNoTracking().CountAsync(i => i.UnitId == unitId && i.StatusCode == DutyIndentStatuses.Approved, cancellationToken);

    public async Task<int> CountOpenDutyDiscrepanciesAsync(Guid unitId, CancellationToken cancellationToken) =>
        await db.Discrepancies.AsNoTracking().CountAsync(
            d => d.UnitId == unitId && d.SourceCode == DiscrepancySources.DutyReturn && d.StatusCode != DiscrepancyStatuses.Resolved && d.StatusCode != DiscrepancyStatuses.Cancelled,
            cancellationToken).ConfigureAwait(false);
}
