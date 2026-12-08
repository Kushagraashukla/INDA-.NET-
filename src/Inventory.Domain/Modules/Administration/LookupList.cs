namespace Inventory.Domain.Modules.Administration;

/// <summary>
/// A named classification list such as <c>RANK</c> or <c>UNIT_OF_MEASURE</c>
/// (table <c>adm_lookup_list</c>, DATABASE_DESIGN T03).
/// </summary>
public sealed class LookupList
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Unique list code.</summary>
    public required string ListCode { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    /// <summary>System lists are referenced by code and cannot be removed.</summary>
    public bool IsSystem { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;

    public ICollection<LookupValue> Values { get; } = new List<LookupValue>();
}
