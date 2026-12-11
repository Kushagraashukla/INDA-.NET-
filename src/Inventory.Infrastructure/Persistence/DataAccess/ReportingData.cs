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
                t => new ItemTypeInfo(t.Id, categories.GetValueOrDefault(t.CategoryId, string.Empty), t.ItemCode, t.Nomenclature, t.IsSerialized, t.IsLotTracked)),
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
