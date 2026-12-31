using Inventory.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>
/// Reads "All records": one small query per workflow table, each restricted to the user's own part (maker or any step actor), then merged.
/// A record that appears under two sources (for example a demand and its approval request) is shown once, under the more specific workflow.
/// </summary>
internal sealed class RecordQueryData(InventoryDbContext db) : IRecordQueryData
{
    private const int CapPerSource = 1000;

    public async Task<IReadOnlyList<MyRecord>> ForUserAsync(Guid u, MyRecordFilter f, CancellationToken ct)
    {
        var rows = new List<MyRecord>();
        var from = f.From;
        var to = f.To;

        // Approval requests: made by the user, or any step decided by the user (covers W1, duty indents, ordinary demands, documents ...).
        var requests = await db.ApprovalRequests.AsNoTracking()
            .Where(r => r.MakerUserId == u || db.ApprovalRequestSteps.Any(s => s.RequestId == r.Id && s.DecidedByUserId == u))
            .OrderByDescending(r => r.SubmittedAt).Take(CapPerSource)
            .Select(r => new { r.ActionCode, r.SubjectReference, r.StatusCode, r.SubmittedAt, r.SubjectType, r.SubjectId, r.ScopeUnitId, Made = r.MakerUserId == u })
            .ToListAsync(ct).ConfigureAwait(false);
        var approvalRows = requests.Select(r => new MyRecord(r.ActionCode, r.SubjectReference, null, r.StatusCode, r.SubmittedAt, r.SubjectType, r.SubjectId, r.ScopeUnitId, r.Made ? "MAKER" : "APPROVER")).ToList();

        // Demands the user raised; a W1 demand is told apart by its permanent-issue row.
        var demands = await db.Demands.AsNoTracking().Where(d => d.MakerUserId == u).OrderByDescending(d => d.CreatedAt).Take(CapPerSource)
            .Select(d => new { d.Id, d.DemandNumber, d.Purpose, d.StatusCode, d.CreatedAt, d.UnitId, Permanent = db.PermanentIssues.Any(p => p.DemandId == d.Id) })
            .ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(demands.Select(d => new MyRecord(d.Permanent ? "DMD.PERMANENT_ISSUE" : "DMD.DEMAND", d.DemandNumber, d.Purpose, d.StatusCode, d.CreatedAt, "dmd_demand", d.Id, d.UnitId, "MAKER")));

        var documents = await db.Documents.AsNoTracking().Where(d => d.MakerUserId == u || d.PostedByUserId == u || d.AcknowledgedByUserId == u)
            .OrderByDescending(d => d.CreatedAt).Take(CapPerSource)
            .Select(d => new { d.Id, d.DocumentNumber, d.DocumentKindCode, d.StatusCode, d.CreatedAt, d.UnitId, Made = d.MakerUserId == u })
            .ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(documents.Select(d => new MyRecord("DOC." + d.DocumentKindCode, d.DocumentNumber, null, d.StatusCode, d.CreatedAt, "trx_document", d.Id, d.UnitId, d.Made ? "MAKER" : "WORKER")));

        var returns = await db.ReturnRequests.AsNoTracking()
            .Where(r => r.RequestedByUserId == u || r.ReceivedByUserId == u || r.VerifiedByUserId == u || r.AccountedByUserId == u)
            .OrderByDescending(r => r.RequestedAt).Take(CapPerSource)
            .Select(r => new { r.Id, r.ReturnNumber, r.StatusCode, r.RequestedAt, r.UnitId, Made = r.RequestedByUserId == u })
            .ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(returns.Select(r => new MyRecord("RETURN", r.ReturnNumber, null, r.StatusCode, r.RequestedAt, "dmd_return_request", r.Id, r.UnitId, r.Made ? "MAKER" : "WORKER")));

        var transfers = await db.TransferRequests.AsNoTracking()
            .Where(t => t.RequestedByUserId == u || t.ApprovedByUserId == u || t.PreparedByUserId == u || t.VerifiedByUserId == u || t.CarrierRecordedByUserId == u || t.ReceivedByUserId == u || t.AccountedByUserId == u)
            .OrderByDescending(t => t.RequestedAt).Take(CapPerSource)
            .Select(t => new { t.Id, t.TransferNumber, t.StatusCode, t.RequestedAt, t.UnitId, Made = t.RequestedByUserId == u })
            .ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(transfers.Select(t => new MyRecord("TRANSFER", t.TransferNumber, null, t.StatusCode, t.RequestedAt, "dmd_transfer_request", t.Id, t.UnitId, t.Made ? "MAKER" : "WORKER")));

        // Daily duty issue: the indent, for whoever raised or decided it or prepared, verified, handed over or returned one of its lines.
        var indents = await db.DutyIndents.AsNoTracking()
            .Where(i => i.RaisedByUserId == u || i.DecisionByUserId == u
                || db.DutyIssueLines.Any(l => l.IndentId == i.Id && (l.PreparedByUserId == u || l.VerifiedByUserId == u || l.AcknowledgementRecordedByUserId == u || l.ReturnedByUserId == u || l.ReturnVerifiedByUserId == u)))
            .OrderByDescending(i => i.CreatedAt).Take(CapPerSource)
            .Select(i => new { i.Id, i.IndentNumber, i.StatusCode, i.CreatedAt, i.UnitId, Made = i.RaisedByUserId == u })
            .ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(indents.Select(i => new MyRecord("DMD.DUTY_INDENT", i.IndentNumber, null, i.StatusCode, i.CreatedAt, "dmd_duty_indent", i.Id, i.UnitId, i.Made ? "MAKER" : "WORKER")));

        var flows = await (from r in db.RepairFlows.AsNoTracking()
                           join s in db.SerializedItems.AsNoTracking() on r.SerializedItemId equals s.Id
                           where r.OpenedByUserId == u
                           orderby r.OpenedAt descending
                           select new { r.Id, s.SerialNumber, r.OpenedAt })
            .Take(CapPerSource).ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(flows.Select(r => new MyRecord("FAULTY", r.SerialNumber, null, "OPEN", r.OpenedAt, "mnt_repair_flow", r.Id, Guid.Empty, "MAKER")));

        var inspections = await db.Inspections.AsNoTracking().Where(i => i.RecordedByUserId == u).OrderByDescending(i => i.InspectedAt).Take(CapPerSource)
            .Select(i => new { i.Id, i.InspectionNumber, i.StatusCode, i.InspectedAt, i.UnitId }).ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(inspections.Select(i => new MyRecord("INSPECTION", i.InspectionNumber, null, i.StatusCode, i.InspectedAt, "mnt_inspection", i.Id, i.UnitId, "MAKER")));

        var receipts = await db.ExpectedReceipts.AsNoTracking()
            .Where(r => r.CreatedByUserId == u || r.CertifiedByUserId == u || r.AcceptedByUserId == u || r.CustodyByUserId == u)
            .OrderByDescending(r => r.CreatedAt).Take(CapPerSource)
            .Select(r => new { r.Id, r.ReceiptNumber, r.StatusCode, r.CreatedAt, r.UnitId, Made = r.CreatedByUserId == u }).ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(receipts.Select(r => new MyRecord("RECEIPT", r.ReceiptNumber, null, r.StatusCode, r.CreatedAt, "rcp_expected_receipt", r.Id, r.UnitId, r.Made ? "MAKER" : "WORKER")));

        var registrations = await db.WeaponRegistrations.AsNoTracking()
            .Where(r => r.SubmittedByUserId == u || r.DecisionByUserId == u || r.DocumentGeneratedByUserId == u || r.SignedConfirmedByUserId == u)
            .OrderByDescending(r => r.SubmittedAt).Take(CapPerSource)
            .Select(r => new { r.Id, r.RegistrationNumber, r.StatusCode, r.SubmittedAt, r.UnitId, Made = r.SubmittedByUserId == u }).ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(registrations.Select(r => new MyRecord("WEAPON_REGISTRATION", r.RegistrationNumber, null, r.StatusCode, r.SubmittedAt, "rcp_weapon_registration", r.Id, r.UnitId, r.Made ? "MAKER" : "WORKER")));

        var ammunition = await db.AmmunitionRequirements.AsNoTracking().Where(r => r.SubmittedByUserId == u).OrderByDescending(r => r.SubmittedAt).Take(CapPerSource)
            .Select(r => new { r.Id, r.RequirementNumber, r.Purpose, r.StatusCode, r.SubmittedAt, r.UnitId }).ToListAsync(ct).ConfigureAwait(false);
        rows.AddRange(ammunition.Select(r => new MyRecord("AMMUNITION", r.RequirementNumber, r.Purpose, r.StatusCode, r.SubmittedAt, "amm_requirement", r.Id, r.UnitId, "MAKER")));

        // One line per record: the rows of the specific workflow tables win over the generic approval-request row of the same subject.
        var seen = new HashSet<Guid>();
        var merged = new List<MyRecord>();
        foreach (var row in rows.Concat(approvalRows))
        {
            if (row.SubjectId == Guid.Empty || seen.Add(row.SubjectId))
            {
                merged.Add(row);
            }
        }

        var search = f.Search?.Trim();
        return [.. merged.Where(r =>
            (string.IsNullOrEmpty(search) || r.Number.Contains(search, StringComparison.OrdinalIgnoreCase) || (r.Summary?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
            && (string.IsNullOrEmpty(f.WorkflowCode) || r.WorkflowCode == f.WorkflowCode || (f.WorkflowCode == "DOC" && r.WorkflowCode.StartsWith("DOC.", StringComparison.Ordinal)))
            && (string.IsNullOrEmpty(f.StatusCode) || r.StatusCode == f.StatusCode)
            && (from is null || r.At >= from) && (to is null || r.At < to))];
    }
}
