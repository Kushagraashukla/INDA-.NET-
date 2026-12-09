namespace Inventory.Domain.Modules.Personnel;

/// <summary>
/// Administrative flag on a person, e.g. missing items (table <c>per_flag</c>, DATABASE_DESIGN T16).
/// A flag records an issue; it is not a finding of responsibility.
/// </summary>
public sealed class PersonnelFlag
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid PersonId { get; set; }

    /// <summary>Lookup list <c>FLAG_TYPE</c>.</summary>
    public Guid FlagTypeValueId { get; set; }

    public required string Reason { get; set; }

    /// <summary>UTC.</summary>
    public DateTime RaisedAt { get; set; }

    /// <summary>UTC; null while the flag is open.</summary>
    public DateTime? ClearedAt { get; set; }

    /// <summary>Required once the flag is cleared.</summary>
    public string? ClearanceRemarks { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
