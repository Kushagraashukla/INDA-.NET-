namespace Inventory.Domain.Modules.Organization;

/// <summary>
/// Tree rules for single-parent hierarchies (units, item categories). Cycle prevention is a
/// domain rule because SQLite triggers cannot use recursive CTEs (DATABASE_DESIGN V-11).
/// </summary>
public static class UnitHierarchy
{
    /// <summary>
    /// Whether making <paramref name="newParentId"/> the parent of <paramref name="nodeId"/> would
    /// create a cycle, given the ancestors of the new parent (nearest first, any order accepted).
    /// </summary>
    public static bool WouldCreateCycle(Guid nodeId, Guid newParentId, IEnumerable<Guid> ancestorsOfNewParent)
    {
        ArgumentNullException.ThrowIfNull(ancestorsOfNewParent);
        return newParentId == nodeId || ancestorsOfNewParent.Contains(nodeId);
    }
}
