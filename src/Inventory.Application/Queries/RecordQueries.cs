using Inventory.Application.Common.Abstractions;

namespace Inventory.Application.Queries;

/// <summary>One record that passed through a workflow and that the signed-in person made, decided or worked on.</summary>
public sealed record MyRecord(
    string WorkflowCode, string Number, string? Summary, string StatusCode, DateTime At, string SubjectType, Guid SubjectId, Guid UnitId, string MyRole);

/// <summary>Filters of "All records": free text (number or summary), workflow, status and a date range; paging is applied after sorting newest first.</summary>
public sealed record MyRecordFilter(string? Search, string? WorkflowCode, string? StatusCode, DateTime? From, DateTime? To);

/// <summary>Port of the "All records" read; implemented in Infrastructure.</summary>
public interface IRecordQueryData
{
    /// <summary>Every record the user made, decided a step of, or worked on, from all workflows (capped per source).</summary>
    Task<IReadOnlyList<MyRecord>> ForUserAsync(Guid userId, MyRecordFilter filter, CancellationToken cancellationToken);
}

/// <summary>
/// "All records" of a portal: every record, from every workflow, that went through the signed-in person's hands (raised, prepared, verified,
/// approved, received, accounted ...). Nothing is added from other people's records, so the list never shows what the person had no part in.
/// </summary>
public sealed class RecordQueries(IRecordQueryData data, IAccessControl access)
{
    public async Task<Page<MyRecord>> MineAsync(MyRecordFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var all = await data.ForUserAsync(user, filter, cancellationToken).ConfigureAwait(false);
        var take = Math.Clamp(page.Take, 1, 200);
        var skip = Math.Max(0, page.Skip);
        return new Page<MyRecord>([.. all.OrderByDescending(r => r.At).Skip(skip).Take(take)], all.Count, skip, take);
    }
}
