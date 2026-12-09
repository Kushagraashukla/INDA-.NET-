namespace Inventory.Domain.Modules.Organization;

/// <summary>
/// Allowed parent/child level combination (table <c>org_level_rule</c>, DATABASE_DESIGN T06).
/// Pure junction: composite key, no surrogate id or row version.
/// </summary>
public sealed class LevelRule
{
    public Guid ParentLevelTypeId { get; set; }

    public LevelType? ParentLevelType { get; set; }

    public Guid ChildLevelTypeId { get; set; }

    public LevelType? ChildLevelType { get; set; }
}
