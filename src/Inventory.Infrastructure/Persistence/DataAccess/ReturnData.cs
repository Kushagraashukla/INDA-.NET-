using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Persistence and read models of the W3 return request. Reads are no-tracking; <c>Find…</c> return tracked entities.</summary>
internal sealed class ReturnData(InventoryDbContext db) : IReturnData
{
    private static readonly string[] OpenLineStatuses = [ReturnLineStatuses.Expected, ReturnLineStatuses.Received];

    public void Add(object entity) => db.Add(entity);

    public Task<ReturnRequest?> FindRequestAsync(Guid id, CancellationToken cancellationToken) =>
        db.ReturnRequests.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ReturnLine>> GetLinesAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.ReturnLines.AsNoTracking().Where(x => x.RequestId == requestId).OrderBy(x => x.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReturnLine>> FindLinesForUpdateAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.ReturnLines.Where(x => x.RequestId == requestId).OrderBy(x => x.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlySet<Guid>> GetIssueLinesWithOpenReturnAsync(IReadOnlyCollection<Guid> issueLineIds, CancellationToken cancellationToken)
    {
        var open = await db.ReturnLines.AsNoTracking()
            .Where(x => issueLineIds.Contains(x.IssueLineId) && OpenLineStatuses.Contains(x.LineStatusCode))
            .Select(x => x.IssueLineId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return open.ToHashSet();
    }

    public async Task<IReadOnlyList<ReturnLine>> FindLinesByReturnDocumentLinesAsync(IReadOnlyCollection<Guid> returnDocumentLineIds, CancellationToken cancellationToken) =>
        await db.ReturnLines.Where(x => x.ReturnDocumentLineId != null && returnDocumentLineIds.Contains(x.ReturnDocumentLineId.Value)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReturnRequest>> GetOpenRequestsOfPersonAsync(Guid personId, CancellationToken cancellationToken) =>
        await db.ReturnRequests.AsNoTracking()
            .Where(x => x.PersonId == personId && x.StatusCode != ReturnRequestStatuses.Closed && x.StatusCode != ReturnRequestStatuses.Cancelled)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Discrepancy>> GetOpenDiscrepanciesOfPersonAsync(Guid personId, CancellationToken cancellationToken) =>
        await db.Discrepancies.AsNoTracking()
            .Where(d => d.ResponsiblePersonId == personId && d.StatusCode != DiscrepancyStatuses.Resolved && d.StatusCode != DiscrepancyStatuses.Cancelled)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DutyIssueLine>> GetDutyLinesHeldByPersonAsync(Guid personId, CancellationToken cancellationToken) =>
        await db.DutyIssueLines.AsNoTracking()
            .Where(l => l.PersonId == personId
                && (l.StatusCode == DutyIssueStatuses.Issued || l.StatusCode == DutyIssueStatuses.HandedOver || l.StatusCode == DutyIssueStatuses.ReturnPrepared))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<(string Code, string Name)?> FindLookupValueAsync(Guid valueId, CancellationToken cancellationToken)
    {
        var value = await db.LookupValues.AsNoTracking().Where(v => v.Id == valueId).Select(v => new { v.ValueCode, v.Name }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return value is null ? null : (value.ValueCode, value.Name);
    }

    public async Task<IReadOnlyList<DocumentLine>> GetIssueLinesOfPersonAsync(Guid personId, CancellationToken cancellationToken) =>
        await db.DocumentLines.AsNoTracking()
            .Where(l => l.PersonId == personId
                && db.Documents.Any(d => d.Id == l.DocumentId && d.DocumentKindCode == DocumentKinds.Issue && d.StatusCode == DocumentStatuses.Posted))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReturnRequestSummary>> ListAsync(ReturnRequestFilter filter, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter.UnitId, cancellationToken).ConfigureAwait(false);
        var query = db.ReturnRequests.AsNoTracking().Where(x => units.Contains(x.UnitId));
        if (filter.PersonId is { } person)
        {
            query = query.Where(x => x.PersonId == person);
        }

        if (filter.StatusCode is { } status)
        {
            query = query.Where(x => x.StatusCode == status);
        }

        var rows = await query
            .Select(x => new { x.Id, x.ReturnNumber, x.UnitId, x.PersonId, x.StatusCode, x.RequestedAt, LineCount = db.ReturnLines.Count(l => l.RequestId == x.Id), PersonName = db.Persons.Where(p => p.Id == x.PersonId).Select(p => p.FullName).FirstOrDefault() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows
            .OrderByDescending(x => x.RequestedAt).ThenBy(x => x.ReturnNumber, StringComparer.Ordinal)
            .Select(x => new ReturnRequestSummary(x.Id, x.ReturnNumber, x.UnitId, x.PersonId, x.StatusCode, x.RequestedAt, x.LineCount, x.PersonName))];
    }

    public async Task<IReadOnlyList<ReturnableAssignment>> GetReturnableAssignmentsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        var people = db.Postings.AsNoTracking().Where(p => p.ToDate == null && units.Contains(p.UnitId)).Select(p => p.PersonId);
        var rows = await db.Assignments.AsNoTracking()
            .Where(a => a.StatusCode == AssignmentStatuses.Active && a.PersonId != null && people.Contains(a.PersonId.Value))
            .Select(a => new { a.Id, a.AssignmentNumber, a.AssignmentTypeCode, a.PersonId, a.TeamId, a.UnitId, a.IssueDocumentId, a.StartDate, a.ExpectedEndDate, a.StatusCode, Holder = db.Persons.Where(p => p.Id == a.PersonId).Select(p => p.FullName).FirstOrDefault() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.OrderByDescending(a => a.StartDate).ThenBy(a => a.AssignmentNumber, StringComparer.Ordinal)
            .Select(a => new ReturnableAssignment(a.Id, a.AssignmentNumber, a.AssignmentTypeCode, a.PersonId, a.TeamId, a.UnitId, a.IssueDocumentId, a.StartDate, a.ExpectedEndDate, a.StatusCode, a.Holder))];
    }

    public async Task<(Guid? PersonId, IReadOnlyList<DocumentLine> Lines)?> GetAssignmentIssueLinesAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var assignment = await db.Assignments.AsNoTracking().Where(a => a.Id == assignmentId).Select(a => new { a.PersonId, a.IssueDocumentId }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (assignment is null)
        {
            return null;
        }

        var lines = await db.DocumentLines.AsNoTracking().Where(l => l.DocumentId == assignment.IssueDocumentId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return (assignment.PersonId, lines);
    }

    /// <summary>The unit and every unit below it. The unit tree is small, so it is walked in memory.</summary>
    private async Task<List<Guid>> SubtreeAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var all = await db.Units.AsNoTracking().Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<Guid> { unitId };
        for (var i = 0; i < result.Count; i++)
        {
            result.AddRange(all.Where(u => u.ParentUnitId == result[i]).Select(u => u.Id));
        }

        return result;
    }
}
