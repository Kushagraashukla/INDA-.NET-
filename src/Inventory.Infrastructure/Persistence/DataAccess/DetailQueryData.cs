using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>No-tracking, projected reads for the detail queries.</summary>
internal sealed class DetailQueryData(InventoryDbContext db) : IDetailQueryData
{
    public async Task<IReadOnlyList<ProfileGrant>> ActiveGrantsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken)
    {
        var grants = await (from ur in db.UserRoles.AsNoTracking()
                            join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                            where ur.UserId == userId && r.IsActive && ur.ValidFrom <= today && (ur.ValidTo == null || ur.ValidTo >= today)
                            select new { ur.Id, ur.RoleId, r.RoleCode, r.Name, r.PortalCode, ur.ScopeUnitId, ur.IncludeSubunits, ur.ValidFrom, ur.ValidTo })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var roleIds = grants.Select(g => g.RoleId).Distinct().ToList();
        var permissions = (await (from rp in db.RolePermissions.AsNoTracking()
                                  join p in db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                                  where roleIds.Contains(rp.RoleId)
                                  select new { rp.RoleId, p.PermissionCode }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(x => x.RoleId, x => x.PermissionCode);
        return [.. grants.Select(g => new ProfileGrant(g.RoleCode, g.Name, g.ScopeUnitId, g.IncludeSubunits, g.ValidFrom, g.ValidTo, [.. permissions[g.RoleId].Order(StringComparer.Ordinal)], g.Id, g.PortalCode))];
    }

    public async Task<PersonProfileView?> PersonProfileAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await db.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.Id == personId, cancellationToken).ConfigureAwait(false);
        if (person is null)
        {
            return null;
        }

        var postings = await (from p in db.Postings.AsNoTracking()
                              join u in db.Units.AsNoTracking() on p.UnitId equals u.Id
                              where p.PersonId == personId
                              orderby p.FromDate descending, p.Id descending
                              select new PostingView(p.UnitId, u.Name, p.PostingTypeCode, p.FromDate, p.ToDate))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var holdings = await (from h in db.Holdings.AsNoTracking()
                              join i in db.ItemTypes.AsNoTracking() on h.ItemTypeId equals i.Id
                              where h.AssignedPersonId == personId
                              orderby i.Nomenclature
                              select new HeldItemView(
                                  h.ItemTypeId, i.ItemCode, i.Nomenclature,
                                  db.SerializedItems.Where(s => s.Id == h.SerializedItemId).Select(s => s.SerialNumber).FirstOrDefault(),
                                  db.Lots.Where(l => l.Id == h.LotId).Select(l => l.LotNumber).FirstOrDefault(),
                                  h.PresenceCode, h.Quantity))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var history = await (from l in db.DocumentLines.AsNoTracking()
                             join d in db.Documents.AsNoTracking() on l.DocumentId equals d.Id
                             join i in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals i.Id
                             where l.PersonId == personId && d.StatusCode == Domain.Modules.Transactions.DocumentStatuses.Posted
                             orderby d.EffectiveAt descending
                             select new CustodyEventView(
                                 d.Id, d.DocumentNumber, d.DocumentKindCode, d.EffectiveAt, i.Nomenclature,
                                 db.SerializedItems.Where(s => s.Id == l.SerializedItemId).Select(s => s.SerialNumber).FirstOrDefault(), l.Quantity))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var request = await db.ApprovalRequests.AsNoTracking()
            .Where(a => a.SubjectType == Domain.Modules.Approvals.ApprovalSubjects.Person && a.SubjectId == personId)
            .OrderByDescending(a => a.SubmittedAt).ThenByDescending(a => a.Id).Select(a => new { a.Id, a.StatusCode })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var current = postings.FirstOrDefault(p => p.PostingTypeCode == Domain.Modules.Personnel.PostingTypes.Posted && p.ToDate == null);
        return new PersonProfileView(
            person.Id, person.PersonnelNumber, person.FullName, person.FullNameLocal, person.RankValueId, person.StatusCode, person.Remarks, current?.UnitId,
            request?.StatusCode, request?.Id, postings, holdings, history);
    }

    public async Task<IReadOnlyList<TeamListItem>> TeamsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await db.Teams.AsNoTracking().Where(t => units.Contains(t.UnitId)).OrderBy(t => t.Name)
            .Select(t => new TeamListItem(t.Id, t.UnitId, t.TeamCode, t.Name, t.LeaderPersonId, t.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InspectionTypeListItem>> InspectionTypesAsync(CancellationToken cancellationToken) =>
        await db.InspectionTypes.AsNoTracking().OrderBy(t => t.Name)
            .Select(t => new InspectionTypeListItem(t.Id, t.TypeCode, t.Name, t.NameLocal, t.FrequencyMonths, t.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TemplateView>> TemplatesAsync(CancellationToken cancellationToken)
    {
        var templates = await db.ChecklistTemplates.AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = (await db.ChecklistItems.AsNoTracking().OrderBy(i => i.ItemNo).ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(i => i.TemplateId);
        return [.. templates.Select(t => new TemplateView(t.Id, t.TemplateCode, t.VersionNo, t.InspectionTypeId, t.ItemCategoryId, t.Name, t.StatusCode, t.EffectiveFrom,
            [.. items[t.Id].Select(i => new ChecklistItemView(i.Id, i.ItemNo, i.ParameterText, i.ParameterTextLocal, i.ResponseTypeCode, i.IsMandatory))]))];
    }

    public async Task<IReadOnlyList<ScheduleListItem>> SchedulesAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await db.InspectionSchedules.AsNoTracking().Where(s => units.Contains(s.UnitId)).OrderBy(s => s.NextDueDate)
            .Select(s => new ScheduleListItem(s.Id, s.InspectionTypeId, s.UnitId, s.StoreId, s.ItemCategoryId, s.NextDueDate, s.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<InspectionDetail?> InspectionAsync(Guid inspectionId, CancellationToken cancellationToken)
    {
        var i = await db.Inspections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == inspectionId, cancellationToken).ConfigureAwait(false);
        if (i is null)
        {
            return null;
        }

        var items = await db.InspectionItems.AsNoTracking().Where(x => x.InspectionId == inspectionId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var itemIds = items.Select(x => x.Id).ToList();
        var responses = (await db.InspectionResponses.AsNoTracking().Where(r => itemIds.Contains(r.InspectionItemId)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(r => r.InspectionItemId);

        var unitName = await db.Units.AsNoTracking().Where(u => u.Id == i.UnitId).Select(u => u.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? i.UnitId.ToString();
        var typeName = await db.InspectionTypes.AsNoTracking().Where(t => t.Id == i.InspectionTypeId).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty;
        var storeName = i.StoreId is { } sid
            ? await db.Stores.AsNoTracking().Where(s => s.Id == sid).Select(s => s.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var templateName = i.TemplateId is { } tid
            ? await db.ChecklistTemplates.AsNoTracking().Where(t => t.Id == tid).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var scheduleDue = i.ScheduleId is { } schedId
            ? await db.InspectionSchedules.AsNoTracking().Where(s => s.Id == schedId).Select(s => (DateOnly?)s.NextDueDate).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;

        var recordedByName = await db.Users.AsNoTracking().Where(u => u.Id == i.RecordedByUserId)
            .Select(u => u.DisplayName != "" ? u.DisplayName : u.Username).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? i.RecordedByUserId.ToString()[..8];
        var personIds = new[] { i.InspectorPersonId, i.SupervisorPersonId }.Where(p => p.HasValue).Select(p => p!.Value).Distinct().ToList();
        var personNames = personIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Persons.AsNoTracking().Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.FullName, cancellationToken).ConfigureAwait(false);
        var inspectorName = i.InspectorPersonId is { } inspPid ? personNames.GetValueOrDefault(inspPid) : null;
        var supervisorName = i.SupervisorPersonId is { } supPid ? personNames.GetValueOrDefault(supPid) : null;

        ApprovalRequestDetail? approval = i.ApprovalRequestId is { } aid
            ? await ApprovalRequestAsync(aid, cancellationToken).ConfigureAwait(false)
            : null;
        var approvalSteps = approval?.Steps ?? [];
        var decidedStep = approvalSteps.LastOrDefault(s => !string.IsNullOrWhiteSpace(s.DecidedByName));
        var submittedByName = approval?.Request.MakerName ?? (i.StatusCode != InspectionStatuses.Draft ? recordedByName : null);
        var submittedAt = approval?.Request.SubmittedAt ?? (i.StatusCode != InspectionStatuses.Draft ? i.InspectedAt : null);
        var decidedByName = decidedStep?.DecidedByName
            ?? (i.ApprovalRequestId is null && i.StatusCode == InspectionStatuses.Approved ? "Auto-approved (no approval rule required)" : null);

        var obsRows = await db.ReviewActions.AsNoTracking()
            .Where(a => a.InspectionId == inspectionId && a.KindCode == ReviewActionKinds.Observation)
            .OrderBy(a => a.TargetDate)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var obsPersonIds = obsRows.Select(a => a.OwnerPersonId).Distinct().ToList();
        var obsUserIds = obsRows.Select(a => a.RecordedByUserId)
            .Concat(obsRows.Where(a => a.ReviewedByUserId != null).Select(a => a.ReviewedByUserId!.Value))
            .Distinct().ToList();
        var obsRecordIds = obsRows.Select(a => a.Id.ToString().ToUpperInvariant()).ToList();
        var obsPersons = obsPersonIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Persons.AsNoTracking().Where(p => obsPersonIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.FullName, cancellationToken).ConfigureAwait(false);
        var obsUsers = obsUserIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => obsUserIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        var obsReopens = obsRecordIds.Count == 0
            ? []
            : await db.AuditEntries.AsNoTracking()
                .Where(e => e.TableName == "rec_review_action" && obsRecordIds.Contains(e.RecordId) && e.ChangesJson.Contains("REOPENED"))
                .OrderByDescending(e => e.OccurredAt)
                .Select(e => new { e.RecordId, e.Reason })
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        var reopenLookup = obsReopens.ToLookup(e => e.RecordId, StringComparer.OrdinalIgnoreCase);

        var observations = obsRows.Select(a =>
        {
            var reopens = reopenLookup[a.Id.ToString().ToUpperInvariant()].ToList();
            return new ReviewActionListItem(
                a.Id, a.ActionNumber, a.UnitId, a.ReviewMonth, a.KindCode, a.Observation, a.Risk, a.Decision,
                a.OwnerPersonId, obsPersons.GetValueOrDefault(a.OwnerPersonId, a.OwnerPersonId.ToString()[..8]),
                a.TargetDate, a.StatusCode, ObservationStates.Of(a.StatusCode, a.ReviewedAt),
                a.RecordedAt, obsUsers.GetValueOrDefault(a.RecordedByUserId, a.RecordedByUserId.ToString()[..8]),
                a.CompletedAt, a.CompletionRemarks,
                a.InspectionId, i.InspectionNumber,
                a.ReviewedByUserId is { } rid ? obsUsers.GetValueOrDefault(rid) : null, a.ReviewedAt,
                0, reopens.Count, reopens.FirstOrDefault()?.Reason, a.RecordedByUserId);
        }).ToList();

        // Build step-by-step workflow trail (what is done and what is next).
        var trail = new List<InspectionTrailStep>();
        var stepNo = 1;
        trail.Add(new InspectionTrailStep(
            stepNo++,
            "Inspection opened",
            "DONE",
            recordedByName,
            i.CreatedAt,
            string.IsNullOrWhiteSpace(templateName) ? $"Type: {typeName}" : $"Type: {typeName} Â· Checklist: {templateName}"));

        trail.Add(new InspectionTrailStep(
            stepNo++,
            "Items & checklist recorded",
            items.Count > 0 ? "DONE" : "NEXT",
            items.Count > 0 ? recordedByName : null,
            items.Count > 0 ? i.InspectedAt : null,
            items.Count > 0
                ? $"{items.Count} item(s) recorded ({items.Count(x => x.ResultCode == "SATISFACTORY")} satisfactory, {items.Count(x => x.ResultCode == "DEFECTIVE")} defective)."
                : "Record at least one item and answer all mandatory SOP checklist questions."));

        var submitted = i.StatusCode != InspectionStatuses.Draft;
        trail.Add(new InspectionTrailStep(
            stepNo++,
            "Submitted for approval",
            submitted ? "DONE" : items.Count > 0 ? "NEXT" : "PENDING",
            submitted ? submittedByName : null,
            submitted ? submittedAt : null,
            submitted
                ? approval is null ? "Submitted and processed directly (no approval chain configured)." : $"Approval status: {approval.Request.StatusCode}"
                : "Click 'Send for approval' once all items are recorded."));

        if (approvalSteps.Count > 0)
        {
            foreach (var s in approvalSteps)
            {
                var roleLabel = string.IsNullOrWhiteSpace(s.RequiredRoleName) ? s.RequiredRoleCode : $"{s.RequiredRoleName} ({s.RequiredRoleCode})";
                var state = s.DecisionCode switch
                {
                    "APPROVED" => "DONE",
                    "REJECTED" or "RETURNED" => "BLOCKED",
                    _ when submitted && i.StatusCode == InspectionStatuses.Submitted =>
                        approvalSteps.FirstOrDefault(x => x.DecisionCode is null || x.DecisionCode == "PENDING")?.StepNo == s.StepNo ? "NEXT" : "PENDING",
                    _ => "PENDING",
                };
                trail.Add(new InspectionTrailStep(
                    stepNo++,
                    $"Approval step {s.StepNo}: {s.StepActionCode ?? "Approve"} â€” {roleLabel}",
                    state,
                    s.DecidedByName,
                    s.DecidedAt,
                    s.DecisionCode is null or "PENDING"
                        ? $"Waiting for {roleLabel} decision."
                        : string.IsNullOrWhiteSpace(s.Remarks) ? $"Decision: {s.DecisionCode}" : $"Decision: {s.DecisionCode} â€” {s.Remarks}"));
            }
        }
        else
        {
            var decisionState = i.StatusCode switch
            {
                InspectionStatuses.Approved => "DONE",
                InspectionStatuses.Rejected => "BLOCKED",
                InspectionStatuses.Submitted => "NEXT",
                _ => "PENDING",
            };
            trail.Add(new InspectionTrailStep(
                stepNo++,
                "Approval decision",
                decisionState,
                decidedByName,
                approval?.Request.CompletedAt ?? (i.StatusCode == InspectionStatuses.Approved ? i.InspectedAt : null),
                i.StatusCode switch
                {
                    InspectionStatuses.Approved => "Approved â€” schedule next due date updated if linked.",
                    InspectionStatuses.Rejected => "Inspection was rejected. Review remarks and open a fresh inspection if required.",
                    InspectionStatuses.Submitted => "Waiting for approving authority decision.",
                    _ => "Available after the inspection is submitted.",
                }));
        }

        var openCount = observations.Count(o => o.ObservationState == ObservationStates.Open);
        var awaitingCount = observations.Count(o => o.ObservationState == ObservationStates.AwaitingReview);
        var closedCount = observations.Count(o => o.ObservationState == ObservationStates.Closed);
        var obsState = observations.Count == 0
            ? (i.StatusCode == InspectionStatuses.Approved ? "NEXT" : "PENDING")
            : openCount > 0 || awaitingCount > 0 ? "NEXT" : "DONE";
        trail.Add(new InspectionTrailStep(
            stepNo++,
            "Annexure C observations & corrective action",
            obsState,
            observations.FirstOrDefault()?.RecordedByName,
            observations.FirstOrDefault()?.RecordedAt,
            observations.Count == 0
                ? "No observations linked yet. Record any findings with risk, owner, and due date (optional if none found)."
                : $"{observations.Count} observation(s): {openCount} open Â· {awaitingCount} awaiting review Â· {closedCount} closed."));

        var closureState = observations.Count > 0 && openCount == 0 && awaitingCount == 0 && i.StatusCode == InspectionStatuses.Approved
            ? "DONE"
            : awaitingCount > 0 ? "NEXT" : "PENDING";
        trail.Add(new InspectionTrailStep(
            stepNo,
            "Reviewing authority closure & monthly review (Annex E)",
            closureState,
            observations.FirstOrDefault(o => o.ReviewedByName is not null)?.ReviewedByName,
            observations.Where(o => o.ReviewedAt is not null).Select(o => o.ReviewedAt).Max(),
            observations.Count == 0
                ? "Track periodic observations in the monthly 2IC + Quartermaster review (Annex E)."
                : closureState == "DONE"
                    ? "All linked observations closed and reviewed."
                    : awaitingCount > 0
                        ? $"{awaitingCount} observation(s) waiting for reviewing authority acceptance or reopen."
                        : "Waiting for owners to upload evidence and report corrective action done."));

        var overview = new InspectionOverview(
            unitName, typeName, storeName, templateName, scheduleDue, i.CreatedAt, recordedByName,
            inspectorName, supervisorName, submittedByName, submittedAt,
            approval?.Request.CompletedAt, approval?.Request.StatusCode, decidedByName,
            approvalSteps, observations, trail);

        return new InspectionDetail(
            new InspectionListItem(i.Id, i.InspectionNumber, i.InspectionTypeId, i.UnitId, i.StoreId, i.InspectedAt, i.StatusCode),
            i.TemplateId, i.ScheduleId, i.InspectorPersonId, i.SourceReference, i.Remarks, i.ApprovalRequestId,
            [.. items.Select(x => new InspectionItemView(x.Id, x.SerializedItemId, x.LotId, x.ResultCode, x.Remarks,
                [.. responses[x.Id].Select(r => new InspectionResponseView(r.ChecklistItemId, r.ResponseCode, r.ResponseText, r.Remarks))]))],
            overview);
    }

    public async Task<VerificationDetail?> VerificationAsync(Guid verificationId, CancellationToken cancellationToken)
    {
        var v = await db.Verifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == verificationId, cancellationToken).ConfigureAwait(false);
        if (v is null)
        {
            return null;
        }

        var isAnnual = VerificationModes.IsAnnual(v.Remarks);
        var isBlind = VerificationModes.IsBlindCount(v.Remarks);
        var hideBook = isBlind && v.StatusCode == VerificationStatuses.Open;

        var rawCounts = await db.CountLines.AsNoTracking().Where(c => c.VerificationId == verificationId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var counts = rawCounts.Select(c => new CountLineView(
            c.Id, c.ItemTypeId, c.SerializedItemId, c.LotId, hideBook ? 0 : c.BookQuantity, c.CountedQuantity, c.Remarks, hideBook)).ToList();
        var members = await db.VerificationMembers.AsNoTracking().Where(m => m.VerificationId == verificationId)
            .Select(m => new VerificationMemberView(m.PersonId, m.MemberRole)).ToListAsync(cancellationToken).ConfigureAwait(false);

        IReadOnlyList<DiscrepancyListItem>? discrepancies = null;
        if (v.StatusCode != VerificationStatuses.Open && rawCounts.Count > 0)
        {
            var lineIds = rawCounts.Select(c => c.Id).ToList();
            discrepancies = await db.Discrepancies.AsNoTracking()
                .Where(d => d.SourceCountLineId != null && lineIds.Contains(d.SourceCountLineId.Value))
                .OrderBy(d => d.DiscrepancyNumber)
                .Select(d => new DiscrepancyListItem(
                    d.Id, d.DiscrepancyNumber, d.DiscrepancyTypeCode, d.UnitId, d.StoreId, d.ItemTypeId,
                    d.SerializedItemId, d.QuantityDifference, d.DetectedAt, d.StatusCode, d.ResolutionCode))
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }

        return new VerificationDetail(
            new VerificationListItem(v.Id, v.VerificationNumber, v.UnitId, v.StoreId, v.StartedAt, v.CompletedAt, v.StatusCode),
            v.SourceReference, VerificationModes.Strip(v.Remarks), counts, members, isAnnual, isBlind, discrepancies);
    }

    public async Task<VerificationCountSheetData?> VerificationCountSheetAsync(Guid verificationId, bool blind, CancellationToken cancellationToken)
    {
        var detail = await VerificationAsync(verificationId, cancellationToken).ConfigureAwait(false);
        if (detail is null)
        {
            return null;
        }

        var v = detail.Verification;
        var unitName = await db.Units.AsNoTracking().Where(u => u.Id == v.UnitId).Select(u => u.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? v.UnitId.ToString();
        var storeName = v.StoreId is { } sid
            ? await db.Stores.AsNoTracking().Where(s => s.Id == sid).Select(s => s.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var memberIds = detail.Members.Select(m => m.PersonId).ToList();
        var persons = memberIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Persons.AsNoTracking().Where(p => memberIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.FullName, cancellationToken).ConfigureAwait(false);
        var memberNames = detail.Members.Select(m =>
            $"{persons.GetValueOrDefault(m.PersonId, m.PersonId.ToString()[..8])}{(string.IsNullOrWhiteSpace(m.MemberRole) ? string.Empty : $" ({m.MemberRole})")}").ToList();

        var itemTypes = await db.ItemTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => (t.ItemCode, t.Nomenclature), cancellationToken).ConfigureAwait(false);
        var serials = await db.SerializedItems.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.SerialNumber, cancellationToken).ConfigureAwait(false);
        var lots = await db.Lots.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.LotNumber, cancellationToken).ConfigureAwait(false);

        var rawCounts = await db.CountLines.AsNoTracking().Where(c => c.VerificationId == verificationId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var lines = new List<CountSheetLine>();

        if (v.StatusCode == VerificationStatuses.Open)
        {
            // Include every holding in scope so counters can tick off items physically on the ground.
            var holdingsQuery = db.Holdings.AsNoTracking().Where(h => h.Quantity != 0);
            if (v.StoreId is { } onlyStore)
            {
                holdingsQuery = holdingsQuery.Where(h => h.StoreId == onlyStore);
            }
            else
            {
                var unitIds = await SubtreeAsync(v.UnitId, cancellationToken).ConfigureAwait(false);
                holdingsQuery = holdingsQuery.Where(h => unitIds.Contains(h.OwnerUnitId));
            }

            var grouped = (await holdingsQuery.ToListAsync(cancellationToken).ConfigureAwait(false))
                .GroupBy(h => (h.ItemTypeId, h.SerializedItemId, h.LotId, h.PresenceCode))
                .OrderBy(g => itemTypes.GetValueOrDefault(g.Key.ItemTypeId).ItemCode, StringComparer.Ordinal)
                .ThenBy(g => g.Key.SerializedItemId is { } s ? serials.GetValueOrDefault(s) : null, StringComparer.Ordinal);
            var countLookup = rawCounts.ToDictionary(c => (c.ItemTypeId, c.SerializedItemId, c.LotId));
            foreach (var g in grouped)
            {
                var (code, name) = itemTypes.GetValueOrDefault(g.Key.ItemTypeId, (g.Key.ItemTypeId.ToString()[..8], string.Empty));
                countLookup.TryGetValue((g.Key.ItemTypeId, g.Key.SerializedItemId, g.Key.LotId), out var entered);
                lines.Add(new CountSheetLine(
                    code, name,
                    g.Key.SerializedItemId is { } sid2 ? serials.GetValueOrDefault(sid2) : null,
                    g.Key.LotId is { } lid2 ? lots.GetValueOrDefault(lid2) : null,
                    g.Key.PresenceCode,
                    g.Sum(x => x.Quantity),
                    entered?.CountedQuantity,
                    entered?.Remarks));
            }

            // Include any count line entered for an item not currently in holdings (e.g. unexpected excess).
            var seen = grouped.Select(g => (g.Key.ItemTypeId, g.Key.SerializedItemId, g.Key.LotId)).ToHashSet();
            foreach (var extra in rawCounts.Where(c => !seen.Contains((c.ItemTypeId, c.SerializedItemId, c.LotId))))
            {
                var (code, name) = itemTypes.GetValueOrDefault(extra.ItemTypeId, (extra.ItemTypeId.ToString()[..8], string.Empty));
                lines.Add(new CountSheetLine(
                    code, name,
                    extra.SerializedItemId is { } sid2 ? serials.GetValueOrDefault(sid2) : null,
                    extra.LotId is { } lid2 ? lots.GetValueOrDefault(lid2) : null,
                    "UNEXPECTED",
                    extra.BookQuantity,
                    extra.CountedQuantity,
                    extra.Remarks));
            }
        }
        else
        {
            foreach (var c in rawCounts.OrderBy(x => itemTypes.GetValueOrDefault(x.ItemTypeId).ItemCode, StringComparer.Ordinal))
            {
                var (code, name) = itemTypes.GetValueOrDefault(c.ItemTypeId, (c.ItemTypeId.ToString()[..8], string.Empty));
                lines.Add(new CountSheetLine(
                    code, name,
                    c.SerializedItemId is { } sid2 ? serials.GetValueOrDefault(sid2) : null,
                    c.LotId is { } lid2 ? lots.GetValueOrDefault(lid2) : null,
                    "COUNTED",
                    c.BookQuantity,
                    c.CountedQuantity,
                    c.Remarks));
            }
        }

        return new VerificationCountSheetData(detail, unitName, storeName, lines, memberNames);
    }

    public async Task<InspectionChecklistData?> InspectionChecklistAsync(Guid inspectionId, CancellationToken cancellationToken)
    {
        var detail = await InspectionAsync(inspectionId, cancellationToken).ConfigureAwait(false);
        if (detail is null)
        {
            return null;
        }

        var i = detail.Inspection;
        var unitName = await db.Units.AsNoTracking().Where(u => u.Id == i.UnitId).Select(u => u.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? i.UnitId.ToString();
        var typeName = await db.InspectionTypes.AsNoTracking().Where(t => t.Id == i.InspectionTypeId).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty;
        var storeName = i.StoreId is { } sid
            ? await db.Stores.AsNoTracking().Where(s => s.Id == sid).Select(s => s.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var template = detail.TemplateId is { } tid
            ? (await TemplatesAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(t => t.Id == tid)
            : null;
        var serialIds = detail.Items.Where(x => x.SerializedItemId is not null).Select(x => x.SerializedItemId!.Value).Distinct().ToList();
        var serialNumbers = serialIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.SerializedItems.AsNoTracking().Where(s => serialIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.SerialNumber, cancellationToken).ConfigureAwait(false);
        return new InspectionChecklistData(detail, unitName, typeName, storeName, template, serialNumbers);
    }

    public async Task<FiringRecordData?> FiringRecordAsync(Guid firingId, CancellationToken cancellationToken)
    {
        var f = await db.TrainingFirings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == firingId, cancellationToken).ConfigureAwait(false);
        if (f is null)
        {
            return null;
        }

        var unitName = await db.Units.AsNoTracking().Where(u => u.Id == f.UnitId).Select(u => u.Name).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? f.UnitId.ToString();
        var steps = new List<(string, InspectionChecklistData?)>();
        foreach (var (title, id) in new[]
        {
            ("Inspection of the arms before issue", f.PreInspectionId),
            ("Cleaning of the arms before issue", f.PreCleaningId),
            ("Inspection of the arms after return", f.PostInspectionId),
            ("Cleaning of the arms after firing", f.PostCleaningId),
        })
        {
            steps.Add((title, id is { } inspectionId ? await InspectionChecklistAsync(inspectionId, cancellationToken).ConfigureAwait(false) : null));
        }

        var item = new FiringListItem(f.Id, f.FiringNumber, f.UnitId, f.TrainingDate, f.Purpose, f.AuthorityReference, f.StatusCode, f.IssuedQuantity, f.ExpendedQuantity, f.ReturnedQuantity, f.PreInspectionId, f.PreCleaningId, f.PostInspectionId, f.PostCleaningId);
        return new FiringRecordData(item, unitName, steps);
    }

    public async Task<IReadOnlyList<ReviewActionListItem>> ReviewActionsAsync(Guid unitId, string? kindCode, string? reviewMonth, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        var query = db.ReviewActions.AsNoTracking().Where(a => units.Contains(a.UnitId));
        if (!string.IsNullOrWhiteSpace(kindCode))
        {
            query = query.Where(a => a.KindCode == kindCode);
        }

        if (!string.IsNullOrWhiteSpace(reviewMonth))
        {
            query = query.Where(a => a.ReviewMonth == reviewMonth);
        }

        var rows = await query.OrderBy(a => a.StatusCode == ReviewActionStatuses.Done ? 1 : 0).ThenBy(a => a.TargetDate).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return [];
        }

        var personIds = rows.Select(a => a.OwnerPersonId).Distinct().ToList();
        var userIds = rows.Select(a => a.RecordedByUserId).Concat(rows.Where(a => a.ReviewedByUserId != null).Select(a => a.ReviewedByUserId!.Value)).Distinct().ToList();
        var inspIds = rows.Where(a => a.InspectionId != null).Select(a => a.InspectionId!.Value).Distinct().ToList();
        var recordIds = rows.Select(a => a.Id.ToString().ToUpperInvariant()).ToList();

        var persons = await db.Persons.AsNoTracking().Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.FullName, cancellationToken).ConfigureAwait(false);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        var inspections = inspIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Inspections.AsNoTracking().Where(i => inspIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.InspectionNumber, cancellationToken).ConfigureAwait(false);
        var reopenEntries = await db.AuditEntries.AsNoTracking()
            .Where(e => e.TableName == "rec_review_action" && recordIds.Contains(e.RecordId) && e.ChangesJson.Contains("REOPENED"))
            .OrderByDescending(e => e.OccurredAt)
            .Select(e => new { e.RecordId, e.Reason })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var reopensById = reopenEntries.ToLookup(e => e.RecordId, StringComparer.OrdinalIgnoreCase);

        return [.. rows.Select(a =>
        {
            var key = a.Id.ToString().ToUpperInvariant();
            var reopens = reopensById[key].ToList();
            return new ReviewActionListItem(
                a.Id, a.ActionNumber, a.UnitId, a.ReviewMonth, a.KindCode, a.Observation, a.Risk, a.Decision,
                a.OwnerPersonId, persons.GetValueOrDefault(a.OwnerPersonId, a.OwnerPersonId.ToString()[..8]),
                a.TargetDate, a.StatusCode, ObservationStates.Of(a.StatusCode, a.ReviewedAt),
                a.RecordedAt, users.GetValueOrDefault(a.RecordedByUserId, a.RecordedByUserId.ToString()[..8]),
                a.CompletedAt, a.CompletionRemarks,
                a.InspectionId, a.InspectionId is { } iid ? inspections.GetValueOrDefault(iid) : null,
                a.ReviewedByUserId is { } rid ? users.GetValueOrDefault(rid) : null, a.ReviewedAt,
                0, reopens.Count, reopens.FirstOrDefault()?.Reason, a.RecordedByUserId);
        })];
    }

    public async Task<IReadOnlyList<ApprovalRuleListItem>> ApprovalRulesAsync(CancellationToken cancellationToken)
    {
        var rules = await db.ApprovalRules.AsNoTracking().OrderBy(r => r.ActionCode).ThenBy(r => r.EffectiveFrom).ToListAsync(cancellationToken).ConfigureAwait(false);
        var steps = (await (from s in db.ApprovalRuleSteps.AsNoTracking()
                            join r in db.Roles.AsNoTracking() on s.RequiredRoleId equals r.Id into roles
                            from r in roles.DefaultIfEmpty()
                            orderby s.StepNo
                            select new { s.RuleId, View = new ApprovalRuleStepView(s.StepNo, s.RequiredRoleId, r == null ? null : r.RoleCode, s.RequiredAppointmentId, s.AllowPriorStepApprover, s.StepActionCode) })
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(x => x.RuleId, x => x.View);
        return [.. rules.Select(r => new ApprovalRuleListItem(r.Id, r.ActionCode, r.ScopeUnitId, r.IncludeSubunits, r.RequiresApproval, r.EffectiveFrom, r.EffectiveTo, r.Remarks, [.. steps[r.Id]]))];
    }

    public async Task<ApprovalRequestDetail?> ApprovalRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var r = await db.ApprovalRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == requestId, cancellationToken).ConfigureAwait(false);
        if (r is null)
        {
            return null;
        }

        var maker = await db.Users.AsNoTracking().Where(u => u.Id == r.MakerUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var steps = await (from s in db.ApprovalRequestSteps.AsNoTracking()
                           where s.RequestId == requestId
                           join role in db.Roles.AsNoTracking() on s.RequiredRoleId equals role.Id into roles
                           from role in roles.DefaultIfEmpty()
                           join u in db.Users.AsNoTracking() on s.DecidedByUserId equals u.Id into users
                           from u in users.DefaultIfEmpty()
                           orderby s.StepNo
                           select new ApprovalStepView(s.StepNo, role == null ? null : role.RoleCode, s.DecisionCode, u == null ? null : u.DisplayName, s.DecidedAt, s.Remarks,
                               s.StepActionCode, role == null ? null : role.Name, role == null ? null : role.PortalCode))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ApprovalRequestDetail(
            new ApprovalRequestListItem(r.Id, r.ActionCode, r.SubjectType, r.SubjectId, r.SubjectReference, r.ScopeUnitId, r.MakerUserId, r.StatusCode, r.SubmittedAt, r.CompletedAt, maker, db.PermanentIssues.Any(p => (p.DemandId == r.SubjectId || p.Id == r.SubjectId) && p.IsUrgent && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Closed && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Cancelled && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Expired)),
            steps);
    }

    public Task<Guid?> AssignmentUnitAsync(Guid assignmentId, CancellationToken cancellationToken) =>
        db.Assignments.AsNoTracking().Where(a => a.Id == assignmentId).Select(a => (Guid?)a.UnitId).FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> AssignmentIssueDocumentAsync(Guid assignmentId, CancellationToken cancellationToken) =>
        db.Assignments.AsNoTracking().Where(a => a.Id == assignmentId).Select(a => (Guid?)a.IssueDocumentId).FirstOrDefaultAsync(cancellationToken);

    private async Task<List<Guid>> SubtreeAsync(Guid root, CancellationToken cancellationToken)
    {
        var children = (await db.Units.AsNoTracking().Where(u => u.ParentUnitId != null).Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(u => u.ParentUnitId!.Value, u => u.Id);
        var result = new List<Guid> { root };
        for (var i = 0; i < result.Count; i++)
        {
            result.AddRange(children[result[i]]);
        }

        return result;
    }
}
