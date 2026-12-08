namespace Inventory.Domain.Modules.Administration;

/// <summary>
/// One value of a classification list (table <c>adm_lookup_value</c>, DATABASE_DESIGN T04).
/// Values are deactivated, never deleted.
/// </summary>
public sealed class LookupValue
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid LookupListId { get; set; }

    public LookupList? LookupList { get; set; }

    /// <summary>Stable code, unique within its list.</summary>
    public required string ValueCode { get; set; }

    /// <summary>Default (English) label.</summary>
    public required string Name { get; set; }

    /// <summary>Optional local-language label.</summary>
    public string? NameLocal { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
