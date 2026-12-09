using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>
/// Ancestor walks over self-referencing trees with <c>WITH RECURSIVE</c> (DATABASE_DESIGN §4.2).
/// The depth bound stops the walk even if a cycle was ever written outside the application.
/// </summary>
internal static class HierarchyQueries
{
    private const int MaxDepth = 64;

    public static async Task<IReadOnlyList<Guid>> UnitAncestorsAsync(InventoryDbContext db, Guid unitId, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE a(id, depth) AS (
                SELECT parent_unit_id, 1 FROM org_unit WHERE id = {unitId} AND parent_unit_id IS NOT NULL
                UNION ALL
                SELECT u.parent_unit_id, a.depth + 1 FROM org_unit u JOIN a ON u.id = a.id
                WHERE u.parent_unit_id IS NOT NULL AND a.depth < {MaxDepth})
            SELECT id AS "Value" FROM a ORDER BY depth
            """).ToListAsync(cancellationToken).ConfigureAwait(false);

    public static async Task<IReadOnlyList<Guid>> CategoryAncestorsAsync(InventoryDbContext db, Guid categoryId, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE a(id, depth) AS (
                SELECT parent_category_id, 1 FROM inv_item_category WHERE id = {categoryId} AND parent_category_id IS NOT NULL
                UNION ALL
                SELECT c.parent_category_id, a.depth + 1 FROM inv_item_category c JOIN a ON c.id = a.id
                WHERE c.parent_category_id IS NOT NULL AND a.depth < {MaxDepth})
            SELECT id AS "Value" FROM a ORDER BY depth
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
}
