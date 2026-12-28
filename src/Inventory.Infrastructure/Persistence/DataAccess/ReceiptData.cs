using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Receipts;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class ReceiptData(InventoryDbContext db, Inventory.Application.Modules.Demands.IPermanentIssueData permanentIssue) : IReceiptData
{
    public Task<ExpectedReceipt?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.ExpectedReceipts.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<BoardSetting?> EffectiveSettingAsync(Guid unitId, DateOnly day, CancellationToken cancellationToken) =>
        db.BoardSettings.Where(s => s.UnitId == unitId && s.EffectiveFrom <= day && (s.EffectiveTo == null || s.EffectiveTo >= day))
            .OrderByDescending(s => s.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);

    public Task<BoardSetting?> LatestSettingAsync(Guid unitId, CancellationToken cancellationToken) =>
        db.BoardSettings.Where(s => s.UnitId == unitId).OrderByDescending(s => s.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BoardSettingMember>> SettingMembersAsync(Guid settingId, CancellationToken cancellationToken) =>
        await db.BoardSettingMembers.AsNoTracking().Where(m => m.SettingId == settingId).OrderBy(m => m.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> AppointmentHolderIdsAsync(Guid appointmentId, DateOnly day, CancellationToken cancellationToken) =>
        await (from h in db.AppointmentHoldings.AsNoTracking()
               where h.AppointmentId == appointmentId && h.FromDate <= day && (h.ToDate == null || h.ToDate >= day)
               join p in db.Persons on h.PersonId equals p.Id
               orderby p.FullName
               select h.PersonId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReceiptBoardMember>> MembersAsync(Guid receiptId, CancellationToken cancellationToken) =>
        await db.ReceiptBoardMembers.Where(m => m.ReceiptId == receiptId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReceiptCheck>> ChecksAsync(Guid receiptId, CancellationToken cancellationToken) =>
        await db.ReceiptChecks.Where(c => c.ReceiptId == receiptId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ReceiptCheck?> FindCheckAsync(Guid receiptId, string checkCode, CancellationToken cancellationToken) =>
        db.ReceiptChecks.FirstOrDefaultAsync(c => c.ReceiptId == receiptId && c.CheckCode == checkCode, cancellationToken);

    public async Task<IReadOnlyList<ReceiptListItem>> ListAsync(ReceiptListFilter filter, CancellationToken cancellationToken)
    {
        var query = db.ExpectedReceipts.AsNoTracking().Where(r => r.UnitId == filter.UnitId);
        if (!string.IsNullOrEmpty(filter.StatusCode))
        {
            query = query.Where(r => r.StatusCode == filter.StatusCode);
        }

        if (!string.IsNullOrEmpty(filter.ReceiptTypeCode))
        {
            query = query.Where(r => r.ReceiptTypeCode == filter.ReceiptTypeCode);
        }

        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var like = $"%{filter.Text.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            query = query.Where(r => EF.Functions.Like(r.ReceiptNumber, like, "\\") || EF.Functions.Like(r.AuthorityReference, like, "\\") || EF.Functions.Like(r.ConsignorName, like, "\\"));
        }

        var found = await (
            from r in query
            from cu in db.Units.Where(u => u.Id == r.ConsignorUnitId).DefaultIfEmpty()
            orderby r.CreatedAt descending
            select new
            {
                r.Id, r.ReceiptNumber, r.ReceiptTypeCode, r.StatusCode, r.AcceptedAt, r.CustodyAt, r.ExpectedOn, r.AuthorityReference,
                Consignor = cu.Name ?? r.ConsignorName ?? string.Empty,
                Lines = db.ExpectedReceiptLines.Count(l => l.ReceiptId == r.Id),
                Quantity = db.ExpectedReceiptLines.Where(l => l.ReceiptId == r.Id).Sum(l => (int?)l.ExpectedQuantity) ?? 0,
            }).Take(500).ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.Select(x => new ReceiptListItem(x.Id, x.ReceiptNumber, x.ReceiptTypeCode, x.StatusCode, StageOf(x.StatusCode, x.AcceptedAt, x.CustodyAt), x.ExpectedOn,
            x.Consignor, x.AuthorityReference, x.Lines, x.Quantity, ResponsibleOf(x.StatusCode, x.AcceptedAt, x.CustodyAt))).ToList();
    }

    public async Task<ReceiptDetail?> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var head = await (
            from r in db.ExpectedReceipts.AsNoTracking()
            where r.Id == id
            join u in db.Units on r.UnitId equals u.Id
            join s in db.Stores on r.StoreId equals s.Id
            join creator in db.Users on r.CreatedByUserId equals creator.Id
            from cu in db.Units.Where(x => x.Id == r.ConsignorUnitId).DefaultIfEmpty()
            from cert in db.Users.Where(x => x.Id == r.CertifiedByUserId).DefaultIfEmpty()
            from acc in db.Users.Where(x => x.Id == r.AcceptedByUserId).DefaultIfEmpty()
            from cus in db.Users.Where(x => x.Id == r.CustodyByUserId).DefaultIfEmpty()
            select new { r, UnitName = u.Name, StoreName = s.Name, Creator = creator.Username, Consignor = cu.Name ?? r.ConsignorName ?? string.Empty, Certifier = cert.Username, Acceptor = acc.Username, Custodian = cus.Username })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (head is null)
        {
            return null;
        }

        var rec = head.r;
        var lines = await (
            from l in db.ExpectedReceiptLines.AsNoTracking()
            where l.ReceiptId == id
            join t in db.ItemTypes on l.ItemTypeId equals t.Id
            orderby l.LineNo
            select new ReceiptLineView(l.Id, l.LineNo, t.Id, t.ItemCode, t.Nomenclature, t.TrackingModeCode, l.ExpectedQuantity, l.ExpectedSerials, l.DocumentReference, null, t.SerialPolicyCode))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var serialRows = await (
            from s in db.ExpectedLineSerials.AsNoTracking()
            join l in db.ExpectedReceiptLines.AsNoTracking() on s.LineId equals l.Id
            where l.ReceiptId == id
            orderby s.Position
            select new { s.LineId, s.SerialNumber }).ToListAsync(cancellationToken).ConfigureAwait(false);
        lines = lines.Select(l => l with
        {
            Serials = serialRows.Where(s => s.LineId == l.Id).Select(s => s.SerialNumber).ToList(),
            SerialPolicyCode = l.TrackingModeCode == "SERIALIZED" ? l.SerialPolicyCode : "NONE",
        }).ToList();
        var members = await (
            from m in db.ReceiptBoardMembers.AsNoTracking()
            where m.ReceiptId == id
            join p in db.Persons on m.PersonId equals p.Id
            orderby m.RoleLabel, p.FullName
            select new ReceiptBoardMemberView(m.Id, m.RoleLabel, p.Id, p.FullName, p.PersonnelNumber, m.IsMandatory, m.ParticipatedAt, m.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var checks = await (
            from c in db.ReceiptChecks.AsNoTracking()
            where c.ReceiptId == id
            join u in db.Users on c.CheckedByUserId equals u.Id
            select new ReceiptCheckView(c.CheckCode, c.ResultCode, c.Remarks, u.Username, c.CheckedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var board = rec.BoardSettingId is { } settingId ? await SettingViewAsync(settingId, cancellationToken).ConfigureAwait(false) : null;

        var sheet = await CheckSheetAsync(id, members, cancellationToken).ConfigureAwait(false);
        var attachments = await (
            from a in db.ReceiptAttachments.AsNoTracking()
            where a.ReceiptId == id && a.RemovedAt == null
            join u in db.Users on a.UploadedByUserId equals u.Id
            orderby a.UploadedAt
            select new ReceiptAttachmentView(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.Sha256, u.Username, a.UploadedAt, false))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var discrepancies = await DiscrepanciesAsync(id, cancellationToken).ConfigureAwait(false);
        return new ReceiptDetail(rec.Id, rec.ReceiptNumber, rec.ReceiptTypeCode, rec.StatusCode, StageOf(rec.StatusCode, rec.AcceptedAt, rec.CustodyAt), rec.UnitId, head.UnitName, rec.StoreId, head.StoreName,
            rec.ExpectedOn, head.Consignor, rec.AuthorityReference, rec.AuthorityDate, rec.Remarks, rec.CreatedAt, head.Creator, rec.CertifiedAt, head.Certifier, rec.DocumentId,
            ResponsibleOf(rec.StatusCode, rec.AcceptedAt, rec.CustodyAt), board, lines, members, checks, [], [], rec.CancelReason,
            rec.AcceptedAt, head.Acceptor, rec.CustodyAt, head.Custodian, discrepancies, sheet, BoardProgress.Pending(sheet, members), attachments);
    }

    private async Task<IReadOnlyList<ReceiptCheckSheetView>> CheckSheetAsync(Guid receiptId, IReadOnlyList<ReceiptBoardMemberView> members, CancellationToken cancellationToken)
    {
        var defs = await db.ReceiptCheckDefs.AsNoTracking().Where(d => d.ReceiptId == receiptId).OrderBy(d => d.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false);
        var decisions = await (
            from x in db.CheckDecisions.AsNoTracking()
            where x.ReceiptId == receiptId
            join p in db.Persons on x.PersonId equals p.Id
            join u in db.Users on x.DecidedByUserId equals u.Id
            select new { x.Id, x.ReceiptCheckDefId, x.PersonId, Name = p.FullName, x.ResultCode, x.Remarks, x.DecidedAt, By = u.Username, x.VersionNo })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var history = await (
            from h in db.CheckDecisionHistories.AsNoTracking()
            join x in db.CheckDecisions.AsNoTracking() on h.DecisionId equals x.Id
            where x.ReceiptId == receiptId
            join u in db.Users on h.DecidedByUserId equals u.Id
            orderby h.VersionNo
            select new { h.DecisionId, View = new DecisionHistoryView(h.VersionNo, h.ResultCode, h.Remarks, h.DecidedAt, u.Username, h.ChangeKind) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return defs.Select(d => new ReceiptCheckSheetView(d.Id, d.CheckCode, d.Title, d.Description, d.IsMandatory, d.SortOrder,
            decisions.Where(x => x.ReceiptCheckDefId == d.Id).OrderBy(x => x.Name).Select(x => new MemberDecisionView(
                x.PersonId, x.Name, string.Join(", ", members.Where(m => m.PersonId == x.PersonId).Select(m => m.RoleLabel).Distinct()), x.ResultCode, x.Remarks, x.DecidedAt, x.By, x.VersionNo,
                history.Where(h => h.DecisionId == x.Id).Select(h => h.View).ToList())).ToList())).ToList();
    }

    public async Task<BoardSettingView?> SettingViewAsync(Guid settingId, CancellationToken cancellationToken)
    {
        var setting = await db.BoardSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == settingId, cancellationToken).ConfigureAwait(false);
        if (setting is null)
        {
            return null;
        }

        var members = await (
            from m in db.BoardSettingMembers.AsNoTracking()
            where m.SettingId == settingId
            from a in db.Appointments.Where(x => x.Id == m.AppointmentId).DefaultIfEmpty()
            from p in db.Persons.Where(x => x.Id == m.PersonId).DefaultIfEmpty()
            orderby m.Id
            select new BoardSettingMemberView(m.RoleLabel, m.AppointmentId, a.Title, m.PersonId, p.FullName, m.IsMandatory))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new BoardSettingView(setting.Id, setting.OrderReference, setting.EffectiveFrom, setting.EffectiveTo, members);
    }

    public Task<Domain.Modules.Inventory.SerializedItem?> FindSerialAsync(Guid itemTypeId, string serialNumber, CancellationToken cancellationToken) =>
        db.SerializedItems.AsNoTracking().FirstOrDefaultAsync(i => i.ItemTypeId == itemTypeId && i.SerialNumber == serialNumber, cancellationToken);

    public async Task<Guid?> FindLotIdAsync(Guid itemTypeId, string lotNumber, CancellationToken cancellationToken) =>
        await db.Lots.AsNoTracking().Where(l => l.ItemTypeId == itemTypeId && l.LotNumber == lotNumber).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> SerialInStockAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        db.Holdings.AsNoTracking().AnyAsync(h => h.SerializedItemId == serializedItemId && h.Quantity > 0, cancellationToken);

    public Task<bool> SerialOnOpenDocumentAsync(Guid serializedItemId, Guid? exceptDocumentId, CancellationToken cancellationToken) =>
        (from l in db.DocumentLines.AsNoTracking()
         where l.SerializedItemId == serializedItemId && l.DocumentId != exceptDocumentId
         join d in db.Documents.AsNoTracking() on l.DocumentId equals d.Id
         where d.StatusCode == DocumentStatuses.Draft || d.StatusCode == DocumentStatuses.Submitted || d.StatusCode == DocumentStatuses.Approved
         select l.Id).AnyAsync(cancellationToken);

    public async Task<ReceiptVoucherView> VoucherAsync(Guid receiptId, CancellationToken cancellationToken)
    {
        var receipt = await db.ExpectedReceipts.AsNoTracking().FirstAsync(r => r.Id == receiptId, cancellationToken).ConfigureAwait(false);
        var expected = await (
            from l in db.ExpectedReceiptLines.AsNoTracking()
            where l.ReceiptId == receiptId
            join t in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals t.Id
            select new { t.Id, t.Nomenclature, l.ExpectedQuantity }).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (receipt.DocumentId is not { } documentId)
        {
            return new ReceiptVoucherView(null, null, null, false, [], expected.GroupBy(e => e.Id).Select(g => new VoucherComparisonRow(g.Key, g.First().Nomenclature, g.Sum(x => x.ExpectedQuantity), 0)).ToList());
        }

        var doc = await db.Documents.AsNoTracking().FirstAsync(d => d.Id == documentId, cancellationToken).ConfigureAwait(false);
        var lines = await (
            from l in db.DocumentLines.AsNoTracking()
            where l.DocumentId == documentId
            join t in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals t.Id
            from s in db.SerializedItems.AsNoTracking().Where(x => x.Id == l.SerializedItemId).DefaultIfEmpty()
            from lot in db.Lots.AsNoTracking().Where(x => x.Id == l.LotId).DefaultIfEmpty()
            orderby l.LineNo
            select new VoucherLineView(l.LineNo, t.Id, t.ItemCode, t.Nomenclature, t.TrackingModeCode, l.Quantity, l.SerializedItemId, s.SerialNumber, s.AssetId, s.ChcNumber,
                s.ManufacturerSerial, lot.LotNumber, l.LineRemarks)).ToListAsync(cancellationToken).ConfigureAwait(false);

        var names = expected.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First().Nomenclature);
        foreach (var line in lines)
        {
            names.TryAdd(line.ItemTypeId, line.Nomenclature);
        }

        var comparison = names.Select(n => new VoucherComparisonRow(n.Key, n.Value, expected.Where(e => e.Id == n.Key).Sum(e => e.ExpectedQuantity), lines.Where(l => l.ItemTypeId == n.Key).Sum(l => l.Quantity)))
            .OrderBy(r => r.Nomenclature).ToList();
        return new ReceiptVoucherView(documentId, doc.DocumentNumber, doc.StatusCode, false, lines, comparison, ReceiptAcceptanceRules.Preview(comparison));
    }

    public async Task<IReadOnlyList<ExpectedReceiptLine>> ExpectedLinesAsync(Guid receiptId, CancellationToken cancellationToken) =>
        await db.ExpectedReceiptLines.AsNoTracking().Where(l => l.ReceiptId == receiptId).OrderBy(l => l.LineNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReceiptDiscrepancyView>> DiscrepanciesAsync(Guid receiptId, CancellationToken cancellationToken) =>
        await (from rd in db.ReceiptDiscrepancies.AsNoTracking()
               where rd.ReceiptId == receiptId
               join d in db.Discrepancies.AsNoTracking() on rd.DiscrepancyId equals d.Id
               join t in db.ItemTypes.AsNoTracking() on d.ItemTypeId equals t.Id
               from s in db.SerializedItems.AsNoTracking().Where(x => x.Id == d.SerializedItemId).DefaultIfEmpty()
               orderby d.DiscrepancyNumber
               select new ReceiptDiscrepancyView(d.Id, d.DiscrepancyNumber, d.DiscrepancyTypeCode, d.StatusCode, t.Id, t.Nomenclature, s.SerialNumber, s.AssetId, d.QuantityDifference))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<Guid>> RoleHolderUserIdsAsync(string roleCode, Guid unitId, DateOnly day, CancellationToken cancellationToken) =>
        permanentIssue.GetRoleHolderUserIdsAsync(roleCode, unitId, day, cancellationToken);

    public Task<bool> NotificationExistsAsync(string dedupeKey, CancellationToken cancellationToken) =>
        db.Notifications.AsNoTracking().AnyAsync(x => x.DedupeKey == dedupeKey, cancellationToken);

    public async Task<IReadOnlyList<CheckDefinition>> DefinitionsAsync(Guid unitId, bool activeOnly, CancellationToken cancellationToken) =>
        await db.CheckDefinitions.Where(d => d.UnitId == unitId && (!activeOnly || d.IsActive)).OrderByDescending(d => d.IsActive).ThenBy(d => d.SortOrder).ThenBy(d => d.CreatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReceiptCheckDef>> ReceiptCheckDefsAsync(Guid receiptId, CancellationToken cancellationToken) =>
        await db.ReceiptCheckDefs.Where(d => d.ReceiptId == receiptId).OrderBy(d => d.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<CheckDecision?> FindDecisionAsync(Guid receiptCheckDefId, Guid personId, CancellationToken cancellationToken) =>
        db.CheckDecisions.FirstOrDefaultAsync(d => d.ReceiptCheckDefId == receiptCheckDefId && d.PersonId == personId, cancellationToken);

    public Task<ReceiptAttachment?> FindAttachmentAsync(Guid receiptId, Guid attachmentId, CancellationToken cancellationToken) =>
        db.ReceiptAttachments.FirstOrDefaultAsync(a => a.ReceiptId == receiptId && a.Id == attachmentId, cancellationToken);

    public Task<int> AttachmentCountAsync(Guid receiptId, CancellationToken cancellationToken) =>
        db.ReceiptAttachments.CountAsync(a => a.ReceiptId == receiptId && a.RemovedAt == null, cancellationToken);

    public void Add(object entity) => db.Add(entity);

    private static string StageOf(string status, DateTime? acceptedAt, DateTime? custodyAt) => status switch
    {
        ReceiptStatuses.Expected => ReceiptStages.BoardVerification,
        ReceiptStatuses.Certified => ReceiptStages.DraftVoucher,
        ReceiptStatuses.Drafted when custodyAt is not null => ReceiptStages.Completed,
        ReceiptStatuses.Drafted when acceptedAt is not null => ReceiptStages.KoteCustody,
        ReceiptStatuses.Drafted => ReceiptStages.QmAcceptance,
        _ => ReceiptStages.Cancelled,
    };

    private static string? ResponsibleOf(string status, DateTime? acceptedAt, DateTime? custodyAt) => status switch
    {
        ReceiptStatuses.Expected => "RECEIVING_BOARD",
        ReceiptStatuses.Certified => "KOTE_NCO",
        ReceiptStatuses.Drafted when custodyAt is not null => null,
        ReceiptStatuses.Drafted when acceptedAt is not null => "KOTE_JCO",
        ReceiptStatuses.Drafted => "QUARTERMASTER",
        _ => null,
    };
}
