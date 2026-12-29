using Inventory.Application.Modules.Reporting;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Reporting;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Read model for report generation and the append-only report register (T59–T60).</summary>
internal sealed class ReportingData(InventoryDbContext db) : IReportingData
{
    public async Task<IReadOnlyList<Guid>> GetSubtreeUnitIdsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        // The unit tree is small; walking it in memory avoids recursive SQL.
        var parents = await db.Units.AsNoTracking().Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var children = parents.Where(u => u.ParentUnitId is not null).ToLookup(u => u.ParentUnitId!.Value, u => u.Id);
        var result = new List<Guid>();
        var pending = new Stack<Guid>([unitId]);
        while (pending.TryPop(out var id))
        {
            result.Add(id);
            foreach (var child in children[id])
            {
                pending.Push(child);
            }
        }

        return result;
    }

    public async Task<(long Ledger, long Audit)> GetWatermarksAsync(CancellationToken cancellationToken)
    {
        var ledger = await db.LedgerEntries.MaxAsync(e => (long?)e.EntrySeq, cancellationToken).ConfigureAwait(false) ?? 0;
        var audit = await db.AuditEntries.MaxAsync(e => (long?)e.EntryId, cancellationToken).ConfigureAwait(false) ?? 0;
        return (ledger, audit);
    }

    public async Task<IReadOnlyList<LedgerPosition>> GetPositionsAsync(DateTime asOfUtc, long ledgerWatermark, CancellationToken cancellationToken)
    {
        var rows = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.EffectiveAt <= asOfUtc && e.EntrySeq <= ledgerWatermark)
            .GroupBy(e => new
            {
                e.ItemTypeId, e.SerializedItemId, e.LotId, e.OwnerUnitId, e.StoreId, e.PresenceCode,
                e.CustodianAppointmentId, e.CustodianPersonId, e.AssignedPersonId, e.AssignedTeamId,
            })
            .Select(g => new { g.Key, Quantity = g.Sum(e => e.QuantityDelta), Last = g.Max(e => e.EntrySeq) })
            .Where(g => g.Quantity != 0)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new LedgerPosition(
            new StockFacets(r.Key.ItemTypeId, r.Key.SerializedItemId, r.Key.LotId, r.Key.OwnerUnitId, r.Key.StoreId, r.Key.PresenceCode,
                r.Key.CustodianAppointmentId, r.Key.CustodianPersonId, r.Key.AssignedPersonId, r.Key.AssignedTeamId),
            r.Quantity,
            r.Last))];
    }

    public async Task<ReportNames> GetNamesAsync(CancellationToken cancellationToken)
    {
        var categories = await db.ItemCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken).ConfigureAwait(false);
        return new ReportNames
        {
            Units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Id, u => (u.UnitCode, u.Name, u.ParentUnitId), cancellationToken).ConfigureAwait(false),
            Stores = await db.Stores.AsNoTracking().ToDictionaryAsync(s => s.Id, s => (s.StoreCode, s.Name, s.UnitId), cancellationToken).ConfigureAwait(false),
            Persons = await db.Persons.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.PersonnelNumber + " " + p.FullName, cancellationToken).ConfigureAwait(false),
            Teams = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.TeamCode + " " + t.Name, cancellationToken).ConfigureAwait(false),
            Appointments = await db.Appointments.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.AppointmentCode, cancellationToken).ConfigureAwait(false),
            Users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Username, cancellationToken).ConfigureAwait(false),
            ItemTypes = (await db.ItemTypes.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(
                t => t.Id,
                t => new ItemTypeInfo(t.Id, categories.GetValueOrDefault(t.CategoryId, string.Empty), t.ItemCode, t.Nomenclature, t.IsSerialized, t.IsLotTracked, t.IsAmmunition)),
            Serials = await db.SerializedItems.AsNoTracking()
                .ToDictionaryAsync(s => s.Id, s => new SerialInfo(s.Id, s.ItemTypeId, s.SerialNumber, s.ChargeStatusCode, s.ServiceabilityCode), cancellationToken).ConfigureAwait(false),
            Lots = await db.Lots.AsNoTracking().ToDictionaryAsync(l => l.Id, l => new LotInfo(l.Id, l.LotNumber, l.ExpiryDate), cancellationToken).ConfigureAwait(false),
            InspectionTypes = await db.InspectionTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken).ConfigureAwait(false),
        };
    }

    public async Task<IReadOnlyList<ItemAuthorization>> GetAuthorizationsAsync(IReadOnlyCollection<Guid> unitIds, DateOnly date, CancellationToken cancellationToken) =>
        await db.ItemAuthorizations.AsNoTracking()
            .Where(a => unitIds.Contains(a.UnitId) && a.EffectiveFrom <= date && (a.EffectiveTo == null || a.EffectiveTo >= date))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<MovementLine>> GetPostedLinesAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await (
            from d in db.Documents.AsNoTracking()
            join l in db.DocumentLines.AsNoTracking() on d.Id equals l.DocumentId
            where d.StatusCode == DocumentStatuses.Posted && unitIds.Contains(d.UnitId) && d.EffectiveAt >= fromUtc && d.EffectiveAt < toUtc
            orderby d.EffectiveAt, l.LineNo
            select new MovementLine(
                d.Id, d.DocumentNumber, d.DocumentKindCode, d.UnitId, d.EffectiveAt, l.ItemTypeId, l.SerializedItemId, l.LotId, l.Quantity,
                l.PersonId, l.TeamId, l.QuantityReturned, l.QuantityExpended, l.CasesDeposited, d.FromStoreId, d.ToStoreId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Assignment>> GetAssignmentsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.Assignments.AsNoTracking().Where(a => unitIds.Contains(a.UnitId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Inspection>> GetInspectionsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.Inspections.AsNoTracking()
            .Where(i => unitIds.Contains(i.UnitId) && i.InspectedAt >= fromUtc && i.InspectedAt < toUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<InspectionItem>> GetInspectionItemsAsync(IReadOnlyCollection<Guid> inspectionIds, CancellationToken cancellationToken) =>
        await db.InspectionItems.AsNoTracking().Where(i => inspectionIds.Contains(i.InspectionId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<InspectionResponse>> GetInspectionResponsesAsync(IReadOnlyCollection<Guid> inspectionItemIds, CancellationToken cancellationToken) =>
        await db.InspectionResponses.AsNoTracking().Where(r => inspectionItemIds.Contains(r.InspectionItemId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ChecklistTemplate>> GetChecklistTemplatesAsync(CancellationToken cancellationToken) =>
        await db.ChecklistTemplates.AsNoTracking().OrderBy(t => t.TemplateCode).ThenByDescending(t => t.VersionNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ChecklistItem>> GetChecklistItemsAsync(IReadOnlyCollection<Guid> templateIds, CancellationToken cancellationToken) =>
        await db.ChecklistItems.AsNoTracking().Where(i => templateIds.Contains(i.TemplateId)).OrderBy(i => i.ItemNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<InspectionSchedule>> GetSchedulesAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.InspectionSchedules.AsNoTracking().Where(s => unitIds.Contains(s.UnitId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Defect>> GetDefectsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.Defects.AsNoTracking().Where(d => d.DetectedAt >= fromUtc && d.DetectedAt < toUtc).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<MaintenanceCase>> GetCasesAsync(CancellationToken cancellationToken) =>
        await db.MaintenanceCases.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Discrepancy>> GetDiscrepanciesAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.Discrepancies.AsNoTracking().Where(d => unitIds.Contains(d.UnitId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Verification>> GetVerificationsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.Verifications.AsNoTracking()
            .Where(v => unitIds.Contains(v.UnitId) && v.StartedAt >= fromUtc && v.StartedAt < toUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CountLine>> GetCountLinesAsync(IReadOnlyCollection<Guid> verificationIds, CancellationToken cancellationToken) =>
        await db.CountLines.AsNoTracking().Where(c => verificationIds.Contains(c.VerificationId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<VerificationMember>> GetVerificationMembersAsync(IReadOnlyCollection<Guid> verificationIds, CancellationToken cancellationToken) =>
        await db.VerificationMembers.AsNoTracking().Where(m => verificationIds.Contains(m.VerificationId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(ApprovalRequest Request, IReadOnlyList<ApprovalRequestStep> Steps)>> GetApprovalHistoryAsync(
        IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        var requests = await db.ApprovalRequests.AsNoTracking()
            .Where(r => unitIds.Contains(r.ScopeUnitId) && r.SubmittedAt >= fromUtc && r.SubmittedAt < toUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var ids = requests.Select(r => r.Id).ToList();
        var steps = (await db.ApprovalRequestSteps.AsNoTracking().Where(s => ids.Contains(s.RequestId)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(s => s.RequestId);
        return [.. requests.Select(r => (r, (IReadOnlyList<ApprovalRequestStep>)[.. steps[r.Id]]))];
    }

    public async Task<IReadOnlyList<AuditEntry>> GetAuditEntriesAsync(DateTime fromUtc, DateTime toUtc, long maxEntryId, CancellationToken cancellationToken) =>
        await db.AuditEntries.AsNoTracking()
            .Where(e => e.OccurredAt >= fromUtc && e.OccurredAt < toUtc && e.EntryId <= maxEntryId)
            .OrderBy(e => e.EntryId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SecurityEvent>> GetSecurityEventsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.SecurityEvents.AsNoTracking()
            .Where(e => e.OccurredAt >= fromUtc && e.OccurredAt < toUtc)
            .OrderBy(e => e.EventId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DemandReportRow>> GetDemandRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        var demands = await db.Demands.AsNoTracking()
            .Where(d => unitIds.Contains(d.UnitId) && d.CreatedAt >= fromUtc && d.CreatedAt < toUtc)
            .Select(d => new
            {
                d.Id, d.DemandNumber, d.UnitId, d.StatusCode, d.Purpose, d.CreatedAt, d.SubmittedAt, d.ApprovalRequestId,
                Maker = db.Users.Where(u => u.Id == d.MakerUserId).Select(u => u.DisplayName).FirstOrDefault(),
                Lines = db.DemandLines.Count(l => l.DemandId == d.Id),
                Quantity = db.DemandLines.Where(l => l.DemandId == d.Id).Sum(l => (int?)l.Quantity) ?? 0,
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var requestIds = demands.Where(d => d.ApprovalRequestId != null).Select(d => d.ApprovalRequestId!.Value).ToList();
        var steps = (await (from s in db.ApprovalRequestSteps.AsNoTracking()
                            join r in db.ApprovalRequests.AsNoTracking() on s.RequestId equals r.Id
                            where requestIds.Contains(s.RequestId)
                            select new { s.RequestId, s.StepNo, s.StepActionCode, s.DecisionCode, r.StatusCode, Role = db.Roles.Where(x => x.Id == s.RequiredRoleId).Select(x => x.Name).FirstOrDefault() })
                .ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(s => s.RequestId);
        return [.. demands.Select(d =>
        {
            var all = d.ApprovalRequestId is { } id ? steps[id].OrderBy(s => s.StepNo).ToList() : [];
            var current = all.FirstOrDefault(s => s.DecisionCode == null && s.StatusCode == "PENDING");
            return new DemandReportRow(d.Id, d.DemandNumber, d.UnitId, d.StatusCode, d.Purpose, d.CreatedAt, d.SubmittedAt, d.Maker, d.Lines, d.Quantity,
                current?.StepNo, current is null ? null : all.Count, current?.StepActionCode, current?.Role);
        })];
    }

    public async Task<IReadOnlyList<DispatchReportRow>> GetDispatchRowsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking()
            .Where(d => d.DocumentKindCode == DocumentKinds.Transfer && d.PresenceCode == HoldingPresences.InTransit && d.StatusCode == DocumentStatuses.Posted
                        && d.EffectiveAt >= fromUtc && d.EffectiveAt < toUtc)
            .Select(d => new DispatchReportRow(
                d.Id, d.DocumentNumber, d.EffectiveAt, d.FromStoreId!.Value, d.ToStoreId!.Value,
                db.DocumentLines.Where(l => l.DocumentId == d.Id).Sum(l => (int?)l.Quantity) ?? 0,
                d.AuthorityReference,
                db.Documents.Where(r => r.DispatchDocumentId == d.Id && r.StatusCode != DocumentStatuses.Cancelled).Select(r => r.DocumentNumber).FirstOrDefault(),
                db.Documents.Where(r => r.DispatchDocumentId == d.Id && r.StatusCode != DocumentStatuses.Cancelled).Select(r => r.StatusCode).FirstOrDefault(),
                db.Documents.Where(r => r.DispatchDocumentId == d.Id && r.StatusCode != DocumentStatuses.Cancelled)
                    .Select(r => db.Users.Where(u => u.Id == r.AcknowledgedByUserId).Select(u => u.DisplayName).FirstOrDefault()).FirstOrDefault(),
                db.Documents.Where(r => r.DispatchDocumentId == d.Id && r.StatusCode != DocumentStatuses.Cancelled).Select(r => r.AcknowledgedAt).FirstOrDefault(),
                db.Documents.Any(r => r.ReversesDocumentId == d.Id && r.StatusCode == DocumentStatuses.Posted)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<VoucherReportRow>> GetVoucherRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking()
            .Where(d => d.StatusCode == DocumentStatuses.Posted && unitIds.Contains(d.UnitId) && d.EffectiveAt >= fromUtc && d.EffectiveAt < toUtc)
            .OrderBy(d => d.EffectiveAt).ThenBy(d => d.DocumentNumber)
            .Select(d => new VoucherReportRow(
                d.Id, d.DocumentNumber, d.DocumentKindCode, d.UnitId, d.EffectiveAt, d.CreatedAt, d.AuthorityReference, d.SourceReference,
                d.FromStoreId, d.ToStoreId, db.DocumentLines.Where(l => l.DocumentId == d.Id).Sum(l => (int?)l.Quantity) ?? 0,
                db.Users.Where(u => u.Id == d.MakerUserId).Select(u => u.DisplayName + (
                    db.AppointmentHoldings.Where(h => h.PersonId == u.PersonId && h.FromDate <= DateOnly.FromDateTime(d.CreatedAt) && (h.ToDate == null || h.ToDate >= DateOnly.FromDateTime(d.CreatedAt)))
                        .Join(db.Appointments, h => h.AppointmentId, ap => ap.Id, (h, ap) => " — " + ap.Title).FirstOrDefault() ?? string.Empty)).FirstOrDefault(),
                db.Users.Where(u => u.Id == (d.AcknowledgedByUserId ?? db.DocumentAcknowledgements.Where(a => a.DocumentId == d.Id).Select(a => (Guid?)a.AcknowledgedByUserId).FirstOrDefault()))
                    .Select(u => u.DisplayName).FirstOrDefault(),
                d.AcknowledgedAt ?? db.DocumentAcknowledgements.Where(a => a.DocumentId == d.Id).Select(a => (DateTime?)a.AcknowledgedAt).FirstOrDefault(),
                db.Documents.Any(r => r.ReversesDocumentId == d.Id && r.StatusCode == DocumentStatuses.Posted),
                d.Purpose,
                db.Persons.Where(p => p.Id == d.ResponsiblePersonId).Select(p =>
                    ((db.LookupValues.Where(v => v.Id == p.RankValueId).Select(v => v.Name).FirstOrDefault() ?? string.Empty) + " " + p.FullName + " — "
                     + (db.AppointmentHoldings.Where(h => h.PersonId == p.Id && h.ToDate == null)
                         .Join(db.Appointments, h => h.AppointmentId, ap => ap.Id, (h, ap) => ap.Title).FirstOrDefault() ?? string.Empty)).Trim()).FirstOrDefault(),
                db.DocumentClosures.Where(c => c.DocumentId == d.Id).Select(c => (DateTime?)c.ReconciledAt).FirstOrDefault(),
                db.DocumentClosures.Where(c => c.DocumentId == d.Id).Select(c => c.ClosedAt).FirstOrDefault()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FiringReportRow>> GetFiringRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.TrainingFirings.AsNoTracking()
            .Where(f => unitIds.Contains(f.UnitId) && f.TrainingDate >= fromUtc && f.TrainingDate < toUtc)
            .OrderBy(f => f.TrainingDate)
            .Select(f => new FiringReportRow(
                f.FiringNumber, f.UnitId, f.TrainingDate, f.Purpose, f.AuthorityReference, f.StatusCode,
                db.Inspections.Where(i => i.Id == f.PreInspectionId).Select(i => i.InspectionNumber).FirstOrDefault(),
                db.Inspections.Where(i => i.Id == f.PostInspectionId).Select(i => i.InspectionNumber).FirstOrDefault(),
                db.Documents.Where(d => d.Id == f.IssueDocumentId).Select(d => d.DocumentNumber).FirstOrDefault(),
                db.Documents.Where(d => d.Id == f.ReturnDocumentId).Select(d => d.DocumentNumber).FirstOrDefault(),
                f.IssuedQuantity, f.ExpendedQuantity, f.ReturnedQuantity,
                db.Inspections.Where(i => i.Id == f.PreCleaningId).Select(i => i.InspectionNumber).FirstOrDefault(),
                db.Inspections.Where(i => i.Id == f.PostCleaningId).Select(i => i.InspectionNumber).FirstOrDefault()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ControlledDocumentRow>> GetControlledDocumentRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.ControlledDocuments.AsNoTracking()
            .Where(d => unitIds.Contains(d.UnitId))
            .OrderBy(d => d.DocumentCode).ThenByDescending(d => d.VersionNo)
            .Select(d => new ControlledDocumentRow(d.DocumentCode, d.VersionNo, d.Title, d.CategoryCode, d.StatusCode, d.IssuedOn, d.ReviewDueOn, d.Summary,
                db.Users.Where(u => u.Id == d.ProposedByUserId).Select(u => u.DisplayName).FirstOrDefault()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PrivateArmReportRow>> GetPrivateArmRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.PrivateArms.AsNoTracking()
            .Where(a => unitIds.Contains(a.UnitId))
            .OrderBy(a => a.ArmNumber)
            .Select(a => new PrivateArmReportRow(
                a.Id, a.ArmNumber, a.UnitId, db.Persons.Where(p => p.Id == a.OwnerPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty,
                a.Description, a.SerialNumber, a.LicenceReference, a.StatusCode,
                db.PrivateArmMovements.Where(m => m.PrivateArmId == a.Id).OrderByDescending(m => m.MovedAt).ThenByDescending(m => m.Id).Select(m => m.KindCode).FirstOrDefault()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PrivateArmMovementReportRow>> GetPrivateArmMovementRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.PrivateArmMovements.AsNoTracking()
            .Join(db.PrivateArms, m => m.PrivateArmId, a => a.Id, (m, a) => new { m, a })
            .Where(x => unitIds.Contains(x.a.UnitId) && x.m.MovedAt >= fromUtc && x.m.MovedAt < toUtc)
            .OrderBy(x => x.m.MovedAt)
            .Select(x => new PrivateArmMovementReportRow(
                x.a.ArmNumber, db.Persons.Where(p => p.Id == x.a.OwnerPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty, x.a.SerialNumber, x.m.KindCode, x.m.MovedAt,
                db.Users.Where(u => u.Id == x.m.RecordedByUserId).Select(u => u.DisplayName).FirstOrDefault(), x.m.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<HandoverReportRow>> GetHandoverRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.Handovers.AsNoTracking()
            .Where(h => unitIds.Contains(h.UnitId) && h.InitiatedAt >= fromUtc && h.InitiatedAt < toUtc)
            .OrderBy(h => h.InitiatedAt)
            .Select(h => new HandoverReportRow(
                h.Id, h.HandoverNumber, h.UnitId,
                db.Appointments.Where(a => a.Id == h.AppointmentId).Select(a => a.Title).FirstOrDefault() ?? string.Empty,
                db.Persons.Where(p => p.Id == h.OutgoingPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty,
                db.Persons.Where(p => p.Id == h.IncomingPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty,
                h.AuthorityReference, h.StatusCode, h.InitiatedAt,
                db.Verifications.Where(v => v.Id == h.VerificationId).Select(v => v.VerificationNumber).FirstOrDefault(), h.DecidedAt, h.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReviewActionRow>> GetReviewActionRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.ReviewActions.AsNoTracking()
            .Where(a => unitIds.Contains(a.UnitId))
            .OrderBy(a => a.TargetDate)
            .Select(a => new ReviewActionRow(
                a.Id, a.ActionNumber, a.UnitId, a.ReviewMonth, a.Decision, db.Persons.Where(p => p.Id == a.OwnerPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty,
                a.TargetDate, a.StatusCode, a.RecordedAt, a.CompletedAt, a.CompletionRemarks,
                a.KindCode, a.Observation, a.Risk, db.Inspections.Where(i => i.Id == a.InspectionId).Select(i => i.InspectionNumber).FirstOrDefault(),
                db.Users.Where(u => u.Id == a.ReviewedByUserId).Select(u => u.DisplayName).FirstOrDefault(), a.ReviewedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> GetVacantAppointmentsAsync(IReadOnlyCollection<Guid> unitIds, DateOnly today, CancellationToken cancellationToken) =>
        await db.Appointments.AsNoTracking()
            .Where(a => a.IsActive && unitIds.Contains(a.UnitId)
                        && !db.AppointmentHoldings.Any(h => h.AppointmentId == a.Id && h.FromDate <= today && (h.ToDate == null || h.ToDate >= today)))
            .OrderBy(a => a.Title).Select(a => a.Title)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<BoardReportRow>> GetBoardRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken) =>
        await db.Boards.AsNoTracking()
            .Where(b => unitIds.Contains(b.UnitId))
            .OrderBy(b => b.OrderedAt)
            .Select(b => new BoardReportRow(b.BoardNumber, b.UnitId, b.KindCode, b.Purpose, b.OrderReference, b.StatusCode, b.OrderedAt, b.ClosedAt, b.Findings))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LossReportRow>> GetLossReportRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.LossReports.AsNoTracking()
            .Where(l => unitIds.Contains(l.UnitId) && l.DiscoveredAt >= fromUtc && l.DiscoveredAt < toUtc)
            .OrderBy(l => l.DiscoveredAt)
            .Select(l => new LossReportRow(
                l.Id, l.ReportNumber, l.UnitId, l.ItemTypeId, l.SerializedItemId, l.Quantity, l.KindCode, l.DiscoveredAt, l.ReportedAt,
                db.Users.Where(u => u.Id == l.ReportedByUserId).Select(u => u.DisplayName).FirstOrDefault(), l.StatusCode, l.InquiryOrderedAt, l.ClosedAt, l.Circumstances, l.Findings))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CondemnationReportRow>> GetCondemnationRowsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        await db.Condemnations.AsNoTracking()
            .Where(c => c.ProposedAt >= fromUtc && c.ProposedAt < toUtc)
            .OrderBy(c => c.ProposedAt)
            .Select(c => new CondemnationReportRow(
                c.Id, c.CondemnationNumber, c.SerializedItemId, c.ProposedAt,
                db.Users.Where(u => u.Id == c.ProposedByUserId).Select(u => u.DisplayName).FirstOrDefault(), c.StatusCode, c.DecidedAt, c.Reason))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DispatchReceiptRow>> GetDispatchReceiptsAsync(CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking()
            .Where(d => d.DispatchDocumentId != null && d.StatusCode == DocumentStatuses.Posted
                        && !db.Documents.Any(r => r.ReversesDocumentId == d.Id && r.StatusCode == DocumentStatuses.Posted))
            .Select(d => new DispatchReceiptRow(d.Id, d.DocumentNumber, d.ToStoreId!.Value, d.EffectiveAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<string, string>> GetReportTermsAsync(string languageCode, CancellationToken cancellationToken) =>
        await db.Terms.AsNoTracking()
            .Where(t => t.LanguageCode == languageCode && t.TermKey.StartsWith("report."))
            .ToDictionaryAsync(t => t.TermKey, t => t.TermText, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);

    public Task<GeneratedReport?> FindReportAsync(Guid id, CancellationToken cancellationToken) =>
        db.GeneratedReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<GeneratedReportContent?> FindContentAsync(Guid reportId, CancellationToken cancellationToken) =>
        db.GeneratedReportContents.AsNoTracking().FirstOrDefaultAsync(c => c.ReportId == reportId, cancellationToken);

    public Task<bool> IsAffectedByLaterEntriesAsync(DateTime asOfUtc, long ledgerWatermark, CancellationToken cancellationToken) =>
        db.LedgerEntries.AnyAsync(e => e.EffectiveAt <= asOfUtc && e.EntrySeq > ledgerWatermark, cancellationToken);

    public async Task<(IReadOnlyList<ReportListItem> Items, int Total)> ListReportsAsync(
        IReadOnlyCollection<Guid> unitIds, string? reportCode, int skip, int take, CancellationToken cancellationToken)
    {
        var query = db.GeneratedReports.AsNoTracking().Where(r => unitIds.Contains(r.UnitId));
        if (reportCode is not null)
        {
            query = query.Where(r => r.ReportCode == reportCode);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderByDescending(r => r.GeneratedAt).Skip(skip).Take(take)
            .Select(r => new ReportListItem(r.Id, r.ReportCode, r.UnitId, r.AsOfAt, r.OutputFormatCode, r.GeneratedAt, r.GeneratedByUserId,
                r.LedgerWatermark, r.FileName, r.ContentSha256, r.SupersedesReportId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return (items, total);
    }

    public void Add(object entity) => db.Add(entity);
}
