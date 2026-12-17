using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Demands;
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

    public async Task<IReadOnlyList<ReturnRequestSummary>> ListAsync(ReturnRequestFilter filter, CancellationToken cancellationToken)
    {
        var query = db.ReturnRequests.AsNoTracking().Where(x => x.UnitId == filter.UnitId);
        if (filter.PersonId is { } person)
        {
            query = query.Where(x => x.PersonId == person);
        }

        if (filter.StatusCode is { } status)
        {
            query = query.Where(x => x.StatusCode == status);
        }

        var rows = await query
            .Select(x => new { x.Id, x.ReturnNumber, x.UnitId, x.PersonId, x.StatusCode, x.RequestedAt, LineCount = db.ReturnLines.Count(l => l.RequestId == x.Id) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows
            .OrderByDescending(x => x.RequestedAt).ThenBy(x => x.ReturnNumber, StringComparer.Ordinal)
            .Select(x => new ReturnRequestSummary(x.Id, x.ReturnNumber, x.UnitId, x.PersonId, x.StatusCode, x.RequestedAt, x.LineCount))];
    }
}
