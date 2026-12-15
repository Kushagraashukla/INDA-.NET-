namespace Inventory.Domain.Modules.Transactions;

/// <summary>
/// Timeline validity for serialized items (DATABASE_DESIGN §7.2.5, review F-C4): replaying an
/// item's ledger in effective-time order, including new entries, every exit (−1) must leave a
/// position the item actually occupied at that time, and the item is never in two places.
/// </summary>
public static class SerializedTimeline
{
    /// <param name="entries">Entries of one serialized item: existing ones and the ones about to be posted.</param>
    /// <returns>Null when consistent; otherwise a description of the first impossible step.</returns>
    public static string? FindViolation(IEnumerable<(DateTime EffectiveAt, long Order, StockFacets Facets, int Delta)> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        StockFacets? position = null;
        foreach (var entry in entries.OrderBy(e => e.EffectiveAt).ThenBy(e => e.Order))
        {
            if (entry.Delta < 0)
            {
                if (position is null || position != entry.Facets)
                {
                    return $"At {entry.EffectiveAt:yyyy-MM-dd HHmm} Hrs UTC the item was not at the position this movement takes it from.";
                }

                position = null;
            }
            else
            {
                if (position is not null)
                {
                    return $"At {entry.EffectiveAt:yyyy-MM-dd HHmm} Hrs UTC the item would be in two places at once.";
                }

                position = entry.Facets;
            }
        }

        return null;
    }
}
